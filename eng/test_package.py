"""Portable checks for release identity, publication and existing installations."""
import io
import os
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
    from .test_release_preflight import versioned_plugin
    from .test_documents import fixture_documents
    from .test_notices import DOORSTOP, NOTICE_MEMBER, SOURCE_MEMBER, fixture_notices
else:
    import package
    from test_release_preflight import versioned_plugin
    from test_documents import fixture_documents
    from test_notices import DOORSTOP, NOTICE_MEMBER, SOURCE_MEMBER, fixture_notices


class ReleaseIdentity(unittest.TestCase):
    def test_repository_instructions_describe_the_plugins_being_shipped(self):
        package.install_notes()

    def test_both_github_file_lists_match_the_bundle_and_its_checksum(self):
        notes = (package.ROOT / "release/GITHUB.md").read_text(encoding="utf-8-sig")
        self.assertTrue(package.references_only(notes, package.BUNDLE))
        for heading in ("Files", "附件"):
            with self.subTest(heading=heading):
                table = notes.partition(f"### {heading}\n")[2].split("\n#", 1)[0]
                rows = [line.split("|")[1].strip() for line in table.splitlines() if line.startswith("|")]
                self.assertEqual([f"`{package.BUNDLE}`", f"`{package.MANIFEST}`"], rows[2:])

    def test_retains_legacy_names_and_distinguishes_all_three_components(self):
        for version, tag in (("0.0.39", "v39"), ("0.1.0", "v0.1.0"), ("1.0.0", "v1.0.0"),
                             ("1.2.39", "v1.2.39"), ("0.39.0", "v0.39.0")):
            with self.subTest(version=version):
                self.assertEqual((tag, f"RatLab-{tag}-WithMaps.zip"), package.release_identity(version))

    def test_rejects_unknown_or_noncanonical_versions(self):
        for value in (None, "", "0.0.0", "v39", "1.0", "0.0.39.0", "0.01.0", "0.0.65535",
                      "1.0.0-rc", "1.0.0+test", "1.２.0", "1.0.0\n"):
            with self.subTest(version=value), self.assertRaises(ValueError):
                package.release_identity(value)


class CompletePackage(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.artifacts = self.root / ".artifacts"
        self.dist = self.artifacts / "dist"
        self.notes = self.root / "docs/install.md"
        self.panel = self.root / "src/RatLab.API/Panel.cs"
        self.session = self.root / "src/RatLab.Advanced/Network/Session.cs"
        for folder in (self.artifacts / "plugins", self.artifacts / "guide", self.notes.parent,
                       self.panel.parent, self.session.parent):
            folder.mkdir(parents=True)
        self.expected = {}
        for module in ("API", "Config", "QoL", "Advanced"):
            name = f"RatLab.{module}.dll"
            data = b"MZ" + module.encode()
            (self.artifacts / "plugins" / name).write_bytes(data)
            self.expected["BepInEx/plugins/" + name] = data
        (self.artifacts / "plugins/RatLab.Multiplayer.dll").write_bytes(b"MZold")
        # Guides and tools are checked in the repository, outside the installation ZIP.
        self.documents = fixture_documents()
        for name in ("RatLab-Guide.html", "RatLab-Roles.html"):
            (self.artifacts / "guide" / name).write_bytes(self.documents[name])
        (self.artifacts / "guide/RatLab-Balance.html").write_bytes(b"internal workbench")
        self.notes.with_name("install.en.md").write_bytes(self.documents["README.en.md"])
        self.panel.write_text("public const string Version = BuildInfo.Version;", encoding="utf-8")
        self.session.write_text(
            'internal const string Channel = "ratlab.advanced." + RatLab.API.Panel.Version;', encoding="utf-8")
        self.panel.with_name("LobbySync.cs").write_text(
            'internal const string Channel = "ratlab.lobby.2";', encoding="utf-8")
        self.expected.update(self.prepare_maps())
        rooms = self.root / "extensions/RatLab.Rooms"
        self.rooms_plugin = rooms / "RoomsPlugin.cs"
        self.rooms_plugin.write_text(
            'public const string Id = "ratlab.rooms";\npublic const string Version = Panel.Version;', encoding="utf-8")
        (rooms / "RoomSync.cs").write_text(
            'private const string Channel = RoomsPlugin.Id + ".5." + RoomsPlugin.Version;', encoding="utf-8")
        self.full = f"RatLab-{package.RELEASE}-WithMaps.zip"
        self.notes.write_bytes(self.documents["README.txt"])
        props = deepcopy(package.PROPS)
        loader_version = props.findtext(".//BepInExVersion")
        self.loader = self.root / ".deps" / f"BepInEx_win_x64_{loader_version}.zip"
        self.loader.parent.mkdir()
        with ZipFile(self.loader, "w") as loader:
            loader.writestr(".doorstop_version", DOORSTOP["version"])
            loader.writestr("winhttp.dll", b"loader")
            loader.writestr("changelog.txt", b"loader notes")
        props.find(".//BepInExSha256").text = sha256(self.loader.read_bytes()).hexdigest()
        fixture_notices(self)
        paths = patch.multiple(package, ROOT=self.root, ARTIFACTS=self.artifacts, DIST=self.dist, PROPS=props)
        paths.start()
        self.addCleanup(paths.stop)

    def build(self):
        with redirect_stdout(io.StringIO()):
            package.build()

    def prepare_maps(self):
        extras = {}
        for name in ("RatLab.MapLoader", "RatLab.Rooms"):
            path = self.root / "extensions" / name / "bin/Release/netstandard2.1" / f"{name}.dll"
            path.parent.mkdir(parents=True)
            data = b"MZ" + name.encode()
            path.write_bytes(data)
            extras["BepInEx/plugins/" + path.name] = data
        rooms = self.root / "extensions/RatLab.Rooms"
        (rooms / "安装说明.txt").write_bytes(self.documents["Maps.txt"])
        editor = rooms / "Editor/room-editor.html"
        editor.parent.mkdir()
        editor.write_bytes(self.documents["room-editor.html"])
        return extras

    def snapshot(self):
        return {p.name: p.read_bytes() for p in self.dist.iterdir() if p.is_file()}

    def test_five_plugin_upgrade_adds_maploader_and_preserves_personal_files(self):
        # A stray DLL in the core output must not displace the freshly built extension.
        (self.artifacts / "plugins/RatLab.MapLoader.dll").write_bytes(b"MZstale")
        self.build()
        game = self.root / "game"
        preserved = {
            "BepInEx/config/ratlab.advanced.cfg": b"custom lobby",
            "BepInEx/config/RatLab/Layouts/Practice.room": b"personal layout",
            "BepInEx/plugins/Other.dll": b"unrelated",
        }
        for path, data in preserved.items():
            (game / path).parent.mkdir(exist_ok=True, parents=True)
            (game / path).write_bytes(data)
        expected = self.expected | {
            ".doorstop_version": DOORSTOP["version"].encode(),
            NOTICE_MEMBER: package.notice_files(package.loader_files())[NOTICE_MEMBER],
            SOURCE_MEMBER: self.source.read_bytes(),
            "winhttp.dll": b"loader",
            "RatLab-Docs/BepInEx-changelog.txt": b"loader notes",
            package.LICENSE_MEMBER: package.project_license(),
        }
        with ZipFile(self.dist / self.full) as full:
            self.assertEqual(sorted(expected), full.namelist())
            self.assertTrue(package.DOCUMENTS.isdisjoint(full.namelist()))
            self.assertIsNone(full.testzip())
            for info in full.infolist():
                self.assertEqual(package.ZIP_TIME, info.date_time)
            for existing_loader in (False, True):
                for name in self.expected:
                    if name.endswith("/RatLab.MapLoader.dll") and not existing_loader:
                        continue
                    (game / name).write_bytes(b"old")
                full.extractall(game)
                actual = {p.relative_to(game).as_posix(): p.read_bytes() for p in game.rglob("*") if p.is_file()}
                self.assertEqual(preserved | expected, actual)

    def test_one_archive_one_digest_and_reproducible_rebuild(self):
        self.build()
        first = self.snapshot()
        self.assertEqual({self.full, "SHA256SUMS.txt"}, set(first))
        expected = f"{sha256(first[self.full]).hexdigest()}  {self.full}\n"
        self.assertEqual(expected.encode("ascii"), first["SHA256SUMS.txt"])
        extras = {"RatLab-v1.zip": b"historic", "RatLab-API.tmp": b"unrelated", "notes.txt": b"keep"}
        for name, data in extras.items():
            (self.dist / name).write_bytes(data)
        os.utime(self.artifacts / "plugins/RatLab.API.dll", (946684800, 946684800))
        self.build()
        self.assertEqual(first | extras, self.snapshot())

    def test_invalid_room_assembly_never_publishes_a_partial_build(self):
        self.build()
        before = self.snapshot()
        binary = self.root / "extensions/RatLab.Rooms/bin/Release/netstandard2.1/RatLab.Rooms.dll"
        for invalid in (b"not a plugin", b"MZdemo.pdb\x00"):
            with self.subTest(invalid=invalid):
                binary.write_bytes(invalid)
                with self.assertRaisesRegex(ValueError, "RatLab.Rooms.dll"):
                    self.build()
                self.assertEqual(before, self.snapshot())

    def test_stale_map_build_does_not_replace_the_published_set(self):
        for module in package.PLUGINS:
            name = f"RatLab.{module}.dll"
            path = next(self.root.rglob(name))
            path.write_bytes(versioned_plugin(path.read_bytes(), "a" * 40))
        self.build()
        before = self.snapshot()
        for module in ("MapLoader", "Rooms"):
            stale = self.root / f"extensions/RatLab.{module}/bin/Release/netstandard2.1/RatLab.{module}.dll"
            original = stale.read_bytes()
            stale.write_bytes(versioned_plugin(module.encode(), "b" * 40))
            with self.subTest(module=module), self.assertRaisesRegex(ValueError, "revision"):
                self.build()
            self.assertEqual(before, self.snapshot())
            stale.write_bytes(original)

    def test_loader_failure_leaves_the_previous_set_intact(self):
        self.build()
        before = self.snapshot()
        (self.artifacts / "plugins/RatLab.API.dll").write_bytes(b"MZchanged")
        self.loader.write_bytes(b"changed after preparation")
        with self.assertRaisesRegex(ValueError, "checksum mismatch"):
            self.build()
        self.assertEqual(before, self.snapshot())

    def test_changed_or_missing_doorstop_source_keeps_the_previous_set(self):
        self.build()
        before = self.snapshot()
        self.source.write_bytes(b"not the pinned source")
        with self.assertRaisesRegex(ValueError, "source checksum"):
            self.build()
        self.source.rename(self.source.with_suffix(".bad"))
        with self.assertRaisesRegex(ValueError, "prepare.ps1"):
            self.build()
        self.assertEqual(before, self.snapshot())

    def test_archive_validation_fails_before_any_publication(self):
        self.build()
        before = self.snapshot()
        (self.artifacts / "plugins/RatLab.API.dll").write_bytes(b"MZchanged")
        readback = ZipFile.testzip

        def corrupt_bundle(archive):
            if package.LICENSE_MEMBER in archive.namelist():
                self.assertEqual(before, self.snapshot())
                return package.LICENSE_MEMBER
            return readback(archive)

        with patch.object(ZipFile, "testzip", corrupt_bundle), self.assertRaisesRegex(ValueError, "validation failed"):
            self.build()
        self.assertEqual(before, self.snapshot())

    def test_interrupted_replacement_restores_the_previous_set(self):
        self.build()
        before = self.snapshot()
        (self.artifacts / "plugins/RatLab.API.dll").write_bytes(b"MZchanged")
        replace = Path.replace

        def fail_once(path, target):
            if target == self.dist / filename and not observed:
                observed.append(set(self.snapshot()))
                raise PermissionError("busy destination")
            return replace(path, target)

        for filename, visible in ((self.full, set()), ("SHA256SUMS.txt", {self.full})):
            with self.subTest(filename=filename):
                observed = []
                with patch.object(Path, "replace", fail_once), self.assertRaisesRegex(PermissionError, "busy destination"):
                    self.build()
                self.assertEqual(before, self.snapshot())
                self.assertEqual([visible], observed)
        self.build()
        self.assertNotEqual(before["SHA256SUMS.txt"], self.snapshot()["SHA256SUMS.txt"])

    def test_interrupt_after_moving_an_original_restores_it(self):
        self.build()
        before = self.snapshot()
        previous = self.artifacts / ".dist-publishing"
        replace = Path.replace

        def interrupt(path, target):
            result = replace(path, target)
            if target == previous / self.full:
                raise KeyboardInterrupt
            return result

        with patch.object(Path, "replace", interrupt), self.assertRaises(KeyboardInterrupt):
            self.build()
        self.assertEqual(before, self.snapshot())
        self.assertFalse(previous.exists())

    def test_extra_archive_names_in_install_guide_block_distribution(self):
        original = self.notes.read_text(encoding="utf-8")
        for extra in ("RatLab-API.zip", f"RatLab-{package.RELEASE}.zip", self.full.replace(".zip", "-Update.zip")):
            with self.subTest(extra=extra):
                self.notes.write_text(original + extra, encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "install.md"):
                    self.build()
                self.assertFalse(self.dist.exists())

    def test_match_channel_must_follow_the_api_version_even_if_the_guide_agrees(self):
        current = f"ratlab.advanced.{package.VERSION}"
        notes = self.notes.read_text(encoding="utf-8-sig")
        for suffix in ("v53", package.VERSION):
            with self.subTest(suffix=suffix):
                channel = "ratlab.advanced." + suffix
                self.session.write_text(f'internal const string Channel = "{channel}";', encoding="utf-8")
                self.notes.write_text(notes.replace(current, channel), encoding="utf-8-sig")
                with self.assertRaisesRegex(ValueError, "Session.cs"):
                    package.install_notes()

    def test_legacy_channel_cannot_hide_behind_a_second_declaration(self):
        declaration = self.session.read_text(encoding="utf-8")
        self.session.write_text('#if OLD\ninternal const string Channel = "ratlab.advanced.v53";\n'
                                f'#else\n{declaration}\n#endif\n', encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "Session.cs"):
            package.install_notes()

    def test_shared_prefix_cannot_hide_the_lobby_channel(self):
        lobby = self.panel.with_name("LobbySync.cs")
        original = lobby.read_text(encoding="utf-8")
        for other in ("advanced", "rooms"):
            with self.subTest(other=other):
                lobby.write_text(original.replace("ratlab.lobby.", f"ratlab.{other}."), encoding="utf-8")
                with self.assertRaisesRegex(ValueError, "channel"):
                    package.player_documents()

    def test_each_guide_requires_only_current_channels(self):
        channels = (
            (b"ratlab.lobby.2", b"ratlab.lobby.1"),
            (f"ratlab.advanced.{package.VERSION}".encode(), b"ratlab.advanced.0.0.0"),
            (f"ratlab.rooms.5.{package.VERSION}".encode(), f"ratlab.rooms.4.{package.VERSION}".encode()),
        )
        for guide in (self.notes, self.notes.with_name("install.en.md"), self.rooms_plugin.with_name("安装说明.txt")):
            original = guide.read_bytes()
            for current, old in channels:
                for replacement in (b"", old, current + b" " + old):
                    with self.subTest(guide=guide.name, channel=current, replacement=replacement):
                        guide.write_bytes(original.replace(current, replacement))
                        with self.assertRaises(ValueError) as error:
                            package.player_documents()
                        self.assertIn(current.decode(), str(error.exception))
            guide.write_bytes(original + b"\nratlab.lobby.cfg ratlab.advanced.cfg ratlab.rooms.cfg")
            package.player_documents()

    def test_version_and_channel_mismatches_block_distribution(self):
        for file, token in ((self.panel, "BuildInfo.Version"), (self.notes, package.VERSION), (self.notes, package.RELEASE),
                            (self.session, "RatLab.API.Panel.Version"), (self.session, "ratlab.advanced."),
                            (self.notes, self.full), (self.notes, "ratlab.lobby.2"),
                            (self.notes, f"ratlab.advanced.{package.VERSION}"),
                            (self.notes, f"ratlab.rooms.5.{package.VERSION}"), (self.rooms_plugin, "Panel.Version")):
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
