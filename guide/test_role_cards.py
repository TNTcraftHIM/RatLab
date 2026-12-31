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
import build
import role_cards


class RoleCardTests(unittest.TestCase):
    def test_tarot_action_and_target_are_separate(self):
        words = role_cards.translations("tarot.tsv")
        self.assertEqual(words["tarot.ally-action"], ("替队友抽牌", "Draw for ally"))
        self.assertEqual(words["tarot.ally"], ("目标 · {target}", "Target · {target}"))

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
                self.assertIn("职业与任务 → 老鼠职业 → 塔罗师 → 抽牌概率", details)
                self.assertIn("Roles & Tasks → Rat roles → Tarot Reader → Draw chances", details)
                self.assertIn("0% 只禁直抽，100% 只抽该牌", details)
                self.assertIn("恋人无搭档时补抽", details)
                self.assertIn("other 14 faces with equal odds", details)
                self.assertEqual([tuple(t.text for t in face.findall("strong/span")) for face in faces],
                                 [pair for key, pair in deck.items() if key.endswith(".name")])
                self.assertIn("谁给谁抽牌", details)
                self.assertIn("幽灵抽一次", details)
                ghost = "".join(card.findall("p[@class='tip']")[-1].itertext())
                self.assertIn("默认 2%", ghost)
                self.assertIn("All other results are The Fool", ghost)
                self.assertIn("without using up a circle revival", ghost)
                self.assertIn("Only the paired rats", details)
                for key in ("gain", "give", "equal"):
                    zh, en = deck["lovers." + key]
                    self.assertIn(zh.format("小麦", 10), details)
                    self.assertIn(en.format("Pip", 10), details)
                self.assertIn("只显示平分结果", details)
                self.assertNotRegex(details, r"(小麦|Pip) [+-]10|[+-]10 (点|Fullness)")
                effects = []
                for key, pair in deck.items():
                    if not key.endswith(".effect"):
                        continue
                    first = ("被复活的队友", "The teammate") if key == "angel.effect" else ("受牌鼠", "The recipient")
                    other = ("另一只鼠", "another rat")
                    effects.append(tuple(line.format(a, b) for line, a, b in zip(pair, first, other)))
                self.assertEqual([tuple(t.text for t in face.findall("span")) for face in faces], effects)
            for lang in ("zh", "en"):
                with self.subTest(role=role, language=lang):
                    en = lang == "en"
                    sprint = ("Left Shift" if en else "左 Shift", "RT / R2")
                    taunt = ("F", "D-pad Right" if en else "方向键右")
                    use = ("E", "X / □")
                    prone = ("C", "L3")
                    action = {
                        "job.none": [("Tab", "Select / View"), use],
                        "job.glider": [("Space" if en else "空格", "A / ×"), sprint],
                        "job.wisp": [prone], "job.wildcard": [], "style.cloak": [sprint, use],
                    }.get(role, [sprint if role.startswith("style.") else taunt])

                    def keys(line):
                        return [tuple(s.text for s in k) for k in card.findall(
                            f"p[@class='{line}']/span[@class='{lang}']/kbd")]

                    def paragraph(line):
                        spans = card.findall(f"p[@class='{line}']/span[@class='{lang}']")
                        return "".join(word for span in spans for word in span.itertext())

                    action_text, tip = paragraph("action"), paragraph("tip")
                    self.assertEqual(keys("action"), action)
                    self.assertNotIn("Off by default" if en else "默认关闭", action_text)
                    if role in ("job.trickster", "job.puppeteer"):
                        if role == "job.trickster":
                            self.assertIn("under a bowl" if en else "同款假碗", action_text)
                            self.assertIn("copies vanish" if en else "假碗消失", tip)
                        else:
                            self.assertIn("wear an item" if en else "披上瞄准的物品", action_text)
                            for part in (("blocks interactions", "still interact", "your feet", "chef gets that item", "2s boost")
                                         if en else ("披物时不能互动", "仍能互动", "脚边", "原物交给厨师", "加速 2 秒")):
                                self.assertIn(part, tip)
                    if role.startswith("job."):
                        headings = [s.text for s in card.findall(f"dl/dt/span[@class='{lang}']")]
                        self.assertEqual(headings, ["Caged", "Held"] if en else ["进笼后", "被抱时"])
                        caged = card.find(f"dl/dd/span[@class='{lang}']").text
                        if role == "job.fighter":
                            held = "".join(card.findall(f"dl/dd/span[@class='{lang}']")[1].itertext())
                            self.assertIn("twice per tug" if en else "每两次拉扯一次", held)
                            self.assertIn("8 taps (4 pairs)" if en else "8 次有效按键（4 组）", held)
                        if role == "job.medium":
                            self.assertEqual(keys("tip"), [taunt, taunt])
                            for phrase in (("first death", "another rat's corpse", "circle revival", "second death", "resets your cage count")
                                           if en else ("首次死亡", "另一只鼠的尸体", "法阵复活", "第二次死亡", "送笼次数清零")):
                                self.assertIn(phrase, tip)
                        if role == "job.tarot":
                            self.assertIn("still draw" if en else "仍可抽牌", caged)
                            self.assertIn("Tower reveals" if en else "高塔会暴露位置", tip)
                            self.assertNotIn("the Mole" if en else "内鬼", tip)
                        if role == "job.wildcard":
                            self.assertIn(names["job.tarot"][int(en)], caged)
                        if role == "job.mole":
                            self.assertIn("Death clears the cooldown" if en else "死亡会清空报点冷却", tip)
                            self.assertIn("Cards, swaps and stand-ins" if en else "塔罗、换位和替身", tip)
                    if role == "style.shepherd":
                        notice = "".join(s.text or "" for s in card.findall(f"dl/dd/span[@class='{lang}']"))
                        self.assertIn("inherits the ping cooldown" if en else "报点冷却由新人继承", notice)
                        self.assertIn("at least 3 starting rats" if en else "开局至少 3 只鼠", notice)
                        self.assertIn("empty-handed" if en else "空手", action_text)
                        self.assertEqual(keys("tip"), [sprint])
                        self.assertRegex(tip, r"gun or item.*leave the rat" if en else r"可带枪和物品.*不能带鼠")
                        self.assertNotIn("empty-handed" if en else "空手", tip)
                    if role == "style.gunslinger":
                        self.assertEqual(keys("tip"), [("Left click" if en else "鼠标左键", "Y / △")])
                        self.assertRegex(tip, r"drop the gun.*1\.5s" if en else r"掉枪.*眩晕 1\.5 秒")
                    if role == "style.scarecrow":
                        self.assertEqual(keys("tip"), [use, sprint])
                        note = "".join(s.text or "" for s in card.findall(f"dl/dd/span[@class='{lang}']"))
                        self.assertIn("only if the robot still holds it" if en else "只有仍被扣留的鼠", note)
                    if role == "style.hunter":
                        self.assertEqual(keys("tip"), [use])
                    if role == "style.gambler":
                        self.assertEqual(keys("tip"), [use, use])
                        self.assertIn("Neither player" if en else "双方都没在读条", action_text)
                        self.assertIn("within 2s" if en else "2 秒内再按", tip)
                        self.assertIn("within 6s" if en else "6 秒内走近", tip)
                        self.assertNotIn("A, S, D" if en else "A、S、D", tip)
                    if role == "style.exile":
                        notice = card.find(f"dl/dd/span[@class='{lang}']").text
                        self.assertIn("return notice" if en else "回场提示", notice)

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
        read = Path.read_text

        def changed(path, **kwargs):
            data = read(path, **kwargs)
            for file, old, new in changes:
                if path == role_cards.ADVANCED / file:
                    self.assertIn(old, data)
                    data = data.replace(old, new)
            return data

        inputs = build.load("inputs")
        with patch.object(Path, "read_text", changed):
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
        self.assertEqual(list(rats), ["被抱时", "鼠夹", "受伤", "开笼", "进笼后", "法阵复活"])
        self.assertEqual(list(chefs), ["主技能冷却", "抱鼠", "放夹", "屏息", "搬空笼", "毒饵警报", "下毒"])
        self.assertIn("连按两次 F 挣扎", rats["被抱时"])
        self.assertIn("格斗家还能挣脱，魔术师优先换位", rats["被抱时"])
        self.assertIn(rules["map.traps"][0], rats["鼠夹"])
        self.assertIn("空手按住 E 帮队友拆夹", rats["鼠夹"])
        self.assertIn("先放下物品。站稳按住 Q 自疗，对准伤鼠按住 E 治疗", rats["受伤"])
        self.assertIn("拆夹和治疗时，进绿区", rats["受伤"])
        self.assertEqual(rules["map.cage-check"][0], rats["开笼"])
        self.assertEqual(rats["进笼后"], rules["chef.cage-hunger"][0])
        self.assertIn("按 Q 点亮 5 支蜡烛，幽灵到法阵按 E 复活。全队共享 3 次", rats["法阵复活"])
        self.assertIn("开局 7～13 只鼠时，依次为 30、29、27、26、25、23、22 秒。更少按 7 只算，更多按 13 只算。", chefs["主技能冷却"])
        self.assertIn("隐行者和赌徒另算。牧羊人策反无冷却，内鬼报点按开局鼠数计时", chefs["主技能冷却"])
        self.assertIn("空手趴下 0.6 秒隐藏心跳。按 C 趴下，每次 5 秒，冷却 20 秒", chefs["屏息"])
        self.assertIn("长按 E。冷却 60 秒", chefs["搬空笼"])
        self.assertIn("长按 鼠标左键。快速下药 · " + rules["map.fast-poison"][0], chefs["下毒"])
        english, pad = pages["chefs", "en", "pad"], pages["rats", "zh", "pad"]
        self.assertIn("7–13 starting rats, the cooldowns are 30, 29, 27, 26, 25, 23, 22 seconds", english["Skill cooldown"])
        self.assertIn("Mole pings. Recruiting has no cooldown", english["Skill cooldown"])
        self.assertIn("Brawlers can also break free. Magicians swap", pages["rats", "en", "pad"]["Held"])
        self.assertIn("Press L3 to go prone. Lasts 5s with a 20s cooldown.", english["Hold breath"])
        self.assertIn("Press B / ○ to place a trap", english["Placing traps"])
        self.assertIn("连按两次 方向键右", pad["被抱时"])
        self.assertIn("空手按住 X / □ 帮队友拆夹", pad["鼠夹"])
        self.assertIn("按住 Y / △ 自疗", pad["受伤"])
        self.assertIn("按 Y / △ 点亮", pad["法阵复活"])
        for page in pages.values():
            for line in (*page, *page.values()):
                self.assertTrue(line.strip())
                self.assertNotRegex(line, r"\{|默认[开关]|Off by default|On by default")

    def test_basics_follow_the_source_defaults(self):
        option = '"Match", "{}", "{}"'
        off = option.format("Traps", "host.traps")
        on = option.format("PoisonAlarm", "host.poison-alarm")
        pages = self.basics([
            ("Settings/HostOptions.cs", off, off + ", false"), ("Settings/HostOptions.cs", on, on.removesuffix(", false")),
            ("Rules/Tuning.cs", "BreathSeconds = 5", "BreathSeconds = 7"), ("Rules/Tuning.cs", "CageCd = 60", "CageCd = 45"),
            ("Rules/ChefCooldown.cs", "MidRats = 10", "MidRats = 9")])
        stock = self.basics()
        note = "房主开启后生效。"
        for page, trap, alarm in ((stock, False, False), (pages, True, False)):
            for name in ("鼠夹", "受伤"):
                self.assertEqual(page["rats", "zh", "key"][name].startswith(note), trap)
            self.assertFalse(page["rats", "zh", "key"]["开笼"].startswith(note))
            self.assertEqual(page["chefs", "zh", "key"]["毒饵警报"].startswith(note), alarm)
        chefs = pages["chefs", "zh", "key"]
        self.assertIn("每次 7 秒", chefs["屏息"])
        self.assertIn("冷却 45 秒", chefs["搬空笼"])
        self.assertIn("30、28、26、25、24、23、22 秒", chefs["主技能冷却"])

    def test_new_defaults_and_input_labels_reach_the_cards(self):
        read = Path.read_text

        def changed(path, **kwargs):
            data = read(path, **kwargs)
            if path == role_cards.ADVANCED / "Rules/Tuning.cs":
                data = re.sub(r"HuntIntervalTenths = \d+", "HuntIntervalTenths = 23", data)
                data = re.sub(r"TarotCooldown = \d+", "TarotCooldown = 43", data)
                data = re.sub(r"GambleRange = \d+", "GambleRange = 7", data)
                data = re.sub(r"GambleSeconds = \d+", "GambleSeconds = 9", data)
                data = re.sub(r"GambleCooldown = \d+", "GambleCooldown = 49", data)
            if path == role_cards.ADVANCED / "Rules/GambleRules.cs":
                data = re.sub(r"ChaseSeconds = [.\d]+", "ChaseSeconds = 1.7", data)
            return data

        inputs = build.load("inputs")
        next(row for row in inputs if row["id"] == "Taunt")["detail"] = "G 或手柄方向键右。"
        next(row for row in inputs if row["id"] == "Interact_Use")["detail"] = "J 或手柄 X／□。"
        with patch.object(Path, "read_text", changed):
            page = role_cards.render_roles(inputs, role_cards.load_roster())
        self.assertIn("2.3 秒后和 4.6 秒后", page)
        self.assertIn("in 2.3s and in 4.6s", page)
        for phrase in ("随机拉一只 7 米内的鼠", "random rat within 7 m", "9 秒内走近", "within 9s",
                       "1.7 秒内再按", "within 1.7s to grab",
                       "冷却 43 秒", "Cooldown lasts 43s", "冷却 49 秒", "Cooldown lasts 49s"):
            self.assertIn(phrase, page)
        self.assertIn('<span class="key">G</span>', page)
        self.assertNotIn('<span class="key">F</span>', page)
        medium = page.split('<article aria-labelledby="title-medium">')[1].split("</article>")[0]
        revival = medium.rsplit('<p class="tip">', 1)[1]
        self.assertEqual(revival.count('<span class="key">G</span>'), 2)
        gambler = page.split('<article aria-labelledby="title-gambler">')[1].split("</article>")[0]
        self.assertEqual(gambler.count('<span class="key">J</span>'), 4)
        self.assertNotIn('<span class="key">E</span>', gambler)
