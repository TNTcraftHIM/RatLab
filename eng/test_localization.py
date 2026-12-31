"""Check the embedded TSV dialect prior to compiling or packaging any player module."""
from collections import Counter
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[1]
TABLES = sorted(table for root in ("src", "extensions") for table in (ROOT / root).glob("*/Text/*.tsv"))
TOKEN = re.compile(
    r"\{[0-9]+(?::[^{}\t<>]+)?\}"             # InvariantCulture arguments, including precision
    r"|<(/?)([a-zA-Z][\w-]*)(=[^<>{}]+)?>"    # Paired TMP tags
    r"|[{}%]|<(?=/?[a-zA-Z])"                 # Literal percent or malformed syntax
)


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


def check_table(data):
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
            if reference is None:
                reference = (label, parts)
            elif reference[1] != parts:
                raise ValueError(f"{key}/{label}: formats, percentages or tags differ from {reference[0]}")
    if not keys:
        raise ValueError("table has no messages")
    return keys


class LanguageTables(unittest.TestCase):
    def test_each_module_table_has_valid_messages(self):
        self.assertTrue(TABLES)
        for path in TABLES:
            with self.subTest(file=path.relative_to(ROOT)):
                check_table(path.read_text(encoding="utf-8-sig"))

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
                            keys = check_table(resource.read_text(encoding="utf-8-sig"))
                            lookup = rf'(?<!\.)\b{field}\s*(?:\[|\.(?:Format|Label)\()\s*"([^"]+)"(?=\s*[\],)])'
                            self.assertEqual(set(), set(re.findall(lookup, code)) - keys)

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
                actual = check_table(path.read_text(encoding="utf-8-sig"))
                self.assertEqual(set(), expected - actual)
                if prefixes:
                    self.assertEqual(set(), {k for k in actual - expected if k.startswith(prefixes)})

        roster = code("Rules/Roster.cs")
        jobs = self.enum_keys(roster, "Job", "job.")
        styles = self.enum_keys(roster, "ChefStyle", "style.")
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
        introductions = styles | rats | {"job.none", "job.mole"}
        tips = {k + ".tip" for k in introductions - {"job.wildcard"}}
        actions = set(re.findall(r'"((?:job|style)\.[a-z][a-z0-9.-]*)"', code("RoleIntro.cs")))
        require("intro", introductions | tips | actions)

        # Only real faces index name and effect. Partner text can select a key inside a conditional.
        cards = self.enum_keys(code("Rules/TarotRules.cs"), "TarotCard") - {"none"}
        faces = {card + suffix for card in cards for suffix in (".name", ".effect")}
        captions = set(re.findall(r'"(turning|(?:target|lovers)\.[a-z][a-z0-9.-]*)"', code("TarotHud.cs")))
        require("tarot", faces | captions)

    def test_practice_menu_covers_each_course_in_shortcut_order(self):
        practice = ROOT / "extensions/Practice"
        rules = (practice / "TrainingRules.cs").read_text(encoding="utf-8")
        table = check_table((practice / "Text/practice.tsv").read_text(encoding="utf-8-sig"))
        keys = self.enum_keys(rules, "Course", "course.", start=1)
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

    def test_practice_home_uses_existing_entries_with_its_own_short_hints(self):
        practice = ROOT / "extensions/Practice"
        catalog = (practice / "PracticeCatalog.cs").read_text(encoding="utf-8")
        home = check_table((practice / "Text/menu.tsv").read_text(encoding="utf-8-sig"))
        featured = catalog.split("[] Featured =", 1)[1].split("}, id =>", 1)[0]
        ids = re.findall(r'"([a-z-]+)"', featured)
        self.assertEqual(ids, ["reorder-storm", "reorder-colossal", "reorder-mirror", "reorder-flooded",
                               "reorder-closing", "drunk-run", "vault-snack", "duel"])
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

        # Choices 16–22 use the matching multiplayer room label, never a second local title.
        lab = (practice / "ReorderLab.cs").read_text(encoding="utf-8")
        numbers = {key: int(n) for key, n in re.findall(r'\b(\w+)\s*=\s*(\d+)\b', lab)}
        routes = (rooms / "NativeShortcutRoute.cs").read_text(encoding="utf-8")
        shared = {int(n): key for n, key in re.findall(r'\((\d+),\s*\d+,\s*\w+,\s*"(rooms\.[a-z-]+)"\)', routes)}
        names = ["openkitchen", "anomaly", "storm", "colossal", "mirror", "flooded", "closing"]
        for number, name in enumerate(names, 16):
            key = "reorder-" + name
            with self.subTest(choice=number):
                self.assertEqual(numbers[dict(entries)[key]], number)
                self.assertIn(shared[number], titles)
                self.assertNotIn("title." + key, labels)
        self.assertEqual({"title." + key for key, _ in entries if key.removeprefix("reorder-") not in names},
                         {key for key in labels if key.startswith("title.reorder-")})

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
