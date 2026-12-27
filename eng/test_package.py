"""Portable tests for the files that are permitted to overwrite a friend's installation."""
import io
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from tempfile import TemporaryDirectory
from unittest.mock import patch
from zipfile import ZipFile

if __package__:
    from . import package
else:
    import package


class UpgradePackage(unittest.TestCase):
    def test_overlay_matches_bundle_and_preserves_the_rest_of_an_existing_install(self):
        with TemporaryDirectory() as directory:
            root = Path(directory)
            artifacts = root / ".artifacts"
            dist = artifacts / "dist"
            for folder in (artifacts / "plugins", artifacts / "guide", root / "docs"):
                folder.mkdir(parents=True)
            expected = {}
            for module in ("API", "Config", "QoL", "Advanced"):
                name = f"RatLab.{module}.dll"
                data = b"MZ" + module.encode()
                (artifacts / "plugins" / name).write_bytes(data)
                expected["BepInEx/plugins/" + name] = data
            (artifacts / "plugins" / "RatLab.Multiplayer.dll").write_bytes(b"MZold")
            for item in ("Card", "Guide", "Balance"):
                (artifacts / "guide" / f"RatLab-{item}.html").write_bytes(b"guide")
            (root / "docs" / "install.txt").write_text("install", encoding="utf-8")
            with patch.multiple(package, ROOT=root, ARTIFACTS=artifacts, DIST=dist), \
                    patch.object(package, "loader_files", return_value={"winhttp.dll": b"loader"}), \
                    redirect_stdout(io.StringIO()):
                package.build()

            game = root / "game"
            preserved = {
                "winhttp.dll": b"installed",
                "doorstop_config.ini": b"local settings",
                "BepInEx/config/ratlab.advanced.cfg": b"custom lobby",
                "BepInEx/plugins/Other.dll": b"unrelated",
            }
            for path, content in (preserved | dict.fromkeys(expected, b"old")).items():
                (game / path).parent.mkdir(exist_ok=True, parents=True)
                (game / path).write_bytes(content)

            with ZipFile(dist / f"{package.BUNDLE}.zip") as full, \
                    ZipFile(dist / f"{package.BUNDLE}-Update.zip") as update:
                self.assertEqual(sorted(expected), sorted(update.namelist()))
                self.assertEqual(sorted(expected), sorted(p for p in full.namelist() if p.startswith("BepInEx/plugins/")))
                for path, data in expected.items():
                    self.assertEqual(full.read(path), data)
                    self.assertEqual(update.read(path), data)
                    self.assertEqual(update.getinfo(path).date_time, full.getinfo(path).date_time)
                    self.assertGreater(update.getinfo(path).date_time, (2000, 1, 1, 0, 0, 0))
                for _ in range(2):
                    update.extractall(game)
                    actual = {p.relative_to(game).as_posix(): p.read_bytes() for p in game.rglob("*") if p.is_file()}
                    self.assertEqual(preserved | expected, actual)


if __name__ == "__main__":
    unittest.main()
