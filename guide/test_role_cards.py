"""Check the standalone role cards with the same inputs as the offline guide."""
from pathlib import Path
import re
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch
from xml.etree import ElementTree

import build
import role_cards


class RoleCardTests(unittest.TestCase):
    def test_built_cards_cover_both_languages_and_devices(self):
        with TemporaryDirectory() as out:
            build.build(out)
            page = (Path(out) / "RatLab-Roles.html").read_text(encoding="utf-8")
        version = ElementTree.parse(build.HERE.parent / "Directory.Build.props").findtext(".//Version")
        self.assertIn("Rat Lab v" + version.removeprefix("0.0."), page)
        self.assertNotRegex(page, r"<script|<link|\b(?:href|src)=|url\(|@import|\{\d[:}]|__[A-Z]+__")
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
                self.assertEqual(len(faces), 8)
                self.assertEqual([tuple(t.text for t in face.findall("strong/span")) for face in faces],
                                 [pair for key, pair in deck.items() if key.endswith(".name")])
                self.assertEqual([tuple(t.text for t in face.findall("span")) for face in faces],
                                 [pair for key, pair in deck.items() if key.endswith(".effect")])
            for lang in ("zh", "en"):
                with self.subTest(role=role, language=lang):
                    en = lang == "en"
                    sprint = ("Left Shift" if en else "左 Shift", "RT / R2")
                    taunt = ("F", "D-pad Right" if en else "方向键右")
                    use = ("E", "X / □")
                    action = {
                        "job.none": [("Tab", "Select / View"), use],
                        "job.glider": [("Space" if en else "空格", "A / ×"), sprint],
                        "job.wisp": [sprint], "job.wildcard": [], "style.cloak": [sprint, use],
                    }.get(role, [sprint if role.startswith("style.") else taunt])

                    def keys(line):
                        return [tuple(s.text for s in k) for k in card.findall(
                            f"p[@class='{line}']/span[@class='{lang}']/kbd")]

                    self.assertEqual(keys("action"), action)
                    action_text = "".join(card.find(f"p[@class='action']/span[@class='{lang}']").itertext())
                    self.assertEqual(("Off by default" if en else "默认关闭") in action_text,
                                     role in {"job.packer", "style.doorman"})
                    if role.startswith("job."):
                        headings = [s.text for s in card.findall(f"dl/dt/span[@class='{lang}']")]
                        self.assertEqual(headings, ["Caged", "Held"] if en else ["进笼后", "被抱时"])
                    if role == "style.gunslinger":
                        self.assertEqual(keys("tip"), [("Left click" if en else "鼠标左键", "Y / △")])
                    if role == "style.hunter":
                        self.assertEqual(keys("tip"), [use])

    def test_new_defaults_and_input_labels_reach_the_cards(self):
        read = Path.read_text

        def changed(path, **kwargs):
            data = read(path, **kwargs)
            if path == role_cards.ADVANCED / "Rules/Tuning.cs":
                data = re.sub(r"HuntIntervalTenths = \d+", "HuntIntervalTenths = 23", data)
                data = re.sub(r"PackSeconds = \d+", "PackSeconds = 9", data)
                data = re.sub(r"PackCooldown = \d+", "PackCooldown = 41", data)
                data = re.sub(r"CurtainWindow = \d+", "CurtainWindow = 13", data)
                data = re.sub(r"CurtainSeconds = \d+", "CurtainSeconds = 4", data)
                data = re.sub(r"CurtainCooldown = \d+", "CurtainCooldown = 47", data)
                data = re.sub(r"TarotCooldown = \d+", "TarotCooldown = 43", data)
                data = re.sub(r"GambleRange = \d+", "GambleRange = 7", data)
                data = re.sub(r"GambleSeconds = \d+", "GambleSeconds = 9", data)
                data = re.sub(r"GambleCooldown = \d+", "GambleCooldown = 49", data)
            return data

        inputs = build.load("inputs")
        next(row for row in inputs if row["id"] == "Taunt")["detail"] = "G 或手柄方向键右。"
        card = (build.HERE / "card.html").read_text(encoding="utf-8")
        with patch.object(Path, "read_text", changed):
            page = role_cards.render_roles(card, inputs, role_cards.load_roster())
        self.assertIn("2.3 秒后和 4.6 秒后", page)
        self.assertIn("in 2.3s and in 4.6s", page)
        for phrase in ("随机拉一只 7 米内的鼠", "random rat within 7 m", "9 秒内三选一", "in 9s",
                       "冷却 43 秒", "Cooldown lasts 43s", "冷却 49 秒", "Cooldown lasts 49s"):
            self.assertIn(phrase, page)
        for phrase in ("9 秒内，所有鼠叼的这些物品", "For 9s, the chef sees identical parcels", "冷却 41 秒", "Cooldown lasts 41s",
                       "13 秒内首人通过后，门口空着才封门 4 秒", "First crossing within 13s seals a clear doorway for 4s",
                       "挂上即冷却 47 秒", "Hanging starts a 47s cooldown"):
            self.assertIn(phrase, page)
        self.assertIn('<span class="key">G</span>', page)
        self.assertNotIn('<span class="key">F</span>', page)
