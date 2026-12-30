"""Build or check two local plugin-only candidates from a verified Rat Lab friends ZIP."""
import argparse
import json
import re
import struct
import zlib
from io import BytesIO
from pathlib import Path
from tempfile import TemporaryDirectory
from zipfile import BadZipFile, ZipFile, is_zipfile

if __package__:
    from . import package, release_preflight as checks
else:
    import package
    import release_preflight as checks


# Verified in https://thunderstore.io/c/rat-game/api/v1/package/ for this loader.
# Recheck the community when changing loader versions. Builds do not contact the service.
LOADERS = {"5.4.23.5": "BepInEx-BepInExPack-5.4.2305"}
NEXUS = f"RatLab-{package.RELEASE}-Nexus.zip"
THUNDERSTORE = f"RatLab-{package.RELEASE}-Thunderstore.zip"


def trusted_plugins(expected):
    # Keep the same byte snapshot from digest verification through extraction.
    archive = checks.read_file(package.DIST / package.BUNDLE, "friends ZIP")
    if expected is None:
        expected = checks.expected_digest(package.DIST / package.MANIFEST)
    version = package.PROPS.findtext(".//BepInExVersion")
    loader = checks.loader_entries(package.ROOT / ".deps" / f"BepInEx_win_x64_{version}.zip")
    digest, _ = checks.inspect_bytes(archive, expected, loader)
    with ZipFile(BytesIO(archive)) as bundle:
        plugins = {name: bundle.read(name) for name in checks.PLUGINS}
    return digest, plugins


def readme(name, loader):
    data = checks.read_file(package.ROOT / "release" / name, name)
    checks.check_content(name, data)
    text = data.decode("utf-8-sig")
    for version in (package.VERSION, loader):
        if not re.search(rf"(?<![\d.]){re.escape(version)}(?!\d|\.\d)", text):
            raise ValueError(f"{name} needs the current version {version}")
    if not re.search(r"BepInEx[\\/]plugins\b", text, re.I):
        raise ValueError(f"{name} needs the manual BepInEx/plugins installation path")
    return data


def icon():
    data = checks.read_file(package.ROOT / "release/icon.png", "icon.png")
    if not data.startswith(b"\x89PNG\r\n\x1a\n"):
        raise ValueError("Expected a PNG icon")
    pos = 8
    compressed = bytearray()
    while pos + 12 <= len(data):
        size, kind = struct.unpack_from(">I4s", data, pos)
        end = pos + 8 + size
        if end + 4 > len(data) or zlib.crc32(data[pos + 4:end]) != int.from_bytes(data[end:end + 4], "big"):
            raise ValueError("Corrupt icon.png chunk")
        if pos == 8 and (kind != b"IHDR" or size != 13 or struct.unpack_from(">II", data, pos + 8) != (256, 256)):
            raise ValueError("Expected a 256 by 256 PNG icon")
        if kind == b"IDAT":
            compressed.extend(data[pos + 8:end])
        if kind == b"IEND":
            # Even a 16-bit RGBA icon plus scanline filters fits well below 1 MiB.
            pixels = zlib.decompressobj()
            scanlines = pixels.decompress(compressed, 1024 * 1024)
            if scanlines and pixels.eof and not pixels.unused_data and size == 0 and end + 4 == len(data):
                return data
            break
        pos = end + 4
    raise ValueError("Incomplete icon.png or unexpected trailing data")


def candidates(plugins):
    loader = package.PROPS.findtext(".//BepInExVersion")
    if loader not in LOADERS:
        raise ValueError("Verify the Rat Game Thunderstore loader dependency first")
    license_bytes = package.project_license()
    manifest = {
        "name": "RatLab",
        "version_number": package.VERSION,
        "website_url": "",
        "description": "Roles, rescue challenges and restaurant layouts for Rat Game on Windows x64. "
                       "Use the same Rat Lab version on every multiplayer client.",
        "dependencies": [LOADERS[loader]],
    }
    nexus = {"README.md": readme("NEXUS.md", loader), "LICENSE": license_bytes, **plugins}
    thunderstore = {
        "README.md": readme("README.md", loader),
        "LICENSE": license_bytes,
        "manifest.json": (json.dumps(manifest, indent=2) + "\n").encode(),
        "icon.png": icon(),
        **{name.removeprefix("BepInEx/"): data for name, data in plugins.items()},
    }
    for items in (nexus, thunderstore):
        if any(is_zipfile(BytesIO(data)) for data in items.values()):
            raise ValueError("Nested ZIP files are not allowed in platform packages")
    return {NEXUS: nexus, THUNDERSTORE: thunderstore}


def build(*, expected=None, check=False):
    source, plugins = trusted_plugins(expected)
    entries = candidates(plugins)
    out = package.ARTIFACTS / "platform-packages"
    if out.resolve() != package.ARTIFACTS.resolve() / out.name or out.resolve() == package.DIST.resolve():
        raise ValueError("Expected a separate local platform-packages directory")
    if not check:
        out.mkdir(parents=True, exist_ok=True)
    with TemporaryDirectory(dir=None if check else out, prefix=".platform-") as scratch:
        stage = Path(scratch)
        sums = [package.write_package(stage / name, files) for name, files in entries.items()]
        (stage / package.MANIFEST).write_text("\n".join(sums) + "\n", encoding="ascii", newline="\n")
        for name in (*entries, package.MANIFEST):
            if check:
                if checks.read_file(out / name, name) != (stage / name).read_bytes():
                    raise ValueError(f"Candidate mismatch in {name}")
            else:
                (stage / name).replace(out / name)
    return source, sums


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--sha256", help="trusted friends ZIP SHA-256 instead of the adjacent manifest")
    parser.add_argument("--check", action="store_true", help="compare existing candidates without modifying them")
    args = parser.parse_args(argv)
    try:
        source, sums = build(expected=args.sha256, check=args.check)
    except (BadZipFile, zlib.error, OSError, EOFError, NotImplementedError, ValueError) as exc:
        message = str(exc) if type(exc) is ValueError else "Invalid input or output"
        print(f"Local packaging failed. {message}")
        return 1
    print(f"Friends ZIP SHA-256 {source}")
    print(*sums, sep="\n")
    print("Local candidates in .artifacts/platform-packages. No upload or mod manager verification.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
