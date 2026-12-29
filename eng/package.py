"""Stage and verify one complete six-plugin release before publishing it."""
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


ROOT = Path(__file__).resolve().parents[1]
ARTIFACTS = ROOT / ".artifacts"
DIST = ARTIFACTS / "dist"
PLUGINS = ("API", "Config", "QoL", "Advanced", "MapLoader", "Rooms")
PROPS = ElementTree.parse(ROOT / "Directory.Build.props")
VERSION = PROPS.findtext(".//Version")
# BepInEx 5 keys its plugin metadata cache by path and file time. Use a stable time per release.
ZIP_TIME = datetime.fromisoformat(PROPS.findtext(".//PackageTimestamp")).timetuple()[:6]
RELEASE, BUNDLE = release_identity(VERSION)
MANIFEST = "SHA256SUMS.txt"


def install_notes():
    def constant(file, name, expression=r'"([^"]+)"'):
        source = (ROOT / file).read_text(encoding="utf-8-sig")
        pattern = rf"^\s*(?:public|internal|private)\s+const\s+string\s+{name}\s*=\s*{expression}\s*;"
        match = re.search(pattern, source, re.M)
        if not match:
            raise ValueError(f"{file}: missing or unexpected {name} constant")
        return match[1]

    constant("src/RatLab.API/Panel.cs", "Version", r"(BuildInfo\.Version)")
    # Protocol revisions can advance independently of the plugin version.
    lobby = constant("src/RatLab.API/LobbySync.cs", "Channel")
    advanced = constant("src/RatLab.Advanced/Network/Session.cs", "Channel")
    plugin = "extensions/RatLab.Rooms/RoomsPlugin.cs"
    constant(plugin, "Version", r"(Panel\.Version)")
    revision = constant("extensions/RatLab.Rooms/RoomSync.cs", "Channel",
                        r'RoomsPlugin\.Id\s*\+\s*"(\.\d+\.)"\s*\+\s*RoomsPlugin\.Version')
    rooms = constant(plugin, "Id") + revision + VERSION
    notes = (ROOT / "docs/install.txt").read_text(encoding="utf-8-sig")
    header = notes.partition("\n")[0]
    if set(re.findall(r"(?<![\w.-])RatLab-[\w.-]+\.zip(?![\w.-])", notes, re.ASCII | re.I)) != {BUNDLE}:
        raise ValueError(f"docs/install.txt: expected only {BUNDLE}")
    for value in (RELEASE, VERSION, lobby, advanced, rooms):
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


def build():
    notes = install_notes()
    entries = loader_files()
    for module in PLUGINS:
        filename = f"RatLab.{module}.dll"
        folder = ARTIFACTS / "plugins"
        if module in ("MapLoader", "Rooms"):
            folder = ROOT / "extensions" / f"RatLab.{module}" / "bin/Release/netstandard2.1"
        entries["BepInEx/plugins/" + filename] = read_plugin(folder / filename)
    for file in ("RatLab-Guide.html", "RatLab-Card.html", "RatLab-Balance.html"):
        entries["RatLab-Docs/" + file] = (ARTIFACTS / "guide" / file).read_bytes()
    rooms = ROOT / "extensions/RatLab.Rooms"
    instructions = (rooms / "安装说明.txt").read_text(encoding="utf-8-sig")
    entries["RatLab-Docs/README.txt"] = notes
    entries["RatLab-Docs/README.en.md"] = (ROOT / "docs/install.en.md").read_bytes()
    entries["RatLab-Docs/Maps.txt"] = instructions.encode("utf-8-sig")
    entries["RatLab-Docs/room-editor.html"] = (rooms / "Editor/room-editor.html").read_bytes()
    entries["RatLab-Docs/remix-paths.html"] = (ROOT / "docs/research/remix-paths.html").read_bytes()
    with TemporaryDirectory(dir=ARTIFACTS, prefix=".pack-") as directory:
        stage = Path(directory)
        manifest = write_package(stage / BUNDLE, entries) + "\n"
        (stage / MANIFEST).write_text(manifest, encoding="ascii", newline="\n")
        publish(stage)
    print(manifest, end="")


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.parse_args()
    build()
