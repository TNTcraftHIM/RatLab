"""Reproducible local packages. No Steam files, loader files, remote upload or installation."""
from hashlib import sha256
from pathlib import Path
import re
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

ROOT = Path(__file__).resolve().parents[1]
ARTIFACTS = ROOT / ".artifacts"
DIST = ARTIFACTS / "dist"
PLUGINS = ["API", "Multiplayer", "QoL", "Advanced"]


def write_package(name, entries):
    target = DIST / name
    temporary = target.with_suffix(".tmp")
    with ZipFile(temporary, "w") as archive:
        for path, data in sorted(entries.items()):
            entry = ZipInfo(path, (2000, 1, 1, 0, 0, 0))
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


def build():
    DIST.mkdir(exist_ok=True, parents=True)
    checksums, all_files = [], {}
    for i, module in enumerate(PLUGINS, 1):
        filename = f"RatLab.{module}.dll"
        data = (ARTIFACTS / "plugins" / filename).read_bytes()
        if not data.startswith(b"MZ") or re.search(rb"(?i)(\.pdb\x00|[a-z]:[\\/]users[\\/]|/home/|/users/)", data):
            raise ValueError(f"Unexpected binary or embedded debug path in {filename}")
        path = "BepInEx/plugins/" + filename
        checksums.append(write_package(f"RatLab-{module}.zip", {path: data}))
        all_files[f"{i:02}-{module}/{path}"] = data
    for file in ("RatLab-Guide.html", "RatLab-Card.html", "RatLab-Balance.html"):
        all_files[file] = (ARTIFACTS / "guide" / file).read_bytes()
    all_files["README.txt"] = (ROOT / "docs" / "install.txt").read_text(encoding="utf-8").encode("utf-8-sig")
    checksums.append(write_package("RatLab.zip", all_files))
    (DIST / "SHA256SUMS.txt").write_text("\n".join(checksums) + "\n", encoding="ascii", newline="\n")
    print("\n".join(checksums))


if __name__ == "__main__":
    build()
