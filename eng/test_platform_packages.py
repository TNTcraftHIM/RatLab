"""Platform builds use a verified, inert friends ZIP and no platform service."""
import json
import struct
import unittest
import zlib
from hashlib import sha256
from io import BytesIO
from pathlib import Path
from unittest.mock import patch
from zipfile import ZipFile, is_zipfile

if __package__:
    from . import package, platform_packages as platforms, test_release_preflight
else:
    import package
    import platform_packages as platforms
    import test_release_preflight


def fixture_readme(name):
    marker, suffix = {"NEXUS.md": ("# Rat Lab · Nexus Mods", "Nexus"),
                      "README.md": ("<!-- Rat Lab · Thunderstore -->", "Thunderstore")}[name]
    return (f"{marker}\n\n"
            f"Rat Lab {package.RELEASE} · Plugins {package.VERSION} · RatLab-{package.RELEASE}-{suffix}.zip\n"
            "Install BepInEx 5.4.23.5 x64 first. Use BepInEx/plugins.")


def fixture_icon(size=256, pixels=None, *, depth=8, color=0, interlace=0):
    def chunk(tag, payload):
        return struct.pack(">I", len(payload)) + tag + payload + struct.pack(">I", zlib.crc32(tag + payload))
    header = struct.pack(">IIBBBBB", size, size, depth, color, 0, 0, interlace)
    data = bytes(size * (size + 1)) if pixels is None else pixels
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(data)) + chunk(b"IEND", b"")


class PlatformAssets(unittest.TestCase):
    """Exercise asset checks directly, without a friends archive or any output files."""

    def read(self, name, text):
        data = text.encode("utf-8")
        with patch.object(platforms.checks, "read_file", return_value=data):
            self.assertEqual(platforms.readme(name, "5.4.23.5"), data)

    def test_platform_name_and_archive_must_agree(self):
        for name, other in (("NEXUS.md", "README.md"), ("README.md", "NEXUS.md")):
            good = fixture_readme(name)
            marker, body = good.split("\n", 1)
            wrong = fixture_readme(other)
            other_marker, other_body = wrong.split("\n", 1)
            self.read(name, good)
            self.read(name, "\ufeff" + good.replace("\n", "\r\n").replace("BepInEx/plugins", "BepInEx\\plugins"))
            for bad in (wrong, "\n" + good, marker + " preview\n" + body, "#" + good,
                        other_marker + "\n" + body, marker + "\n" + other_body, good + "\n" + wrong,
                        good.replace(f"RatLab-{package.RELEASE}-", "RatLab-v0-")):
                with self.subTest(name=name, text=bad), self.assertRaises(ValueError):
                    self.read(name, bad)

    def test_thunderstore_page_leaves_the_title_to_the_site(self):
        loader = package.PROPS.findtext(".//BepInExVersion")
        text = platforms.readme("README.md", loader).decode("utf-8-sig")
        for line in text.splitlines():
            self.assertNotRegex(line, r"^# +Rat Lab\b")

    def test_rat_lab_release_labels_must_agree_with_the_archive(self):
        for name, version, stale in (("NEXUS.md", "0.0.57", "v56"), ("README.md", "1.0.0", "v57")):
            release, _ = package.release_identity(version)
            marker, archive = platforms.README_TARGETS[name]
            target = (marker, archive.replace(package.RELEASE, release))
            with patch.multiple(package, RELEASE=release, VERSION=version), patch.dict(
                    platforms.README_TARGETS, {name: target}):
                good = fixture_readme(name) + "\nBepInEx v5.4.23.5"
                self.read(name, good)
                for bad in (good.replace(f"Rat Lab {release}", f"Rat Lab {stale}"),
                            good.replace(f"Rat Lab {release}", f"Rat Lab {release}-rc1"),
                            good.replace(f"Rat Lab {release}", "Rat Lab"),
                            good + "\nRat Lab v0.1.0", good + f"\nRat Lab {stale}-beta"):
                    with self.subTest(name=name, text=bad), self.assertRaises(ValueError):
                        self.read(name, bad)

    def test_current_plugin_loader_and_manual_path_are_required(self):
        name = "NEXUS.md"
        good = fixture_readme(name)
        for bad in (good.replace(f"Plugins {package.VERSION}", "Plugins 0.0.0"),
                    good.replace(f"Plugins {package.VERSION}", f"Plugins {package.VERSION}.1"),
                    good + "\n插件包 0.0.0",
                    good.replace("5.4.23.5", "5.4.2305"), good.replace("5.4.23.5", "5.4.23.50"),
                    good.replace("BepInEx 5.4.23.5", "BepInEx 5.4.0.0") + "\nOther 5.4.23.5",
                    good.replace("BepInEx/plugins", "plugins"), good.replace("plugins.", "plugins-old.")):
            with self.subTest(text=bad), self.assertRaises(ValueError):
                self.read(name, bad)

    def test_png_uses_full_scanlines_and_valid_filter_bytes(self):
        gray = bytes(256 * 257)
        bad_rows = (b"", b"\0\0", gray[:-1], gray + b"\0", gray[:257] + b"\x05" + gray[258:])
        invalid = [fixture_icon(pixels=data) for data in bad_rows]
        invalid.extend((fixture_icon(depth=4, color=2), fixture_icon(interlace=2), fixture_icon(color=5)))
        for image in invalid:
            with self.subTest(header=image[24:29], size=len(image)), patch.object(
                    platforms.checks, "read_file", return_value=image), self.assertRaises(ValueError):
                platforms.icon()
        for image in (fixture_icon(), fixture_icon(pixels=(b"\x04" + bytes(1024)) * 256, color=6),
                      fixture_icon(pixels=bytes(256 * 33), depth=1),
                      fixture_icon(pixels=bytes(256 * 256 * 8 + 480), color=6, depth=16, interlace=1)):
            with self.subTest(size=len(image)), patch.object(platforms.checks, "read_file", return_value=image):
                self.assertEqual(platforms.icon(), image)


class PlatformPackages(unittest.TestCase):
    def setUp(self):
        # Reuse the preflight fixture's fake loader, pinned notices and release files.
        notes = (package.ROOT / "release/CHANGELOG.md").read_bytes()
        self.friends = test_release_preflight.Preflight()
        self.addCleanup(self.friends.doCleanups)
        self.friends.setUp()
        artifacts = self.friends.dist.parent
        paths = patch.object(package, "ARTIFACTS", artifacts)
        paths.start()
        self.addCleanup(paths.stop)
        self.out = artifacts / "platform-packages"
        self.license = self.friends.root / "LICENSE"
        self.assets = self.friends.root / "release"
        self.assets.mkdir()
        for name in ("README.md", "NEXUS.md"):
            (self.assets / name).write_text(fixture_readme(name), encoding="utf-8")
        self.notes = self.assets / "CHANGELOG.md"
        self.notes.write_bytes(notes)
        (self.assets / "icon.png").write_bytes(fixture_icon())

    def test_interrupted_publication_restores_only_the_managed_files(self):
        self.out.mkdir()
        other = self.out / "other.zip"
        other.write_bytes(b"keep")
        replace = Path.replace
        names = (package.PUBLIC_BUNDLE, platforms.NEXUS, platforms.THUNDERSTORE, package.MANIFEST)
        for existing in (False, True):
            if existing:
                for name in names:
                    (self.out / name).write_bytes(b"previous " + name.encode())
            before = {p.name: p.read_bytes() for p in self.out.iterdir()}
            for index, name in enumerate(names):
                for moved in (False, True):
                    with self.subTest(existing=existing, name=name, moved=moved):
                        observed = []

                        def interrupt(path, target):
                            if target == self.out / name and not observed:
                                if moved:
                                    replace(path, target)
                                observed.append({p.name for p in self.out.iterdir() if p.is_file()})
                                raise KeyboardInterrupt
                            return replace(path, target)

                        with patch.object(Path, "replace", interrupt), self.assertRaises(KeyboardInterrupt):
                            platforms.build()
                        self.assertEqual(before, {p.name: p.read_bytes() for p in self.out.iterdir()})
                        self.assertEqual(observed, [{other.name, *names[:index + int(moved)]}])
                        self.assertFalse(self.out.with_name(".platform-packages-publishing").exists())

    def test_reproducible_plugin_only_packages_and_independent_checksums(self):
        original = {f.name: f.read_bytes() for f in self.friends.dist.iterdir()}
        digest = sha256(original[package.BUNDLE]).hexdigest()
        source, sums = platforms.build()
        self.assertEqual(source, digest)
        packages = {
            f"RatLab-{package.RELEASE}.zip": (None, "BepInEx/plugins/"),
            f"RatLab-{package.RELEASE}-Nexus.zip": ("NEXUS.md", "BepInEx/plugins/"),
            f"RatLab-{package.RELEASE}-Thunderstore.zip": ("README.md", "plugins/"),
        }
        first = {f.name: f.read_bytes() for f in self.out.iterdir()}
        self.assertEqual(set(first), {*packages, package.MANIFEST})
        expected = [f"{sha256(first[name]).hexdigest()}  {name}" for name in packages]
        self.assertEqual(sums, expected)
        self.assertEqual(first[package.MANIFEST].decode(), "\n".join(expected) + "\n")
        for name, (readme, prefix) in packages.items():
            with ZipFile(self.out / name) as archive:
                dlls = {f"{prefix}RatLab.{mod}.dll" for mod in ("API", "Config", "QoL", "Advanced", "Rooms")}
                extra = {"manifest.json", "icon.png", "CHANGELOG.md"} if readme == "README.md" else set()
                docs = {"README.md", "LICENSE"} if readme else {"LICENSE"}
                self.assertEqual(archive.namelist(), sorted(dlls | extra | docs))
                self.assertEqual(archive.read("LICENSE"), self.license.read_bytes())
                self.assertEqual(archive.read("LICENSE"), self.friends.files[package.LICENSE_MEMBER])
                if readme:
                    self.assertEqual(archive.read("README.md"), (self.assets / readme).read_bytes())
                for filename in dlls:
                    self.assertEqual(archive.read(filename), self.friends.files["BepInEx/plugins/" + Path(filename).name])
                for item in archive.infolist():
                    self.assertFalse(is_zipfile(BytesIO(archive.read(item))))
                    self.assertEqual(item.date_time, package.ZIP_TIME)
                if extra:
                    self.assertEqual(archive.read("CHANGELOG.md"), self.notes.read_bytes())
                    self.assertEqual(archive.read("icon.png"), fixture_icon())
                    manifest = json.loads(archive.read("manifest.json"))
                    self.assertEqual(set(manifest), {"name", "version_number", "website_url", "description", "dependencies"})
                    self.assertEqual(manifest["name"], "RatLab")
                    self.assertEqual(manifest["version_number"], package.VERSION)
                    self.assertEqual(manifest["dependencies"], ["BepInEx-BepInExPack-5.4.2305"])
                    self.assertTrue(0 < len(manifest["description"]) <= 250)
        platforms.build(expected=digest)
        platforms.build(check=True)
        self.assertEqual(first, {f.name: f.read_bytes() for f in self.out.iterdir()})
        self.assertEqual(original, {f.name: f.read_bytes() for f in self.friends.dist.iterdir()})

    def test_bad_digest_or_repacked_release_fails_before_output(self):
        with self.assertRaisesRegex(ValueError, "checksum mismatch"):
            platforms.build(expected="0" * 64)
        files = self.friends.files
        api = "BepInEx/plugins/RatLab.API.dll"
        for changed in ({api: files[api].replace(package.VERSION.encode(), b"9.9.9")},
                        {"BepInEx/plugins/RatLab.Practice.dll": b"not for upload"},
                        {"BepInEx/plugins/RatLab.MapLoader.dll": b"retired"},
                        {"Rat Game_Data/Managed/Assembly-CSharp.dll": b"not for upload"},
                        {"winhttp.dll": b"changed"}, {"extra.zip": b"not for upload"}):
            with self.subTest(entry=next(iter(changed))):
                self.friends.write(files | changed)
                with self.assertRaises(ValueError):
                    platforms.build()
        self.assertFalse(self.out.exists())

    def test_invalid_platform_assets_do_not_replace_an_existing_candidate(self):
        platforms.build()
        original = {f.name: f.read_bytes() for f in self.out.iterdir()}
        for name, bad in (("NEXUS.md", b"old instructions"), ("README.md", b"/home/private/game"),
                          ("README.md", b"\xff"), ("icon.png", fixture_icon(128)), ("icon.png", fixture_icon(pixels=b"")),
                          ("icon.png", fixture_icon()[:-1]), ("icon.png", fixture_icon() + b"extra")):
            with self.subTest(name=name):
                path = self.assets / name
                good = path.read_bytes()
                path.write_bytes(bad)
                with self.assertRaises(ValueError):
                    platforms.build()
                path.write_bytes(good)
        self.assertEqual(original, {f.name: f.read_bytes() for f in self.out.iterdir()})

    def test_thunderstore_requires_a_current_changelog_before_writing(self):
        good = self.notes.read_bytes()
        current = package.RELEASE.encode()
        for case, bad in (("empty", b" "), ("invalid UTF-8", b"\xff"), ("private", good + b"/home/private/game"),
                          ("stale first", good.replace(current, b"v0.0.0\n## " + current)),
                          ("prerelease", good.replace(current, current + b"-rc1"))):
            with self.subTest(case=case), self.assertRaises(ValueError):
                self.notes.write_bytes(bad)
                platforms.build()
        self.notes.unlink()
        with self.assertRaisesRegex(ValueError, "CHANGELOG"):
            platforms.build()
        self.assertFalse(self.out.exists())

    def test_thunderstore_requires_matching_release_headings_in_both_languages(self):
        chinese, end, english = self.notes.read_bytes().partition(b"</details>")
        current = package.RELEASE.encode()
        for case, bad in (("missing English", chinese + end), ("missing Chinese", english),
                          ("stale English", chinese + end + english.replace(current, b"v0.0.0", 1)),
                          ("different title", chinese + end + english.replace(current, current + b" old", 1))):
            with self.subTest(case=case), self.assertRaisesRegex(ValueError, "CHANGELOG"):
                self.notes.write_bytes(bad)
                platforms.build()
        self.assertFalse(self.out.exists())

    def test_changing_only_the_changelog_invalidates_the_thunderstore_zip(self):
        platforms.build()
        original = {f.name: f.read_bytes() for f in self.out.iterdir()}
        self.notes.write_bytes(self.notes.read_bytes() + b"\nEdited notes\n")
        with self.assertRaisesRegex(ValueError, "Candidate mismatch in .*Thunderstore"):
            platforms.build(check=True)
        self.assertEqual(original, {f.name: f.read_bytes() for f in self.out.iterdir()})

    def test_plugin_with_an_appended_archive_is_not_repackaged(self):
        files = self.friends.files
        api = "BepInEx/plugins/RatLab.API.dll"
        embedded = BytesIO()
        with ZipFile(embedded, "w") as archive:
            archive.writestr("extra.txt", b"not a plugin")
        self.friends.write(files | {api: files[api] + embedded.getvalue()})
        with self.assertRaisesRegex(ValueError, "Nested ZIP"):
            platforms.build()
        self.assertFalse(self.out.exists())

    def test_invalid_or_missing_license_stops_packaging(self):
        self.license.write_bytes(b"Not the project's license")
        with self.assertRaises(ValueError):
            platforms.build()
        self.license.unlink()
        with self.assertRaises(ValueError):
            platforms.build()
        self.assertFalse(self.out.exists())

    def test_check_rejects_modified_outputs_without_repairing_them(self):
        platforms.build()
        for name in (package.PUBLIC_BUNDLE, platforms.NEXUS, platforms.THUNDERSTORE, package.MANIFEST):
            target = self.out / name
            saved = target.read_bytes()
            target.write_bytes(b"edited")
            with self.assertRaisesRegex(ValueError, "Candidate mismatch"):
                platforms.build(check=True)
            self.assertEqual(target.read_bytes(), b"edited")
            target.write_bytes(saved)

    def test_check_rejects_repacked_github_zip_even_with_updated_checksum(self):
        _, sums = platforms.build()
        target = self.out / package.PUBLIC_BUNDLE
        with ZipFile(target) as archive:
            files = {name: archive.read(name) for name in archive.namelist()}
        for name in ("README.md", "winhttp.dll", "docs/install.md", "src/Plugin.cs", "icon.png",
                     "LICENSE", "BepInEx/plugins/RatLab.Rooms.dll"):
            with self.subTest(name=name):
                changed = files.copy()
                if name in files:
                    del changed[name]
                else:
                    changed[name] = b"extra"
                sums[0] = package.write_package(target, changed)
                (self.out / package.MANIFEST).write_text("\n".join(sums) + "\n", encoding="ascii", newline="\n")
                with self.assertRaisesRegex(ValueError, "Candidate mismatch"):
                    platforms.build(check=True)

    def test_unknown_loader_must_be_verified_before_generating_a_manifest(self):
        with patch.dict(platforms.LOADERS, {}, clear=True):
            with self.assertRaisesRegex(ValueError, "loader dependency"):
                platforms.build()
        self.assertFalse(self.out.exists())


if __name__ == "__main__":
    unittest.main()
