"""Portable verification entry. Local game builds and distribution stay separate."""
import argparse
import shutil
import subprocess
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

if __package__:
    from . import package, release_preflight
else:
    import package
    import release_preflight

ROOT = Path(__file__).resolve().parents[1]


def run(*command):
    print("+", *command, flush=True)
    subprocess.run(command, cwd=ROOT, check=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--content-only", action="store_true", help="skip the C# checks, which need the .NET SDK")
    parser.add_argument("--offline", action="store_true", help="use cached packages without a live NuGet audit")
    args = parser.parse_args()
    tools = ("node",) if args.content_only else ("node", "dotnet")
    missing = [tool for tool in tools if not shutil.which(tool)]
    if missing:
        parser.error(f"install {' and '.join(missing)} first; without the .NET SDK, use --content-only")
    python = (sys.executable, "-B")
    run(*python, "eng/check.py")
    run(*python, "-m", "unittest", "discover", "-s", "eng", "-p", "test_*.py")
    run(*python, "-m", "unittest", "discover", "-s", "guide", "-p", "test_*.py")
    run(*python, "guide/build.py")
    # Guides and tools stay in the repository. Keep their content and local-path checks here.
    for name, data in package.player_documents().items():
        release_preflight.check_content(name, data)
    run(*python, "RatLabTheory/labs/tasks/odds.py", "--check")
    run("node", "eng/install-card/check-files.test.mjs")
    run("node", "guide/test_score.cjs")
    run("node", "RatLabTheory/labs/check-cage.cjs")
    run("node", "RatLabTheory/labs/draw/check.cjs")
    run("node", "RatLabTheory/labs/tasks/check.cjs")
    run("node", "examples/TwinTurns/check.cjs")
    run("node", "docs/performance/verify.cjs")
    run("node", "docs/research/verify-rooms.cjs")
    run("node", "docs/research/verify-paths.cjs")
    rooms = "extensions/RatLab.Rooms"
    builtin = ("Quayside", "TwinLocks", "Switchback")
    samples = ("ScreenedHatch", "SplitDining")
    run("node", f"{rooms}/Editor/verify-room-editor.cjs",
        "examples/TwinTurns/Practice.room",
        "examples/CageFork/Practice.room",
        *(f"{rooms}/Layouts/{name}.room" for name in builtin),
        *(f"{rooms}/Editor/Samples/{name}.room" for name in samples),
        *(f"{rooms}/Editor/Tiled/{name}.tmj" for name in builtin + samples))
    run("node", f"{rooms}/Editor/draw-plans.cjs", "--check")
    with TemporaryDirectory() as scratch:
        workshop = Path(scratch) / "workshop"
        run(*python, "eng/workshop.py", str(workshop))
        if list(workshop.glob("*.zip")) != [workshop / f"RatLab-{package.RELEASE}-MapKit.zip"]:
            raise ValueError("Expected one standalone MapKit archive for this release")
        reviews = "RatLabTheory/ratings"
        generated = str(Path(scratch) / "ratings")
        run(*python, "-X", "utf8", f"{reviews}/check.py")
        run(*python, "-X", "utf8", f"{reviews}/build.py", "--edition", "v39", "--out", generated)
        run("node", f"{reviews}/check-reviews.cjs", generated)
        run(*python, "-X", "utf8", f"{reviews}/picks/build.py", "--out", generated)
        run("node", f"{reviews}/compare/build.cjs", generated)
        for page in ("picks", "compare"):
            run("node", f"{reviews}/{page}/check.cjs", generated)
    if not args.content_only:
        for folder in ("src", "tests", "examples", "extensions/Practice", "extensions/RatLab.Rooms"):
            run("dotnet", "format", "whitespace", folder, "--folder", "--verify-no-changes")
        flags = ["-p:NuGetAudit=false"] if args.offline else []
        run("dotnet", "restore", "tests/RatLab.Tests", "--locked-mode", *flags)
        run("dotnet", "run", "--project", "extensions/RatLab.Rooms/tests", "-c", "Release", *flags)
        run("dotnet", "test", "tests/RatLab.Tests", "-c", "Release", "--no-restore", "--nologo",
            "--", "RunConfiguration.TreatNoTestsAsError=true")


if __name__ == "__main__":
    try:
        main()
    except subprocess.CalledProcessError as failure:
        sys.exit(failure.returncode)
