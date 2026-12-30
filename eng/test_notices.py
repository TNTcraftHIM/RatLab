"""Tests use a tiny inert local source ZIP, never the publisher's cache or the network."""
import io
import json
import shutil
import subprocess
import unittest
from copy import deepcopy
from hashlib import sha256
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch
from zipfile import ZipFile

if __package__:
    from . import package
else:
    import package


ROOT = Path(__file__).resolve().parents[1]
RECORDS = json.loads((ROOT / "notices/sources.json").read_text(encoding="utf-8"))
DOORSTOP = RECORDS["UnityDoorstop"]
SOURCE_NAME = f"UnityDoorstop-{DOORSTOP['version']}-source.zip"
SOURCE_MEMBER = "RatLab-Docs/" + SOURCE_NAME
NOTICE_MEMBER = "RatLab-Docs/THIRD-PARTY-NOTICES.txt"


def sample_source(prefix="UnityDoorstop-4.5.0/", license_text=None):
    data = io.BytesIO()
    with ZipFile(data, "w") as archive:
        archive.comment = DOORSTOP["source_commit"].encode()
        archive.writestr(prefix + "LICENSE", license_text or (ROOT / "notices/UnityDoorstop.txt").read_bytes())
        for name in ("build.ps1", "xmake.lua", "src/windows/entrypoint.c"):
            archive.writestr(prefix + name, b"fixture only")
    return data.getvalue()


def fixture_notices(test):
    shutil.copytree(ROOT / "notices", test.root / "notices")
    (test.root / "LICENSE").write_bytes((ROOT / "LICENSE").read_bytes())
    records = deepcopy(RECORDS)
    test.source = test.root / ".deps" / SOURCE_NAME
    test.source.parent.mkdir(exist_ok=True)
    test.source.write_bytes(sample_source())
    records["UnityDoorstop"]["source_sha256"] = sha256(test.source.read_bytes()).hexdigest()
    (test.root / "notices/sources.json").write_text(json.dumps(records), encoding="utf-8")
    inputs = patch.multiple(package, ROOT=test.root, INCLUDE_NOTICES=True, SOURCES=records)
    inputs.start()
    test.addCleanup(inputs.stop)


class Notices(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        fixture_notices(self)
        self.loader = {".doorstop_version": DOORSTOP["version"].encode()}

    def test_six_pinned_notices_exactly_once_and_one_unchanged_source_zip(self):
        expected = {"BepInEx", "BepInEx.Harmony", "HarmonyX", "Mono.Cecil", "MonoMod", "UnityDoorstop"}
        self.assertEqual(expected, set(RECORDS))
        result = package.notice_files(self.loader)
        self.assertEqual({NOTICE_MEMBER, SOURCE_MEMBER}, set(result))
        self.assertEqual(self.source.read_bytes(), result[SOURCE_MEMBER])
        for name, info in RECORDS.items():
            text = (ROOT / "notices" / f"{name}.txt").read_bytes()
            self.assertEqual(sha256(text).hexdigest(), info["sha256"])
            self.assertEqual(1, result[NOTICE_MEMBER].count(text))
            for key in ("version", "url", "sha256", "files"):
                self.assertIn(info[key].encode(), result[NOTICE_MEMBER])
        self.assertIn(DOORSTOP["source_url"].encode(), result[NOTICE_MEMBER])
        self.assertIn(sha256(self.source.read_bytes()).hexdigest().encode(), result[NOTICE_MEMBER])

    def test_pinned_source_root_license_and_loader_marker_are_required(self):
        for bad in (b"4.4.0", b""):
            with self.assertRaisesRegex(ValueError, "doorstop_version"):
                package.notice_files({".doorstop_version": bad})
        for invalid in (sample_source("wrong/"), sample_source(license_text=b"wrong")):
            with patch.dict(package.SOURCES["UnityDoorstop"], source_sha256=sha256(invalid).hexdigest()):
                with self.assertRaisesRegex(ValueError, "UnityDoorstop"):
                    package.notice_files(self.loader, invalid)

    def test_changed_notice_cannot_silently_replace_the_upstream_text(self):
        (self.root / "notices/MonoMod.txt").write_bytes(b"local edit")
        with self.assertRaisesRegex(ValueError, "MonoMod"):
            package.notice_files(self.loader)

    def test_missing_license_record_and_unlisted_loader_components_fail_closed(self):
        with self.assertRaisesRegex(ValueError, "Unlisted loader DLL"):
            package.notice_files(self.loader | {"BepInEx/core/Unexpected.dll": b"new library"})
        package.SOURCES.pop("MonoMod")
        with self.assertRaisesRegex(ValueError, "notice inventory"):
            package.notice_files(self.loader)

    def test_source_is_only_required_from_v40_onwards(self):
        for version, expected in (("0.0.39", False), ("0.0.40", True), ("0.1.0", True), ("1.0.0", True)):
            with self.subTest(version=version):
                self.assertEqual(expected, package.includes_notices(version))

    @unittest.skipUnless(shutil.which("pwsh"), "PowerShell 7 is required to check preparation")
    def test_offline_prepare_never_downloads_or_extracts_doorstop(self):
        (self.root / "eng").mkdir()
        shutil.copyfile(ROOT / "eng/prepare.ps1", self.root / "eng/prepare.ps1")
        props = deepcopy(package.PROPS)
        with ZipFile(self.root / "loader.zip", "w") as archive:
            archive.writestr(".doorstop_version", DOORSTOP["version"])
        props.find(".//BepInExSha256").text = sha256((self.root / "loader.zip").read_bytes()).hexdigest()
        props.write(self.root / "Directory.Build.props", encoding="utf-8")
        self.source.rename(self.root / "local-source.zip")

        def prepare(args):
            script = ("$ErrorActionPreference = 'Stop'\nfunction Invoke-WebRequest { throw 'network attempted' }\n"
                      "./eng/prepare.ps1 -Offline -ForPackage " + args)
            result = subprocess.run(["pwsh", "-NoProfile", "-NonInteractive", "-Command", script],
                                    cwd=self.root, capture_output=True, text=True, encoding="utf-8", errors="replace")
            self.assertNotIn("network attempted", result.stderr)
            return result

        self.assertNotEqual(0, prepare("").returncode)
        self.assertNotEqual(0, prepare("-Archive loader.zip").returncode)
        ready = prepare("-Archive loader.zip -DoorstopArchive local-source.zip")
        self.assertEqual(0, ready.returncode, ready.stderr)
        self.assertEqual((self.root / "local-source.zip").read_bytes(), self.source.read_bytes())
        self.assertFalse((self.source.parent / "UnityDoorstop-4.5.0").exists())
        previous = self.source.read_bytes()
        (self.root / "local-source.zip").write_bytes(b"changed")
        rejected = prepare("-DoorstopArchive local-source.zip")
        self.assertNotEqual(0, rejected.returncode)
        self.assertIn("checksum mismatch", rejected.stderr)
        self.assertEqual(previous, self.source.read_bytes())


if __name__ == "__main__":
    unittest.main()
