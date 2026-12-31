"""Stage and verify one complete six-plugin release before publishing it."""
import json
import re
from datetime import datetime
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from tempfile import TemporaryDirectory
from xml.etree import ElementTree
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


def release_identity(version):
    # Keep vN for the original 0.0.N series. Dropping the major or minor
    # elsewhere would make 0.1.0 and 1.0.0 overwrite the same archive.
    if (not version or not re.fullmatch(r"(?:0|[1-9][0-9]{0,4})(?:\.(?:0|[1-9][0-9]{0,4})){2}", version)
            or version == "0.0.0" or max(map(int, version.split("."))) > 65534):
        raise ValueError(f"Invalid Rat Lab release version: {version!r}")
    tag = "v" + version.removeprefix("0.0.")
    return tag, f"RatLab-{tag}-WithMaps.zip"


def includes_notices(version):
    # The already issued v39 bundle must retain its original inventory.
    return tuple(map(int, version.split("."))) >= (0, 0, 40)


ROOT = Path(__file__).resolve().parents[1]
ARTIFACTS = ROOT / ".artifacts"
DIST = ARTIFACTS / "dist"
PLUGINS = ("API", "Config", "QoL", "Advanced", "MapLoader", "Rooms")
PROPS = ElementTree.parse(ROOT / "Directory.Build.props")
VERSION = PROPS.findtext(".//Version")
MATCH_PREFIX = "ratlab.advanced."
# BepInEx 5 keys its plugin metadata cache by path and file time. Use a stable time per release.
ZIP_TIME = datetime.fromisoformat(PROPS.findtext(".//PackageTimestamp")).timetuple()[:6]
RELEASE, BUNDLE = release_identity(VERSION)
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
    "RatLab-Docs/README.txt": f"Rat Lab {RELEASE} 安装与开房指南",
    "RatLab-Docs/README.en.md": f"# Rat Lab {RELEASE} · Installation and first game",
    "RatLab-Docs/Maps.txt": f"Rat Lab {RELEASE} 地图指南",
}
PAGES = {
    "RatLab-Docs/RatLab-Guide.html": ("guide", VERSION),
    "RatLab-Docs/RatLab-Roles.html": ("roles", VERSION),
    "RatLab-Docs/room-editor.html": ("room-editor", "RatLab.Rooms/1"),
}
DOCUMENTS = GUIDES.keys() | PAGES.keys()


def check_match_channel(name, text, expected):
    # Ignore the config filename (ratlab.advanced.cfg), but reject mixed old and new channels.
    pattern = rf"(?<![\w.-]){re.escape(MATCH_PREFIX)}v?\d[\w.-]*"
    channels = {value.rstrip(".") for value in re.findall(pattern, text, re.ASCII | re.I)}
    if channels != {expected}:
        raise ValueError(f"{name}: expected only match channel {expected}")


def check_document(name, text):
    if name in GUIDES:
        first = text.partition("\n")[0].rstrip("\r")
        title = GUIDES[name]
        versions = re.findall(r"(?:插件|Plugins)\s+(\d+(?:\.\d+)+)(?![\w-]|\.\d)", text)
        if (not references_only(text, BUNDLE) or not (first == title or first.startswith(title + " · ")) or
                set(versions) != {VERSION}):
            raise ValueError(f"Wrong release or guide in {name}")
        check_match_channel(name, text, MATCH_PREFIX + VERSION)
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


def install_notes():
    def constant(file, name, expression=r'"([^"]+)"'):
        source = (ROOT / file).read_text(encoding="utf-8-sig")
        pattern = rf"^\s*(?:public|internal|private)\s+const\s+string\s+{name}\s*=\s*([^;]+);"
        values = re.findall(pattern, source, re.M)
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
    rooms = constant(plugin, "Id") + revision + VERSION
    notes = (ROOT / "docs/install.txt").read_text(encoding="utf-8-sig")
    header = notes.partition("\n")[0]
    if not references_only(notes, BUNDLE):
        raise ValueError(f"docs/install.txt: expected only {BUNDLE}")
    check_match_channel("docs/install.txt", notes, advanced)
    for value in (RELEASE, VERSION, lobby, rooms):
        text = header if value in (RELEASE, VERSION) else notes
        if not re.search(rf"(?<![\w.-]){re.escape(value)}(?![\w.-])", text, re.ASCII):
            raise ValueError(f"docs/install.txt: missing current {value}")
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


def publish(stage):
    # Only the manifest identifies a complete set. Retire it first and restore it last.
    DIST.mkdir(exist_ok=True)
    previous = DIST.parent / ".dist-publishing"
    previous.mkdir()  # Exclusive. An interrupted rollback leaves originals outside the temporary tree.
    saved, installed = [], []
    try:
        for name in (MANIFEST, BUNDLE):
            current = DIST / name
            if current.is_symlink() or (current.exists() and not current.is_file()):
                raise ValueError(f"Expected a regular file: {current}")
            if current.exists():
                current.replace(previous / name)
                saved.append(name)
        for name in (BUNDLE, MANIFEST):
            (stage / name).replace(DIST / name)
            installed.append(name)
        previous.rename(stage / "previous")
    except BaseException:
        for name in reversed(installed):
            (DIST / name).replace(stage / name)
        for name in reversed(saved):
            (previous / name).replace(DIST / name)
        previous.rmdir()
        raise


def read_plugin(path):
    data = path.read_bytes()
    if not data.startswith(b"MZ") or re.search(rb"(?i)(\.pdb\x00|[a-z]:[\\/]users[\\/]|/home/|/users/)", data):
        raise ValueError(f"Unexpected binary or embedded debug path in {path.name}")
    return data


def player_documents():
    rooms = ROOT / "extensions/RatLab.Rooms"
    pages = ARTIFACTS / "guide"
    entries = {
        "RatLab-Docs/README.txt": install_notes(),
        "RatLab-Docs/README.en.md": (ROOT / "docs/install.en.md").read_bytes(),
        "RatLab-Docs/Maps.txt": (rooms / "安装说明.txt").read_text(encoding="utf-8-sig").encode("utf-8-sig"),
        "RatLab-Docs/RatLab-Guide.html": (pages / "RatLab-Guide.html").read_bytes(),
        "RatLab-Docs/RatLab-Roles.html": (pages / "RatLab-Roles.html").read_bytes(),
        "RatLab-Docs/room-editor.html": (rooms / "Editor/room-editor.html").read_bytes(),
    }
    for name, data in entries.items():
        check_document(name, data.decode("utf-8-sig"))
    return entries


def build():
    player_documents()  # Keep release, channel and rendered-page checks out of the ZIP contents.
    entries = distribution_inputs()
    for module in PLUGINS:
        filename = f"RatLab.{module}.dll"
        folder = ARTIFACTS / "plugins"
        if module in ("MapLoader", "Rooms"):
            folder = ROOT / "extensions" / f"RatLab.{module}" / "bin/Release/netstandard2.1"
        entries["BepInEx/plugins/" + filename] = read_plugin(folder / filename)
    entries[LICENSE_MEMBER] = project_license()
    with TemporaryDirectory(dir=ARTIFACTS, prefix=".pack-") as directory:
        stage = Path(directory)
        manifest = write_package(stage / BUNDLE, entries) + "\n"
        (stage / MANIFEST).write_text(manifest, encoding="ascii", newline="\n")
        publish(stage)
    print(manifest, end="")


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check-inputs", action="store_true", help="verify cached third-party inputs only")
    if parser.parse_args().check_inputs:
        distribution_inputs()
    else:
        build()
