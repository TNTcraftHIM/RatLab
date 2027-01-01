"""Exercise the player-facing document contract without an installer or a game copy."""
import re
import unittest
from unittest.mock import patch

if __package__:
    from . import package, release_preflight
else:
    import package
    import release_preflight


def fixture_documents():
    def page(kind, revision):
        body = "<article>Rat Lab</article>" if kind == "roles" else "<script>void 0;</script>"
        return (f'<!doctype html><html lang="zh-CN" data-ratlab-page="{kind}" data-ratlab-version="{revision}">'
                f'<head><title>Rat Lab</title><style>main{{display:block}}</style></head><body><main>{body}</main></body></html>').encode()

    tag, version = package.RELEASE, package.VERSION
    channels = f"ratlab.lobby.2 ratlab.advanced.{version} ratlab.rooms.5.{version}"
    return {
        "README.txt": (f"# Rat Lab {tag} 安装与开房指南 · 插件 {version}\n"
                       f"{package.PUBLIC_BUNDLE} {channels}\n").encode("utf-8-sig"),
        "README.en.md": (f"# Rat Lab {tag} · Installation and first game\nPlugins {version}\n"
                         f"{package.PUBLIC_BUNDLE} {channels}").encode(),
        "Maps.txt": f"Rat Lab {tag} 地图指南 · Windows x64 · 插件 {version}\n{package.PUBLIC_BUNDLE} {channels}".encode("utf-8-sig"),
        "RatLab-Guide.html": page("guide", version),
        "RatLab-Roles.html": page("roles", version),
        "room-editor.html": page("room-editor", "RatLab.Rooms/1"),
    }


class PlayerDocuments(unittest.TestCase):
    def test_nexus_has_parallel_localized_art_and_a_visible_language_entry(self):
        release = package.ROOT / "release"
        self.assertLessEqual(len((release / "NEXUS.summary.txt").read_text("utf-8").strip()), 350)
        page = (release / "NEXUS.bbcode.txt").read_text("utf-8")
        lead, _, body = page.partition("[spoiler]")
        self.assertIn("简体中文", lead)
        self.assertNotIn("[img]", lead)
        chinese, _, english = body.partition("[/spoiler]")
        self.assertNotIn("[spoiler]", chinese)
        prefix = "https://raw.githubusercontent.com/TNTcraftHIM/RatLab/main/release/shots/store/"

        def artwork(section):
            names = re.findall(r"\[img\](.*?)\[/img\]", section)
            self.assertTrue(names)
            for url in names:
                self.assertTrue(url.startswith(prefix))
                self.assertTrue((release / "shots/store" / url.removeprefix(prefix)).is_file(), url)
            return names

        self.assertEqual(artwork(chinese), [url.replace(".webp", "-zh.webp").replace(".png", "-zh.png")
                                            for url in artwork(english)])

    def test_player_instructions_do_not_offer_retired_maps_or_downloads(self):
        # The editor and sample drawings remain available to developers in the repository.
        retired = (r"(?i)地图来源|拼房地图|自制地图|原房重组挑战|Map source|Custom maps|Remix challenge|"
                   r"room-editor\.html|(?:ScreenedHatch|SplitDining)\.room\b|-MapKit\.zip")
        for path in ("docs/install.md", "docs/install.en.md", "extensions/RatLab.Rooms/安装说明.txt",
                     "release/GITHUB.md", "release/NEXUS.md", "release/README.md"):
            with self.subTest(page=path):
                for line in (package.ROOT / path).read_text(encoding="utf-8-sig").splitlines():
                    self.assertNotRegex(line, retired)

    def test_every_document_has_its_own_slot(self):
        samples = fixture_documents()
        self.assertEqual(package.DOCUMENTS, {"RatLab-Docs/" + key for key in samples})
        for key, expected in samples.items():
            name = "RatLab-Docs/" + key
            release_preflight.check_content(name, expected)
            for other, data in samples.items():
                if key != other:
                    with self.subTest(key=key, other=other), self.assertRaises(ValueError):
                        release_preflight.check_content(name, data)

    def test_stale_incomplete_and_placeholder_pages_fail(self):
        for key, sample in fixture_documents().items():
            if not key.endswith(".html"):
                continue
            revision = b"RatLab.Rooms/1" if key == "room-editor.html" else package.VERSION.encode()
            for bad in (b"Rat Lab placeholder", sample.replace(revision, b"0.0.0"),
                        sample[:-7], sample.replace(b"</main>", b""), sample.replace(b"</style>", b""),
                        sample.replace(b"<html ", b'<html data-ratlab-page="other" '),
                        sample.replace(b"<html ", b'<html data-ratlab-version="old" '),
                        sample.replace(b"</article>" if key == "RatLab-Roles.html" else b"</script>", b"")):
                with self.subTest(key=key), self.assertRaisesRegex(ValueError, "offline page"):
                    release_preflight.check_content("RatLab-Docs/" + key, bad)

    def test_versions_are_checked_on_their_own_guides(self):
        for key, sample in fixture_documents().items():
            if key.endswith(".html"):
                continue
            for bad in (sample.replace(package.VERSION.encode(), b"0.0.0") + b"\n" + package.VERSION.encode(),
                        sample.replace(package.VERSION.encode(), package.VERSION.encode() + b"0"),
                        sample.replace(package.PUBLIC_BUNDLE.encode(), b"RatLab-v0.zip"),
                        sample + b" and RatLab-v0.zip",
                        sample + b"\nPlugins 0.0.0"):
                with self.subTest(key=key), self.assertRaisesRegex(ValueError, "Wrong release"):
                    release_preflight.check_content("RatLab-Docs/" + key, bad)

    def test_standalone_documents_still_reject_empty_invalid_or_private_content(self):
        for key, sample in fixture_documents().items():
            name = "RatLab-Docs/" + key
            for bad in (b" ", b"\xff", b"old release", sample + b"\x00"):
                with self.subTest(key=key, bad=bad), self.assertRaises(ValueError):
                    release_preflight.check_content(name, bad)
            for path in (b"/home/PrivateName/game", b"C:\\Users\\PrivateName\\file.txt"):
                with self.subTest(key=key, path=path), self.assertRaisesRegex(ValueError, "local path") as error:
                    release_preflight.check_content(name, sample + path)
                self.assertNotIn("PrivateName", str(error.exception))

    def test_player_guides_use_only_the_versioned_match_channel(self):
        channel = f"ratlab.advanced.{package.VERSION}".encode()
        for key, sample in fixture_documents().items():
            if key.endswith(".html"):
                continue
            name = "RatLab-Docs/" + key
            release_preflight.check_content(name, sample + b"\nBepInEx/config/ratlab.advanced.cfg")
            for bad in (sample.replace(channel, b"ratlab.advanced.v53"), sample.replace(channel, b""),
                        sample.replace(channel, channel + b".1"), sample + b"\nratlab.advanced.v53",
                        sample + b"\nratlab.advanced.0.0.0"):
                with self.subTest(key=key, bad=bad), self.assertRaisesRegex(ValueError, "channel"):
                    release_preflight.check_content(name, bad)

    def test_preparation_checks_each_page_before_reading_plugins(self):
        # Exercise the real install guides and editor. Replace only the two generated pages.
        samples = fixture_documents()
        read = package.Path.read_bytes

        def page_or_file(path):
            return samples[path.name] if path.parent == package.ARTIFACTS / "guide" else read(path)

        with patch.object(package.Path, "read_bytes", page_or_file):
            self.assertEqual(set(package.player_documents()), package.DOCUMENTS)
            samples["RatLab-Guide.html"] = samples["RatLab-Roles.html"]
            with self.assertRaisesRegex(ValueError, "RatLab-Guide"):
                package.player_documents()
