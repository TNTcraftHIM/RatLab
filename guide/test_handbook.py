"""Check the GitHub handbook against the word tables, the source defaults and its other language."""
import re
import unittest

import brand
import handbook
from build import board_words, furniture_titles, restaurant_maps
from role_cards import load_roster, translations

HAN = re.compile(r"[\u3000-\u303f\u4e00-\u9fff\uff00-\uffef]")
PARTS = {"joke", "does", "cost", "caught", "counter"}
# Ordinary words such as rat and chef stay free. Every other role name belongs to the word table.
PLAIN = ("job.none", "job.chef", "job.ghost", "style.none", "duty.")


def written_by_hand(path):
    return handbook.BLOCK.sub("", path.read_text(encoding="utf-8"))


class HandbookTests(unittest.TestCase):
    def setUp(self):
        duties, styles, self.names = load_roster()
        self.roles = ["job." + job.lower() for job in duties] + ["style." + style.lower() for style in styles] + ["job.mole"]
        self.words = translations("handbook.tsv", handbook.HERE)

    def test_pages_match_the_game(self):
        for path in handbook.PAGES:
            with self.subTest(page=path.name):
                self.assertEqual(path.read_text(encoding="utf-8"), handbook.render(path),
                                 "Run python -B guide/handbook.py and commit the pages")

    def test_escape_odds_and_messages_match_the_game(self):
        hud, events = translations("hud.tsv"), translations("events.tsv")
        for page, language in zip(handbook.PAGES[2:4], (handbook.EN, handbook.ZH)):
            with self.subTest(page=page.name):
                rat = page.read_text(encoding="utf-8").split('<a id="none"')[1].split('###')[0]
                self.assertIn("0.1%", rat)
                self.assertIn("0.05%", rat)
                self.assertIn("5s" if language == handbook.EN else "5 秒", rat)
                self.assertIn(hud["cage.slip"][language], rat)
                self.assertIn(hud["cage.slipping"][language].format(1), rat)
                for key in ("escape.self", "slip.self"):
                    self.assertIn(events[key][language], rat)
                self.assertIn("other rats and ghosts" if language == handbook.EN else "其他鼠和幽灵", rat)
                self.assertNotIn("You lost your grip!" if language == handbook.EN else "「手滑了！」", rat)

    def test_every_role_has_its_copy_icon_and_link(self):
        expected = {f"{role}.{part}" for role in [*self.roles, "job.none"] for part in PARTS}
        spare = [key for key in self.words if key not in expected and not re.fullmatch(r"(rats|chefs)\.\w+", key)]
        self.assertEqual(spare, [])
        for role in self.roles:
            self.assertTrue({role + ".joke", role + ".counter"} <= self.words.keys(), role)
            # The front page says what each role does before its joke. The Mole's one line already does.
            self.assertEqual(role + ".does" in self.words, role != "job.mole", role)
        brand.reject_spare_art([*self.roles, "job.none"])
        for path in handbook.PAGES[:4]:
            page = path.read_text(encoding="utf-8")
            for role in self.roles:
                with self.subTest(page=path.name, role=role):
                    # The front page shows each role in action. Only the Mole, who has no clip, keeps its icon there.
                    clip = path.name.startswith("README") and role != "job.mole"
                    self.assertEqual(page.count(f"/role/{role.split('.')[1]}.webp" if clip else f"/{role}.svg"), 1)
                    self.assertRegex(page, rf'(?:id="|roles[\w.-]*\.md#){role.split(".")[1]}"')

    def test_names_and_numbers_are_never_typed_by_hand(self):
        sources = {path.name: written_by_hand(path) for path in handbook.PAGES[:4]}
        sources["handbook.tsv"] = "\n".join(re.sub(r"\{[\w.-]+\}", "", line) for pair in self.words.values() for line in pair)
        self.assertNotRegex(sources["handbook.tsv"], r"\d")
        for key, (zh, en) in self.names.items():
            if key.startswith(PLAIN):
                continue
            for source, text in sources.items():
                with self.subTest(name=key, source=source):
                    self.assertNotIn(zh, text)
                    self.assertNotRegex(text, rf"\b{en}\b")

    def test_both_languages_have_the_same_parts(self):
        guide = [handbook.ROOT / f"docs/guide/README{suffix}.md" for suffix in ("", ".zh-CN")]
        for en, zh in [*zip(handbook.PAGES[::2], handbook.PAGES[1::2]), guide]:
            with self.subTest(page=en.name):
                pages = [path.read_text(encoding="utf-8") for path in (en, zh)]
                shapes = [[re.findall(pattern, page, re.M) for pattern in
                           (r"^#+(?= )", r"<!-- [\w-]+:start", r'<a id="\w+"', r"<tr>", r"^- ", r"^\d\. ")] for page in pages]
                self.assertEqual(*shapes)
                self.assertNotRegex(pages[0].replace("简体中文", ""), HAN)
                for page in pages:
                    self.assertNotRegex(page, r"\{[\w.]+\}|<(?:script|style|svg)|\sstyle=")
                    for image in re.findall(r"<img [^>]*>", page):
                        self.assertRegex(image, r'src="(?!\w+:|/)[^"]+" width="\d+" height="\d+" alt="[^"]+"')

    def test_the_map_guide_uses_the_menu_names_of_the_game(self):
        rooms = {word for pair in translations("rooms.tsv", handbook.ROOMS).values() for word in pair}
        rooms.update(board_words()["tab.maps"])
        for path in handbook.PAGES[4:]:
            text = written_by_hand(path)
            names = {part for bold in re.findall(r"\*\*(.+?)\*\*", text) for part in bold.split(" → ")} | set(re.findall("「(.+?)」", text))
            self.assertEqual(names - {"F8"} - rooms, set(), path.name)

    def test_only_selectable_maps_are_listed_in_the_pick_table(self):
        rooms = translations("rooms.tsv", handbook.ROOMS)
        manual, _ = restaurant_maps()
        examples = furniture_titles()
        for path, language in zip(handbook.PAGES[4:], (handbook.EN, handbook.ZH)):
            with self.subTest(page=path.name):
                page = path.read_text(encoding="utf-8")
                block = next(match[0] for match in handbook.BLOCK.finditer(page) if match[2] == "layouts")
                self.assertEqual(re.findall(r"^\| \*\*(.+?)\*\* \|", block, re.M),
                                 [rooms[key][language] for key in manual.values()])
                self.assertEqual(re.findall(r"^- \*\*(.+?)\*\* ·", block, re.M),
                                 [rooms[key][language] for key in examples.values()])
                self.assertIn("6 choices cover 15 layouts" if language == handbook.EN else "6 个选项共有 15 种布局", block)

    def test_map_guides_and_index_link_only_to_playable_restaurant_options(self):
        labels = translations("rooms.tsv", handbook.ROOMS)
        retired = (r"地图来源|自制地图|拼房地图|地图编辑器|原房重组|自己画|环线|双廊餐厅|房主自带图|"
                   r"Map source|Custom maps|Remix challenge|Ring route|draw your own|Host drawing|Practice\.room|room-editor\.html|MapLoader")
        for path, language in zip(handbook.PAGES[4:], (handbook.EN, handbook.ZH)):
            with self.subTest(page=path.name):
                page = path.read_text(encoding="utf-8")
                index = path.with_name(path.name.replace("maps", "README")).read_text(encoding="utf-8")
                self.assertIn(f"]({path.name})", index)
                self.assertNotRegex(page + index, re.compile(retired, re.I))
                self.assertEqual([part[2] for part in handbook.BLOCK.finditer(page)], ["layouts", "expansions"])
                for key in ("choose", "manual", "random-reorder", "expansion", "screen", "off", "no-screen"):
                    self.assertIn(labels["rooms." + key][language], page)


if __name__ == "__main__":
    unittest.main()
