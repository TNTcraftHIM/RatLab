"""Stage and verify all local release archives before replacing any live files."""
import re
from datetime import datetime
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from tempfile import TemporaryDirectory
from xml.etree import ElementTree
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parents[1]
ARTIFACTS = ROOT / ".artifacts"
DIST = ARTIFACTS / "dist"
PLUGINS = ["API", "Config", "QoL", "Advanced"]
PROPS = ElementTree.parse(ROOT / "Directory.Build.props")
VERSION = PROPS.findtext(".//Version")
# BepInEx 5 keys its plugin metadata cache by path and file time. Use a stable time per release.
ZIP_TIME = datetime.fromisoformat(PROPS.findtext(".//PackageTimestamp")).timetuple()[:6]
RELEASE = "v" + VERSION.removeprefix("0.0.")
BUNDLE = "RatLab-" + RELEASE
MANIFEST = "SHA256SUMS.txt"


def install_notes():
    def constant(file, name):
        source = (ROOT / file).read_text(encoding="utf-8-sig")
        match = re.search(rf'^\s*(?:public|internal)\s+const\s+string\s+{name}\s*=\s*"([^"]+)"\s*;', source, re.M)
        if not match:
            raise ValueError(f"{file}: missing {name} constant")
        return match[1]

    if constant("src/RatLab.API/Panel.cs", "Version") != VERSION:
        raise ValueError(f"Panel.cs: expected plugin version {VERSION} from Directory.Build.props")
    # Patch releases can keep their protocol. Read its owner independently.
    channel = constant("src/RatLab.Advanced/Network/Session.cs", "Channel")
    notes = (ROOT / "docs/install.txt").read_text(encoding="utf-8-sig")
    header = notes.partition("\n")[0]
    for value in (RELEASE, VERSION, f"{BUNDLE}.zip", f"{BUNDLE}-Update.zip", channel):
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


def publish(stage, names):
    # Only the manifest identifies a complete set. Retire it first and restore it last.
    DIST.mkdir(exist_ok=True)
    previous = DIST.parent / ".dist-publishing"
    previous.mkdir()  # Exclusive. An interrupted rollback leaves originals outside the temporary tree.
    saved, installed = [], []
    try:
        for name in (MANIFEST, *names):
            current = DIST / name
            if current.is_symlink() or (current.exists() and not current.is_file()):
                raise ValueError(f"Expected a regular file: {current}")
            if current.exists():
                current.replace(previous / name)
                saved.append(name)
        for name in (*names, MANIFEST):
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


def build(maps=False):
    notes = install_notes()
    packages, plugins = {}, {}
    for module in PLUGINS:
        filename = f"RatLab.{module}.dll"
        data = read_plugin(ARTIFACTS / "plugins" / filename)
        path = "BepInEx/plugins/" + filename
        packages[f"RatLab-{module}.zip"] = {path: data}
        plugins[path] = data
    # Never copy the loader, player settings or unrelated plugins into an overlay.
    packages[f"{BUNDLE}-Update.zip"] = plugins
    all_files = loader_files() | plugins
    for file in ("RatLab-Guide.html", "RatLab-Card.html", "RatLab-Balance.html"):
        all_files["RatLab-Docs/" + file] = (ARTIFACTS / "guide" / file).read_bytes()
    all_files["RatLab-Docs/README.txt"] = notes
    all_files["RatLab-Docs/README.en.md"] = (ROOT / "docs/install.en.md").read_bytes()
    packages[f"{BUNDLE}.zip"] = all_files
    if maps:
        extra = {}
        for name in ("RatLab.MapLoader", "RatLab.Rooms"):
            filename = name + ".dll"
            binary = ROOT / "extensions" / name / "bin/Release/netstandard2.1" / filename
            extra["BepInEx/plugins/" + filename] = read_plugin(binary)
        rooms = ROOT / "extensions/RatLab.Rooms"
        instructions = (rooms / "安装说明.txt").read_text(encoding="utf-8")
        packages["RatLab-Maps.zip"] = extra
        packages[f"{BUNDLE}-WithMaps-Update.zip"] = plugins | extra
        packages[f"{BUNDLE}-WithMaps.zip"] = all_files | extra | {
            "RatLab-Docs/Maps.txt": instructions.encode("utf-8-sig"),
            "RatLab-Docs/room-editor.html": (rooms / "Editor/room-editor.html").read_bytes(),
            "RatLab-Docs/remix-paths.html": (ROOT / "docs/research/remix-paths.html").read_bytes(),
        }
    with TemporaryDirectory(dir=ARTIFACTS, prefix=".pack-") as directory:
        stage = Path(directory)
        checksums = [write_package(stage / name, entries) for name, entries in packages.items()]
        manifest = "\n".join(checksums) + "\n"
        (stage / MANIFEST).write_text(manifest, encoding="ascii", newline="\n")
        publish(stage, packages)
    print(manifest, end="")


if __name__ == "__main__":
    import argparse
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--maps", action="store_true")
    build(parser.parse_args().maps)
