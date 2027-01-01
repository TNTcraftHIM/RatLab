"""Fill the generated parts of README.md and docs/guide from the word tables, the source defaults and the map files.

Everything between <!-- name:start --> and <!-- name:end --> comes from here. The rest of each page is written by hand.
Run without arguments to rewrite the pages, or with --check to list the ones that are out of date.
"""
import argparse
import re
import sys
from html import escape

from brand import ROLE_ART
from budget import ADVANCED, HERE, draw_rules, load_json, own_numbers
from build import ROOMS, ROUTE, furniture_titles, reorder_titles, room_array, room_labels
from role_cards import bindings, chef_presets, load_roster, prompts, source_value, translations, tuning_defaults

ROOT = HERE.parent
EDITOR = ROOMS / "Editor"
PAGES = [ROOT / f"{page}{suffix}.md" for page in ("README", "docs/guide/roles", "docs/guide/maps") for suffix in ("", ".zh-CN")]
BLOCK = re.compile(r"(<!-- ([\w-]+):start.*? -->\n).*?(\n<!-- \2:end -->)", re.S)
ZH, EN = 0, 1  # Column order of the word tables.


class Handbook:
    """One language of the handbook. `up` leads from the page back to the repository root."""

    def __init__(self, language, up, suffix):
        self.language, self.up, self.suffix = language, up, suffix
        self.duties, self.styles, self.names = load_roster()
        self.rats = ["job." + job.lower() for job in self.duties]
        self.chefs = ["style." + style.lower() for style in self.styles]
        self.words = translations("handbook.tsv", HERE)
        self.intro = prompts()
        self.rules = translations("settings.tsv")
        self.rooms = translations("rooms.tsv", ROOMS)
        self.keys = bindings(load_json(HERE / "data/inputs.json"))
        self.facts = self.collect_facts()

    def say(self, zh, en):
        return (zh, en)[self.language]

    # --- words and numbers ---

    def collect_facts(self):
        """Everything handbook.tsv may name in braces. A number of a role is written as {role.key}, like its row in the word table."""
        facts = tuning_defaults()
        (small, _), (large, _) = chef_presets(facts)
        facts.update(SmallRats=small, LargeRats=large,
                     GrabLockSeconds=float(source_value("Rules/Balance.cs", r"GrabLockSeconds = ([.\d]+)f")),
                     slotPercent=int(source_value("Rules/JobDraw.cs", r"\bSlotPercent\s*=\s*(\d+)")),
                     shepherd=draw_rules((ADVANCED / "Rules/JobDraw.cs").read_text(encoding="utf-8"))["shepherd"][0],
                     offers=int(source_value("Rules/ChefOffer.cs", r"third == ChefStyle\.None \? \d : (\d)")))
        facts.update((f"{role}.{key}", value) for role in (name.split(".")[1] for name in (*self.rats, *self.chefs))
                     for key, value in own_numbers(role).items())
        facts = {key: f"{value:g}" for key, value in facts.items()}
        facts.update((key, pair[self.language]) for key, pair in self.names.items())
        facts.update((key, pair[self.language]) for key, pair in translations("tarot.tsv").items() if key.endswith(".name"))
        facts.update(("both." + action, self.both(action)) for action in self.keys)
        return facts

    def word(self, key):
        """A line of the handbook's own copy, or nothing when a role has no such line."""
        if key not in self.words:
            return ""
        line = re.sub(r"\{([\w.-]+)\}", lambda token: self.facts[token[1]], self.words[key][self.language])
        return line.replace("） ", "）")

    def both(self, action):
        keyboard, pad = (f"<kbd>{escape(key)}</kbd>" for key in self.keys[action][self.language])
        return self.say(f"{keyboard}（手柄 {pad}）", f"{keyboard} (gamepad {pad})")

    def prompt(self, key):
        """The same opening prompt the player sees in the game, as full sentences."""
        line = re.sub(r"\{(\w+)\}", lambda slot: f"<kbd>{escape(self.keys[slot[1]][self.language][0])}</kbd>", self.intro[key][self.language])
        return line if line.endswith(("。", ".", "！", "!")) else line + self.say("。", ".")

    def label(self, room):
        return self.rooms["rooms." + room][self.language]

    # --- roles ---

    def icon(self, role, size, extra=""):
        art = ROLE_ART / f"{role}.svg"
        if not art.is_file():
            raise FileNotFoundError(art)
        alt = self.names[role][self.language] + self.say("的图标", " icon")
        return f'<img src="{self.up}{art.relative_to(ROOT).as_posix()}" width="{size}" height="{size}" alt="{alt}"{extra}>'

    def overview(self):
        """Rats on the left, chefs on the right, icons meeting in the middle. The Mole fills the gap under the chefs."""
        def cell(role, side, size=44, rows=1):
            span = f' rowspan="{rows}"' if rows > 1 else ""
            icon = self.icon(role, size, f' align="{side}"')
            return (f'<td width="50%" align="{side}"{span}>'
                    f'<a href="docs/guide/roles{self.suffix}.md#{role.split(".")[1]}">{icon}<b>{self.names[role][self.language]}</b></a>'
                    f'<br>{self.word(role + ".short")}</td>')

        rest = len(self.rats) - len(self.chefs)
        if rest < 1:
            raise ValueError("The README table expects more rat roles than chef styles")
        right = [cell(role, "left") for role in self.chefs] + [cell("job.mole", "left", 56, rest)] + [""] * (rest - 1)
        rows = "\n".join(f'<tr>{cell(rat, "right")}{chef}</tr>' for rat, chef in zip(self.rats, right))
        return (f'<table>\n<tr><th align="right">{self.say("老鼠", "Rats")}<br>{self.word("rats.head")}</th>'
                f'<th align="left">{self.say("厨师", "Chefs")}<br>{self.word("chefs.head")}</th></tr>\n{rows}\n</table>')

    def jump(self):
        """Names in page order. The heading ids stay the same in both languages, so links survive a new name."""
        def line(title, roles):
            return f"**{title}** " + " · ".join(f"[{self.names[r][self.language]}](#{r.split('.')[1]})" for r in roles)

        return "\n\n".join((line(self.say("老鼠", "Rats"), ["job.none", *self.rats]),
                            line(self.say("厨师", "Chefs"), self.chef_order())))

    def chef_order(self):
        """The Mole follows the chef who recruits it."""
        return [role for style in self.chefs for role in ([style, "job.mole"] if style == "style.shepherd" else [style])]

    def entry(self, role):
        name, short = self.names[role][self.language], role.split(".")[1]
        icon = self.icon(role, 56, ' align="absmiddle"')
        duty = self.duties.get(next((job for job in self.duties if job.lower() == short), ""))
        facts = [pair[self.language] for key, pair in self.names.items() if key.startswith("duty.") and pair[0] == duty]
        # A role may do without a tip. The tip of an ordinary rat repeats what the line below it says.
        shown = [key for key in (role, role + ".tip") if key in self.intro and key != "job.none.tip"]
        # A prompt without a key slot has nothing to press, or changes keys during the round.
        used = dict.fromkeys(action for key in shown for action in re.findall(r"\{(\w+)\}", self.intro[key][self.language]))
        facts += [self.both(action) for action in used] + [self.word(role + ".cost")]
        prompt = "<br>".join(map(self.prompt, shown))
        lines = [(self.say("被抓后", "When caught"), self.word(role + ".caught")),
                 (self.say("怎么对付", "How to beat it"), self.word(role + ".counter"))]
        return "\n\n".join((
            f'### <a id="{short}" href="#{short}">{icon}</a>&nbsp;{name}',
            " · ".join(filter(None, facts)), prompt,
            "\n".join(f"- **{title}** · {line}" for title, line in lines if line)))

    def rat_roles(self):
        return "\n\n".join([self.word("rats.intro"), *map(self.entry, ["job.none", *self.rats])])

    def chef_roles(self):
        tools = [("host.cage", "chefs.cage")]
        return "\n\n".join([self.word("chefs.intro"), self.say("另外，每个厨师都能做这件事。", "Every chef can also do this."),
                            "\n".join(f"- **{self.rules[title][self.language]}** · {self.word(line)}" for title, line in tools),
                            *map(self.entry, self.chef_order())])

    # --- maps ---

    def table(self, rows):
        head = self.say("| 名字 | 有什么不同 |", "| Name | What changes |")
        return "\n".join((head, "| --- | --- |", *(f"| {name} | {note} |" for name, note in rows)))

    def layouts(self):
        route = ROUTE.read_text(encoding="utf-8")
        titles, _ = reorder_titles(route)
        count = len(titles) + len(re.findall(r"\(\s*\d+\s*,", room_array(route, "ExtraFurniture")))

        def describe(key):
            return f"**{self.rooms[key][self.language]}**", self.rooms[key + "-note"][self.language]

        menu = self.table(describe(key) for key in titles.values())
        random = " · ".join(describe("rooms.random-reorder"))
        night = self.label("furniture-layout")
        note = self.say(f"这 {len(titles)} 个选项共有 {count} 种布局。下面两种要在「{night}」里抽，不能单独手选。",
                        f"The {len(titles)} choices cover {count} layouts. These two can come up in **{night}**. "
                        "You can’t pick them individually.")
        examples = "\n".join("- " + " · ".join(describe(key)) for key in furniture_titles(route).values())
        return "\n\n".join((menu, random, note, examples))

    def expansions(self):
        plugin = (ROOMS / "RoomsPlugin.cs").read_text(encoding="utf-8")
        rooms = self.say("、", ", ").join(self.rooms[key][self.language] for key in room_labels(plugin, "Annexes") if key != "rooms.random")
        return "\n".join((f"- **{self.label('expansion')}** · {self.label('passage')}{self.say('可选', ' Choose from ')}{rooms}{self.say('。', '.')}",
                          f"- **{self.label('screen')}** · {self.label('screen-note')}"))

    def customs(self):
        """Names and notes come from the game. The two samples are not built in, so theirs come from the editor kit."""
        builtin = re.findall(r'"(\w+)"', re.search(r"string\[\] Names = \{([^}]*)\}", (ROOMS / "RoomCatalog.cs").read_text(encoding="utf-8"))[1])
        editor = (EDITOR / "room-editor.html").read_text(encoding="utf-8")
        kit = (EDITOR / "Workshop/start.html.in").read_text(encoding="utf-8")
        parts = []
        for index, key in enumerate(builtin, 1):
            dashed = re.sub(r"(?<!^)(?=[A-Z])", "-", key).lower()
            parts.append(self.plan(key, self.label(dashed), self.label(f"drawing-{index}"), ROOMS / f"Layouts/{key}.room"))
        parts.append(f"**{self.label('generated')}** · {self.label('drawing-0')}")
        parts.append(self.say("下面两张不在游戏里。下载后把文件名改成 `Practice.room`，由房主[放进地图文件夹](#画一张自己的图)。",
                              "The next two aren't built in. Download one, rename it to `Practice.room` and have the host [put it in the map folder](#draw-your-own)."))
        for file in sorted((EDITOR / "Samples").glob("*.room")):
            title = re.search(rf'"map\.{file.stem}": \["([^"]+)", "([^"]+)"\]', editor)
            note = re.search(rf"<!-- preview {file.stem} \| \[\[(.+?) \|\| (.+?)\]\] -->", kit)
            path = self.up + file.relative_to(ROOT).as_posix()
            link = self.say(f"[下载 {file.name}]({path})", f"[Download {file.name}]({path})")
            parts.append(self.plan(file.stem, title[self.language + 1], note[self.language + 1] + self.say("", " ") + link, file))
        return "\n\n".join(parts)

    def plan(self, key, name, note, file):
        spots = dict(re.findall(r"^(bell|valve) (\w\d)$", file.read_text(encoding="utf-8"), re.M))
        alt = self.say(f"{name}的平面图。鼠窝在 A2，鼠笼在 F3，服务铃在 {spots['bell']}，水槽在 {spots['valve']}",
                       f"Floor plan of {name}. Nest at A2, cage at F3, bell at {spots['bell']}, sink at {spots['valve']}")
        return f'### {name}\n\n{note}\n\n<img src="maps/{key}{self.suffix}.svg" width="480" height="336" alt="{alt}">'

    def remixes(self):
        keys = sorted(int(key.rsplit("-", 1)[1]) for key in self.rooms if re.fullmatch(r"rooms\.layout-\d+", key))
        return self.table((f"**{self.label(f'layout-{n}')}**", self.label(f"route-{n}")) for n in keys)

    BLOCKS = {"overview": overview, "jump": jump, "rats": rat_roles, "chefs": chef_roles,
              "layouts": layouts, "expansions": expansions, "customs": customs, "remixes": remixes}


def render(path):
    """The page as it should be. Only the text between the markers can differ from the file."""
    folder = path.parent.relative_to(ROOT)
    suffix = ".zh-CN" if path.stem.endswith(".zh-CN") else ""
    book = Handbook(ZH if suffix else EN, "../" * len(folder.parts), suffix)
    page = path.read_text(encoding="utf-8")
    if not BLOCK.search(page):
        raise ValueError(f"No generated part in {path.name}")
    return BLOCK.sub(lambda part: part[1] + "\n" + Handbook.BLOCKS[part[2]](book) + "\n" + part[3], page)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true", help="only report pages that are out of date")
    check = parser.parse_args().check
    stale = [path for path in PAGES if render(path) != path.read_text(encoding="utf-8")]
    for path in stale:
        if not check:
            path.write_text(render(path), encoding="utf-8", newline="\n")
        print("Out of date" if check else "Updated", path.relative_to(ROOT).as_posix())
    return bool(check and stale)


if __name__ == "__main__":
    sys.exit(main())
