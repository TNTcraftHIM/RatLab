"""Offline hygiene, module graph and handbook checks. No game or external Python packages required."""
import html
import os
import posixpath
import re
import subprocess
from pathlib import Path, PurePosixPath
from urllib.parse import unquote
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[1]


def source_files():
    if (ROOT / ".git").exists():
        paths = subprocess.check_output(
            ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"], cwd=ROOT
        )
        # An unstaged deletion is still listed by --cached. A broken symlink must
        # remain in the inventory so check_tree can reject it.
        listed = (ROOT / raw.decode() for raw in paths.split(b"\0") if raw)
        return [path for path in listed if path.exists() or path.is_symlink()]
    # A source archive has no Git index. Prune build trees before descending into them.
    ignored = {".deps", ".artifacts", ".ratlab-local", "obj", "bin", ".vs", "__pycache__", "node_modules"}
    files = []
    for folder, dirs, names in os.walk(ROOT):
        dirs[:] = [name for name in dirs if name not in ignored]
        files.extend(Path(folder) / name for name in names)
    return files


def check_tree(files):
    targets, documents = set(), {}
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
        # Use the source inventory, including directories, with Git's exact spelling on every OS.
        name = PurePosixPath(relative.as_posix())
        targets.add(name)
        targets.update(name.parents)
        if path.suffix.lower() in {".png", ".jpg", ".webp"}:
            continue
        try:
            text = path.read_text(encoding="utf-8-sig")
        except UnicodeDecodeError:
            yield f"Expected UTF-8: {relative}"
            continue
        if private.search(text):
            yield f"Possible secret or local user path: {relative}"
        if path.suffix.lower() == ".md":
            documents[name] = markdown_index(text)

    for source, (_, links) in documents.items():
        for line, link in links:
            error = link_error(source, link, targets, documents)
            if error:
                yield f"{source}:{line}: {error}: {link}"


INLINE = re.compile(
    r"(?<!\\)!?\[([^\[\]]*)\]\(\s*(<[^>]*>|(?:[^()\\]|\\.|\([^()]*\))*?)"
    r"""(?:\s+(?:"[^"]*"|'[^']*'|\([^()]*\)))?\s*\)"""
)
REFERENCE = re.compile(r"^ {0,3}\[[^\]]+\]:\s*(<[^>]+>|\S+)")
HTML_LINK = re.compile(r"""<(?:a|img)\b[^>]*?\s(?:href|src)\s*=\s*(["'])(.*?)\1""", re.I)
EXPLICIT = re.compile(r"""<a\b[^>]*?\s(?:id|name)\s*=\s*(["'])(.+?)\1""", re.I)
CODE = re.compile(r"(?<![\\`])(`+)(?!`)(.*?)(?<!`)\1(?!`)")
PUNCTUATION = re.compile(r"[^\w\s-]")


def markdown_index(text):
    anchors, explicit, links = set(), set(), []
    fence = previous = ""
    for number, line in enumerate(text.splitlines(), 1):
        line = re.sub(r"^(?: {0,3}> ?)+", "", line)
        if fence:
            if re.fullmatch(r" {0,3}" + fence + fence[0] + r"*\s*", line):
                fence = ""
            continue
        marker = re.match(r"^ {0,3}(`{3,}(?=[^`]*$)|~{3,})", line)
        if marker or line.startswith(("    ", "\t")):
            fence = marker[1] if marker else ""
            previous = ""
            continue

        # Code spans contribute visible heading text but never example links.
        plain = CODE.sub(lambda span: PUNCTUATION.sub("", span[2]), line)
        # Resolve linked images from the inside out before deriving heading IDs.
        while INLINE.search(plain):
            links.extend((number, match[2].strip("<>")) for match in INLINE.finditer(plain))
            plain = INLINE.sub(r"\1", plain)
        if reference := REFERENCE.match(plain):
            links.append((number, reference[1].strip("<>")))
        links.extend((number, match[2]) for match in HTML_LINK.finditer(plain))
        explicit.update(match[2].lower() for match in EXPLICIT.finditer(plain))

        atx = re.match(r"^ {0,3}#{1,6}\s+(.+)", plain)
        if atx:
            heading = re.sub(r"\s+#+\s*$", "", atx[1])
        elif previous and re.fullmatch(r" {0,3}(?:=+|-+)\s*", plain):
            heading = previous
        else:
            previous = plain.strip()
            continue
        previous = ""
        title = re.sub(r"<[^>]+>", "", heading)
        base = PUNCTUATION.sub("", html.unescape(title).lower()).strip()
        if not base:
            continue
        base = re.sub(r"\s+", "-", base)
        slug, suffix = base, 0
        while slug in anchors:
            suffix += 1
            slug = f"{base}-{suffix}"
        anchors.add(slug)
    return anchors | explicit, links


def link_error(source, link, targets, documents):
    # Classify URLs before decoding. An encoded slash must not become an external URL.
    link = html.unescape(link)
    if re.match(r"^(?:file:|[a-z]:)", link, re.I):
        return "Absolute local path"
    if re.match(r"^(?:[a-z][a-z0-9+.-]*:|//[^/])", link, re.I):
        return None
    path, _, fragment = link.partition("#")
    path = path.partition("?")[0]
    if re.search(r"%(?![0-9a-fA-F]{2})", path + "#" + fragment):
        return "Invalid URL encoding"
    try:
        path = unquote(path, errors="strict").replace("\\", "/")
        fragment = unquote(fragment, errors="strict").lower()
    except UnicodeDecodeError:
        return "Invalid URL encoding"
    if re.match(r"^(?:/|[a-z]:|file:)", path, re.I):
        return "Absolute local path"
    target = PurePosixPath(posixpath.normpath(source.parent / path)) if path else source
    if ".." in target.parts:
        return "Link leaves repository"
    if target not in targets:
        return "Missing link target"
    if fragment and target in documents and fragment not in documents[target][0]:
        return "Missing Markdown anchor"
    return None


def check_graph(files):
    # Compare repository paths with Git's spelling, independent of the host filesystem.
    def project_path(path, parent=""):
        if parent and path.startswith("$(RatLabRoot)"):
            parent, path = "", path.removeprefix("$(RatLabRoot)").lstrip("/\\")
        return posixpath.normpath(posixpath.join(parent, path.replace("\\", "/")))

    def item_paths(tree, tag):
        for node in tree.iter(tag):
            paths = node.get("Project" if tag == "Import" else "Include", "").split(";")
            if tag == "Reference":
                paths.append(node.get("HintPath", ""))
                paths.extend(hint.text or "" for hint in node.findall("HintPath"))
            for item in paths:
                if item.strip():
                    yield item.strip()

    modules = {f"src/RatLab.{name}/RatLab.{name}.csproj" for name in ("API", "Config", "QoL", "Advanced")}
    required = modules | {"tests/RatLab.Tests/RatLab.Tests.csproj",
                          "tests/RatLab.ContractCheck/RatLab.ContractCheck.csproj"}
    paths = {path.relative_to(ROOT).as_posix() for path in files}
    projects = {path for path in paths if path.lower().endswith(".csproj")}
    for path in sorted(required - projects):
        yield f"Missing project: {path}"
    for path in sorted(projects - modules):
        if path.startswith("src/"):
            yield f"Unexpected module: {path}"

    if "RatLab.slnx" not in paths:
        yield "Missing solution: RatLab.slnx"
        return
    solution = ElementTree.parse(ROOT / "RatLab.slnx")
    listed = [project_path(node.get("Path", "")) for node in solution.iter("Project")]
    for path in sorted(required | set(listed)):
        count = listed.count(path)
        expected = 1 if path in required else 0
        if count != expected:
            yield f"RatLab.slnx: {path} appears {count} times, expected {expected}"

    api = "src/RatLab.API/RatLab.API.csproj"
    rooms = "extensions/RatLab.Rooms/RatLab.Rooms.csproj"
    dependencies = {name: [] if name == api else [api] for name in modules}
    dependencies[rooms] = [api]
    retired = "extensions/RatLab.MapLoader/RatLab.MapLoader.csproj"
    if retired in projects:
        yield f"Retired plugin project: {retired}"
    # The two solo rooms share sources through SinglePlayer.props. Shipped plugins
    # must not pull those sources back in via a project import or an assembly.
    plugins = set(dependencies) | {retired, "extensions/Practice/RatLab.Practice.csproj",
                                   "extensions/TestRoom/RatLab.TestRoom.csproj"}
    for name in sorted(dependencies.keys() & projects):
        project = ROOT / name
        tree = ElementTree.parse(project)
        parent = posixpath.dirname(name)
        refs = [project_path(ref, parent) for ref in item_paths(tree, "ProjectReference")]
        if sorted(refs) != sorted(dependencies[name]):
            yield f"Unexpected module dependencies for {project.name}: {refs}, expected {dependencies[name]}"
        for missing in sorted(set(refs) - projects):
            yield f"{project.name} references a missing project: {missing}"

        peers = plugins - {name}
        directories = tuple(posixpath.dirname(peer).casefold() + "/" for peer in peers)
        for source in (*item_paths(tree, "Compile"), *item_paths(tree, "Import")):
            if project_path(source, parent).casefold().startswith(directories):
                yield f"{project.name} links another plugin's source: {source}"
        forbidden = {PurePosixPath(peer).stem.casefold() for peer in peers.difference(dependencies[name])}
        for ref in item_paths(tree, "Reference"):
            assembly = posixpath.basename(ref.replace("\\", "/")).partition(",")[0].strip().casefold()
            if assembly.removesuffix(".dll") in forbidden:
                yield f"{project.name} references another plugin's assembly: {ref}"

        for path in (project.parent / "Rules").glob("*.cs"):
            if re.search(r"\b(UnityEngine|Unity\.Netcode|BepInEx|HarmonyLib|Steamworks)\b", path.read_text(encoding="utf-8")):
                yield f"Pure rules must not import game or loader code: {path.name}"


def check_skills():
    def value(line):
        # These fields use one line. A comment requires whitespace before '#', unlike C#.
        return re.split(r"(?:^|\s)#", line, maxsplit=1)[0].strip(" \t\"'")

    for folder in (ROOT / ".agents/skills").iterdir():
        text = (folder / "SKILL.md").read_text(encoding="utf-8")
        name = re.escape(folder.name)
        header = re.match(rf"---\nname: {name}\ndescription: ([^\n]*)\n---\n", text)
        if not header or not value(header[1]) or not text[header.end():].strip() or "[TODO" in text:
            yield f"Invalid skill metadata: {folder.name}"
        ui = (folder / "agents/openai.yaml").read_text(encoding="utf-8")
        prompts = re.findall(r"^  default_prompt: (.*)$", ui, re.M)
        if len(prompts) != 1 or not re.search(rf"(?<![\w$-])\${name}(?![\w-])", value(prompts[0]), re.ASCII):
            yield f"Invalid default prompt: {folder.name}"


def table_cells(line):
    # A pipe inside a cell is written as \|, so it does not separate columns.
    row = re.sub(r"^\||(?<!\\)\|$", "", line.strip())
    return [cell.strip() for cell in re.split(r"(?<!\\)\|", row)]


def check_ledger(text):
    """Every open item needs its own number and a way to tell that it is finished."""
    header, previous, columns, seen = 0, -1, [], set()
    for number, line in enumerate(text.splitlines(), 1):
        if not re.match(r" {0,3}\|", line):
            continue
        cells = table_cells(line)
        first_row = number != previous + 1
        previous = number
        if first_row:
            header, columns = number, cells
            if re.fullmatch(r"[TD]\d+", cells[0]):
                yield f"docs/status.md:{number}: Item outside its table: {cells[0]}"
            if cells[0] == "编号" and not {"做到什么算完", "不定会卡住什么"} & set(cells):
                yield f"docs/status.md:{number}: Missing column 做到什么算完"
            continue
        separator = number == header + 1 and all(re.fullmatch(r":?-+:?", cell) for cell in cells)
        if columns[0] != "编号" or separator:
            continue
        if not re.fullmatch(r"[TD][1-9]\d*", cells[0]):
            yield f"docs/status.md:{number}: Invalid item number: {cells[0]}"
        elif cells[0] in seen:
            yield f"docs/status.md:{number}: Duplicate item number: {cells[0]}"
        seen.add(cells[0])
        if len(cells) != len(columns) or not all(cells):
            yield f"docs/status.md:{number}: Incomplete item: {cells[0]}"


def check_numbers(text, code):
    """docs/research/numbers.md names the code behind each value. A rename must not leave it pointing at nothing."""
    reference = re.compile(r"`([^\s`]+\.cs)\s+([^\s`][^`]*)`")
    base, column = "src/RatLab.Advanced", None
    for number, line in enumerate(text.splitlines(), 1):
        where = f"docs/research/numbers.md:{number}"
        if line.startswith("## "):
            base = "extensions/RatLab.Rooms" if line.strip() == "## 地图" else "src/RatLab.Advanced"

        cells = table_cells(line) if line.lstrip().startswith("|") else []
        if not cells:
            column = None
        elif "代码" in cells:
            column = cells.index("代码")
        elif column is not None and not re.fullmatch(r":?-+:?", cells[0]):
            cell = cells[column] if column < len(cells) else ""
            if not re.fullmatch(rf"(?:{reference.pattern}[ 、]*)+", cell):
                yield f"{where}: Expected `file.cs symbol` in code column"

        # Distance notes also cite files outside the code column.
        for name, symbols in reference.findall(line):
            path = posixpath.normpath(posixpath.join(base, name))
            if path not in code:
                yield f"{where}: Missing source: {path}"
                continue
            for symbol in symbols.split():
                if not re.search(rf"\b{re.escape(symbol)}\b", code[path]):
                    yield f"{where}: {path} has no {symbol}"


def check_entries():
    for name in ("AGENTS.md", "docs/status.md"):
        try:
            raw = (ROOT / name).read_bytes()
            text = raw.decode("utf-8-sig")
        except (OSError, UnicodeDecodeError):
            raw, text = b"", ""  # An unreadable entry is as useless to its reader as an empty one.
        if not text.strip():
            yield f"Missing, empty or unreadable: {name}"
        elif name == "docs/status.md":
            yield from check_ledger(text)
        elif len(raw) > 32 * 1024:
            # Codex reads 32 KiB of project instructions by default and drops the rest.
            # https://learn.chatgpt.com/docs/agent-configuration/agents-md
            yield "AGENTS.md exceeds the default 32 KiB that Codex loads"


if __name__ == "__main__":
    files = source_files()
    code = {path.relative_to(ROOT).as_posix(): path.read_text("utf-8-sig") for path in files
            if path.suffix == ".cs" and path.relative_to(ROOT).parts[0] in ("src", "extensions")}
    numbers = (ROOT / "docs/research/numbers.md").read_text("utf-8")
    errors = [*check_tree(files), *check_graph(files), *check_skills(), *check_entries(), *check_numbers(numbers, code)]
    if errors:
        raise SystemExit("\n".join(errors))
    print(f"Checked {len(files)} source files, module boundaries, documentation links, number sources, skill metadata and open items.")
