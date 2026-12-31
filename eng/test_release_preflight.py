"""Offline tests for the friends ZIP inspector. No game, loader download or installed copy."""
import io
import struct
import unittest
from contextlib import redirect_stderr, redirect_stdout
from copy import deepcopy
from hashlib import sha256
from pathlib import Path, PureWindowsPath
from tempfile import TemporaryDirectory
from unittest.mock import patch
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

if __package__:
    from . import install_card, package, release_preflight as preflight
    from .test_documents import fixture_documents
    from .test_notices import DOORSTOP, NOTICE_MEMBER, SOURCE_MEMBER, fixture_notices
else:
    import install_card
    import package
    import release_preflight as preflight
    from test_documents import fixture_documents
    from test_notices import DOORSTOP, NOTICE_MEMBER, SOURCE_MEMBER, fixture_notices


def indexed_plugin(stub, *, plus=False):
    """Small PE with a real v50 MethodDef row and separately addressable heaps."""
    # Name, Signature and ParamList are 0x3a63, 0x6b2f, 0x0108. Their raw bytes
    # appear to spell c:/k, even after the NUL-stripping pass.
    method = bytes.fromhex("20940000 0000 9300 633a 2f6b 0801")
    tables = (struct.pack("<IBBBBQQIII", 0, 2, 0, 0, 1, 0x141, 0, 1, 1, 263)
              + bytes(10) + method + bytes(263 * 6) + bytes(2))
    streams = [(b"#~", tables), (b"#Strings", bytes(0x3a63) + b"method\0\0\0"),
               (b"#US", bytes(128)), (b"#GUID", bytes(16)), (b"#Blob", bytes(0x6c00))]
    root = bytearray(struct.pack("<4sHHII12sHH", b"BSJB", 1, 1, 0, 12, b"v4.0.30319", 0, len(streams)))
    stream_headers = {}
    for name, _ in streams:
        stream_headers[name] = len(root)
        root.extend(bytes(8) + name + bytes(4 - len(name) % 4))
    offsets = {}
    for name, payload in streams:
        offsets[name] = len(root)
        struct.pack_into("<II", root, stream_headers[name], len(root), len(payload))
        root.extend(payload)

    pe, section, rva = 0x80, 0x200, 0x2000
    optional = pe + 24
    directory = 112 if plus else 96
    size = directory + 16 * 8
    data = bytearray(section + 128)
    data[:2] = b"MZ"
    struct.pack_into("<I", data, 0x3c, pe)
    struct.pack_into("<4sHH12xH", data, pe, b"PE\0\0", 0x8664 if plus else 0x14c, 1, size)
    struct.pack_into("<H", data, optional, 0x20b if plus else 0x10b)
    struct.pack_into("<I", data, optional + directory - 4, 16)
    struct.pack_into("<II", data, optional + directory + 14 * 8, rva, 72)
    struct.pack_into("<8s4I", data, optional + size, b".text", 128 + len(root), rva, 128 + len(root), section)
    struct.pack_into("<IHHII", data, section, 72, 2, 5, rva + 128, len(root))
    return bytes(data + root + stub), len(data), offsets, stream_headers


class Preflight(unittest.TestCase):
    private_path = PureWindowsPath("C:/", "Users", "PrivateName", "file.txt")

    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.dist = self.root / ".artifacts/dist"
        self.dist.mkdir(parents=True)
        self.zip = self.dist / package.BUNDLE
        self.manifest = self.dist / package.MANIFEST
        props = deepcopy(package.PROPS)
        version = props.findtext(".//BepInExVersion")
        self.loader = self.root / f".deps/BepInEx_win_x64_{version}.zip"
        self.loader.parent.mkdir()
        with ZipFile(self.loader, "w") as archive:
            archive.writestr(".doorstop_version", DOORSTOP["version"])
            archive.writestr("winhttp.dll", b"loader")
            archive.writestr("changelog.txt", b"changes")
        props.find(".//BepInExSha256").text = sha256(self.loader.read_bytes()).hexdigest()
        fixture_notices(self)
        paths = patch.multiple(package, ROOT=self.root, DIST=self.dist, PROPS=props)
        paths.start()
        self.addCleanup(paths.stop)
        self.files = package.loader_files()
        self.files.update(package.notice_files(self.files))
        self.files[package.LICENSE_MEMBER] = package.project_license()
        for name in preflight.PLUGINS:
            self.files[name] = b"MZBSJB\0" + Path(name).name.encode() + b"\0" + package.VERSION.encode() + b"\0"
        self.files.update({"RatLab-Docs/" + name: data for name, data in fixture_documents().items()})
        self.write()

    def write(self, files=None):
        line = package.write_package(self.zip, files or self.files)
        self.manifest.write_text(line + "\n", encoding="ascii")

    def run_check(self, *args, result=1):
        out, err = io.StringIO(), io.StringIO()
        with redirect_stdout(out), redirect_stderr(err):
            code = preflight.main([str(a) for a in args])
        self.assertEqual(result, code, out.getvalue() + err.getvalue())
        self.assertNotIn(str(self.root), err.getvalue())
        if result == 0:
            self.assertEqual("", err.getvalue())
            return out.getvalue()
        self.assertEqual("", out.getvalue())
        return err.getvalue()

    def test_single_manifest_entry_and_public_gaps_without_changes(self):
        (self.dist / "old.zip").write_bytes(b"ignore unrelated files")

        def snapshot():
            return {p: (p.read_bytes(), p.stat().st_mtime_ns) for p in self.root.rglob("*") if p.is_file()}

        before = snapshot()
        output = self.run_check(result=0)
        for marker in (package.BUNDLE, "6 plugins", "6 documents", "NOT assessed", "LICENSE",
                       "LGPL", "Nexus Mods", "README.md", "icon.png", "manifest.json"):
            self.assertIn(marker, output)
        self.assertEqual(before, snapshot())

    def test_file_card_identifies_each_plugin_and_the_whole_archive(self):
        before = self.zip.read_bytes()
        record = install_card.reference(self.dist)
        self.assertEqual(record["version"], package.VERSION)
        self.assertEqual(record["zip"], {"name": package.BUNDLE, "size": len(before),
                                         "sha256": sha256(before).hexdigest()})
        self.assertEqual([f["name"] for f in record["dlls"]],
                         [f"RatLab.{name}.dll" for name in package.PLUGINS])
        for entry in record["dlls"]:
            content = self.files["BepInEx/plugins/" + entry["name"]]
            self.assertEqual((entry["size"], entry["sha256"]), (len(content), sha256(content).hexdigest()))
        page = install_card.render(record)
        self.assertIn(record["zip"]["sha256"], page)
        self.assertNotIn("/* MATCH */", page)
        self.assertNotIn("/* MANIFEST */", page)
        self.assertEqual(self.zip.read_bytes(), before)

    def test_file_card_rejects_stale_checksum_and_unlisted_entries(self):
        self.zip.write_bytes(self.zip.read_bytes() + b"changed")
        with self.assertRaisesRegex(ValueError, "checksum mismatch"):
            install_card.reference(self.dist)
        self.write({**self.files, "BepInEx/plugins/Copy.dll": b"extra"})
        with self.assertRaisesRegex(ValueError, "Unlisted"):
            install_card.reference(self.dist)

    def test_independent_digest_or_external_manifest(self):
        separate = self.root / "receipt.txt"
        self.manifest.rename(separate)
        digest = sha256(self.zip.read_bytes()).hexdigest()
        self.assertIn(package.MANIFEST, self.run_check())
        self.run_check(self.zip, "--sha256", digest.upper(), "--loader", self.loader, result=0)
        self.run_check(self.zip, "--manifest", separate, result=0)
        self.assertIn("checksum mismatch", self.run_check(self.zip, "--sha256", "0" * 64))
        self.assertIn("current friends bundle", self.run_check(self.dist / "old.zip", "--sha256", digest))

    def test_notice_and_source_verified_from_bundle_without_cached_source(self):
        self.source.rename(self.root / "saved.zip")
        self.assertIn("UnityDoorstop", self.run_check(result=0))
        for name in (SOURCE_MEMBER, NOTICE_MEMBER, package.LICENSE_MEMBER):
            with self.subTest(name=name):
                self.write(self.files | {name: b"replacement"})
                self.run_check()
                self.write({k: v for k, v in self.files.items() if k != name})
                self.assertIn("Missing required", self.run_check())

    def test_original_v39_inventory_remains_distinct(self):
        with patch.object(package, "INCLUDE_NOTICES", False):
            self.assertIn("Unlisted", self.run_check())
            self.write({k: v for k, v in self.files.items() if k not in (SOURCE_MEMBER, NOTICE_MEMBER, package.LICENSE_MEMBER)})
            self.assertIn("No separate license", self.run_check(result=0))

    def test_manifest_cannot_select_another_file_or_more_than_one_file(self):
        original = self.manifest.read_text(encoding="ascii")
        for line in ("", original * 2, original.replace(package.BUNDLE, "another.zip"), original[1:]):
            with self.subTest(line=line):
                self.manifest.write_text(line, encoding="ascii")
                self.assertIn("one checksum line", self.run_check())

    def test_loader_origin_and_exact_bytes_are_independently_required(self):
        self.write(self.files | {"winhttp.dll": b"replaced"})
        self.assertIn("Changed BepInEx", self.run_check())
        self.loader.write_bytes(b"replaced")
        self.assertIn("Directory.Build.props", self.run_check())

    def test_unlisted_content_is_rejected_even_with_updated_checksum(self):
        for path in ("Rat Game_Data/Managed/Assembly-CSharp.dll", "BepInEx/config/ratlab.cfg",
                     "BepInEx/plugins/RatLab.Practice.dll", "BepInEx/config/RatLab/Layouts/Practice.room",
                     "BepInEx/plugins/ratlab.api.dll", "../winhttp.dll", "more.zip", "Player.log",
                     "manifest.json", self.private_path.as_posix()):
            with self.subTest(path=path):
                self.write(self.files | {path: b"extra"})
                error = self.run_check()
                self.assertIn("Unlisted", error)
                self.assertNotIn("PrivateName", error)

    def test_all_three_player_guides_identify_exactly_one_current_release(self):
        for guide in ("README.txt", "README.en.md", "Maps.txt"):
            for text in (f"RatLab-v0-WithMaps.zip {package.VERSION}",
                         f"{package.BUNDLE} 0.0.0",
                         f"{package.BUNDLE} {package.VERSION}0",
                         f"{package.BUNDLE} {package.VERSION} and RatLab-v0-WithMaps.zip"):
                with self.subTest(guide=guide, text=text):
                    self.write(self.files | {f"RatLab-Docs/{guide}": text.encode("utf-8-sig")})
                    self.assertIn("Wrong release", self.run_check())

    def test_missing_mislabelled_or_empty_files_fail(self):
        api = "BepInEx/plugins/RatLab.API.dll"
        self.write({k: v for k, v in self.files.items() if k != api})
        self.assertIn("Missing required", self.run_check())
        for name, content in ((api, self.files["BepInEx/plugins/RatLab.Config.dll"]),
                              (api, self.files[api] + b"symbols.pdb\0"),
                              (api, self.files[api].replace(package.VERSION.encode(), b"1" + package.VERSION.encode())),
                              ("RatLab-Docs/README.txt", b"old release"),
                              ("RatLab-Docs/Maps.txt", b" "),
                              ("RatLab-Docs/README.en.md", b"\xff")):
            with self.subTest(name=name):
                self.write(self.files | {name: content})
                self.run_check()

    def test_private_paths_in_utf8_or_binary_are_never_echoed(self):
        for name, suffix in (("RatLab-Docs/README.en.md", b"/home/PrivateName/game"),
                             ("RatLab-Docs/room-editor.html", str(self.private_path).encode()),
                             ("BepInEx/plugins/RatLab.API.dll", self.private_path.as_posix().encode("utf-16le"))):
            with self.subTest(name=name):
                self.write(self.files | {name: self.files[name] + suffix})
                error = self.run_check()
                self.assertIn("local path", error)
                self.assertNotIn("PrivateName", error)

    def test_binary_indices_and_embedded_drive_paths_are_distinct(self):
        plugin = "BepInEx/plugins/RatLab.Advanced.dll"
        # Little-endian indices from the metadata of a real build.
        indices = bytes.fromhex("373a 573a 5c3a 683a 723a 853a")
        data = self.files[plugin] + indices
        preflight.check_content(plugin, data)
        for suffix in ("W:\\", "W:\\build\\PrivateName", "D:/私有/文件", "C:\\OneDrive\\PrivateName"):
            for encoding in ("utf-8", "utf-16le"):
                with self.subTest(encoding=encoding, suffix=suffix):
                    with self.assertRaisesRegex(ValueError, "Embedded local path"):
                        preflight.check_content(plugin, data + b"\x00 " + suffix.encode(encoding))

    def test_only_verified_cli_rows_are_excluded_from_the_path_scan(self):
        plugin = "BepInEx/plugins/RatLab.Advanced.dll"
        for plus in (False, True):
            data, root, offsets, _ = indexed_plugin(self.files[plugin], plus=plus)
            self.assertRegex(data, preflight.LOCAL_PATH)
            self.assertRegex(data.replace(b"\0", b""), preflight.LOCAL_PATH)
            preflight.check_content(plugin, data)
            # The same bytes in text, an unrelated image, the program, a heap
            # or an appended payload must still be rejected, including short paths.
            with self.assertRaisesRegex(ValueError, "Embedded local path"):
                preflight.check_content("RatLab-Docs/README.txt", data)
            for at in (0x250, root + offsets[b"#Strings"], root + offsets[b"#US"],
                       root + offsets[b"#Blob"], len(data)):
                for encoding in ("utf-8", "utf-16le"):
                    with self.subTest(plus=plus, at=at, encoding=encoding):
                        path = b" " + "c:/k".encode(encoding) + b"\0\0"
                        altered = data[:at] + path + data[at + len(path):]
                        with self.assertRaisesRegex(ValueError, "Embedded local path"):
                            preflight.check_content(plugin, altered)
        for text in (b"c:/k", b"c:/k\x08\x01", b"C:\\", b"/home/me", b"file://x"):
            with self.assertRaisesRegex(ValueError, "Embedded local path"):
                preflight.check_content("RatLab-Docs/room-editor.html", text)

    def test_inconsistent_cli_directories_fall_back_to_scanning_all_bytes(self):
        plugin = "BepInEx/plugins/RatLab.Advanced.dll"
        data, root, offsets, headers = indexed_plugin(self.files[plugin])
        for at, value in ((0x3c, len(data) + 1), (root + 12, 0xffffffff),
                          (root + headers[b"#~"], 0),
                          (root + headers[b"#~"] + 4, 0xffffffff),
                          (root + headers[b"#Strings"], offsets[b"#~"]),
                          (root + offsets[b"#~"] + 24, 2),
                          (root + offsets[b"#~"] + 28, 200)):
            with self.subTest(at=at):
                altered = bytearray(data)
                struct.pack_into("<I", altered, at, value)
                with self.assertRaisesRegex(ValueError, "Embedded local path"):
                    preflight.check_content(plugin, bytes(altered))

    def test_duplicate_or_link_with_allowed_name_is_rejected(self):
        for link in (False, True):
            with self.subTest(link=link), ZipFile(self.zip, "w") as archive:
                entry = ZipInfo("winhttp.dll", package.ZIP_TIME)
                entry.external_attr = (0o120777 if link else 0o100644) << 16
                archive.writestr(entry, b"loader", ZIP_DEFLATED)
                if not link:
                    with self.assertWarns(UserWarning):
                        archive.writestr(deepcopy(entry), b"loader", ZIP_DEFLATED)
            error = self.run_check("--sha256", sha256(self.zip.read_bytes()).hexdigest())
            self.assertIn("metadata" if link else "duplicate", error)

    def test_corrupt_zip_fails_without_extracting(self):
        self.zip.write_bytes(b"not a zip")
        self.assertIn("Invalid ZIP", self.run_check("--sha256", sha256(self.zip.read_bytes()).hexdigest()))

    def test_prepended_and_appended_data_are_not_part_of_a_friends_zip(self):
        original = self.zip.read_bytes()
        for data in (b"config" + original, original + b"config"):
            self.zip.write_bytes(data)
            self.assertIn("preamble", self.run_check("--sha256", sha256(data).hexdigest()))


if __name__ == "__main__":
    unittest.main()
