"""Offline hygiene, module graph and handbook checks. No game or external Python packages required."""
import re
import subprocess
from pathlib import Path
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[1]


def source_files():
    if (ROOT / ".git").exists():
        paths = subprocess.check_output(
            ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"], cwd=ROOT
        )
        return [ROOT / raw.decode() for raw in paths.split(b"\0") if raw]
    ignored = {".deps", ".artifacts", "obj", "bin", ".vs", "__pycache__"}
    return [path for path in ROOT.rglob("*") if path.is_file() and not ignored.intersection(path.parts)]


def check_tree(files):
    forbidden = re.compile(r"\.(dll|exe|so|dylib|assets|bak|pdb|zip|nupkg|acf|log|cfg|bin|mdb)$", re.I)
    private = re.compile(r"gh[pousr]_[a-zA-Z0-9]{20,}|-----BEGIN [A-Z ]*PRIVATE KEY-----|[A-Za-z]:[\\/]Users[\\/]", re.I)
    for path in files:
        relative = path.relative_to(ROOT)
        if forbidden.search(path.name) or set(relative.parts) & {"Managed", "decompiled", "Rat Game_Data"}:
            yield f"Unexpected file in source tree: {relative}"
            continue
        if path.is_symlink() or not path.is_file():
            yield f"Expected a regular file: {relative}"
            continue
        if path.suffix == ".png":
            continue
        try:
            text = path.read_text(encoding="utf-8-sig")
        except UnicodeDecodeError:
            yield f"Expected UTF-8: {relative}"
            continue
        if private.search(text):
            yield f"Possible secret or local user path: {relative}"
        if path.suffix == ".md":
            for link in re.findall(r"\[[^\]]*\]\(([^)]+)\)", text):
                target = link.split("#")[0]
                if target and "://" not in target and not (path.parent / target).exists():
                    yield f"Broken relative link in {relative}: {target}"


def check_graph():
    projects = sorted((ROOT / "src").glob("*/*.csproj"))
    expected = {"RatLab.API", "RatLab.Multiplayer", "RatLab.QoL", "RatLab.Advanced"}
    if {project.stem for project in projects} != expected:
        yield "Update the module manifest and shipping checks before changing the four-plugin boundary."
    for project in projects:
        tree = ElementTree.parse(project)
        refs = [Path(ref.get("Include")).stem for ref in tree.iter("ProjectReference")]
        if refs != ([] if project.stem == "RatLab.API" else ["RatLab.API"]):
            yield f"Unexpected module dependencies for {project.name}: {refs}"
        for path in (project.parent / "Rules").glob("*.cs"):
            if re.search(r"\b(UnityEngine|Unity\.Netcode|BepInEx|HarmonyLib|Steamworks)\b", path.read_text(encoding="utf-8")):
                yield f"Pure rules must not import game or loader code: {path.name}"


def check_skills():
    for folder in (ROOT / ".agents/skills").iterdir():
        text = (folder / "SKILL.md").read_text(encoding="utf-8")
        if not text.startswith(f"---\nname: {folder.name}\ndescription: ") or "[TODO" in text:
            yield f"Invalid skill metadata: {folder.name}"
        ui = (folder / "agents/openai.yaml").read_text(encoding="utf-8")
        if f"${folder.name}" not in ui:
            yield f"Invalid default prompt: {folder.name}"


if __name__ == "__main__":
    files = source_files()
    errors = [*check_tree(files), *check_graph(), *check_skills()]
    if errors:
        raise SystemExit("\n".join(errors))
    print(f"Checked {len(files)} source files, module boundaries, documentation links and skill metadata.")
