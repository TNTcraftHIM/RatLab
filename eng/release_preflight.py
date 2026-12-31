"""Read-only checks for one Rat Lab friends ZIP. Never contacts a platform."""
import argparse
import re
import stat
import struct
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


def table_rows(data, begin, end):
    # ECMA-335 II.22 and II.24.2.6. Only recognise small heaps and tables where
    # all indices except the five-bit HasCustomAttribute fit in two bytes.
    if end - begin < 24 or data[begin:begin + 8] != b"\0\0\0\0\x02\0\0\x01":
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
    attribute = 8 if any(sizes[i] >= 1 << 11 for i in parents) else 6
    # Row widths in table ID order (hex), including optional pointer tables.
    widths = (
        10, 6, 14, 2, 6, 2, 14, 2, 6, 4, 6, 6, attribute, 4, 6, 8,  # 00–0f
        6, 2, 4, 2, 6, 4, 2, 6, 6, 6, 2, 2, 8, 6, 8, 4,            # 10–1f
        22, 4, 12, 20, 6, 14, 8, 14, 12, 4, 8, 4, 4,               # 20–2c
    )
    stop = rows + sum(n * width for n, width in zip(sizes, widths))
    if not 0 <= end - stop <= 4 or any(data[stop:end]):
        return None
    return rows, stop


def metadata_rows(data):
    """Locate numeric CLI table rows, never the string/blob heaps (ECMA-335 II.24)."""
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
    return table_rows(data, root + tables[0][0], root + tables[0][1])


def path_scan_data(name, data):
    if name in PLUGINS and data.startswith(b"MZ"):
        try:
            span = metadata_rows(data)
        except (ValueError, struct.error):
            span = None
        if span:
            # Remove verified CLI table rows before scanning. Binary method
            # bodies remain covered by the stricter path patterns below.
            start, end = span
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
    if name in PLUGINS:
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
    expected = PLUGINS | loader.keys()
    attachments = {}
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
        if missing := expected - seen:
            raise ValueError("Missing required files: " + ", ".join(sorted(missing)))
    if package.INCLUDE_NOTICES and attachments != package.notice_files(loader, attachments[package.SOURCE_MEMBER]):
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
    print(f"{len(names)} files. {len(loader)} loader files, {len(PLUGINS)} plugins, "
          f"{len(names) - len(loader) - len(PLUGINS)} {kind}.")
    if package.INCLUDE_NOTICES:
        print("Also checked the combined third-party notices and pinned UnityDoorstop source ZIP.")
    public_review(names)
    return 0


if __name__ == "__main__":
    sys.exit(main())
