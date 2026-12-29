"""Build one offline guide from the catalog, no network access or Python dependencies."""
import argparse
import csv
import json
import re
from pathlib import Path
from xml.etree import ElementTree
from budget import chef_styles, load_json, rat_duties, render_budget

HERE = Path(__file__).resolve().parent
OUT = HERE.parent / ".artifacts" / "guide"
HOST_MAP = "BepInEx/config/RatLab/Layouts/Practice.room"
SECTIONS = {
    "actions": "场景交互", "items": "可拿物品", "goals": "任务与规则",
    "inputs": "输入与能力", "controls": "界面控件", "network": "联网预制体",
}


def load(name):
    return load_json(HERE / "data" / (name + ".json"))


def settings_index():
    """Use the game's page assignments and captions, without duplicating a tuning table."""
    src = HERE.parent / "src/RatLab.Advanced"

    def labels(file, project=src):
        with (project / "Text" / file).open(encoding="utf-8-sig") as stream:
            return {row["key"]: row["Chinese (Simplified)"] for row in csv.DictReader(stream, delimiter="\t")}

    text, roles = labels("settings.tsv"), labels("roles.tsv")
    host = (src / "Settings/HostOptions.cs").read_text(encoding="utf-8")
    skills = (src / "Settings/SkillOptions.cs").read_text(encoding="utf-8")
    home = "房间规则 → " + text["page.advanced"]
    index = {}

    def add(section, key, *parts, root=home):
        config = f"[{section}] {key}"
        if config in index:
            raise ValueError(f"Duplicate menu entry {config}")
        index[config] = " → ".join((root, *parts))

    qol = labels("qol.tsv", src.parent / "RatLab.QoL")
    rescue = "房间规则 → " + qol["page.qol"]
    add("Room", "Players", qol["room.limit"], root=rescue)
    add("Cage", "Rescue", qol["rescue.title"], root=rescue)
    add("Cage", "Sudoku", qol["sudoku.title"], root=rescue)

    options = {field: (section, key, text[label], detail) for field, section, key, label, detail in re.findall(
        r'(_\w+) = new Option\(config, "(\w+)", "(\w+)", "([^"]+)"(?:, detail: (\w+))?', host)}

    def visit(method, *page):
        body = host.split(f"void {method}(Panel panel)", 1)[1].split("\n    }", 1)[0]
        for field in re.findall(r'\b(_\w+)\.Draw\(panel', body):
            section, key, caption, detail = options[field]
            add(section, key, *page, caption)
            if detail:
                visit(detail, *page, caption)

        for label, child in re.findall(r'panel.Page\(Text, "([^"]+)", (\w+)\)', body):
            if child not in ("Rats", "Chefs"):
                visit(child, *page, text[label])

    visit("Draw")
    role_page = text["host.enabled"]
    add("Match", "SkillSlots", role_page, text["rats.slots"] + "（关闭全员职业后显示）")
    add("Match", "GoalLockSeconds", text["host.tasks"], text["map.lock-time"] + " · 开启任务锁定后显示")

    # Host-only sliders are referenced by variable inside the role arrays.
    sliders = {var: (key, label) for var, key, label in re.findall(
        r'(\w+) = new Slider\(config, nameof\(Plugin\.(\w+)\), "([^"]+)"', skills)}
    bindings = re.compile(r'Bind\(nameof\(Tuning\.(\w+)\), "([^"]+)"')
    draw = (src / "Rules/JobDraw.cs").read_text(encoding="utf-8")
    for section, kind, prefix, page in (("Rats", "Job", "job", "page.rats"),
                                        ("Chef", "ChefStyle", "style", "page.chefs")):
        arrays = dict(re.findall(rf'\[{kind}\.(\w+)\] = new\[\]\s*\{{([^}}]+)\}}', skills))
        keys = rat_duties(draw) if kind == "Job" else chef_styles(draw)
        for key in keys:
            name = roles[prefix + "." + key.lower()]
            body = arrays.get(key, "")
            note = "右侧开关" if body else "右侧开关，详情仅有说明"
            add(section, key, role_page, text[page], f"{name}（{note}）")
            for field, label in bindings.findall(body):
                add("Skills", field, role_page, text[page], name, text[label])
            for var, (field, label) in sliders.items():
                if re.search(rf'\b{var}\b', body):
                    add("Match", field, role_page, text[page], name, text[label])
    # Echo's second strike has its own page, separate from the first strike's three sliders.
    follow = skills.split("_follow = new[]", 1)[1].split("};", 1)[0]
    for field, label in bindings.findall(follow):
        add("Skills", field, role_page, text["page.chefs"], roles["style.listen"],
            text["page.listen-follow"], text[label])
    common = skills.split("_cooldowns = new[]", 1)[1]
    for key, label in bindings.findall(common):
        add("Skills", key, role_page, text["page.common"], text[label] + (" · 基础冷却" if key.startswith("Chef") else ""))

    # Rooms has its own configuration and sits next to Advanced on the root menu.
    rooms = HERE.parent / "extensions/RatLab.Rooms"
    room = labels("rooms.tsv", rooms)
    plugin = (rooms / "RoomsPlugin.cs").read_text(encoding="utf-8")

    def choices(name):
        # Mode 0 and 1 share the first page. The configuration numbers are not the menu order.
        body = plugin.split("[] " + name + " = {", 1)[1].split("};", 1)[0]
        return " · ".join(room[key] for key in re.findall(r'"(rooms\.[^"]+)"', body))

    root = "房间规则 → " + room["rooms.menu"] + " → " + room["rooms.select"]
    add("Match", "Mode", choices("Modes") + " · " + room["rooms.challenge"], root=root)
    add("Match", "Room", room["rooms.original"], room["rooms.choose"] + " · " + choices("Shortcuts"), root=root)
    add("Match", "Screen", room["rooms.original"], room["rooms.screen"] + " · " + room["rooms.screens"], root=root)
    add("Match", "Drawing", room["rooms.title"], " · ".join((room["rooms.drawing"], room["rooms.drawings"], HOST_MAP)), root=root)
    add("Match", "Layout", room["rooms.remix"], room["rooms.remix-layout"] + " · " + room["rooms.remix-layouts"], root=root)
    return index


def build(out=None):
    out = OUT if out is None else Path(out)
    rows = []
    for key, section in SECTIONS.items():
        entries = load(key)
        for row in entries:
            if not all(row.get(k) for k in ("name", "id", "kind", "roles", "detail", "source")):
                raise ValueError(f"Missing fields in {key}: {row}")
            rows.append(dict(row, group=section))
    actions = load("actions")
    if len({r["id"] for r in actions}) != len(actions):
        raise ValueError("Duplicate interactable class")
    ideas = load("ideas")
    jobs = [idea["job"] for idea in ideas if "job" in idea]
    for idea in ideas:
        if idea["status"] not in {"进阶", "QoL", "原版可试"}:
            raise ValueError(f"Unknown status in {idea['name']}")
        if not any(idea["query"] in " ".join(row.values()) for row in rows if row["group"] != "联网预制体"):
            raise ValueError(f"No catalog match for {idea['name']}")
    data = json.dumps({"rows": rows, "ideas": ideas, "settings": settings_index()}, ensure_ascii=False, separators=(",", ":"))
    html = (HERE / "template.html").read_text(encoding="utf-8")
    html = html.replace("__SLOTS__", str(len(jobs)))
    html = html.replace("__STYLE__", (HERE / "style.css").read_text(encoding="utf-8"))
    html = html.replace("__SCRIPT__", (HERE / "app.js").read_text(encoding="utf-8"))
    html = html.replace("__DATA__", data.replace("<", r"\u003c"))
    balance = render_budget(load("abilities"), ideas)
    card = (HERE / "card.html").read_text(encoding="utf-8")
    plugin_version = ElementTree.parse(HERE.parent / "Directory.Build.props").findtext(".//Version")
    version = plugin_version.removeprefix("0.0.")
    out.mkdir(exist_ok=True, parents=True)
    for name, page in (("Guide", html), ("Card", card), ("Balance", balance)):
        if "__VERSION__" not in page:
            raise ValueError(f"Missing version placeholder in {name}")
        page = page.replace("__VERSION__", version).replace("__PLUGIN_VERSION__", plugin_version).replace("__HOST_MAP__", HOST_MAP)
        (out / f"RatLab-{name}.html").write_text(page, encoding="utf-8", newline="\n")
    print(f"Validated {len(rows)} records and {len(ideas)} rules and ideas.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=OUT, help="Directory for the three offline HTML pages")
    build(parser.parse_args().out)
