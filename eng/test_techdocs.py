"""Keep technical docs aligned with live Tuning, Message wire kinds and Role API counts."""
from pathlib import Path
import re
import unittest

ROOT = Path(__file__).resolve().parents[1]
ADVANCED = ROOT / "src/RatLab.Advanced"
TUNING_CS = ADVANCED / "Rules/Tuning.cs"
MESSAGE_CS = ADVANCED / "Network/Message.cs"
WIRE_PS1 = ROOT / "tests/RatLab.LocalPair/Wire.ps1"
DOCS = ("docs/protocol.md", "docs/api.md", "docs/architecture.md", "docs/maintenance.md",
        "docs/compatibility.md", "tests/RatLab.RushTrio/README.md")

# Unambiguous Tuning fields retired in fd445c9f when every built-in role moved to RoleInfo/RoleNumber.
# Excludes identifiers still used outside Tuning (Acceleration, Scarecrow, Scout, Stamina, Spirit).
RETIRED_TUNING_FIELDS = (
    "ChefMidCd", "ChefLargeCd",
    "TricksterCd", "SixDecoyBoostSeconds", "SixDecoyTenths",
    "FighterCd", "FighterTugs", "FighterStunTenths",
    "GlideCost", "GlideDescentTenths", "WallCost", "GlideSpeed", "GlideSprint",
    "ScoutRest", "ScoutRecharge",
    "SpiritRest", "SpiritRecharge",
    "ThunderCd", "SwapCd", "SwapCost",
    "WarningTenths", "EchoTenths", "RecallWindupTenths",
    "PuppetCost", "PuppetDrainTenths", "PuppetCd",
    "HuntSeconds", "HuntSpeed", "HuntPressure", "HuntIntervalTenths", "HuntMarkerTenths",
    "CloakCd", "CloakEnterTenths", "CloakExitTenths", "CloakSlow", "CloakSpeed",
    "DuelSeconds", "DuelShots", "DuelStunTenths", "GunRecallCd",
    "ExileSeconds", "ExileMissCost", "ExileRingTenths", "ExileStayTenths",
    "WispOpacity",
    "MoleSwapTenths", "MoleFood", "MoleBoost",
    "ListenScanTenths", "ListenFollow", "ListenCastTenths", "ListenRootTenths", "ListenExtraCd",
    "PatrolSpeedTenths", "PatrolChaseTenths",
    "TarotCooldown",
    "GambleRange", "GambleSeconds", "GambleCooldown",
    "BreathSeconds", "BreathCd", "BreathWait", "BreathCharge", "HiddenUntil",
)

RETIRED_PATTERNS = (
    ("retired [Match] WatchTenths key", re.compile(r"\[Match\]\s*WatchTenths|\bWatchTenths\b")),
    ("retired [Chef] Gambler key", re.compile(r"\[Chef\]\s*Gambler\b")),
    ("retired skill.mole-swap key", re.compile(r"\bskill\.mole-swap\b")),
    ("retired Action wire message", re.compile(
        r"12\s*(?:·\s*)?`?Action`?|Session\.RequestAction|`Action`\s*只带|\[`Action`\]\(#|操作码\s*[05]|大于\s*5\s*的操作码"
    )),
    ("stale 73-byte Numbers size", re.compile(r"\b73\s*字节")),
    ("stale pre-migration Role API note", re.compile(
        r"自带职业还没搬到|源码里还没有代码接上\s*`?Session\.Inbox`?|现在还没有登记的职业|进阶职业仍由\s*Advanced\s*内部定义"
    )),
)


def live_tuning_fields():
    text = TUNING_CS.read_text(encoding="utf-8-sig")
    body = re.search(r"\bstruct Tuning\b[^{]*\{([^}]*)\}", text, re.S)[1]
    return re.findall(r"\bpublic byte (\w+);", body)


def live_messages():
    text = MESSAGE_CS.read_text(encoding="utf-8-sig")
    body = re.search(r"\benum Message\s*:\s*byte\s*\{([^}]*)\}", text, re.S)[1]
    body = re.sub(r"//[^\n]*", "", body)
    entries, value = [], 0
    for item in body.split(","):
        item = item.strip()
        if not item:
            continue
        name, _, number = item.partition("=")
        value = int(number.strip()) if number else value + 1
        entries.append((value, name.strip()))
    return entries


def live_role_number_counts():
    counts = {}
    for folder in ("Rats", "Chefs"):
        total = 0
        for path in sorted((ADVANCED / folder).glob("*.cs")):
            code = path.read_text(encoding="utf-8-sig")
            role_names = set(re.findall(r'\[BuiltInRole\]\s+internal static RoleInfo \w+ =>\s*new\("([a-z0-9-]+)"', code))
            for key, _ in re.findall(r'\bnew(?: RoleNumber)?\("([a-z0-9-]+)",\s*([^)]*)\)', code):
                if key not in role_names:
                    total += 1
        counts[folder] = total
    return counts


def wire_sizes_and_settings():
    text = WIRE_PS1.read_text(encoding="utf-8-sig")
    table = re.search(r"\$RatLabWire\s*=\s*\[ordered\]@\{([^}]*)\}", text)[1]
    sizes = {name: int(size) for name, size in re.findall(r"(\w+)\s*=\s*(\d+)", table)}
    settings = int(re.search(r"\$RatLabSettings\s*=\s*(\d+)", text)[1])
    return sizes, settings


def doc_problems(texts, messages=None):
    if messages is None:
        messages = live_messages()
    retired_word = re.compile(r"\b(" + "|".join(re.escape(name) for name in RETIRED_TUNING_FIELDS) + r")\b")
    shared = len(live_tuning_fields())
    total = shared + sum(live_role_number_counts().values())

    for doc, text in texts.items():
        for line_no, line in enumerate(text.splitlines(), 1):
            for match in retired_word.finditer(line):
                yield f"{doc}:{line_no}: retired Tuning field `{match[1]}`"
            for label, pattern in RETIRED_PATTERNS:
                if pattern.search(line):
                    yield f"{doc}:{line_no}: {label}"
            plain = line.replace("**", "").replace("[", "").replace("`", "")
            for count in re.findall(r"(\d+)\s*项(?:可调的)?(?:同步)?(?:技能)?参数", plain):
                if int(count) != total:
                    yield f"{doc}:{line_no}: expected {total} synced parameters, found {count}"
            for count in re.findall(r"(\d+)\s*(?:字节|个字段)的?\s*Tuning", plain):
                if int(count) != shared:
                    yield f"{doc}:{line_no}: expected {shared} bytes of Tuning, found {count}"

    protocol = texts.get("docs/protocol.md", "")
    # Extract the numbered Message table rows from docs/protocol.md (e.g. `| 房主到客机 | 1 `State` | ...`).
    table_rows = [
        (int(num), name)
        for num, name in re.findall(r"^\|\s*[^|\n]+\|\s*(\d+)\s+`([A-Za-z]+)`\s*\|", protocol, re.M)
    ]
    # One Paper ID has two different bodies. Keep both rows in place and reject other duplicates.
    expected = [row for row in messages for _ in range(2 if row[1] == "Paper" else 1)]
    if table_rows != expected:
        yield f"docs/protocol.md: message table {table_rows} does not match expected rows {expected}"


class TechnicalDocsTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.texts = {doc: (ROOT / doc).read_text(encoding="utf-8-sig") for doc in DOCS}
        cls.tuning = live_tuning_fields()
        cls.messages = live_messages()
        cls.role_counts = live_role_number_counts()

    def test_retired_list_disjoint_from_live_tuning(self):
        self.assertEqual(
            self.tuning,
            ["ChefCd", "CageCd"],
        )
        self.assertEqual(set(), set(RETIRED_TUNING_FIELDS) & set(self.tuning))

    def test_live_wire_and_parameter_totals_agree(self):
        sizes, settings_count = wire_sizes_and_settings()
        self.assertEqual(settings_count, len(self.tuning))
        self.assertEqual(sizes["Numbers"], 5 + len(self.tuning))
        self.assertEqual(sizes["Choice"], 6)
        self.assertEqual(self.role_counts["Rats"], 29)
        self.assertEqual(self.role_counts["Chefs"], 34)
        self.assertEqual(len(self.tuning) + self.role_counts["Rats"] + self.role_counts["Chefs"], 65)

    def test_technical_docs_have_no_retired_tuning_or_wire_references(self):
        self.assertEqual([], list(doc_problems(self.texts, self.messages)))

    def test_task_feature_width_and_packet_sizes(self):
        protocol = self.texts["docs/protocol.md"]
        flags = (ADVANCED / "Rules/Frame.cs").read_text(encoding="utf-8-sig")
        self.assertRegex(flags, r"\benum TaskFeatures\s*:\s*ushort\b")
        self.assertRegex(flags, r"\bPaper\s*=\s*256\b")
        rows = re.findall(r"^\| Features \| ([^|]+) \| (.*)$", protocol, re.M)
        self.assertEqual(len(rows), 2)
        for kind, details in rows:
            self.assertEqual(kind, "`ushort`")
            self.assertIn("Paper = 256", details)

        sizes, _ = wire_sizes_and_settings()
        packets = re.findall(r"^\| ([^|]+) \| \d+ `(State|Tasks|Paper)` \| [^|]*整条 (\d+) 字节", protocol, re.M)
        self.assertEqual([name for _, name, _ in packets], ["State", "Tasks", "Paper", "Paper"])
        self.assertTrue(packets[2][0].endswith("到房主"))
        self.assertTrue(packets[3][0].startswith("房主到"))
        self.assertEqual([int(size) for _, _, size in packets],
                         [sizes[key] for key in ("State", "Tasks", "Paper", "PaperEffect")])

    def test_guard_catches_stale_regressions(self):
        clean_table = "\n".join(line for line in self.texts["docs/protocol.md"].splitlines()
                                if re.match(r"^\| [^|]+ \| \d+ `\w+` \|", line))
        base = {"docs/protocol.md": clean_table, "docs/api.md": "", "docs/architecture.md": ""}
        self.assertEqual([], list(doc_problems(base, self.messages)))
        stale = len(self.tuning) + sum(self.role_counts.values()) + 1

        for doc, snippet, expected in (
            ("docs/api.md", "`[Skills] GunRecallCd`", "GunRecallCd"),
            ("docs/api.md", "`[Skills] ChefMidCd`", "ChefMidCd"),
            ("docs/api.md", "`[Match] WatchTenths`", "WatchTenths"),
            ("docs/api.md", f"共 {stale} 项技能参数", "synced parameters"),
            ("docs/protocol.md", f"共 **{stale} 项**可调的同步技能参数", "synced parameters"),
            ("docs/architecture.md", f"共 {stale} 项[同步参数](design.md)", "synced parameters"),
            ("docs/protocol.md", f"{len(self.tuning) + 1} 字节的 `Tuning`", "bytes of Tuning"),
            ("docs/protocol.md", "| 客机到房主 | 12 `Action` | 1 字节 |", "Action"),
            ("docs/protocol.md", "Numbers 固定 73 字节", "73-byte"),
            ("docs/architecture.md", "巡逻读取 `PatrolSpeedTenths`", "PatrolSpeedTenths"),
        ):
            with self.subTest(doc=doc, expected=expected):
                sample = {**base, doc: base[doc] + "\n" + snippet}
                errors = list(doc_problems(sample, self.messages))
                self.assertTrue(any(expected in err for err in errors), errors)

        for name in ("Refuse", "Paper"):
            row = next(line for line in clean_table.splitlines() if f"`{name}`" in line)
            for count in (0, 2):
                with self.subTest(message=name, copies=count):
                    changed = clean_table.replace(row, "\n".join([row] * count))
                    errors = list(doc_problems({**base, "docs/protocol.md": changed}, self.messages))
                    self.assertTrue(any("message table" in err for err in errors), errors)


if __name__ == "__main__":
    unittest.main()
