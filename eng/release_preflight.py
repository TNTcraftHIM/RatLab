"""Read-only checks for one Rat Lab friends ZIP. Never contacts a platform."""
import argparse
import re
import stat
import sys
import zlib
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from zipfile import BadZipFile, ZipFile, ZIP_DEFLATED

if __package__:
    from . import package
else:
    if __name__ == "__main__":
        sys.dont_write_bytecode = True
    import package


PLUGINS = {f"BepInEx/plugins/RatLab.{name}.dll" for name in package.PLUGINS}
V39_PLUGINS = PLUGINS | {"BepInEx/plugins/RatLab.MapLoader.dll"}
THUNDERSTORE = {"icon.png", "README.md", "manifest.json"}
# A path component cannot start with a colon. Adjacent CLR metadata indices
# can look like a drive prefix followed by another colon, even in a clean DLL.
LOCAL_PATH = re.compile(
    rb"(?i)(?:(?<![a-z0-9])[a-z]:[\\/](?!:)(?:[^\x00-\x1f#]{1,256}(?=\x00|[\x00-\x1f]|$)|(?=\x00|$))"
    rb"|[\\/](?:users|home|documents and settings)[\\/][^\x00-\x1f#]{1,256}"
    rb"|file://[^\x00-\x1f#])")
LOCAL_PATH_UTF16 = re.compile(
    rb"(?i)(?:[a-z]\x00:\x00[\\/]\x00|/\x00(?:users|home|documents and settings)\x00[\\/]\x00|"
    rb"f\x00i\x00l\x00e\x00:\x00/\x00/)")
VERSION_MARKER = re.compile(rb"(?<![\d.])" + re.escape(package.VERSION.encode()) + rb"\0")
# The v39 archive contains about 3 MiB expanded. Bound memory before reading untrusted members.
LIMIT = 64 * 1024 * 1024


def read_file(path, label, limit=LIMIT):
    try:
        with path.open("rb") as stream:
            data = stream.read(limit + 1)
    except OSError:
        raise ValueError(f"Cannot read {label}") from None
    if len(data) > limit:
        raise ValueError(f"{label} exceeds the local preflight size limit")
    return data


def expected_digest(manifest):
    line = read_file(manifest, package.MANIFEST, 1024)
    match = re.fullmatch(rb"([a-fA-F0-9]{64})  " + re.escape(package.BUNDLE.encode()) + rb"(?:\r?\n)?", line)
    if not match:
        raise ValueError(f"Expected exactly one checksum line for {package.BUNDLE}")
    return match[1].decode()


def loader_entries(path):
    data = read_file(path, "BepInEx archive (use --loader for an existing copy)")
    if sha256(data).hexdigest() != package.PROPS.findtext(".//BepInExSha256"):
        raise ValueError("BepInEx archive does not match Directory.Build.props")
    with ZipFile(BytesIO(data)) as loader:
        files = {entry.filename: loader.read(entry) for entry in loader.infolist() if not entry.is_dir()}
    files["RatLab-Docs/BepInEx-changelog.txt"] = files.pop("changelog.txt")
    return files


def expected_plugins():
    return PLUGINS if package.INCLUDE_NOTICES else V39_PLUGINS


def path_scan_data(name, data):
    if name in expected_plugins() and data.startswith(b"MZ"):
        span = package.plugin_metadata(data)
        if span and not span.heaps:
            # Remove verified CLI table rows before scanning. Binary method
            # bodies remain covered. Keep scanning wide-heap files in full.
            start, end = span.start, span.stop
            return data[:start] + b"\n" + data[end:]
    return data


def check_content(name, data):
    # The trusted loader has its own upstream build paths. Scan only Rat Lab additions.
    scanned = path_scan_data(name, data)
    unity_smoke = rb"(?i)t\x00:\x00/\x00I\x00n\x00t\x00e\x00r\x00a\x00c\x00t\x00i\x00o\x00n\x00s\x00/\x00"
    utf16_paths = [m for m in LOCAL_PATH_UTF16.finditer(scanned)
                   if not re.match(unity_smoke, scanned[m.start():m.start() + 48])]
    if LOCAL_PATH.search(scanned) or utf16_paths:
        raise ValueError(f"Embedded local path in {name}")
    if name in expected_plugins():
        # Basic markers catch swapped plugins. This does not replace the managed assembly tests.
        marker = b"\0" + Path(name).name.encode() + b"\0"
        if (not data.startswith(b"MZ") or b"BSJB" not in data or marker not in data
                or not VERSION_MARKER.search(data) or b".pdb\0" in data.lower()):
            raise ValueError(f"Unexpected plugin content or debug reference in {name}")
    else:
        text = data.decode("utf-8-sig")
        if not text.strip() or "\0" in text:
            raise ValueError(f"Expected nonempty UTF-8 text in {name}")
        if name in package.DOCUMENTS:
            package.check_document(name, text)


def inspect_bundle(path, digest, loader):
    if path.name != package.BUNDLE:
        raise ValueError(f"Expected the current friends bundle {package.BUNDLE}")
    return inspect_bytes(read_file(path, "friends ZIP"), digest, loader)


def inspect_bytes(data, digest, loader):
    actual = sha256(data).hexdigest()
    if actual != digest.lower():
        raise ValueError(f"Friends ZIP checksum mismatch. Actual SHA-256 {actual}")
    expected = expected_plugins() | loader.keys()
    attachments = {}
    plugins = {}
    if package.INCLUDE_NOTICES:
        expected.update((package.LICENSE_MEMBER, package.NOTICE_MEMBER, package.SOURCE_MEMBER))
    else:
        # Retain the original v39 test inventory. Never accept extra guides in a current bundle.
        expected.update(package.DOCUMENTS)
    with ZipFile(BytesIO(data)) as archive:
        entries = archive.infolist()
        # The packager emits ordinary ZIPs with no preamble, comment or data after the 22-byte end record.
        if archive.comment or (entries and entries[0].header_offset != 0) or data[-22:-18] != b"PK\x05\x06":
            raise ValueError("Unexpected ZIP preamble, comment or trailing data")
        if sum(item.file_size for item in entries) > LIMIT:
            raise ValueError("Expanded ZIP exceeds the local preflight size limit")
        seen = set()
        for index, item in enumerate(entries, 1):
            name = item.filename
            # No arbitrary paths in diagnostics. Personal filenames must stay private.
            if name != item.orig_filename or name not in expected or name in seen:
                raise ValueError(f"Unlisted or duplicate ZIP entry #{index}. Only the exact friends file list is allowed")
            seen.add(name)
            if (item.extra or item.comment or item.flag_bits & 1 or item.compress_type != ZIP_DEFLATED
                    or not stat.S_ISREG(item.external_attr >> 16) or item.date_time != package.ZIP_TIME):
                raise ValueError(f"Unexpected ZIP metadata in {name}")
            content = archive.read(item)  # Also checks the CRC. Nothing is extracted.
            if name in loader:
                if content != loader[name]:
                    raise ValueError(f"Changed BepInEx file {name}")
            elif name == package.LICENSE_MEMBER:
                if content != package.project_license():
                    raise ValueError("Different Rat Lab LICENSE in friends ZIP")
            elif name in (package.NOTICE_MEMBER, package.SOURCE_MEMBER):
                attachments[name] = content
            else:
                check_content(name, content)
                if name in expected_plugins():
                    plugins[name] = content
        if missing := expected - seen:
            raise ValueError("Missing required files: " + ", ".join(sorted(missing)))
    if package.INCLUDE_NOTICES:
        package.check_plugin_revisions(plugins)
        if attachments != package.notice_files(loader, attachments[package.SOURCE_MEMBER]):
            raise ValueError("Changed third-party notices in friends ZIP")
    return actual, seen


def public_review(names):
    print("Public release NOT assessed. No upload, platform validation or game test.")
    if package.LICENSE_MEMBER in names:
        print("- Rat Lab LICENSE verified. Confirm rights for all contributed content and platform uploads.")
    if not any(re.search(r"(?i)(licen[cs]e|notice|copying)", name) for name in names):
        print("- No separate license or notice file in the ZIP.")
    if package.SOURCE_MEMBER in names:
        print("- Nexus Mods rejects nested ZIPs. Do not upload this friends bundle.")
    print("- Review MIT notices, UnityDoorstop LGPL terms and corresponding source before redistribution.")
    print("- Nexus Mods requires a separate review of multiplayer traffic, disclosures and permissions.")
    if missing := THUNDERSTORE - names:
        print("- Thunderstore root files absent: " + ", ".join(sorted(missing)))
    print("- See docs/distribution.md for additional checks, including dependency and installation tests.")


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("bundle", nargs="?", type=Path, default=package.DIST / package.BUNDLE)
    parser.add_argument("--loader", type=Path, help="existing official BepInEx Windows x64 ZIP (default in .deps)")
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--manifest", type=Path, help="trusted single-line SHA256SUMS.txt (default beside ZIP)")
    source.add_argument("--sha256", help="trusted bundle SHA-256 instead of a checksum file")
    args = parser.parse_args(argv)
    version = package.PROPS.findtext(".//BepInExVersion")
    try:
        digest = args.sha256
        if digest is None:
            digest = expected_digest(args.manifest or args.bundle.with_name(package.MANIFEST))
        loader = loader_entries(args.loader or package.ROOT / ".deps" / f"BepInEx_win_x64_{version}.zip")
        actual, names = inspect_bundle(args.bundle, digest, loader)
    except (BadZipFile, UnicodeError, zlib.error, EOFError, NotImplementedError):
        print("Invalid ZIP data or text encoding.", file=sys.stderr)
        return 1
    except ValueError as exc:
        print(f"Local check failed. {exc}", file=sys.stderr)
        return 1
    print(f"Local inventory only: {package.BUNDLE}  SHA-256 {actual}")
    kind = "license/source files" if package.INCLUDE_NOTICES else "documents"
    count = len(expected_plugins())
    print(f"{len(names)} files. {len(loader)} loader files, {count} plugins, "
          f"{len(names) - len(loader) - count} {kind}.")
    if package.INCLUDE_NOTICES:
        print("Also checked the combined third-party notices and pinned UnityDoorstop source ZIP.")
    public_review(names)
    return 0


if __name__ == "__main__":
    sys.exit(main())
