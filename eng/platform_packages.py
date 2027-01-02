"""Build or check GitHub, Nexus Mods and Thunderstore plugin ZIPs from a verified friends ZIP."""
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
README_TARGETS = {
    "NEXUS.md": ("# Rat Lab · Nexus Mods", NEXUS),
    # Thunderstore displays the package title above the README.
    "README.md": ("<!-- Rat Lab · Thunderstore -->", THUNDERSTORE),
}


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
        license_bytes = bundle.read(package.LICENSE_MEMBER) if package.INCLUDE_NOTICES else package.project_license()
    return digest, plugins, license_bytes


def readme(name, loader):
    if name not in README_TARGETS:
        raise ValueError(f"Unknown platform instructions: {name}")
    marker, archive = README_TARGETS[name]
    data = checks.read_file(package.ROOT / "release" / name, name)
    checks.check_content(name, data)
    text = data.decode("utf-8-sig")
    if text.partition("\n")[0].removesuffix("\r") != marker:
        raise ValueError(f"{name} must start with {marker}")
    if not package.references_only(text, archive):
        raise ValueError(f"{name} must identify {archive}")
    releases = re.findall(r"\bRat Lab\s+(v\d[\w.+-]*)", text, re.ASCII | re.I)
    if {tag.rstrip(".") for tag in releases} != {package.RELEASE}:
        raise ValueError(f"{name} needs the current release {package.RELEASE}")
    for label, version in ((r"(?:Plugins|插件包|Rat Lab)", package.VERSION), ("BepInEx", loader)):
        declared = re.findall(rf"\b{label}\s+(\d+(?:\.\d+)+)(?![\w-]|\.\d)", text, re.I)
        if set(declared) != {version}:
            raise ValueError(f"{name} needs the current version {version}")
    if not re.search(r"\bBepInEx[\\/]plugins(?![\w-]|\.\w)", text, re.I):
        raise ValueError(f"{name} needs the manual BepInEx/plugins installation path")
    return data


def changelog():
    name = "CHANGELOG.md"
    data = checks.read_file(package.ROOT / "release" / name, name)
    checks.check_content(name, data)
    chinese, _, english = data.decode("utf-8-sig").partition("</details>")
    heading = re.compile(r"^## +(v\d[^\r\n]*)", re.MULTILINE)
    titles = heading.findall(chinese)
    if not chinese.startswith("<details>") or not titles or titles != heading.findall(english):
        raise ValueError(f"{name} needs matching Chinese and English release headings")
    if titles[0].split()[0] != package.RELEASE:
        raise ValueError(f"{name} must list {package.RELEASE} first")
    return data


def check_scanlines(header, compressed):
    depth, color, compression, filtering, interlace = header
    # PNG color type determines both samples per pixel and valid sample depths.
    samples, depths = {
        0: (1, (1, 2, 4, 8, 16)), 2: (3, (8, 16)), 3: (1, (1, 2, 4, 8)),
        4: (2, (8, 16)), 6: (4, (8, 16)),
    }.get(color, (0, ()))
    if depth not in depths or compression or filtering or interlace not in (0, 1):
        raise ValueError("Invalid icon.png image header")
    # At 256x256 the seven Adam7 passes have fixed dimensions. Each row has one filter byte.
    passes = ((256, 256),)
    if interlace:
        passes = ((32, 32), (32, 32), (64, 32), (64, 64), (128, 64), (128, 128), (256, 128))
    rows = [(1 + (width * samples * depth + 7) // 8, height) for width, height in passes]
    expected = sum(stride * height for stride, height in rows)
    pixels = zlib.decompressobj()
    data = pixels.decompress(compressed, expected + 1)
    if len(data) != expected or not pixels.eof or pixels.unused_data:
        raise ValueError("Wrong icon.png scanline length or compressed stream")
    offset = 0
    for stride, height in rows:
        end = offset + stride * height
        if any(value > 4 for value in data[offset:end:stride]):
            raise ValueError("Invalid icon.png scanline filter")
        offset = end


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
        if pos == 8:
            if kind != b"IHDR" or size != 13 or struct.unpack_from(">II", data, pos + 8) != (256, 256):
                raise ValueError("Expected a 256 by 256 PNG icon")
            header = data[pos + 16:end]
        elif kind == b"IHDR":
            raise ValueError("Duplicate icon.png image header")
        if kind == b"IDAT":
            compressed.extend(data[pos + 8:end])
        if kind == b"IEND":
            if size == 0 and end + 4 == len(data):
                check_scanlines(header, compressed)
                return data
            break
        pos = end + 4
    raise ValueError("Incomplete icon.png or unexpected trailing data")


def candidates(plugins, license_bytes):
    loader = package.PROPS.findtext(".//BepInExVersion")
    if loader not in LOADERS:
        raise ValueError("Verify the Rat Game Thunderstore loader dependency first")
    manifest = {
        "name": "RatLab",
        "version_number": package.VERSION,
        "website_url": "",
        "description": "A full overhaul of Rat Game. New roles, skills, tasks and maps. "
                       "Private lobbies for 2 to 16 players, everyone on the same version.",
        "dependencies": [LOADERS[loader]],
    }
    github = {"LICENSE": license_bytes, **plugins}
    nexus = {"README.md": readme("NEXUS.md", loader), **github}
    thunderstore = {
        "README.md": readme("README.md", loader),
        "CHANGELOG.md": changelog(),
        "LICENSE": license_bytes,
        "manifest.json": (json.dumps(manifest, indent=2) + "\n").encode(),
        "icon.png": icon(),
        **{name.removeprefix("BepInEx/"): data for name, data in plugins.items()},
    }
    entries = {package.PUBLIC_BUNDLE: github, NEXUS: nexus, THUNDERSTORE: thunderstore}
    for items in entries.values():
        if any(is_zipfile(BytesIO(data)) for data in items.values()):
            raise ValueError("Nested ZIP files are not allowed in platform packages")
    return entries


def build(*, expected=None, check=False):
    source, plugins, license_bytes = trusted_plugins(expected)
    entries = candidates(plugins, license_bytes)
    out = package.ARTIFACTS / "platform-packages"
    if out.resolve() != package.ARTIFACTS.resolve() / out.name or out.resolve() == package.DIST.resolve():
        raise ValueError("Expected a separate local platform-packages directory")
    with TemporaryDirectory(dir=None if check else package.ARTIFACTS, prefix=".platform-") as scratch:
        stage = Path(scratch)
        sums = [package.write_package(stage / name, files) for name, files in entries.items()]
        (stage / package.MANIFEST).write_text("\n".join(sums) + "\n", encoding="ascii", newline="\n")
        if check:
            for name in (*entries, package.MANIFEST):
                if checks.read_file(out / name, name) != (stage / name).read_bytes():
                    raise ValueError(f"Candidate mismatch in {name}")
        else:
            package.publish(stage, out, *entries)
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
