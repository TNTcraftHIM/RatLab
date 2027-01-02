"""Check the standalone role cards with the same inputs as the offline guide."""
import json
from pathlib import Path
import re
from shutil import copytree
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from xml.etree import ElementTree

import brand
import budget
import build
import role_cards


def edited(case, changes):
    """Read the game sources with some lines replaced, each as (file, old, new)."""
    read = Path.read_text

    def changed(path, **kwargs):
        data = read(path, **kwargs)
        for file, old, new in changes:
            if path == role_cards.ADVANCED / file:
                case.assertIn(old, data)
                data = data.replace(old, new)
        return data

    return patch.object(Path, "read_text", changed)


class RoleCardTests(unittest.TestCase):
    def test_tarot_action_and_target_are_separate(self):
        words = role_cards.translations("tarot.tsv")
        self.assertEqual(words["tarot.ally-action"], ("替队友抽牌", "Draw for ally"))
        self.assertEqual(words["tarot.ally"], ("替{target}抽", "Draw for {target}"))

    def test_contact_distance_follows_the_gap_between_two_stock_rats(self):
        with edited(self, [("InteractionReach.cs", "ContactGap = .05f", "ContactGap = .08f")]):
            self.assertAlmostEqual(role_cards.rat_contact_distance(), .28)

    def test_built_cards_cover_both_languages_and_devices(self):
        with TemporaryDirectory() as out:
            build.build(out)
            page = (Path(out) / "RatLab-Roles.html").read_text(encoding="utf-8")
        version = ElementTree.parse(build.HERE.parent / "Directory.Build.props").findtext(".//Version")
        self.assertIn("Rat Lab v" + version.removeprefix("0.0."), page)
        self.assertNotRegex(page.replace(brand.favicon(), ""), r"<script|<link|\b(?:href|src)=(?!\"#)|url\((?!#)|@import|\{\d[:}]|__[A-Z]+__")
        duties, styles, names = role_cards.load_roster()
        roles = ["job." + job.lower() for job in duties] + ["job.none", "job.mole"]
        roles += ["style." + style.lower() for style in styles]
        lines, notes = role_cards.prompts(), role_cards.translations("settings.tsv")
        bound = role_cards.bindings(build.load("inputs"))
        rats = budget.draw_rules((role_cards.ADVANCED / "Rules/JobDraw.cs").read_text(encoding="utf-8"))["shepherd"][0]
        reach = role_cards.rat_contact_distance()
        cards = [ElementTree.fromstring(node) for node in re.findall(r"<article\b.*?</article>", page, re.S)]
        self.assertEqual([c.get("aria-labelledby") for c in cards], ["title-" + r.split(".")[1] for r in roles])
        for role, card in zip(roles, cards):
            self.assertEqual(tuple(s.text for s in card.findall("h2/span")), names[role])
            if role == "job.tarot":
                deck = role_cards.translations("tarot.tsv")
                faces = card.findall("details/ul/li")
                self.assertEqual(len(faces), 15)
                self.assertIn("天使无人可救", "".join(card.find("details").itertext()))
                names_in_game = re.findall(r"\b[A-Za-z]+\b", role_cards.source_value(
                    "Rules/TarotRules.cs", r"enum TarotCard : byte\s*\{([^}]+)\}"))
                self.assertEqual([key.split(".")[0] for key in deck if key.endswith(".name")],
                                 [name.lower() for name in names_in_game if name != "None"])
                details = "".join(card.find("details").itertext())
                self.assertIn("默认初抽概率为世界、教皇、死神和天使各 2%，愚者 4%，太阳和月亮各 6%，命运之轮正位 12%、逆位 10%，高塔和恶魔各 3%，倒吊人 8%，魔术师 16%，恋人和星星各 12%", details)
                self.assertIn("「老鼠 → 塔罗师」", details)
                self.assertIn("Rats → Tarot Reader", details)
                self.assertIn("0% 只禁直抽，100% 只抽该牌", details)
                self.assertIn("恋人无搭档时补抽", details)
                self.assertIn("other 14 faces with equal odds", details)
                self.assertEqual([tuple(t.text for t in face.findall("strong/span")) for face in faces],
                                 [pair for key, pair in deck.items() if key.endswith(".name")])
                self.assertIn("谁受影响、是谁抽的", details)
                self.assertNotRegex(details, r"幽灵抽一次|one ghost draw")
                ghost = "".join(card.findall("p[@class='tip']")[-1].itertext())
                self.assertRegex(ghost, r"首次死亡后.*立即按.*默认 2%.*愚者.*抽牌冷却.*再按.*复活或结算.*第二次死亡")
                self.assertIn("All other results are The Fool", ghost)
                self.assertIn("without using up a circle revival", ghost)
                self.assertRegex(ghost, r"first death.*immediately.*cooldown.*again.*round ends.*second death")
                self.assertIn("Only the paired rats", details)
                for key in ("gain", "give", "effect"):
                    zh, en = deck["lovers." + key]
                    self.assertIn(zh.format(10), details)
                    self.assertIn(en.format(10), details)
                self.assertIn("只显示平分结果", details)
                self.assertNotRegex(details, r"[+-]10 (点|Fullness)|(gained|lost) [+-]")
                shown = {face.find("strong/span").text: tuple(t.text for t in face.findall("span")) for face in faces}
                self.assertEqual(shown["太阳"], ("受牌鼠饱食度回满了", "The recipient filled up."))
                self.assertEqual(shown["星星"], ("受牌鼠到另一只鼠身旁现身了", "The recipient went to another rat in a flash."))
                self.assertEqual(shown["魔术师"], ("受牌鼠和另一只鼠交换了位置", "The recipient and another rat swapped places."))
                self.assertEqual(shown["天使"], ("被复活的队友复活了", "The teammate came back to life."))
                self.assertEqual(shown["愚者"], deck["fool.effect"])
            numbers = {} if role == "job.none" else budget.own_numbers(role.split(".")[1])
            for i, lang in enumerate(("zh", "en")):
                with self.subTest(role=role, language=lang):
                    def spoken(node):
                        return "".join(word for span in node.findall(f"span[@class='{lang}']") for word in span.itertext())

                    def filled(line):
                        return re.sub(r"\{(\w+)\}", lambda slot: "".join(bound[slot[1]][i]), line)

                    # The lines of the word tables come first and in full, with the keys and numbers filled in.
                    self.assertEqual(spoken(card.find("p[@class='action']")), filled(lines[role][i]))
                    pressed = card.find(f"p[@class='action']/span[@class='{lang}']/kbd/span")
                    first = {"job.none": ("Tab", "Tab"), "job.glider": ("空格", "Space"), "job.wisp": ("C", "C"), "job.wildcard": (None, None)}.get(
                        role, ("左 Shift", "Left Shift") if role.startswith("style.") else ("F", "F"))
                    self.assertEqual(pressed.text if pressed is not None else None, first[i])
                    tips = [spoken(node) for node in card.findall("p[@class='tip']")]
                    told = [table[key][i] for table, key in ((lines, role + ".tip"), (notes, role)) if key in table and key != "job.none.tip"]
                    self.assertEqual(tips[:len(told)], [filled(line) for line in told])
                    if role == "job.shaman":
                        full = " ".join(tips)
                        for phrase in (("机器厨师", "脱夹", "不治伤、不解毒", "决斗中的厨师"),
                                       ("robot", "stunned in traps", "doesn't heal injuries, cure poison", "chef in a duel"))[i]:
                            self.assertEqual(full.count(phrase), 1, full)
                    if role.startswith("style."):
                        self.assertEqual(spoken(card.find("p")), budget.own_words(role[6:])[role[6:] + ".card"][i])
                    remarks = "".join(tips[len(told):])
                    rows = {spoken(term): spoken(body) for term, body in zip(card.findall("dl/dt"), card.findall("dl/dd"))}
                    for words in (*tips, *rows, *rows.values()):
                        self.assertTrue(words.strip())
                        self.assertNotRegex(words, r"[{}]|\.\.|。。|，。| $")
                    caged, held, cooldown = ("进笼后", "Caged")[i], ("被抱时", "Held")[i], ("冷却", "Cooldown")[i]
                    if role.startswith("job."):
                        self.assertEqual(list(rows), [caged, held] + [cooldown] * ("cooldown" in numbers))
                    if "cooldown" in numbers:
                        self.assertEqual(rows[cooldown], f"{numbers['cooldown']:g}" + (" 秒", "s")[i])
                    # What follows is written for the cards. No word table says it.
                    for key, place, phrases in (
                            ("job.none", held, ("每次普通拉扯有 0.1%", "each ordinary tug has a 0.1% chance")),
                            ("job.none", caged, ("每满 5 秒试一次，每次成功率 0.05%", "0.05% chance every 5s")),
                            ("job.trickster", None, ("3 只左转、3 只右转", "3 rats turn left and 3 turn right")),
                            ("job.fighter", held, ("算普通拉扯", "ordinary tugs")), ("job.medium", held, ("不能离体", "can't leave")),
                            ("job.medium", None, ("法阵或被天使复活过", "circle or by The Angel")),
                            ("job.puppeteer", None, (f"高于 {numbers.get('cost', 0):g}%", f"over {numbers.get('cost', 0):g}%")),
                            ("job.puppeteer", None, ("脚边", "your feet")),
                            ("job.puppeteer", None, (f"两鼠中心相距不超过 {reach:g} 米", f"{reach:g} m apart")),
                            ("job.puppeteer", None, ("对准无遮挡的鼠身", "aim directly at a teammate or rat corpse")),
                            ("job.puppeteer", None, ("不会改选别的鼠", "without picking another rat")),
                            ("job.tarot", caged, ("仍可抽牌", "still draw")),
                            ("job.tarot", None, (f"两鼠中心相距不超过 {reach:g} 米", f"{reach:g} m apart")),
                            ("job.tarot", None, ("离得更远就给自己抽", "farther away, you draw for yourself")),
                            ("job.wildcard", caged, names["job.tarot"]),
                            ("job.mole", None, ("报点冷却默认 45 秒", "Ping cooldown starts at 45s")),
                            ("job.mole", None, ("饱食度至少 50%", "at least 50% Fullness")),
                            ("job.mole", None, ("立即扣 50 个百分点", "immediately costs 50 percentage points")),
                            ("job.mole", None, ("红眼持续时间和传送时限相同，默认 3 秒", "eyes stay red for the full teleport window, 3s by default")),
                            ("job.mole", None, ("进食只恢复饱食度，不缩短报点冷却", "Eating restores Fullness without shortening the cooldown")),
                            ("job.mole", None, ("看不到任务清单、进度和任务高亮", "task list, progress and highlights are hidden")),
                            ("job.mole", None, ("仍能看到公共消息和地图", "still see public messages and the map")),
                            ("job.mole", None, ("死亡和复活都不重置冷却", "Death and revival keep the timer running")),
                            ("job.mole", None, ("塔罗、换位和替身", "Cards, swaps and stand-ins")),
                            ("style.shepherd", ("策反时", "Recruiting")[i], ("换人后旧报点失效", "Replacing your Mole clears old pings")),
                            ("style.shepherd", ("传送时", "Teleport")[i], ("提示相同", "same prompt")),
                            ("style.gunslinger", ("决斗时", "In the duel")[i], ("落败眩晕 1.5 秒", "stuns you for 1.5s")),
                            ("style.scarecrow", ("折返时", "Returning")[i], ("只有仍被扣留的鼠", "only if the robot still holds it")),
                            ("style.gambler", ("选鼠时", "Selection")[i], ("双方都没在读条", "Neither player")),
                            ("style.exile", ("回场时", "On return")[i], ("回场提示", "return notice"))):
                        if key == role:
                            self.assertIn(phrases[i], rows[place] if place else remarks)
                    if role == "style.shepherd":
                        self.assertIn(f"至少 {rats} 只鼠" if lang == "zh" else f"at least {rats} rats", tips[1])
                    if role == "job.mole":
                        self.assertIn(f"{role_cards.mole_report_cost():g}%", spoken(card.find("p[@class='action']")))

    def test_every_role_shows_its_own_drawing(self):
        with TemporaryDirectory() as out:
            build.build(out)
            cards, guide = ((Path(out) / f"RatLab-{name}.html").read_text(encoding="utf-8") for name in ("Roles", "Guide"))
        duties, styles, names = role_cards.load_roster()
        drawn = ["job." + job.lower() for job in duties] + ["style." + style.lower() for style in styles] + ["job.mole"]
        for role in drawn + ["job.none"]:
            with self.subTest(role=role):
                short, mark = role.split(".")[1], brand.role_mark(role)
                self.assertEqual(cards.count(f'<symbol viewBox="0 0 128 128" id="{brand.role_id(role)}">'), 1)
                self.assertEqual(cards.count(mark), 2)
                self.assertIn(f'<label for="{short}">{mark}<span', cards)
                self.assertIn(f'<h2 id="title-{short}">{mark}<span', cards)
        ideas = json.loads(re.search(r'<script id="records" type="application/json">(.*?)</script>', guide, re.S)[1])["ideas"]
        self.assertEqual({idea["name"]: idea["icon"] for idea in ideas if "icon" in idea},
                         {names[role][0]: brand.role_mark(role) for role in drawn})
        self.assertEqual(sorted(re.findall(r'<symbol [^>]*id="([^"]+)"', guide)), sorted(map(brand.role_id, drawn)))

    def test_a_missing_or_surplus_drawing_stops_the_build(self):
        for name, change in (("job.scout.svg", Path.unlink), ("job.retired.svg", Path.touch)):
            with self.subTest(file=name), TemporaryDirectory() as folder:
                art = Path(copytree(brand.ROLE_ART, Path(folder) / "roles"))
                change(art / name)
                with patch.object(brand, "ROLE_ART", art), self.assertRaisesRegex((FileNotFoundError, ValueError), re.escape(name)):
                    build.build(Path(folder) / "out")

    def basics(self, changes=()):
        """Render the shared rules, optionally from edited game sources."""
        inputs = build.load("inputs")
        with edited(self, changes):
            body = role_cards.render_basics(inputs, role_cards.keycaps(inputs))
        root = ElementTree.fromstring(f"<section>{body}</section>")

        def copy(node, lang, device):
            if node.get("class") in ({"zh", "en"} - {lang}) | ({"key", "pad"} - {device}):
                return ""
            return (node.text or "") + "".join(copy(child, lang, device) + (child.tail or "") for child in node)

        return {(side.get("class"), lang, device): {
            copy(term, lang, device): copy(body, lang, device) for term, body in zip(side.findall("dl/dt"), side.findall("dl/dd"))
        } for side in root.findall("div") for lang in ("zh", "en") for device in ("key", "pad")}

    def test_basics_cover_shared_rules_in_both_languages_and_devices(self):
        rules = role_cards.translations("settings.tsv")
        pages = self.basics()
        rats, chefs = pages["rats", "zh", "key"], pages["chefs", "zh", "key"]
        self.assertEqual(list(rats), ["被抱时", "鼠夹", "受伤", "药夹中毒", "开笼", "进笼后", "碰运气钻缝", "法阵复活"])
        self.assertEqual(list(chefs), ["主技能冷却", "抱鼠", "放夹", "搬空笼", "毒饵警报", "下毒", "鼠夹抹药"])
        self.assertIn("连按两次 F 挣扎", rats["被抱时"])
        self.assertIn("格斗家能用技能挣脱，魔术师优先换位", rats["被抱时"])
        self.assertIn(rules["map.traps"][0], rats["鼠夹"])
        self.assertIn("空手按住 E 帮队友拆夹", rats["鼠夹"])
        self.assertIn("普通伤可站稳按住 Q 自疗。给队友治伤时对准它按住 E", rats["受伤"])
        self.assertIn("拆夹和治疗时，进绿区", rats["受伤"])
        self.assertEqual(rules["map.cage-check"][0], rats["开笼"])
        self.assertEqual(rats["进笼后"], rules["chef.cage-hunger"][0])
        self.assertIn("按 Q 点亮 5 支蜡烛，幽灵到法阵按 E 复活。全队共享 3 次", rats["法阵复活"])
        self.assertIn("开局 7～13 只鼠时，依次为 30、29、27、26、25、23、22 秒。更少按 7 只算，更多按 13 只算。", chefs["主技能冷却"])
        self.assertIn("隐行者、赌徒和内鬼另算。牧羊人策反无冷却", chefs["主技能冷却"])
        self.assertIn("长按 E。冷却 60 秒", chefs["搬空笼"])
        self.assertIn("长按 鼠标左键。快速下药 · " + rules["map.fast-poison"][0], chefs["下毒"])
        english, pad = pages["chefs", "en", "pad"], pages["rats", "zh", "pad"]
        self.assertIn("7–13 starting rats, the cooldowns are 30, 29, 27, 26, 25, 23, 22 seconds", english["Skill cooldown"])
        self.assertIn("Mole pings use a separate timer. Recruiting has no cooldown", english["Skill cooldown"])
        self.assertIn("Brawlers can use Escape. Magicians swap", pages["rats", "en", "pad"]["Held"])
        slip, squeeze = role_cards.translations("hud.tsv")["cage.slip"]
        self.assertEqual((slip, squeeze), ("碰运气钻缝", "Try your luck squeezing out"))
        for device, use in (("key", "E"), ("pad", "X / □")):
            zh, en = pages["rats", "zh", device], pages["rats", "en", device]
            self.assertIn("每次普通拉扯有 0.1% 的机会让厨师手滑", zh["被抱时"])
            self.assertIn("each ordinary tug has a 0.1% chance", en["Held"])
            self.assertIn(f"按住 {use}，每满 5 秒试一次，每次成功率 0.05%", zh[slip])
            self.assertIn(f"hold {use} for a 0.05% chance every 5s", en[squeeze])
            self.assertIn("中央读条显示第几次", zh[slip])
            self.assertIn("attempt number", en[squeeze])
        self.assertIn("Press B / ○ to place a trap", english["Placing traps"])
        self.assertIn("连按两次 方向键右", pad["被抱时"])
        self.assertIn("空手按住 X / □ 帮队友拆夹", pad["鼠夹"])
        self.assertIn("按住 Y / △ 自疗", pad["受伤"])
        self.assertIn("按 Y / △ 点亮", pad["法阵复活"])
        for page in pages.values():
            for line in (*page, *page.values()):
                self.assertTrue(line.strip())
                self.assertNotRegex(line, r"\{|\.\.|默认[开关]|Off by default|On by default")

    def test_poisoned_traps_need_a_teammate_before_the_deadline(self):
        pages = self.basics()
        for device, use, coat in (("key", "E", ("鼠标左键", "Left click")), ("pad", "X / □", ("Y / △", "Y / △"))):
            zh = pages["rats", "zh", device]["药夹中毒"]
            en = pages["rats", "en", device]["Trap poison"]
            self.assertIn("不能自己包扎", zh)
            self.assertIn(f"队友空手按住 {use} 治疗 4 秒", zh)
            self.assertIn("倒计时，默认 45 秒", zh)
            self.assertIn("暂停，再中毒不重置", zh)
            self.assertIn("倒计时归零前没治好就会死", zh)
            self.assertIn("can't heal yourself", en)
            self.assertIn(f"teammate must hold {use} for 4s", en)
            self.assertIn("45s timer", en)
            self.assertIn("pauses during Three Bowls, duels and exile trials", en)
            self.assertIn("won't reset it", en)
            self.assertIn("timer hits zero before you're cured, you die", en)
            for lang, label, key, color in (("zh", "鼠夹抹药", coat[0], "粉色"), ("en", "Poison traps", coat[1], "pink")):
                tip = pages["chefs", lang, device][label]
                self.assertIn(key, tip)
                self.assertIn(color, tip)
        changed = self.basics([("Rules/TrapPoison.cs", "DefaultSeconds = 45", "DefaultSeconds = 55"),
                               ("TrapSnare.cs", "TreatSeconds = 4f", "TreatSeconds = 5f")])
        self.assertIn("治疗 5 秒", changed["rats", "zh", "key"]["药夹中毒"])
        self.assertIn("55s timer", changed["rats", "en", "pad"]["Trap poison"])

    def test_basics_follow_the_source_defaults(self):
        option = '"Match", "{}", "{}"'
        off = option.format("Traps", "host.traps")
        on = option.format("PoisonAlarm", "host.poison-alarm")
        pages = self.basics([
            ("Settings/HostOptions.cs", off, off + ", false"), ("Settings/HostOptions.cs", on, on.removesuffix(", false")),
            ("Rules/Tuning.cs", "CageCd = 60", "CageCd = 45"),
            ("Rules/Tuning.cs", "ChefCd = 30", "ChefCd = 45")])
        stock = self.basics()
        note = "房主开启后生效。"
        for page, trap, alarm in ((stock, False, False), (pages, True, False)):
            for name in ("鼠夹", "受伤", "药夹中毒"):
                self.assertEqual(page["rats", "zh", "key"][name].startswith(note), trap)
            self.assertEqual(page["chefs", "zh", "key"]["鼠夹抹药"].startswith(note), trap)
            self.assertFalse(page["rats", "zh", "key"]["开笼"].startswith(note))
            self.assertEqual(page["chefs", "zh", "key"]["毒饵警报"].startswith(note), alarm)
        chefs = pages["chefs", "zh", "key"]
        self.assertIn("冷却 45 秒", chefs["搬空笼"])
        self.assertIn("45、43、41、39、37、35、33 秒", chefs["主技能冷却"])
        coating = option.format("PoisonTraps", "host.poison-traps")
        plain = self.basics([("Settings/HostOptions.cs", coating, coating + ", false")])
        self.assertTrue(plain["rats", "zh", "key"]["药夹中毒"].startswith(note))
        self.assertTrue(plain["chefs", "zh", "key"]["鼠夹抹药"].startswith(note))
        self.assertFalse(plain["rats", "zh", "key"]["受伤"].startswith(note))

    def test_new_defaults_and_input_labels_reach_the_cards(self):
        inputs = build.load("inputs")
        next(row for row in inputs if row["id"] == "Taunt")["detail"] = "G 或手柄方向键右。"
        next(row for row in inputs if row["id"] == "Interact_Use")["detail"] = "J 或手柄 X／□。"
        with edited(self, [(file, f'"{key}", initial: {old},', f'"{key}", initial: {new},') for file, key, old, new in (
                ("Chefs/Hunter.cs", "interval", 30, 23), ("Rats/TarotReader.cs", "cooldown", 30, 43),
                ("Chefs/Gambler.cs", "range", 6, 7), ("Chefs/Gambler.cs", "time", 6, 9), ("Chefs/Gambler.cs", "cooldown", 30, 49))]):
            page = role_cards.render_roles(inputs, role_cards.load_roster())
        cards = {short: page.split(f'<article aria-labelledby="title-{short}">')[1].split("</article>")[0]
                 for short in ("hunter", "tarot", "gambler", "medium")}
        for short, phrases in (("hunter", ("每 2.3 秒报一次", "every 2.3s")), ("tarot", (">43 秒<", ">43s<")),
                               ("gambler", ("圈灭时抽 7 米内一只鼠", "within 7 m", "9 秒内走近", "within 9s", ">49 秒<", ">49s<"))):
            for phrase in phrases:
                self.assertIn(phrase, cards[short])
        self.assertIn('<span class="key">G</span>', cards["medium"])
        self.assertNotIn('<span class="key">F</span>', page)
        self.assertEqual(cards["gambler"].count('<span class="key">J</span>'), 2)
        self.assertNotIn('<span class="key">E</span>', page)
