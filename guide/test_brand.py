"""Keep every offline page on the same wordmark, palette and source-led defaults."""
from pathlib import Path
import re
from tempfile import TemporaryDirectory
import unittest
from xml.etree import ElementTree

import brand
import build

EDITOR = build.ROOMS / "Editor/room-editor.html"
HEX = re.compile(r"#[0-9a-fA-F]{3,8}\b(?=[\s;,)\"'])")


def luminance(colour):
    channels = (int(colour[i:i + 2], 16) / 255 for i in (1, 3, 5))
    linear = [c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in channels]
    return sum(weight * c for weight, c in zip((.2126, .7152, .0722), linear))


def shapes(root):
    """Every drawn shape in order, without the placement that differs between layouts."""
    return [(node.tag, {k: v for k, v in node.items() if k != "transform"})
            for node in root.iter() if node.tag.rpartition("}")[2] in ("path", "circle", "ellipse")]


class BrandTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        with TemporaryDirectory() as out:
            build.build(out)
            cls.pages = {name: (Path(out) / f"RatLab-{name}.html").read_text(encoding="utf-8")
                         for name in ("Guide", "Roles", "Balance")}
        cls.pages["Editor"] = EDITOR.read_text(encoding="utf-8")
        cls.tokens = dict(re.findall(r"--([a-z]+): (#[0-9a-f]{6});", brand.palette()))

    def test_every_page_carries_the_same_theme_and_wordmark(self):
        for name, page in self.pages.items():
            with self.subTest(page=name):
                self.assertEqual(page.count(brand.palette()), 1, "Copy guide/brand.css into this page again")
                self.assertEqual(page.count(brand.wordmark()), 1, "Copy the wordmark from brand.wordmark() again")
                self.assertEqual(page.count('<header class="site">'), 1)

    def test_cover_banner_and_page_header_share_the_release_wordmark(self):
        source = ElementTree.parse(brand.WORDMARK).getroot()
        self.assertEqual(source.find(f"{{{brand.SVG}}}rect").get("fill"), self.tokens["navy"])
        letters = shapes(source)
        colours = {node.get("fill") for node in source.iter()} - {None}
        self.assertEqual(colours, {self.tokens[name] for name in ("navy", "cream", "gold", "mint", "coral")})
        header = shapes(ElementTree.fromstring(brand.wordmark()))
        self.assertEqual([shape for _, shape in header], [shape for _, shape in letters])
        for name in ("cover.svg", "banner.svg"):
            # The letters are drawn last, on top of their own shadow.
            art = shapes(ElementTree.parse(brand.WORDMARK.with_name(name)).getroot())
            self.assertEqual(art[-len(letters):], letters, f"Copy the letters from wordmark.svg into {name} again")

    def test_pages_add_no_colours_of_their_own(self):
        for file in ("template.html", "style.css", "app.js", "role-cards.html.in", "balance.html"):
            self.assertEqual(HEX.findall((brand.HERE / file).read_text(encoding="utf-8")), [], file)
        page = self.pages["Editor"].replace(brand.palette(), "").replace(brand.wordmark(), "")
        rooms = re.search(r"const colors = (\[[^]]+\]);", page)[1]
        layers = re.search(r"const tmjColors = (\[[^]]+\]);", page)[1]
        # Eight room tints and the layer colours written into a Tiled file tell areas apart.
        extra = page.replace(rooms, "").replace(layers, "").replace('backgroundcolor:"#faf7ef"', "")
        self.assertEqual(HEX.findall(extra), [])

    def test_text_colours_stay_readable(self):
        def ratio(a, b):
            light, dark = sorted((luminance(self.tokens[a]), luminance(self.tokens[b])), reverse=True)
            return (light + .05) / (dark + .05)

        for text, grounds in (("navy", ("paper", "white", "cream", "gold", "mint", "coral")),
                              ("soft", ("paper", "white", "cream")), ("teal", ("paper", "white", "cream")),
                              ("red", ("paper", "white", "cream")), ("cream", ("navy",)), ("gold", ("navy",))):
            for ground in grounds:
                with self.subTest(text=text, ground=ground):
                    self.assertGreaterEqual(ratio(text, ground), 4.5)

    def test_pages_need_no_network(self):
        for name, page in self.pages.items():
            with self.subTest(page=name):
                self.assertNotRegex(page, r"""<link\b|<img\b|\bsrc=|@import|@font-face|url\((?!#)|\bfetch\(|XMLHttpRequest""")

    def test_guide_reads_each_switch_default_from_the_option_list(self):
        source = brand.OPTIONS.read_text(encoding="utf-8")
        defaults = brand.switch_defaults()
        self.assertEqual(sorted(defaults), sorted(re.findall(r'new Option\(config, "\w+", "(\w+)"', source)))
        template = (brand.HERE / "template.html").read_text(encoding="utf-8")
        named = re.findall(r"<code>(\w+)</code> ([^<，。]+?)默认__DEFAULT_(\w+)__", template)
        self.assertGreater(len(named), 10)
        for key, label, token in named:
            self.assertEqual(key, token, label)
            state = "开" if defaults[key] else "关"
            self.assertIn(f"<code>{key}</code> {label}默认{state}", self.pages["Guide"])
        self.assertNotRegex(self.pages["Guide"], r"__[A-Z]+_\w*__")


if __name__ == "__main__":
    unittest.main()
