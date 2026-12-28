"""Portable checks for release identity, publication and existing installations."""
import io
import unittest
from contextlib import redirect_stdout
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


class ReleaseIdentity(unittest.TestCase):
    def test_repository_instructions_describe_the_plugins_being_shipped(self):
        package.install_notes()


class UpgradePackage(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.artifacts = self.root / ".artifacts"
        self.dist = self.artifacts / "dist"
        self.notes = self.root / "docs/install.txt"
        self.panel = self.root / "src/RatLab.API/Panel.cs"
        session = self.root / "src/RatLab.Advanced/Network/Session.cs"
        for folder in (self.artifacts / "plugins", self.artifacts / "guide", self.notes.parent,
                       self.panel.parent, session.parent):
            folder.mkdir(parents=True)
        self.modules = ("API", "Config", "QoL", "Advanced")
        self.expected = {}
        for module in self.modules:
            name = f"RatLab.{module}.dll"
            data = b"MZ" + module.encode()
            (self.artifacts / "plugins" / name).write_bytes(data)
            self.expected["BepInEx/plugins/" + name] = data
        (self.artifacts / "plugins/RatLab.Multiplayer.dll").write_bytes(b"MZold")
        for item in ("Card", "Guide", "Balance"):
            (self.artifacts / "guide" / f"RatLab-{item}.html").write_bytes(b"guide")
        self.notes.with_name("install.en.md").write_bytes(b"English quick start")
        self.panel.write_text(f'public const string Version = "{package.VERSION}";', encoding="utf-8")
        # A patch release can keep the previous wire protocol.
        session.write_text('internal const string Channel = "ratlab.advanced.v7";', encoding="utf-8")
        self.full, self.update = f"{package.BUNDLE}.zip", f"{package.BUNDLE}-Update.zip"
        self.notes.write_text(f"Rat Lab {package.BUNDLE.removeprefix('RatLab-')} / 插件 {package.VERSION}\n"
                              f"{self.full} {self.update} ratlab.advanced.v7\n", encoding="utf-8")
        props = deepcopy(package.PROPS)
        loader_version = props.findtext(".//BepInExVersion")
        self.loader = self.root / ".deps" / f"BepInEx_win_x64_{loader_version}.zip"
        self.loader.parent.mkdir()
        with ZipFile(self.loader, "w") as loader:
            loader.writestr("winhttp.dll", b"loader")
            loader.writestr("changelog.txt", b"loader notes")
        props.find(".//BepInExSha256").text = sha256(self.loader.read_bytes()).hexdigest()
        paths = patch.multiple(package, ROOT=self.root, ARTIFACTS=self.artifacts, DIST=self.dist, PROPS=props)
        paths.start()
        self.addCleanup(paths.stop)

    def build(self):
        with redirect_stdout(io.StringIO()):
            package.build()

    def snapshot(self):
        return {p.name: p.read_bytes() for p in self.dist.iterdir() if p.is_file()}

    def test_overlay_matches_bundle_and_preserves_the_rest_of_an_existing_install(self):
        self.build()
        game = self.root / "game"
        preserved = {
            "winhttp.dll": b"installed",
            "doorstop_config.ini": b"local settings",
            "BepInEx/config/ratlab.advanced.cfg": b"custom lobby",
            "BepInEx/plugins/Other.dll": b"unrelated",
        }
        for path, content in (preserved | dict.fromkeys(self.expected, b"old")).items():
            (game / path).parent.mkdir(exist_ok=True, parents=True)
            (game / path).write_bytes(content)

        with ZipFile(self.dist / self.full) as full, ZipFile(self.dist / self.update) as update:
            self.assertEqual(sorted(self.expected), sorted(update.namelist()))
            docs = {"RatLab-Docs/README.txt", "RatLab-Docs/README.en.md", "RatLab-Docs/BepInEx-changelog.txt",
                    "RatLab-Docs/RatLab-Guide.html", "RatLab-Docs/RatLab-Card.html", "RatLab-Docs/RatLab-Balance.html"}
            self.assertEqual(sorted(set(self.expected) | docs | {"winhttp.dll"}), sorted(full.namelist()))
            self.assertEqual(b"loader", full.read("winhttp.dll"))
            self.assertEqual(b"English quick start", full.read("RatLab-Docs/README.en.md"))
            self.assertEqual(b"loader notes", full.read("RatLab-Docs/BepInEx-changelog.txt"))
            self.assertEqual(self.notes.read_text(encoding="utf-8").encode("utf-8-sig"), full.read("RatLab-Docs/README.txt"))
            for path, data in self.expected.items():
                self.assertEqual(full.read(path), data)
                self.assertEqual(update.read(path), data)
                self.assertEqual(update.getinfo(path).date_time, full.getinfo(path).date_time)
                self.assertEqual(package.ZIP_TIME, update.getinfo(path).date_time)
                self.assertGreater(update.getinfo(path).date_time, (2000, 1, 1, 0, 0, 0))
            for _ in range(2):
                update.extractall(game)
                actual = {p.relative_to(game).as_posix(): p.read_bytes() for p in game.rglob("*") if p.is_file()}
                self.assertEqual(preserved | self.expected, actual)

    def test_only_six_archives_are_listed_and_rebuilding_is_byte_stable(self):
        self.dist.mkdir()
        extras = {"RatLab-v1.zip": b"historic", "RatLab-API.tmp": b"unrelated", "notes.txt": b"keep"}
        for name, data in extras.items():
            (self.dist / name).write_bytes(data)
        self.build()
        first = self.snapshot()
        names = [f"RatLab-{m}.zip" for m in self.modules] + [self.update, self.full]
        expected = "".join(f"{sha256(first[name]).hexdigest()}  {name}\n" for name in names)
        self.assertEqual(expected.encode("ascii"), first["SHA256SUMS.txt"])
        self.assertEqual(set(names) | {"SHA256SUMS.txt"} | set(extras), set(first))
        for name, data in extras.items():
            self.assertEqual(data, first[name])
        for module in self.modules:
            with ZipFile(self.dist / f"RatLab-{module}.zip") as archive:
                path = f"BepInEx/plugins/RatLab.{module}.dll"
                self.assertEqual([path], archive.namelist())
                self.assertEqual(self.expected[path], archive.read(path))
        self.build()
        self.assertEqual(first, self.snapshot())

    def test_loader_failure_leaves_the_previous_set_intact(self):
        self.build()
        before = self.snapshot()
        (self.artifacts / "plugins/RatLab.API.dll").write_bytes(b"MZchanged")
        self.loader.write_bytes(b"changed after preparation")
        with self.assertRaisesRegex(ValueError, "checksum mismatch"):
            self.build()
        self.assertEqual(before, self.snapshot())

    def test_last_archive_validation_fails_before_any_publication(self):
        self.build()
        before = self.snapshot()
        (self.artifacts / "plugins/RatLab.API.dll").write_bytes(b"MZchanged")
        readback = ZipFile.testzip

        def corrupt_bundle(archive):
            if "RatLab-Docs/README.txt" in archive.namelist():
                self.assertEqual(before, self.snapshot())
                return "RatLab-Docs/README.txt"
            return readback(archive)

        with patch.object(ZipFile, "testzip", corrupt_bundle), self.assertRaisesRegex(ValueError, "validation failed"):
            self.build()
        self.assertEqual(before, self.snapshot())

    def test_interrupted_replacement_restores_the_previous_set(self):
        self.build()
        before = self.snapshot()
        (self.artifacts / "plugins/RatLab.API.dll").write_bytes(b"MZchanged")
        replace = Path.replace
        observed = []

        def fail_once(path, target):
            if target == self.dist / self.full and not observed:
                observed.append((self.dist / "SHA256SUMS.txt").exists())
                raise PermissionError("busy archive")
            return replace(path, target)

        with patch.object(Path, "replace", fail_once), self.assertRaisesRegex(PermissionError, "busy archive"):
            self.build()
        self.assertEqual(before, self.snapshot())
        self.assertEqual([False], observed)
        self.build()
        self.assertNotEqual(before["SHA256SUMS.txt"], self.snapshot()["SHA256SUMS.txt"])

    def test_version_and_channel_mismatches_block_distribution(self):
        for file, token in ((self.panel, package.VERSION), (self.notes, package.VERSION), (self.notes, package.RELEASE),
                            (self.notes, self.full), (self.notes, self.update), (self.notes, "ratlab.advanced.v7")):
            with self.subTest(token=token, file=file.name):
                original = file.read_text(encoding="utf-8")
                file.write_text(original.replace(token, token + ".1", 1), encoding="utf-8")
                try:
                    with self.assertRaisesRegex(ValueError, file.name):
                        self.build()
                finally:
                    file.write_text(original, encoding="utf-8")
                self.assertFalse(self.dist.exists() and any(self.dist.iterdir()))


if __name__ == "__main__":
    unittest.main()
