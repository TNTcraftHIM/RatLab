"""Build the offline guides from the catalog and game sources, using the standard library."""
import argparse
import json
import re
from html import escape
from pathlib import Path
from xml.etree import ElementTree
from brand import role_art, role_mark, switch_defaults, theme
from budget import load_json, own_numbers, own_ranges, own_roles, own_words, render_budget
from role_cards import (ADVANCED, chef_presets, chef_times, escape_luck, escape_prompts, gambler_miss_divisor, load_roster,
                        mole_report_cost, rat_contact_distance, render_roles, source_value, translations,
                        trap_poison_seconds, tuning_defaults)

HERE = Path(__file__).resolve().parent
OUT = HERE.parent / ".artifacts" / "guide"
ROOMS = HERE.parent / "extensions/RatLab.Rooms"
ROUTE = ROOMS / "NativeShortcutRoute.cs"
SECTIONS = {
    "actions": "场景交互", "items": "可拿物品", "goals": "任务与规则",
    "inputs": "输入与能力", "controls": "界面控件", "network": "联网预制体",
}


def load(name):
    return load_json(HERE / "data" / (name + ".json"))


def room_array(source, name):
    """Read a literal data array without depending on the surrounding C# declaration."""
    match = re.search(rf"\b{name}\s*=\s*\{{([^{{}}]*)\}}", re.sub(r"//[^\n]*", "", source))
    if not match:
        raise ValueError(f"Missing room data: {name}")
    return match[1]


def room_labels(source, name):
    return re.findall(r'"(rooms\.[\w-]+)"', room_array(source, name))


def reorder_titles(route):
    """Use room numbers and title keys in menu order. Network codes and layouts belong to the game."""
    data = room_array(route, "ManualMaps")
    row = re.compile(r'\(\s*(\d+)\s*,[^()"]*,\s*"(rooms\.[\w-]+)"\s*\)')
    entries = [(int(number), key) for number, key in row.findall(data)]
    if not entries or row.sub("", data).strip(" ,\r\n\t"):
        raise ValueError("Invalid ManualMaps entry")
    manual = dict(entries)
    if len(manual) != len(entries) or len(set(manual.values())) != len(entries):
        raise ValueError("Duplicate room or title in ManualMaps")
    # ShortcutRoute derives the random pool from the same rows, in menu order.
    return manual, list(manual)


def restaurant_maps():
    return reorder_titles(ROUTE.read_text(encoding="utf-8"))


def furniture_titles(route=None):
    """Named layouts now drawn inside Different Every Night, with their old saved numbers."""
    if route is None:
        route = ROUTE.read_text(encoding="utf-8")
    switch = re.search(r"\bReorderTitle\([^)]*\)\s*=>\s*\w+\s+switch\s*\{([^{}]+)\}", route)
    if not switch:
        raise ValueError("Missing ReorderTitle in ShortcutRoute")
    return {int(number): key for number, key in re.findall(r'(\d+)\s*=>\s*"(rooms\.[\w-]+)"', switch[1])}


def manual_map_lines(rooms, titles):
    """Share F8's order, saved room numbers and bilingual titles across both references."""
    for number, key in titles.items():
        zh, en = rooms[key]
        note = rooms[key + "-note"][0]
        yield f'{number}「{escape(zh)}」（<span lang="en">{escape(en)}</span>）　{escape(note)}'


def board_words():
    """Config labels the board itself. API labels the tabs and groups."""
    config = translations("config.tsv", ADVANCED.parent / "RatLab.Config")
    board = {key: config[key] for key in ("rules.show", "board.title")}
    board.update((key, pair) for key, pair in translations("api.tsv", ADVANCED.parent / "RatLab.API").items()
                 if key.startswith(("tab.", "group.")))
    return board


def settings_index(roster=None, rooms=None, maps=None):
    """Use the game's tabs, groups and captions, without duplicating a tuning table."""
    src = ADVANCED

    def labels(entries):
        return {key: pair[0] for key, pair in entries.items()}

    duties, styles, roles = load_roster() if roster is None else roster
    text = labels(translations("settings.tsv"))
    board = labels(board_words())
    host = (src / "Settings/HostOptions.cs").read_text(encoding="utf-8")
    skills = (src / "Settings/SkillOptions.cs").read_text(encoding="utf-8")
    index = {}

    def add(section, key, *parts):
        config = f"[{section}] {key}"
        if config in index:
            raise ValueError(f"Duplicate menu entry {config}")
        index[config] = " → ".join((board["board.title"], *parts))

    qol = labels(translations("qol.tsv", src.parent / "RatLab.QoL"))
    match, cage = board["tab.match"], board["group.cage"]
    add("Room", "Players", match, qol["room.limit"])
    add("Cage", "Rescue", match, cage, qol["rescue.title"])
    add("Cage", "Sudoku", match, cage, qol["sudoku.title"])

    options = {field: (section, key, text[label], detail) for field, section, key, label, detail in re.findall(
        r'(_\w+) = new Option\(config, "(\w+)", "(\w+)", "([^"]+)"(?:, detail: (\w+))?', host)}
    role_pages = {}

    def rows(body, *page):
        for field in re.findall(r'\b(_\w+)\.Draw\(', body):
            if field in options:
                section, key, caption, detail = options[field]
                add(section, key, *page, caption)
                if detail:
                    visit(detail, *page, caption)

    def visit(method, *page):
        if method in ("Rats", "Chefs"):
            if method in role_pages:
                raise ValueError(f"Duplicate role page {method}")
            role_pages[method] = page
        body = host.split(f"void {method}(Panel panel)", 1)[1].split("\n    }", 1)[0]
        # A group has its name on the board. A card has none, so its rows sit right under the tab.
        blocks = re.compile(r'panel\.(Group|Card)\("(\w+)", \w+ =>\n        \{(.*?)\n        \}\);', re.S)
        rows(blocks.sub("", body), *page)
        for kind, key, lines in blocks.findall(body):
            rows(lines, *page, *([board["group." + key]] if kind == "Group" else []))
        for label, child in re.findall(r'panel\.Page\(Text, "([^"]+)", (\w+)\)', body):
            visit(child, *page, text[label])

    for tab, method in re.findall(r"panel\.Tab\(Panel\.Tab(\w+), (\w+)\)", host):
        visit(method, board["tab." + tab.lower()])
    add("Match", "PoisonSeconds", match, board["group.harm"], text["trap.poison-seconds"] + " · 开启" + text["host.poison-traps"] + "后显示")

    # Host-only sliders are referenced by variable inside the role arrays.
    sliders = {var: (key, label) for var, key, label in re.findall(
        r'(\w+) = new Slider\(config, nameof\(Plugin\.(\w+)\), "([^"]+)"', skills)}
    bindings = re.compile(r'Bind\(nameof\(Tuning\.(\w+)\), "([^"]+)"')
    own = own_roles()
    for section, kind, prefix, page, keys in (("Rats", "Job", "job", role_pages["Rats"], duties),
                                              ("Chef", "ChefStyle", "style", role_pages["Chefs"], styles)):
        arrays = dict(re.findall(rf'\[{kind}\.(\w+)\] = new\[\]\s*\{{([^}}]+)\}}', skills))
        for key in keys:
            name = roles[prefix + "." + key.lower()][0]
            # A role with its own class has its own section in the config file, named after the role.
            if (role := key.lower()) in own:
                numbers, words = own_numbers(role), own_words(role)
                add(role, "Enabled", *page, f"{name}（名单上的开关）")
                for number in numbers:
                    add(role, number, *page, name, words[f"{role}.{number}"][0])
                continue
            body = arrays[key]
            add(section, key, *page, f"{name}（名单上的开关）")
            for field, label in bindings.findall(body):
                add("Skills", field, *page, name, text[label])
            for var, (field, label) in sliders.items():
                if re.search(rf'\b{var}\b', body):
                    add("Match", field, *page, name, text[label])
    # Host-only draw percentages use card enum names as config keys and translated names in the menu.
    tarot = (src / "Settings/TarotOptions.cs").read_text(encoding="utf-8")
    faces = labels(translations("tarot.tsv"))
    groups = dict(re.findall(r"TarotCard\[\]\s+(\w+)\s*=\s*\{([^}]+)\}", tarot))
    targets = dict(re.findall(r"void (\w+)\(Panel panel\)\s*=>\s*DrawGroup\(panel, (\w+)\)", tarot))
    odds_page = (*role_pages["Rats"], roles["job.tarot"][0])
    for label, method in re.findall(r'panel.Page\(Text, "([^"]+)", (\w+)\)', tarot):
        for card in re.findall(r"TarotCard\.(\w+)", groups[targets[method]]):
            add("Tarot", card, *odds_page, text[label], faces[card.lower() + ".name"])
    if sum(key.startswith("[Tarot] ") for key in index) != sum(key.endswith(".name") for key in faces):
        raise ValueError("Tarot probability pages must include every card exactly once")

    cooldowns, common = skills.split("_cooldowns = new[]", 1)[1].split("};", 1)
    tools = *role_pages["Chefs"], text["page.common"]
    for key, label in bindings.findall(cooldowns):
        add("Skills", key, *tools, text["page.cooldowns"], text[label])
    for key, label in bindings.findall(common):
        add("Skills", key, *tools, text[label])

    # Rooms has its own configuration and its own tab.
    room = labels(translations("rooms.tsv", ROOMS) if rooms is None else rooms)
    plugin = (ROOMS / "RoomsPlugin.cs").read_text(encoding="utf-8")

    def choices(name):
        return [room[key] for key in room_labels(plugin, name)]

    maps_tab = board["tab.maps"]
    keep, random, manual, annex = choices("Variants")[:4]
    restaurant = maps_tab, room["rooms.choose"]
    add("Match", "Mode", *restaurant, keep)
    # One saved room number has three distinct menu routes. Keep each route searchable on its own.
    titles, pool = restaurant_maps() if maps is None else maps
    names = {number: room[key] for number, key in titles.items()}
    index["[Match] Room"] = "\n".join(" → ".join((board["board.title"], *restaurant, *route)) for route in (
        (f"{random} · {' · '.join(names[n] for n in pool)}",),
        (manual, f"{room['rooms.map']} · {' · '.join(names.values())}"),
        (annex, f"{room['rooms.annex']} · {' · '.join(choices('Annexes'))}"),
    ))
    add("Match", "Screen", maps_tab, room["rooms.screen"] + " · " + room["rooms.screens"])
    return index


def setting_search_names(settings, rooms):
    """Resolve English labels and retired furniture choices to current menu paths."""
    sliders = {f"{role}.{number}": words[f"{role}.{number}"] for role in own_roles() for words in (own_words(role),) for number in own_numbers(role)}
    qol = translations("qol.tsv", ADVANCED.parent / "RatLab.QoL")
    faces = {key: pair for key, pair in translations("tarot.tsv").items() if key.endswith(".name")}
    tables = (translations("settings.tsv"), translations("roles.tsv"), sliders, faces, qol, rooms, board_words())
    aliases = {en.lower(): zh for table in tables
               for zh, en in table.values() if zh and en and any(zh in route for route in settings.values())}
    # Old names and saved Room values lead to the one menu entry, never to a specific draw.
    furniture = rooms["rooms.furniture-layout"][0]
    previous = {7: "rooms.swap", 8: "rooms.dining", 9: "rooms.swap-dining", 10: "rooms.central",
                12: "rooms.tables", 13: "rooms.cross", 14: "rooms.dispatch-layout", 15: "rooms.east-layout"}
    for number, key in (previous | furniture_titles()).items():
        for name in (*rooms[key], f"Room={number}", f"Room = {number}",
                     f"[Match] Room={number}", f"[Match] Room = {number}", f"{number} 号图", f"{number}号图"):
            aliases[name.lower()] = furniture
    for name in ("配货间", "环廊", "后廊", "洗杯后廊"):
        aliases[name] = furniture
    return aliases


def cooldown_rows(presets, hunt, report):
    """One row per starting rat count, including the two flat ends of the curve."""
    pings = chef_times(presets, report)
    for i, seconds in enumerate(chef_times(presets)):
        rats = presets[0][0] + i
        label = f"{rats} 只" + ("及以下" if i == 0 else "及以上" if rats == presets[-1][0] else "")
        reduced = min(seconds, max(seconds * 0.75, hunt + 4))
        yield f'<tr><th scope="row">{label}</th><td>{seconds}</td><td>{reduced:g}</td><td>{pings[i]:g}</td></tr>'


def build(out=None):
    out = OUT if out is None else Path(out)
    catalog = {key: load(key) for key in SECTIONS}
    rows = []
    for key, section in SECTIONS.items():
        for row in catalog[key]:
            if not all(row.get(k) for k in ("name", "id", "kind", "roles", "detail", "source")):
                raise ValueError(f"Missing fields in {key}: {row}")
            rows.append(dict(row, group=section))
    actions = catalog["actions"]
    if len({r["id"] for r in actions}) != len(actions):
        raise ValueError("Duplicate interactable class")
    ideas = load("ideas")
    jobs = [idea["job"] for idea in ideas if "job" in idea]
    for idea in ideas:
        if idea["status"] not in {"进阶", "QoL", "原版可试"}:
            raise ValueError(f"Unknown status in {idea['name']}")
        if not any(idea["query"] in " ".join(row.values()) for row in rows if row["group"] != "联网预制体"):
            raise ValueError(f"No catalog match for {idea['name']}")
    roster = load_roster()
    rooms = translations("rooms.tsv", ROOMS)
    maps = restaurant_maps()
    settings = settings_index(roster, rooms, maps)
    search_names = setting_search_names(settings, rooms)
    values = tuning_defaults()
    cooldown, shortest, longest = own_ranges("gambler")["cooldown"]
    report, report_min, report_max = own_ranges("shepherd")["report-cd"]
    divisor = gambler_miss_divisor()
    timing = {"chef": chef_presets(values),
              "gambleMissDivisor": divisor,
              "moleReportCost": mole_report_cost(),
              "moleReportCd": report,
              "lock": int(source_value("Rules/GoalLockRules.cs", r"\bBaseSeconds\s*=\s*(\d+)"))}
    duties, styles, names = roster
    roles = ["job.mole", *("job." + job.lower() for job in duties), *("style." + style.lower() for style in styles)]
    marks = {names[role][0]: role_mark(role) for role in roles}
    shown = [dict(idea, icon=marks[idea["name"]]) if idea["name"] in marks else idea for idea in ideas]
    data = json.dumps({"rows": rows, "ideas": shown, "settings": settings, "searchNames": search_names, "timing": timing},
                      ensure_ascii=False, separators=(",", ":"))

    manual = list(manual_map_lines(rooms, maps[0]))
    furniture = manual_map_lines(rooms, furniture_titles())
    deck, defaults, board = translations("tarot.tsv"), switch_defaults(), board_words()
    luck = escape_luck()
    facts = {"__ROLE_ART__": role_art(roles),
             "__BOARD_OPEN__": escape(board["rules.show"][0]), "__BOARD_TITLE__": escape(board["board.title"][0]),
             "__POISON_SECONDS__": str(trap_poison_seconds()),
             "__TUG_CHANCE__": f"{luck['tugChance']:g}",
             "__SLIP_CHANCE__": f"{luck['slipChance']:g}",
             "__SLIP_SECONDS__": f"{luck['slipSeconds']:g}",
             "__GAMBLER_COOLDOWN__": f"{cooldown:g}",
             "__GAMBLER_MISS_FRACTION__": f"1/{divisor}",
             "__GAMBLER_MISS__": f"{cooldown / divisor:g}",
             "__GAMBLER_MISS_EXAMPLES__": (f"调到最短 {shortest:g} 秒时等 {shortest / divisor:g} 秒，"
                                           f"调到最长 {longest:g} 秒时等 {longest / divisor:g} 秒"),
             "__MOLE_REPORT_COST__": f"{timing['moleReportCost']:g}",
             "__MOLE_REPORT_CD__": f"{report:g} 秒（{report_min:g}～{report_max:g} 秒）",
             "__RAT_CONTACT_DISTANCE__": f"{rat_contact_distance():g}",
             "__ROOM_COUNT__": str(len(manual)), "__ROOM_MANUAL__": "</p>\n              <p>".join(manual),
             "__ROOM_FURNITURE__": "</p>\n              <p>".join("原 " + line for line in furniture),
             "__COOLDOWN_ROWS__": "".join(cooldown_rows(timing["chef"], own_numbers("hunter")["time"], report)),
             "__ROOM_VARIANTS__": escape(rooms["rooms.variants"][0].replace(" · ", "、")),
             "__SLOTS__": str(len(jobs)), "__SETTING_COUNT__": str(len(settings))}
    for key in ("gain", "give", "effect"):
        facts[f"__LOVERS_{key.upper()}__"] = escape(deck["lovers." + key][0].format(10))
    for key, pair in escape_prompts().items():
        facts[f"__{key.replace('.', '_').upper()}__"] = escape(pair[0])
    html = (HERE / "template.html").read_text(encoding="utf-8")
    for token, fact in facts.items():
        if token not in html:
            raise ValueError(f"Missing {token} in template.html")
        html = html.replace(token, fact)
    html = re.sub(r"__DEFAULT_([A-Za-z]+)__", lambda name: "开" if defaults[name[1]] else "关", html)
    html = html.replace("__STYLE__", (HERE / "style.css").read_text(encoding="utf-8"))
    html = html.replace("__SCRIPT__", (HERE / "app.js").read_text(encoding="utf-8"))
    html = html.replace("__DATA__", data.replace("<", r"\u003c"))
    balance = render_budget(load("abilities"), ideas)
    cards = render_roles(catalog["inputs"], roster)
    plugin_version = ElementTree.parse(HERE.parent / "Directory.Build.props").findtext(".//Version")
    version = plugin_version.removeprefix("0.0.")
    out.mkdir(exist_ok=True, parents=True)
    for name, page in (("Guide", html), ("Roles", cards), ("Balance", balance)):
        if "__VERSION__" not in page:
            raise ValueError(f"Missing version placeholder in {name}")
        page = theme(page).replace("__VERSION__", version).replace("__PLUGIN_VERSION__", plugin_version)
        (out / f"RatLab-{name}.html").write_text(page, encoding="utf-8", newline="\n")
    print(f"Validated {len(rows)} records and {len(ideas)} rules and ideas.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=OUT, help="Directory for the offline HTML pages")
    build(parser.parse_args().out)
