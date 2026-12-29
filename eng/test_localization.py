"""Check the embedded TSV dialect prior to compiling or packaging any player module."""
from collections import Counter
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[1]
TABLES = sorted(table for root in ("src", "extensions") for table in (ROOT / root).glob("*/Text/*.tsv"))
TOKEN = re.compile(r"\{([0-9]+)(?::[^{}\t]+)?\}")


def check_table(data):
    lines = data.splitlines()
    if not lines:
        raise ValueError("empty table")
    header = lines[0].split("\t")
    if (header[:1] != ["key"] or not {"English", "Chinese (Simplified)"} <= set(header)
            or len(set(header)) != len(header) or any(not h.strip() for h in header)):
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
        reference = fields[header.index("English")]
        tokens = Counter(TOKEN.findall(reference))
        for label, text in zip(header[1:], fields[1:]):
            if not text and label not in ("English", "Chinese (Simplified)"):
                continue
            if not text.strip() or text.strip() != text:
                raise ValueError(f"{key}/{label}: empty string or outside whitespace")
            remainder = TOKEN.sub("", text)
            if "{" in remainder or "}" in remainder or Counter(TOKEN.findall(text)) != tokens:
                raise ValueError(f"{key}/{label}: placeholder mismatch")
    if not keys:
        raise ValueError("table has no messages")
    return keys


class LanguageTables(unittest.TestCase):
    def test_each_module_table_has_valid_messages(self):
        self.assertTrue(TABLES)
        for path in TABLES:
            with self.subTest(file=path.name):
                check_table(path.read_text(encoding="utf-8-sig"))

    def test_first_party_role_identifiers_agree_with_the_rules(self):
        src = ROOT / "src/RatLab.Advanced"
        roster = (src / "Rules/Roster.cs").read_text(encoding="utf-8")
        table = check_table((src / "Text/roles.tsv").read_text(encoding="utf-8-sig"))
        for kind, prefix in (("Job", "job."), ("ChefStyle", "style.")):
            body = re.search(rf"\benum {kind}\s*\{{([^}}]+)\}}", roster)[1]
            entries = [value.strip() for value in body.split(",") if value.strip()]
            keys = set()
            for i, entry in enumerate(entries):
                name, _, number = entry.partition("=")
                if number:
                    self.assertEqual(i, int(number), "the role name lookup expects consecutive IDs")
                keys.add(prefix + name.strip().lower())
            self.assertEqual(keys, {k for k in table if k.startswith(prefix)})

    def test_practice_menu_covers_each_course_in_shortcut_order(self):
        practice = ROOT / "extensions/Practice"
        rules = (practice / "TrainingRules.cs").read_text(encoding="utf-8")
        table = check_table((practice / "Text/practice.tsv").read_text(encoding="utf-8-sig"))
        body = re.search(r"\benum Course\s*\{([^}]+)\}", rules)[1]
        entries = [value.strip() for value in body.split(",") if value.strip()]
        keys = set()
        for i, entry in enumerate(entries, 1):
            name, _, number = entry.partition("=")
            if number:
                self.assertEqual(i, int(number), "practice shortcuts expect consecutive IDs starting at 1")
            keys.add("course." + name.strip().lower())
        self.assertEqual(keys, {k for k in table if k.startswith("course.")})

    def test_translations_can_reorder_values_and_have_optional_languages(self):
        data = "key\tEnglish\tChinese (Simplified)\tFrench\nx\t{0} in {1:F1}s\t{1:F1} 秒后{0}\t"
        self.assertEqual(check_table(data), {"x"})

    def test_missing_duplicate_or_damaged_messages_fail(self):
        header = "key\tEnglish\tChinese (Simplified)\n"
        for entry in ("", "x\t\t甲", "x\tReady\t", "x\tNow\t甲\nx\tEnd\t乙", "x\t{0}s\t秒",
                      "x\t{0}s\t{1}秒", "x\t{0}s\t{0秒", "x\tTime\textra\t秒"):
            with self.subTest(entry=entry), self.assertRaises(ValueError):
                check_table(header + entry)
        with self.assertRaises(ValueError):
            check_table("key\tEnglish\tEnglish\nx\tEnd\tEnd")
