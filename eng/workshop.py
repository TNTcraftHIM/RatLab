"""Build a standalone offline kit and one optional one-file overlay per host drawing."""
import argparse
import subprocess
from pathlib import Path
from tempfile import TemporaryDirectory

from package import RELEASE, ROOT, write_package

EDITOR = ROOT / "extensions/RatLab.Rooms/Editor"
HOST_PATH = "BepInEx/config/RatLab/Layouts/Practice.room"
OVERLAYS = {"ScreenedHatch": "传菜窗 Serving Hatch", "SplitDining": "分席厅 Split Dining Room"}


def build(destination):
    # Generate first. A damaged sample must not leave a half-populated user folder.
    with TemporaryDirectory() as scratch:
        folder = Path(scratch) / "workshop"
        subprocess.run(["node", str(EDITOR / "build-workshop.cjs"), str(folder)], check=True)
        for key, name in OVERLAYS.items():
            data = (folder / f"Layouts/{key}.room").read_bytes()
            write_package(folder / f"{name} - 房主 Host.zip", {HOST_PATH: data})
        files = {f.relative_to(folder).as_posix(): f.read_bytes() for f in folder.rglob("*") if f.is_file()}
        archive = Path(scratch) / f"RatLab-{RELEASE}-MapKit.zip"
        digest = write_package(archive, files)
        destination.mkdir(parents=True, exist_ok=False)
        for key, data in files.items():
            target = destination / "地图工坊 Map workshop" / key
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(data)
        (destination / archive.name).write_bytes(archive.read_bytes())
        print(digest)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("destination", type=Path, help="A new folder outside your game installation")
    build(parser.parse_args().destination)
