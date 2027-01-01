"""Stage and verify one complete five-plugin release before publishing it."""
import json
import re
import struct
from datetime import datetime
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from tempfile import TemporaryDirectory
from typing import NamedTuple
from xml.etree import ElementTree
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


def release_identity(version):
    # Keep vN for the original 0.0.N series. Dropping the major or minor
    # elsewhere would make 0.1.0 and 1.0.0 overwrite the same archive.
    if (not version or not re.fullmatch(r"(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}", version)
            or version == "0.0.0" or max(map(int, version.split("."))) > 65534):
        raise ValueError(f"Invalid Rat Lab release version: {version!r}")
    tag = "v" + version.removeprefix("0.0.")
    return tag, f"RatLab-{tag}-Friends.zip"


def includes_notices(version):
    # The already issued v39 bundle must retain its original inventory.
    return tuple(map(int, version.split("."))) >= (0, 0, 40)


ROOT = Path(__file__).resolve().parents[1]
ARTIFACTS = ROOT / ".artifacts"
DIST = ARTIFACTS / "dist"
PLUGINS = ("API", "Config", "QoL", "Advanced", "Rooms")
PROPS = ElementTree.parse(ROOT / "Directory.Build.props")
VERSION = PROPS.findtext(".//Version")
MATCH_PREFIX = "ratlab.advanced."
# BepInEx 5 keys its plugin metadata cache by path and file time. Use a stable time per release.
ZIP_TIME = datetime.fromisoformat(PROPS.findtext(".//PackageTimestamp")).timetuple()[:6]
RELEASE, BUNDLE = release_identity(VERSION)
PUBLIC_BUNDLE = f"RatLab-{RELEASE}.zip"
MANIFEST = "SHA256SUMS.txt"
INCLUDE_NOTICES = includes_notices(VERSION)
SOURCES = json.loads((ROOT / "notices/sources.json").read_text(encoding="utf-8"))
LICENSE_MEMBER = "RatLab-Docs/LICENSE.txt"
NOTICE_MEMBER = "RatLab-Docs/THIRD-PARTY-NOTICES.txt"
SOURCE_MEMBER = f"RatLab-Docs/UnityDoorstop-{SOURCES['UnityDoorstop']['version']}-source.zip"


def references_only(text, archive):
    return set(re.findall(r"(?<![\w.-])RatLab-[\w.-]+\.zip(?![\w.-])", text, re.ASCII | re.I)) == {archive}


# Repository guides and tools are validated separately from the installation inventory.
# The editor targets a room file format, independently of the plugin version.
GUIDES = {
    "RatLab-Docs/README.txt": f"# Rat Lab {RELEASE} 安装与开房指南",
    "RatLab-Docs/README.en.md": f"# Rat Lab {RELEASE} · Installation and first game",
    "RatLab-Docs/Maps.txt": f"Rat Lab {RELEASE} 地图指南",
}
PAGES = {
    "RatLab-Docs/RatLab-Guide.html": ("guide", VERSION),
    "RatLab-Docs/RatLab-Roles.html": ("roles", VERSION),
    "RatLab-Docs/room-editor.html": ("room-editor", "RatLab.Rooms/1"),
}
DOCUMENTS = GUIDES.keys() | PAGES.keys()


def check_channels(name, text, channels):
    # Ignore config filenames such as ratlab.advanced.cfg, but reject mixed old and new channels.
    for prefix, expected in channels:
        pattern = rf"(?<![\w.-]){re.escape(prefix)}v?\d[\w.-]*"
        found = {value.rstrip(".") for value in re.findall(pattern, text, re.ASCII | re.I)}
        if found != {expected}:
            raise ValueError(f"{name}: expected only channel {expected}")


def check_document(name, text, channels=None):
    if name in GUIDES:
        first = text.partition("\n")[0].rstrip("\r")
        title = GUIDES[name]
        versions = re.findall(r"(?:插件|Plugins)\s+(\d+(?:\.\d+)+)(?![\w-]|\.\d)", text)
        if (not references_only(text, PUBLIC_BUNDLE) or not (first == title or first.startswith(title + " · ")) or
                set(versions) != {VERSION}):
            raise ValueError(f"Wrong release or guide in {name}")
        # Legacy ZIP preflight can validate the match channel without a source checkout.
        check_channels(name, text, channels or ((MATCH_PREFIX, MATCH_PREFIX + VERSION),))
        return

    role, version = PAGES[name]
    # Check the two identifiers on the root element, not a string in the body.
    root = re.match(r"\s*<!doctype html>\s*<html\s+([^>]*)>", text, re.I)
    attrs = re.findall(r'\bdata-ratlab-(page|version)\s*=\s*"([^"]*)"', root[1] if root else "")
    # Role cards use CSS radio buttons. The guide and editor use inline JavaScript.
    complete = ("</article>" in text and "<script" not in text.lower()) if role == "roles" else "</script>" in text
    if (sorted(attrs) != [("page", role), ("version", version)] or not complete or
            not text.rstrip().endswith("</html>") or "<main" not in text or "</main>" not in text or
            "<style" not in text or "</style>" not in text):
        raise ValueError(f"Wrong or incomplete offline page in {name}")


def project_license():
    try:
        text = (ROOT / "LICENSE").read_text(encoding="utf-8-sig")
    except OSError as exc:
        raise ValueError("Missing Rat Lab LICENSE") from exc
    if not text.startswith("MIT License\n") or "Permission is hereby granted" not in text or "TNTcraft" not in text:
        raise ValueError("Expected Rat Lab's MIT LICENSE")
    return text.encode("utf-8")


def source_channels():
    sources = {}

    def constant(file, name, expression=r'"([^"]+)"'):
        if file not in sources:
            sources[file] = (ROOT / file).read_text(encoding="utf-8-sig")
        pattern = rf"^\s*(?:public|internal|private)\s+const\s+string\s+{name}\s*=\s*([^;]+);"
        values = re.findall(pattern, sources[file], re.M)
        match = re.fullmatch(expression, values[0].strip()) if len(values) == 1 else None
        if not match:
            raise ValueError(f"{file}: missing or unexpected {name} constant")
        return match[1]

    constant("src/RatLab.API/Panel.cs", "Version", r"(BuildInfo\.Version)")
    # The lobby has its own revision. Match traffic follows the API build exactly.
    lobby = constant("src/RatLab.API/LobbySync.cs", "Channel")
    advanced = constant("src/RatLab.Advanced/Network/Session.cs", "Channel",
                        rf'"({re.escape(MATCH_PREFIX)})"\s*\+\s*RatLab\.API\.Panel\.Version') + VERSION
    plugin = "extensions/RatLab.Rooms/RoomsPlugin.cs"
    constant(plugin, "Version", r"(Panel\.Version)")
    revision = constant("extensions/RatLab.Rooms/RoomSync.cs", "Channel",
                        r'RoomsPlugin\.Id\s*\+\s*"(\.\d+\.)"\s*\+\s*RoomsPlugin\.Version')
    room_id = constant(plugin, "Id")
    return (
        (lobby.rpartition(".")[0] + ".", lobby),
        (MATCH_PREFIX, advanced),
        (room_id + ".", room_id + revision + VERSION),
    )


def install_notes(channels=None):
    notes = (ROOT / "docs/install.md").read_text(encoding="utf-8-sig")
    header = notes.partition("\n")[0]
    if not references_only(notes, PUBLIC_BUNDLE):
        raise ValueError(f"docs/install.md: expected only {PUBLIC_BUNDLE}")
    check_channels("docs/install.md", notes, channels or source_channels())
    for value in (RELEASE, VERSION):
        if not re.search(rf"(?<![\w.-]){re.escape(value)}(?![\w.-])", header, re.ASCII):
            raise ValueError(f"docs/install.md: missing current {value}")
    return notes.encode("utf-8-sig")


def write_package(target, entries):
    with ZipFile(target, "w") as archive:
        for path, data in sorted(entries.items()):
            entry = ZipInfo(path, ZIP_TIME)
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            archive.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=9)
    with ZipFile(target) as archive:
        if archive.namelist() != sorted(entries) or archive.testzip() is not None:
            raise ValueError(f"Archive validation failed: {target.name}")
        for key, value in entries.items():
            if archive.read(key) != value:
                raise ValueError(f"Round-trip mismatch: {key}")
    return f"{sha256(target.read_bytes()).hexdigest()}  {target.name}"


def loader_files():
    version = PROPS.findtext(".//BepInExVersion")
    archive = ROOT / ".deps" / f"BepInEx_win_x64_{version}.zip"
    data = archive.read_bytes()
    if sha256(data).hexdigest() != PROPS.findtext(".//BepInExSha256"):
        raise ValueError("BepInEx archive checksum mismatch. Run eng/prepare.ps1 first.")
    with ZipFile(BytesIO(data)) as loader:
        return {("RatLab-Docs/BepInEx-changelog.txt" if name == "changelog.txt" else name): loader.read(name)
                for name in loader.namelist() if not name.endswith("/")}


def notice_files(loader, source=None):
    """Verify the six original license texts and the matching opaque Doorstop source archive."""
    directory = ROOT / "notices"
    if set(SOURCES) != {file.stem for file in directory.glob("*.txt")}:
        raise ValueError("Upstream notice inventory differs from notices/sources.json")
    declared = {filename for record in SOURCES.values() for filename in record["files"].split(", ")}
    if any(Path(name).name not in declared for name in loader if name.lower().endswith(".dll")):
        raise ValueError("Unlisted loader DLL. Review notices/sources.json")
    if SOURCES["BepInEx"]["version"] != PROPS.findtext(".//BepInExVersion"):
        raise ValueError("Review notices/sources.json for this BepInEx version")
    doorstop = SOURCES["UnityDoorstop"]
    version = doorstop["version"]
    if loader.get(".doorstop_version") != version.encode():
        raise ValueError("BepInEx .doorstop_version does not match notices/sources.json")
    filename = Path(SOURCE_MEMBER).name
    if source is None:
        try:
            source = (ROOT / ".deps" / filename).read_bytes()
        except OSError:
            raise ValueError("Cannot read UnityDoorstop source. Run ./eng/prepare.ps1 -ForPackage first.") from None
    if sha256(source).hexdigest() != doorstop["source_sha256"]:
        raise ValueError("UnityDoorstop source checksum mismatch. Check notices/sources.json")

    # Check the pinned upstream bytes before parsing any ZIP entries. Never unpack or run them.
    prefix = f"UnityDoorstop-{version}/"
    with ZipFile(BytesIO(source)) as archive:
        paths = archive.namelist()
        required = ("LICENSE", "build.ps1", "xmake.lua", "src/windows/entrypoint.c")
        if (archive.comment != doorstop["source_commit"].encode() or len(paths) != len(set(paths))
                or any(not name.startswith(prefix) or ".." in name.split("/") for name in paths)
                or any(prefix + name not in paths for name in required)):
            raise ValueError("Unexpected UnityDoorstop source revision or archive layout")
        license_text = archive.read(prefix + "LICENSE")

    parts = [("Rat Lab / Third-party notices\n"
              "These terms apply to the listed loader components. Rat Lab has separate authorship.\n"
              "UnityDoorstop is included as winhttp.dll. The adjacent source ZIP is provided for reference.\n"
              "It is not an installer. You do not need to unpack or run it to play.\n"
              "第三方许可仅适用于列出的加载器组件。旁边的源码包供查阅，游玩无需解压或运行它。\n"
              f"Source file: {filename}\nSource URL: {doorstop['source_url']}\n"
              f"Source revision: {doorstop['source_commit']}\nSource SHA-256: {doorstop['source_sha256']}\n").encode()]
    for name, record in SOURCES.items():
        try:
            text = (directory / f"{name}.txt").read_bytes()
        except OSError:
            raise ValueError(f"Missing upstream notice for {name}") from None
        if sha256(text).hexdigest() != record["sha256"]:
            raise ValueError(f"License checksum mismatch for {name}")
        if name == "UnityDoorstop" and text != license_text:
            raise ValueError("UnityDoorstop LICENSE differs from the pinned source")
        header = (f"\n\n===== {name} {record['version']} ({record['license']}) =====\n"
                  f"Files: {record['files']}\nLicense URL: {record['url']}\n"
                  f"License SHA-256: {record['sha256']}\n\n")
        parts.extend((header.encode(), text))
    return {NOTICE_MEMBER: b"".join(parts), SOURCE_MEMBER: source}


def distribution_inputs():
    entries = loader_files()
    if INCLUDE_NOTICES:
        entries.update(notice_files(entries))
    return entries


def publish(stage, destination, *archives):
    # Only the manifest identifies a complete set. Retire it first and restore it last.
    destination.mkdir(exist_ok=True)
    previous = destination.with_name(f".{destination.name}-publishing")
    previous.mkdir()  # Exclusive. An interrupted rollback leaves originals outside the temporary tree.
    names = (*archives, MANIFEST)
    try:
        for name in (MANIFEST, *archives):
            current = destination / name
            if current.is_symlink() or (current.exists() and not current.is_file()):
                raise ValueError(f"Expected a regular file: {current}")
            if current.exists():
                current.replace(previous / name)
        for name in names:
            (stage / name).replace(destination / name)
        previous.rename(stage / "previous")
    except BaseException:
        # Ctrl+C can arrive after a move succeeds but before Python returns from it.
        # Once the backup is inside this stage the new set is committed.
        if (stage / "previous").is_dir():
            raise
        for name in reversed(names):
            incoming = stage / name
            current = destination / name
            if not incoming.exists() and current.is_file():
                current.replace(incoming)
        for name in names:
            saved = previous / name
            if saved.exists():
                saved.replace(destination / name)
        previous.rmdir()
        raise


class PluginMetadata(NamedTuple):
    start: int
    stop: int
    sizes: list[int]
    widths: tuple[int, ...]
    strings: memoryview
    blobs: memoryview
    heaps: int
    attribute: struct.Struct

    def table(self, data, index):
        start = self.start + sum(n * w for n, w in zip(self.sizes[:index], self.widths))
        return memoryview(data)[start:start + self.sizes[index] * self.widths[index]]


def table_rows(data, begin, end, strings, blobs):
    # ECMA-335 II.22 and II.24.2.6. Advanced can outgrow a 16-bit string or blob
    # index before any of the tables require wider indices (except HasCustomAttribute).
    if end - begin < 24 or data[begin:begin + 6] != b"\0\0\0\0\x02\0" or data[begin + 7] != 1:
        return None
    heaps = data[begin + 6]
    if heaps & ~5:
        return None
    mask = struct.unpack_from("<Q", data, begin + 8)[0]
    rows = begin + 24 + mask.bit_count() * 4
    if mask >> 45 or rows >= end:
        return None
    counts = iter(struct.unpack_from(f"<{mask.bit_count()}I", data, begin + 24))
    sizes = [next(counts) if mask & (1 << i) else 0 for i in range(45)]
    if sizes[0] != 1 or max(sizes) >= 1 << 13:
        return None
    parents = (6, 4, 1, 2, 8, 9, 10, 0, 14, 23, 20, 17, 26, 27, 32, 35, 38, 39, 40, 42, 44, 43)
    owner = "I" if any(sizes[i] >= 1 << 11 for i in parents) else "H"
    s = 4 if heaps & 1 else 2  # #Strings
    b = 4 if heaps & 4 else 2  # #Blob
    attribute = struct.Struct("<" + owner + "H" + ("I" if b == 4 else "H"))
    # Row widths in table ID order (hex), including optional pointer tables.
    widths = (
        8 + s, 2 + 2*s, 10 + 2*s, 2, 2 + s + b, 2, 10 + s + b, 2,         # 00–07
        4 + s, 4, 2 + s + b, 4 + b, attribute.size, 2 + b, 4 + b, 8,     # 08–0f
        6, b, 4, 2, 4 + s, 4, 2, 2 + s + b, 6, 6, s, b, 6 + s, 6, 8, 4, # 10–1f
        16 + b + 2*s, 4, 12, 12 + 2*b + 2*s, 6, 14, 4 + s + b, 10 + 2*s, # 20–27
        10 + s, 4, 6 + s, 2 + b, 4,                                      # 28–2c
    )
    stop = rows + sum(n * width for n, width in zip(sizes, widths))
    if not 0 <= end - stop <= 4 or any(data[stop:end]):
        return None
    return PluginMetadata(rows, stop, sizes, widths, strings, blobs, heaps, attribute)


def plugin_metadata(data):
    """Locate CLI tables and heaps, keeping their bounds separate (ECMA-335 II.24)."""
    try:
        return parse_metadata(data)
    except (ValueError, struct.error):
        return None


def parse_metadata(data):
    def u32(at):
        return struct.unpack_from("<I", data, at)[0]

    # Follow the PE directory rather than trusting a BSJB sequence in a resource.
    pe = u32(0x3c)
    if pe < 64 or data[pe:pe + 4] != b"PE\0\0":
        return None
    count, size, magic = struct.unpack_from("<H12xH2xH", data, pe + 6)
    directory = {0x10b: 96, 0x20b: 112}.get(magic)
    optional = pe + 24
    sections = optional + size
    if (not directory or not 1 <= count <= 96 or size < directory + 15 * 8
            or u32(optional + directory - 4) < 15 or sections + 40 * count > len(data)):
        return None

    def locate(rva, length):
        for i in range(count):
            virtual, base, raw, offset = struct.unpack_from("<4I", data, sections + i * 40 + 8)
            if (offset >= sections + count * 40 and offset + raw <= len(data)
                    and base <= rva and rva + length <= base + min(virtual, raw)):
                return offset + rva - base
        raise ValueError("Unmapped CLI directory")

    address, length = struct.unpack_from("<II", data, optional + directory + 14 * 8)
    cli = locate(address, length)
    if length < 72 or not 72 <= u32(cli) <= length:
        return None
    cli_end = cli + length
    address, length = struct.unpack_from("<II", data, cli + 8)
    root = locate(address, length)
    if length < 20 or data[root:root + 4] != b"BSJB" or (root < cli_end and cli < root + length):
        return None
    cursor = 16 + u32(root + 12)
    if cursor < 20 or cursor % 4 or cursor + 4 > length:
        return None
    flags, streams = struct.unpack_from("<HH", data, root + cursor)
    if flags or not 1 <= streams <= 64:
        return None
    cursor += 4
    spans = {}
    for _ in range(streams):
        offset, size = struct.unpack_from("<II", data, root + cursor)
        start = root + cursor + 8
        end = data.index(b"\0", start, min(start + 32, root + length))
        name = data[start:end]
        cursor = (end - root + 4) & ~3
        if not name or name in spans or offset % 4 or offset + size > length:
            return None
        spans[name] = (offset, offset + size)
    for start, end in sorted(spans.values()):
        if start < cursor:
            return None
        cursor = end
    tables = [spans[key] for key in (b"#~", b"#-") if key in spans]
    if len(tables) != 1 or not {b"#Strings", b"#Blob", b"#GUID"} <= spans.keys():
        return None

    def heap(name):
        start, end = spans[name]
        return memoryview(data)[root + start:root + end]

    return table_rows(data, root + tables[0][0], root + tables[0][1], heap(b"#Strings"), heap(b"#Blob"))


def plugin_revision(name, data):
    """Read only the SDK's assembly-level InformationalVersion, never user text or resources."""
    meta = plugin_metadata(data)
    if not meta or meta.sizes[32] != 1:
        return None

    def string(index, expected):
        return meta.strings[index:index + len(expected) + 1] == expected + b"\0"

    # CustomAttribute -> MemberRef constructor -> TypeRef (ECMA-335 II.22.10, 25, 38).
    members = meta.table(data, 10)
    types = meta.table(data, 1)
    versions = set()
    text = "I" if meta.heaps & 1 else "H"
    blob_index = "I" if meta.heaps & 4 else "H"
    for owner, ctor, value in meta.attribute.iter_unpack(meta.table(data, 12)):
        if owner != (1 << 5 | 14) or ctor & 7 != 3:  # Assembly #1, MemberRef
            continue
        if not 1 <= ctor >> 3 <= meta.sizes[10]:
            raise ValueError(f"Invalid revision metadata in {name}")
        parent, member, signature = struct.unpack_from("<H" + text + blob_index, members,
                                                       ((ctor >> 3) - 1) * meta.widths[10])
        if parent & 7 != 1 or not 1 <= parent >> 3 <= meta.sizes[1]:  # TypeRef
            continue
        _, type_name, namespace = struct.unpack_from("<H" + text * 2, types, ((parent >> 3) - 1) * meta.widths[1])
        if not (string(namespace, b"System.Reflection") and string(type_name, b"AssemblyInformationalVersionAttribute")
                and string(member, b".ctor") and meta.blobs[signature:signature + 5] == b"\x04\x20\x01\x01\x0e"):
            continue

        # One short UTF-8 string and no named arguments. Both lengths fit in one byte.
        blob = meta.blobs[value:]
        if (len(blob) < 6 or blob[0] >= 128 or blob[1:3] != b"\x01\0" or blob[0] != blob[3] + 5
                or blob[4 + blob[3]:6 + blob[3]] != b"\0\0"):
            raise ValueError(f"Invalid revision metadata in {name}")
        version = bytes(blob[4:4 + blob[3]])
        match = re.fullmatch(re.escape(VERSION.encode()) + rb"(?:\+([0-9a-fA-F]{40}))?", version)
        if not match:
            raise ValueError(f"Unexpected version or revision in {name}")
        versions.add(match[1].lower() if match[1] else None)
    if len(versions) > 1:
        raise ValueError(f"Conflicting plugin revisions in {name}")
    return next(iter(versions), None)


def check_plugin_revisions(entries):
    # A source archive may lack Git IDs throughout. A mismatch catches stale outputs.
    # Matching IDs cannot establish that the working tree was clean.
    groups = {}
    for module in PLUGINS:
        name = f"BepInEx/plugins/RatLab.{module}.dll"
        revision = plugin_revision(name, entries[name])
        groups.setdefault(revision, []).append(module)
    if len(groups) > 1:
        raise ValueError("Mixed plugin revisions in " + " / ".join(", ".join(names) for names in groups.values()))


def read_plugin(path):
    data = path.read_bytes()
    if not data.startswith(b"MZ") or re.search(rb"(?i)(\.pdb\x00|[a-z]:[\\/]users[\\/]|/home/|/users/)", data):
        raise ValueError(f"Unexpected binary or embedded debug path in {path.name}")
    return data


def player_documents():
    rooms = ROOT / "extensions/RatLab.Rooms"
    pages = ARTIFACTS / "guide"
    channels = source_channels()
    entries = {
        "RatLab-Docs/README.txt": install_notes(channels),
        "RatLab-Docs/README.en.md": (ROOT / "docs/install.en.md").read_bytes(),
        "RatLab-Docs/Maps.txt": (rooms / "安装说明.txt").read_text(encoding="utf-8-sig").encode("utf-8-sig"),
        "RatLab-Docs/RatLab-Guide.html": (pages / "RatLab-Guide.html").read_bytes(),
        "RatLab-Docs/RatLab-Roles.html": (pages / "RatLab-Roles.html").read_bytes(),
        "RatLab-Docs/room-editor.html": (rooms / "Editor/room-editor.html").read_bytes(),
    }
    for name, data in entries.items():
        check_document(name, data.decode("utf-8-sig"), channels)
    return entries


def build():
    player_documents()  # Keep release, channel and rendered-page checks out of the ZIP contents.
    entries = distribution_inputs()
    for module in PLUGINS:
        filename = f"RatLab.{module}.dll"
        folder = ARTIFACTS / "plugins"
        if module == "Rooms":
            folder = ROOT / "extensions" / f"RatLab.{module}" / "bin/Release/netstandard2.1"
        entries["BepInEx/plugins/" + filename] = read_plugin(folder / filename)
    check_plugin_revisions(entries)
    entries[LICENSE_MEMBER] = project_license()
    with TemporaryDirectory(dir=ARTIFACTS, prefix=".pack-") as directory:
        stage = Path(directory)
        manifest = write_package(stage / BUNDLE, entries) + "\n"
        (stage / MANIFEST).write_text(manifest, encoding="ascii", newline="\n")
        publish(stage, DIST, BUNDLE)
    print(manifest, end="")


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check-inputs", action="store_true", help="verify cached third-party inputs only")
    if parser.parse_args().check_inputs:
        distribution_inputs()
    else:
        build()
