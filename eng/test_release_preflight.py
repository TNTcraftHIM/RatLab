"""Offline tests for the friends ZIP inspector. No game, loader download or installed copy."""
import io
import unittest
from contextlib import redirect_stderr, redirect_stdout
from copy import deepcopy
from hashlib import sha256
from pathlib import Path, PureWindowsPath
from tempfile import TemporaryDirectory
from unittest.mock import patch
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

if __package__:
    from . import package, release_preflight as preflight
    from .test_notices import DOORSTOP, NOTICE_MEMBER, SOURCE_MEMBER, fixture_notices
else:
    import package
    import release_preflight as preflight
    from test_notices import DOORSTOP, NOTICE_MEMBER, SOURCE_MEMBER, fixture_notices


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
        for name in preflight.PLUGINS:
            self.files[name] = b"MZBSJB\0" + Path(name).name.encode() + b"\0" + package.VERSION.encode() + b"\0"
        for name in preflight.DOCUMENTS:
            self.files[name] = f"{package.BUNDLE} {package.VERSION}".encode()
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
        for marker in (package.BUNDLE, "6 plugins", "8 documents", "NOT assessed", "LICENSE",
                       "LGPL", "Nexus Mods", "README.md", "icon.png", "manifest.json"):
            self.assertIn(marker, output)
        self.assertEqual(before, snapshot())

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
        for name in (SOURCE_MEMBER, NOTICE_MEMBER):
            with self.subTest(name=name):
                self.write(self.files | {name: b"replacement"})
                self.run_check()
                self.write({k: v for k, v in self.files.items() if k != name})
                self.assertIn("Missing required", self.run_check())

    def test_original_v39_inventory_remains_distinct(self):
        with patch.object(package, "INCLUDE_NOTICES", False):
            self.assertIn("Unlisted", self.run_check())
            self.write({k: v for k, v in self.files.items() if k not in (SOURCE_MEMBER, NOTICE_MEMBER)})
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
