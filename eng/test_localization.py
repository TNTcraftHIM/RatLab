"""Check the embedded TSV dialect prior to compiling or packaging any player module."""
from collections import Counter
from pathlib import Path
import re
import unittest

if __package__:
    from .test_registration import built_in_roles, sources
else:
    from test_registration import built_in_roles, sources

ROOT = Path(__file__).resolve().parents[1]
TABLES = sorted(table for root in ("src", "extensions") for table in (ROOT / root).glob("*/Text/*.tsv"))
TOKEN = re.compile(
    r"\{[0-9]+(?::[^{}\t<>]+)?\}"             # InvariantCulture arguments, including precision
    r"|\{[A-Za-z][\w-]*\}"                   # The keys and the numbers of a role, by name
    r"|<(/?)([a-zA-Z][\w-]*)(=[^<>{}]+)?>"    # Paired TMP tags
    r"|[{}%]|<(?=/?[a-zA-Z])"                 # Literal percent or malformed syntax
)

CHINESE, ENGLISH = "Chinese (Simplified)", "English"
HAN = "[\u3400-\u9fff]"
# Each pattern finds text that breaks a format rule in docs/standards.md. Tags are removed first.
# A bare parameter can hold a name, which takes no spaces, or a number, which takes them. Only a number
# format such as {0:F1} settles which one it is, so a bare parameter just needs the same on both sides.
FORMAT = (
    (CHINESE, "write a range with ～", r"[\d}%]\s?[-–—~]\s?[\d{]"),
    (ENGLISH, "write a range with –", r"[\d}%]\s?[-—~～]\s?[\d{]"),
    (None, "write a minus sign as −", r"(?<![\w}%-])[-–](?=[\d{])"),
    (None, "write a multiple with ×",
     r"(?<![A-Za-z])(?:[x*]\s?|X)(?=[\d{])(?!64\b|86\b)|(?<=[\d}])(?:\s?[x*]|X)(?![A-Za-z])"),
    (None, "use a single space", r"[ \u00a0\u3000]{2}"),
    (None, "put one space on each side of ·", r"(?<! )·|·(?! )"),
    (CHINESE, "put a space between Chinese and Latin letters or digits",
     rf"{HAN}[A-Za-z0-9]|[A-Za-z0-9%]{HAN}|{HAN}\{{\d:[^}}]+\}}|\{{\d:[^}}]+\}}%?{HAN}"),
    (CHINESE, "put a space on both sides of a parameter or on neither",
     rf"{HAN} \{{[a-z\d-]+\}}{HAN}|{HAN}\{{[a-z\d-]+\}} {HAN}"),
    (ENGLISH, "write seconds as 3s", r"[\d}][ -](?:s|secs?|seconds?)\b"),
)
# Rows that need a character the rules forbid, with the reason.
FORMAT_EXCEPTIONS = {
    ("settings", "odds.cfg"): "Players type -1 into the config file, which does not accept −.",
}
# Names we once gave to things the original game already labels on the same screen.
OWN_NAMES = ("洗手间", "服务铃", "密码纸", "餐巾", "酒头", "鼠笼", "嘲讽")
# Rows of one table that read the same in both languages on purpose, with the reason.
SAME_TEXT = {
    ("timing", frozenset({"heal.hit", "cage.hit"})):
        "Treating and opening a cage share one timing check. Only the misses differ.",
    ("practice", frozenset({"hub.drop", "puppet.drop"})):
        "Two drills use the same key for the same action.",
}


def role_numbers(code):
    return set(re.findall(r'\bnew(?: RoleNumber)?\("([a-z0-9-]+)",\s*(?:initial:|-?\d)', code))


ROLES = built_in_roles(sources())
ROLE_TABLES = {ROOT / f"src/RatLab.Advanced/Text/{name}.tsv": (name, code) for name, code in ROLES.items()}
# RoleSheet.Fill puts these in. {cooldown} is the cooldown all chefs share when a role has none of its own.
# {target} is the player the role has selected, {distance} how far away they are. A capital letter starts the name of an input action of the game.
INPUTS = set(re.findall(r'"(\w+)"', re.search(r"\bInputs =\s*\{([^}]+)\}", (
    ROOT / "src/RatLab.API/RoleCheck.cs").read_text(encoding="utf-8-sig"))[1]))
ROLE_NAMES = {path: {"key", "cooldown", "target", "distance"} | INPUTS | role_numbers(code) for path, (_, code) in ROLE_TABLES.items()}

# The four fixed lines of a role and their longest Chinese and English, see docs/game-copy.md. A filled-in name counts as two.
ROLE_LINES = {"card": (16, 40), "use": (30, 100), "tip": (30, 100), "note": (60, 180)}


def message_parts(text):
    """Keep format strings and the scope of paired TMP tags, allowing translated clauses to move."""
    parts = Counter()
    tags = []
    for match in TOKEN.finditer(text):
        token = match[0]
        closing, name, value = match.groups()
        if token in ("{", "}", "<"):
            raise ValueError("malformed placeholder or rich text")
        if closing:
            if value or not tags or tags.pop()[0] != name:
                raise ValueError(f"unmatched {token}")
            continue
        parts[token, tuple(tags)] += 1
        if name:
            tags.append((name, value))
    if tags:
        raise ValueError(f"unclosed <{tags[-1][0]}>")
    return parts


def check_table(data, names=frozenset()):
    """Return the keys. Only the table of a role can use names, and only those of its own key and numbers."""
    if not data:
        raise ValueError("empty table")
    # Match StreamReader.ReadLine. splitlines() would silently consume controls such as U+0085.
    lines = re.split(r"\r\n?|\n", data)
    header = lines[0].split("\t")
    if (header[:1] != ["key"] or not {"English", "Chinese (Simplified)"} <= set(header)
            or len(set(header)) != len(header) or any(not h or h != h.strip() for h in header)):
        raise ValueError("expected distinct game language names and a key column")
    keys = set()
    for n, line in enumerate(lines[1:], 2):
        if not line:
            continue
        fields = line.split("\t")
        key = fields[0]
        if len(fields) != len(header) or not re.fullmatch("[a-z][a-z0-9.-]*", key) or key in keys:
            raise ValueError(f"row {n} has a duplicate or invalid key or wrong field count: {key}")
        keys.add(key)
        reference = None
        for label, text in zip(header[1:], fields[1:]):
            if not text and label not in ("English", "Chinese (Simplified)"):
                continue
            if bad := re.search(r"[\x00-\x1f\x7f-\x9f\ufffd]", text):
                raise ValueError(f"{key}/{label}: control or replacement character U+{ord(bad[0]):04X}")
            if not text.strip() or text.strip() != text:
                raise ValueError(f"{key}/{label}: empty string or outside whitespace")
            try:
                parts = message_parts(text)
            except ValueError as error:
                raise ValueError(f"{key}/{label}: {error}") from error
            for token, _ in parts:
                if re.fullmatch(r"\{[A-Za-z].*\}", token) and token[1:-1] not in names:
                    raise ValueError(f"{key}/{label}: nothing fills in {token}")
            if reference is None:
                reference = (label, parts)
            elif reference[1] != parts:
                raise ValueError(f"{key}/{label}: formats, percentages or tags differ from {reference[0]}")
    if not keys:
        raise ValueError("table has no messages")
    return keys


def messages(data):
    """Map each key to its text by language. check_table has already rejected malformed rows."""
    header, *lines = data.splitlines()
    languages = header.split("\t")[1:]
    return {key: dict(zip(languages, texts)) for key, *texts in (line.split("\t") for line in lines if line)}


def format_errors(language, text):
    text = re.sub(r"</?[a-zA-Z][^<>]*>", "", text)
    return [f"{rule}: {match[0]}" for only, rule, pattern in FORMAT if only in (None, language)
            for match in re.finditer(pattern, text)]


def same_text(table):
    """Group the keys of one table whose Chinese and English are both identical."""
    groups = {}
    for key, texts in table.items():
        groups.setdefault((texts[CHINESE], texts[ENGLISH]), set()).add(key)
    return {frozenset(keys) for keys in groups.values() if len(keys) > 1}


def same_options(keys, table):
    """Return the labels that two options of one menu share, in either language."""
    return {label for language in (CHINESE, ENGLISH)
            for label, count in Counter(table[key][language].lower() for key in keys).items() if count > 1}


def option_arrays(code):
    """Read the menus declared as arrays of word table keys, and the map list with its keys in tuples."""
    arrays = {name: re.findall(r'"([^"]+)"', body)
              for name, body in re.findall(r"\bstring\[\] (\w+) =\s*\{([^{}]*)\}", code)}
    if maps := re.search(r"\[\] ManualMaps =\s*\{(.*?)\};", code, re.S):
        arrays["ManualMaps"] = re.findall(r'"([^"]+)"', maps[1])
    return arrays


class LanguageTables(unittest.TestCase):
    def test_each_module_table_has_valid_messages(self):
        self.assertTrue(TABLES)
        for path in TABLES:
            with self.subTest(file=path.relative_to(ROOT)):
                check_table(path.read_text(encoding="utf-8-sig"), ROLE_NAMES.get(path, frozenset()))

    def test_each_built_in_role_has_its_words(self):
        self.assertTrue(ROLES)
        for path, (name, code) in ROLE_TABLES.items():
            with self.subTest(file=path.relative_to(ROOT)):
                text = path.read_text(encoding="utf-8-sig")
                keys = check_table(text, ROLE_NAMES[path])
                if name == "mole":
                    # The inherited placeholder displays the shared chef value, not the ping timer.
                    self.assertNotIn("{cooldown}", text, "The Mole's ping interval is set under Shepherd.")
                needed = {name} | {f"{name}.{number}" for number in role_numbers(code)}
                if "Passive = true" not in code:
                    needed.add(name + ".use")
                self.assertEqual(set(), needed - keys)

    def test_the_fixed_lines_of_a_role_stay_short(self):
        for path, (name, _) in ROLE_TABLES.items():
            for line, limits in ROLE_LINES.items():
                texts = messages(path.read_text(encoding="utf-8-sig")).get(f"{name}.{line}")
                for language, limit in zip((CHINESE, ENGLISH), limits) if texts else ():
                    with self.subTest(role=name, line=line, language=language):
                        self.assertLessEqual(len(re.sub(r"\{[^}]*\}", "[]", texts[language])), limit)

    def test_text_follows_the_format_rules(self):
        excepted = set()
        for path in TABLES:
            for key, texts in messages(path.read_text(encoding="utf-8-sig")).items():
                errors = [f"{language}: {error}" for language in (CHINESE, ENGLISH)
                          for error in format_errors(language, texts[language])]
                if errors and (path.stem, key) in FORMAT_EXCEPTIONS:
                    excepted.add((path.stem, key))
                    continue
                with self.subTest(file=path.relative_to(ROOT), key=key):
                    self.assertEqual([], errors)
        self.assertEqual(set(FORMAT_EXCEPTIONS), excepted, "Remove exceptions that no longer apply")

    def test_shared_objects_keep_the_name_the_original_game_shows(self):
        # docs/localization.md explains each name. Only the released tables are checked. The trial tasks never ship.
        trials = ("doors.", "candles.", "pour.", "sinks.")
        for path in TABLES:
            if path.stem == "pour" or path.parents[1].parent.name != "src" and path.parents[1].name != "RatLab.Rooms":
                continue
            for key, texts in messages(path.read_text(encoding="utf-8-sig")).items():
                if path.stem == "tasks" and key.startswith(trials):
                    continue
                with self.subTest(file=path.relative_to(ROOT), key=key):
                    self.assertEqual([], [old for old in OWN_NAMES if old in texts[CHINESE]])

    def test_rows_of_one_table_say_different_things(self):
        found = {(path.stem, keys) for path in TABLES
                 for keys in same_text(messages(path.read_text(encoding="utf-8-sig")))}
        self.assertEqual(set(SAME_TEXT), found)

    def test_options_of_one_room_menu_have_different_names(self):
        rooms = ROOT / "extensions/RatLab.Rooms"
        table = messages((rooms / "Text/rooms.tsv").read_text(encoding="utf-8-sig"))
        menus = {}
        for file in ("RoomsPlugin.cs", "NativeShortcutRoute.cs"):
            menus.update(option_arrays((rooms / file).read_text(encoding="utf-8-sig")))
        self.assertEqual({"Variants", "Annexes", "Screens", "ManualMaps"}, set(menus))
        self.assertEqual(["rooms.off", "rooms.random-reorder", "rooms.manual", "rooms.expansion"], menus["Variants"])
        for name, keys in menus.items():
            with self.subTest(menu=name):
                self.assertGreater(len(keys), 1)
                self.assertEqual(set(), same_options(keys, table))

    def test_literal_lookups_in_the_file_declaring_a_module_table(self):
        # Only check unambiguous direct lookups. Other files can import shared tables and
        # use the same field name for different resources, notably in the practice assembly.
        declaration = re.compile(r'\bTextTable\s+(\w+)\s*=\s*new(?:\s+TextTable)?\s*'
                                 r'\(\s*typeof\([^)]+\)\s*,\s*"([^"]+)"')
        for root in (ROOT / "src", ROOT / "extensions"):
            for module in root.glob("RatLab.*"):
                for path in module.rglob("*.cs"):
                    if {"bin", "obj", "tests"}.intersection(path.relative_to(module).parts):
                        continue
                    code = path.read_text(encoding="utf-8-sig")
                    for field, table in declaration.findall(code):
                        with self.subTest(file=path.relative_to(ROOT), table=table):
                            resource = module / f"Text/{table}.tsv"
                            keys = check_table(resource.read_text(encoding="utf-8-sig"),
                                               ROLE_NAMES.get(resource, frozenset()))
                            lookup = rf'(?<!\.)\b{field}\s*(?:\[|\.(?:Format|Label)\()\s*"([^"]+)"(?=\s*[\],)])'
                            self.assertEqual(set(), set(re.findall(lookup, code)) - keys)

    def test_kitchen_tasks_have_prompts_and_conditional_captions(self):
        # The completion lines are looked up by task id, so the normal literal lookup check cannot see them.
        advanced = ROOT / "src/RatLab.Advanced"
        book = (advanced / "TaskBook.cs").read_text(encoding="utf-8-sig")
        words = messages((advanced / "Text/tasks.tsv").read_text(encoding="utf-8-sig"))
        for task, action in (("flour", "cut"), ("napkins", "burn")):
            for suffix in ("goal", "complete", action):
                key = f"{task}.{suffix}"
                with self.subTest(key=key):
                    self.assertIn(f'"{key}"', book)
                    self.assertIn(key, words)

    def enum_keys(self, source, kind, prefix="", start=0):
        # Words indexes the lowercase names by their wire IDs. TarotCard declares a byte base type.
        match = re.search(rf"\benum\s+{kind}\s*(?::\s*\w+\s*)?\{{([^}}]+)\}}", source)
        self.assertIsNotNone(match, f"Missing {kind} declaration")
        body = re.sub(r"//[^\n]*|/\*.*?\*/", "", match[1], flags=re.S)
        entries = [value.strip() for value in body.split(",") if value.strip()]
        keys = set()
        for i, entry in enumerate(entries, start):
            name, _, number = entry.partition("=")
            if number:
                self.assertEqual(i, int(number), f"{kind} lookup expects consecutive IDs starting at {start}")
            keys.add(prefix + name.strip().lower())
        self.assertTrue(keys, kind)
        return keys

    def test_role_names_choice_details_and_intro_cover_the_roster(self):
        src = ROOT / "src/RatLab.Advanced"

        def code(file):
            return (src / file).read_text(encoding="utf-8-sig")

        def require(table, expected, prefixes=()):
            path = src / f"Text/{table}.tsv"
            with self.subTest(file=path.relative_to(ROOT)):
                actual = check_table(path.read_text(encoding="utf-8-sig"), ROLE_NAMES.get(path, frozenset()))
                self.assertEqual(set(), expected - actual)
                if prefixes:
                    self.assertEqual(set(), {k for k in actual - expected if k.startswith(prefixes)})

        # A role with a class of its own keeps all of its words in its own table.
        roster = code("Rules/Roster.cs")
        jobs = self.enum_keys(roster, "Job", "job.") - {"job." + name for name in ROLES}
        styles = self.enum_keys(roster, "ChefStyle", "style.") - {"style." + name for name in ROLES}
        duties = set(re.findall(r'"(duty\.[a-z-]+)"', code("Rules/JobDraw.cs")))
        require("roles", jobs | styles | duties, ("job.", "style."))

        # ChefOffer uses the same pool for the preselected style and its alternatives.
        choices = styles - {"style.none"}
        require("choice", choices, ("style.",))
        rats = jobs - {"job.none", "job.chef", "job.ghost", "job.mole"}
        details = rats | {k.replace("style.", "chef.") for k in choices}
        pages = code("Settings/SkillOptions.cs") + code("Settings/TarotOptions.cs")
        details.update(re.findall(r'"((?:job|chef|skill|odds|page)\.[a-z][a-z0-9.-]*)"', pages))
        require("settings", details)

        # Alternate actions keep the original tip. Wildcard shows its own text instead of a tip.
        introductions = styles | rats | ({"job.none", "job.mole"} & jobs)
        tips = {k + ".tip" for k in introductions - {"job.wildcard"}}
        actions = set(re.findall(r'"((?:job|style)\.[a-z][a-z0-9.-]*)"', code("RoleIntro.cs")))
        require("intro", introductions | tips | actions)

        # Only real faces index name and effect. Partner text can select a key inside a conditional.
        cards = self.enum_keys(code("Rules/TarotRules.cs"), "TarotCard") - {"none"}
        faces = {card + suffix for card in cards for suffix in (".name", ".effect")}
        captions = set(re.findall(r'"(turning|(?:target|partner|caster|lovers)\.[a-z][a-z0-9.-]*)"', code("TarotHud.cs")))
        require("tarot", faces | captions)

    def test_practice_menu_covers_each_course_in_shortcut_order(self):
        practice = ROOT / "extensions/Practice"
        rules = (practice / "TrainingRules.cs").read_text(encoding="utf-8")
        table = check_table((practice / "Text/practice.tsv").read_text(encoding="utf-8-sig"))
        # TestTask names the active restaurant task. Only ordinary courses index practice.tsv.
        test_only = re.compile(r"^#if RATLAB_TEST_ROOM\n(.*?)^#endif\b", re.M | re.S)
        keys = self.enum_keys(test_only.sub("", rules), "Course", "course.", start=1)
        test_keys = self.enum_keys(test_only.sub(r"\1", rules), "Course", "course.", start=1)
        self.assertEqual({"course.testtask"}, test_keys - keys)
        self.assertEqual(keys, {k for k in table if k.startswith("course.")})

        # Basic lessons use a course key for their title and a separate menu ID for their goal.
        catalog = (practice / "PracticeCatalog.cs").read_text(encoding="utf-8")
        goals = check_table((practice / "Text/catalog.tsv").read_text(encoding="utf-8-sig"))
        basic = re.findall(r'Basic\("([^"]+)",\s*Course\.(\w+)\)', catalog)
        self.assertIn(("drunk-run", "DrunkRun"), basic)
        self.assertIn(("vault-snack", "VaultSnack"), basic)
        for name, course in basic:
            with self.subTest(lesson=name):
                self.assertIn("course." + course.lower(), table)
                self.assertIn("goal." + name, goals)

    def test_test_room_tasks_use_the_host_option_titles_and_local_hints(self):
        room = ROOT / "extensions/TestRoom"
        advanced = ROOT / "src/RatLab.Advanced"
        catalog = (room / "TestCatalog.cs").read_text(encoding="utf-8")
        options = (advanced / "Settings/HostOptions.cs").read_text(encoding="utf-8")
        titles = dict(re.findall(r'"Goal(\w+)",\s*"(pool\.[a-z-]+)"', options))
        settings = check_table((advanced / "Text/settings.tsv").read_text(encoding="utf-8-sig"))
        tasks = re.findall(r'\[ServiceTask\.(\w+)\]\s*=\s*\("([^"]+)",\s*GoalPool\.(\w+)\)', catalog)
        self.assertEqual(set(titles), {goal for goal, _, _ in tasks})
        for goal, key, pool in tasks:
            with self.subTest(task=goal):
                self.assertEqual((goal, titles[goal]), (pool, key))
                self.assertTrue({key, key + "-note"} <= settings)

        local = check_table((room / "Text/testroom.tsv").read_text(encoding="utf-8-sig"))
        lookup = r'\bCopy(?:\[|\.(?:Format|Prompt)\()"([^"]+)"'
        used = set(re.findall(r'(?<!\.)' + lookup, catalog))
        for source in room.glob("*.cs"):
            used.update(re.findall(r'\bTestCatalog\.' + lookup, source.read_text(encoding="utf-8")))
        self.assertEqual(local, used)

    def test_practice_home_uses_existing_entries_with_its_own_short_hints(self):
        practice = ROOT / "extensions/Practice"
        catalog = (practice / "PracticeCatalog.cs").read_text(encoding="utf-8")
        home = check_table((practice / "Text/menu.tsv").read_text(encoding="utf-8-sig"))
        featured = catalog.split("[] Featured =", 1)[1].split("}, id =>", 1)[0]
        ids = re.findall(r'"([a-z-]+)"', featured)
        self.assertEqual(ids, ["reorder-storm", "reorder-mirror", "reorder-flooded",
                               "reorder-closing", "reorder-unfinished", "drunk-run", "vault-snack", "duel"])
        self.assertEqual({"hint." + name for name in ids}, {key for key in home if key.startswith("hint.")})
        self.assertFalse(any(key.startswith("title.") for key in home))

    def test_practice_restaurant_variants_share_room_titles_and_have_local_goals(self):
        practice = ROOT / "extensions/Practice"
        rooms = ROOT / "extensions/RatLab.Rooms"
        catalog = (practice / "PracticeCatalog.cs").read_text(encoding="utf-8")
        labels = check_table((practice / "Text/catalog.tsv").read_text(encoding="utf-8-sig"))
        titles = check_table((rooms / "Text/rooms.tsv").read_text(encoding="utf-8-sig"))
        entries = re.findall(r'new PracticeEntry\("(reorder-[a-z-]+)",\s*(?:ReorderLab\.)?(\w+)\)', catalog)
        self.assertEqual(len(entries), 20)
        self.assertEqual({"goal." + key for key, _ in entries},
                         {key for key in labels if key.startswith("goal.reorder-")})
        self.assertTrue({"row.variants", "hint.variants"} <= labels)

        # Practice uses the room table even for maps now drawn inside Different Every Night.
        lab = (practice / "ReorderLab.cs").read_text(encoding="utf-8")
        numbers = {key: int(n) for key, n in re.findall(r'\b(\w+)\s*=\s*(\d+)\b', lab)}
        routes = (rooms / "NativeShortcutRoute.cs").read_text(encoding="utf-8")
        shared = {int(n): key for n, key in re.findall(r'\((\d+),\s*\d+,\s*\w+,\s*"(rooms\.[a-z-]+)"\)', routes)}
        self.assertEqual(shared[7], "rooms.furniture-layout")
        self.assertIn(shared[7], titles)
        title_switch = routes.split("ReorderTitle(int room)", 1)[1].split("};", 1)[0]
        standalone = {int(n): key for n, key in re.findall(r'(\d+)\s*=>\s*"(rooms\.[a-z-]+)"', title_switch)}
        self.assertEqual({16: "rooms.open-kitchen-layout", 22: "rooms.closing-layout"}, standalone)
        self.assertTrue(shared.keys().isdisjoint(standalone))
        shared.update(standalone)
        names = ["openkitchen", "anomaly", "storm", "mirror", "flooded", "closing", "unfinished"]
        for number, name in zip((16, 17, 18, 20, 21, 22, 23), names):
            key = "reorder-" + name
            with self.subTest(choice=number):
                self.assertEqual(numbers[dict(entries)[key]], number)
                self.assertIn(shared[number], titles)
                self.assertNotIn("title." + key, labels)
        self.assertEqual({"title." + key for key, _ in entries if key.removeprefix("reorder-") not in names},
                         {key for key in labels if key.startswith("title.reorder-")})

        # The other eight layouts in the same draw still have local practice titles.
        # Their translations must match the individual names in rooms.tsv.
        local = messages((practice / "Text/catalog.tsv").read_text(encoding="utf-8-sig"))
        shown = messages((rooms / "Text/rooms.tsv").read_text(encoding="utf-8-sig"))
        layouts = dict(re.findall(r'\(\d+,\s*\d+,\s*(\w+),\s*"(rooms\.[a-z-]+)"\)', routes))
        layouts.update({
            "1": "rooms.swap",
            "2": "rooms.dining",
            "3": "rooms.swap-dining",
            "4": "rooms.central",
            "8": "rooms.tables",
            "9": "rooms.cross",
            "DispatchLayout": "rooms.dispatch-layout",
            "EastLayout": "rooms.east-layout",
        })
        pairs = {"title." + key: layouts[layout] for key, layout in entries
                 if layout in layouts and key != "reorder-cross"}  # This one names its opening tasks instead.
        self.assertEqual(len(pairs), 5)
        pairs.update({"title.reorder-dispatch": layouts["DispatchLayout"], "row.two-rooms": layouts["9"],
                      "title.reorder-east-loop": layouts["EastLayout"]})
        for key, room in pairs.items():
            with self.subTest(title=key):
                self.assertEqual(shown[room], local[key])

    def test_translations_can_reorder_values_and_have_optional_languages(self):
        data = ("key\tEnglish\tChinese (Simplified)\tFrench\n"
                "x\t{0} in <b>{1:F1}s</b>\t<b>{1:F1} 秒</b>后{0}\t")
        self.assertEqual(check_table(data), {"x"})
        with self.assertRaises(ValueError):
            check_table(data + "{0} dans <b>{1}s</b>")

    def test_translations_keep_number_formats_percentages_and_highlighted_values(self):
        header = "key\tEnglish\tChinese (Simplified)\n"
        for english, chinese in (
            ("{0:F1}s", "{0} 秒"), ("{0:F1}s", "{0:F2} 秒"), ("{0}%", "{0}"),
            ("{0}/{1} or {1}", "{0}/{1}"), ("<b>{0}</b> {1}", "{0} <b>{1}</b>"),
            ("<color=#8EEA92>{0}</color>", "<color=#EE8892>{0}</color>"),
            ("<b>Now", "<b>现在"), ("<b><i>Now</b></i>", "<b><i>现在</b></i>"),
        ):
            with self.subTest(english=english, chinese=chinese), self.assertRaises(ValueError):
                check_table(f"{header}x\t{english}\t{chinese}")

    def test_control_codes_and_replacement_characters_in_player_text(self):
        row = ("key\tEnglish\tChinese (Simplified)\n"
               "x\tPress Esc <size=70%>{0}</size>\t按 Esc <size=70%>{0}</size>")
        self.assertEqual(check_table(row), {"x"})
        for bad in (row.replace("Esc", "\x1b"), row.replace("按", "\ufffd"), row + "\x85"):
            with self.subTest(row=bad), self.assertRaisesRegex(ValueError, r"x/.*U\+"):
                check_table(bad)

    def test_each_format_rule_rejects_a_bad_sample_and_allows_correct_text(self):
        samples = {
            "write a range with ～": ((CHINESE, "2–16 人"), (CHINESE, "调到 {0}-{1} 秒"), (CHINESE, "20% ~ 30%")),
            "write a range with –": ((ENGLISH, "2-16 players"), (ENGLISH, "{0}～{1}"), (ENGLISH, "5 - 10")),
            "write a minus sign as −": ((CHINESE, "饱食度 -5%"), (ENGLISH, "Fullness -{0}%"), (ENGLISH, "(–5)")),
            "write a multiple with ×": ((CHINESE, "饥饿 x{0}"), (ENGLISH, "2x speed"), (ENGLISH, "6 x 4"),
                                        (ENGLISH, "{0}X"), (ENGLISH, "3 * 2")),
            "use a single space": ((ENGLISH, "Ready  now"), (CHINESE, "左　　右")),
            "put one space on each side of ·": ((CHINESE, "时间到· 眩晕"), (ENGLISH, "Hunt ·Tracks")),
            "put a space between Chinese and Latin letters or digits":
                ((CHINESE, "按F 换位"), (CHINESE, "等 3秒"), (CHINESE, "缩短 25%的时间"), (CHINESE, "还剩{0:F1} 秒"),
                 (CHINESE, "按 <b>F</b>换位")),
            "put a space on both sides of a parameter or on neither": ((CHINESE, "按 {0}折返"), (CHINESE, "按 {key}折返"), (CHINESE, "剩{0} 秒")),
            "write seconds as 3s": ((ENGLISH, "for 5 seconds"), (ENGLISH, "{0} s left"), (ENGLISH, "a 3-second hold")),
        }
        self.assertEqual({rule for _, rule, _ in FORMAT}, set(samples))
        for rule, rows in samples.items():
            for language, text in rows:
                with self.subTest(text=text):
                    self.assertTrue(any(error.startswith(rule + ": ") for error in format_errors(language, text)))
        for language, text in (
            (CHINESE, "2～16 人，按 F8 打开 · 剩 {0:F1} 秒"), (CHINESE, "{0}和你换位，饱食度 −{1}%"),
            (CHINESE, "已入笼 {0} 次，饥饿 ×{1}"), (CHINESE, "<b>{0:0.#} 秒</b>后开始"), (CHINESE, "按 X 或 {0} 跳过"),
            (ENGLISH, "2–16 players · Drain ×{1}"), (ENGLISH, "Fullness −{0}% in {1:F1}s"),
            (ENGLISH, "Six-plugin kit for Windows x64"), (ENGLISH, "Press X, then {0}"), (ENGLISH, "Max speed 5"),
            (ENGLISH, "Hold {0} for a 4-star round"),
        ):
            with self.subTest(text=text):
                self.assertEqual([], format_errors(language, text))

    def test_repeated_rows_and_options_are_found(self):
        table = messages(f"key\t{CHINESE}\t{ENGLISH}\n"
                         "map.off\t保持原图\tOriginal layout\nwall.off\t不加隔断\tOriginal layout\n"
                         "a.done\t完成\tDone\nb.done\t完成\tDone\n")
        self.assertEqual({frozenset({"a.done", "b.done"})}, same_text(table))
        self.assertEqual({"original layout"}, same_options(["map.off", "wall.off", "a.done"], table))
        self.assertEqual({"完成", "done"}, same_options(["a.done", "b.done"], table))
        self.assertEqual(set(), same_options(["map.off", "a.done"], table))
        code = 'string[] Walls = { "wall.off",\n "wall.on" };\n(int, string)[] ManualMaps =\n{\n(7, "map.swap"),\n(8, "map.turn")\n};'
        self.assertEqual({"Walls": ["wall.off", "wall.on"], "ManualMaps": ["map.swap", "map.turn"]}, option_arrays(code))

    def test_missing_duplicate_or_damaged_messages_fail(self):
        header = "key\tEnglish\tChinese (Simplified)\n"
        for entry in ("", "x\t\t甲", "x\tReady\t", "x\tNow\t甲\nx\tEnd\t乙", "x\t{0}s\t秒",
                      "x\t{0}s\t{1}秒", "x\t{0}s\t{0秒", "x\tTime\textra\t秒"):
            with self.subTest(entry=entry), self.assertRaises(ValueError):
                check_table(header + entry)
        with self.assertRaises(ValueError):
            check_table("key\tEnglish\tEnglish\nx\tEnd\tEnd")


if __name__ == "__main__":
    unittest.main()
