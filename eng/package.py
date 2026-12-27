"""Build local module archives and a ready-to-extract, verified Windows bundle."""
from datetime import datetime
from hashlib import sha256
from pathlib import Path
from xml.etree import ElementTree
import re
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parents[1]
ARTIFACTS = ROOT / ".artifacts"
DIST = ARTIFACTS / "dist"
PLUGINS = ["API", "Config", "QoL", "Advanced"]
PROPS = ElementTree.parse(ROOT / "Directory.Build.props")
VERSION = PROPS.findtext(".//Version")
# BepInEx 5 keys its plugin metadata cache by path and file time. Use a stable time per release.
ZIP_TIME = datetime.fromisoformat(PROPS.findtext(".//PackageTimestamp")).timetuple()[:6]
BUNDLE = "RatLab-v" + VERSION.removeprefix("0.0.")


def write_package(name, entries):
    target = DIST / name
    temporary = target.with_suffix(".tmp")
    with ZipFile(temporary, "w") as archive:
        for path, data in sorted(entries.items()):
            entry = ZipInfo(path, ZIP_TIME)
            entry.create_system = 3
            entry.external_attr = 0o100644 << 16
            archive.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=9)
    with ZipFile(temporary) as archive:
        if archive.namelist() != sorted(entries) or archive.testzip() is not None:
            raise ValueError(f"Archive validation failed: {name}")
        for key, value in entries.items():
            if archive.read(key) != value:
                raise ValueError(f"Round-trip mismatch: {key}")
    temporary.replace(target)
    return f"{sha256(target.read_bytes()).hexdigest()}  {name}"


def loader_files():
    version = PROPS.findtext(".//BepInExVersion")
    archive = ROOT / ".deps" / f"BepInEx_win_x64_{version}.zip"
    if sha256(archive.read_bytes()).hexdigest() != PROPS.findtext(".//BepInExSha256"):
        raise ValueError("BepInEx archive checksum mismatch. Run eng/prepare.ps1 first.")
    with ZipFile(archive) as loader:
        return {("RatLab-Docs/BepInEx-changelog.txt" if name == "changelog.txt" else name): loader.read(name)
                for name in loader.namelist() if not name.endswith("/")}


def build():
    DIST.mkdir(exist_ok=True, parents=True)
    checksums, plugins = [], {}
    for module in PLUGINS:
        filename = f"RatLab.{module}.dll"
        data = (ARTIFACTS / "plugins" / filename).read_bytes()
        if not data.startswith(b"MZ") or re.search(rb"(?i)(\.pdb\x00|[a-z]:[\\/]users[\\/]|/home/|/users/)", data):
            raise ValueError(f"Unexpected binary or embedded debug path in {filename}")
        path = "BepInEx/plugins/" + filename
        checksums.append(write_package(f"RatLab-{module}.zip", {path: data}))
        plugins[path] = data
    # Never copy the loader, player settings or unrelated plugins into an overlay.
    checksums.append(write_package(f"{BUNDLE}-Update.zip", plugins))
    all_files = loader_files() | plugins
    for file in ("RatLab-Guide.html", "RatLab-Card.html", "RatLab-Balance.html"):
        all_files["RatLab-Docs/" + file] = (ARTIFACTS / "guide" / file).read_bytes()
    all_files["RatLab-Docs/README.txt"] = (ROOT / "docs" / "install.txt").read_text(encoding="utf-8").encode("utf-8-sig")
    checksums.append(write_package(f"{BUNDLE}.zip", all_files))
    (DIST / "SHA256SUMS.txt").write_text("\n".join(checksums) + "\n", encoding="ascii", newline="\n")
    print("\n".join(checksums))


if __name__ == "__main__":
    build()
