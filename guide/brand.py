"""One wordmark, one palette and one list of host defaults for every offline page."""
import re
from pathlib import Path
from xml.etree import ElementTree

HERE = Path(__file__).resolve().parent
ICON = HERE.parent / "release/icon.svg"
OPTIONS = HERE.parent / "src/RatLab.Advanced/Settings/HostOptions.cs"
SVG = "http://www.w3.org/2000/svg"
# The six letters inside the 512 px icon, without the empty margin around them.
LETTERS = "22 100 470 308"


def wordmark():
    """Lift the letters off the release icon. Their dark details need the same navy behind them."""
    ElementTree.register_namespace("", SVG)
    icon = ElementTree.parse(ICON).getroot()
    icon.remove(icon.find(f"{{{SVG}}}rect"))
    icon.attrib.clear()
    icon.attrib.update({"class": "logo", "viewBox": LETTERS, "role": "img", "aria-label": "Rat Lab"})
    return ElementTree.tostring(icon, encoding="unicode").replace(f' xmlns="{SVG}"', "")


def palette():
    return (HERE / "brand.css").read_text(encoding="utf-8").rstrip()


def theme(page):
    for token, value in (("__BRAND__", palette()), ("__LOGO__", wordmark())):
        if page.count(token) != 1:
            raise ValueError(f"Expected one {token} in the page")
        page = page.replace(token, value)
    return page


def switch_defaults():
    """Starting state of each host switch, so the pages never keep their own copy."""
    rows = re.findall(r'new Option\(config, "\w+", "(\w+)"([^;]*)\);', OPTIONS.read_text(encoding="utf-8"))
    if not rows:
        raise ValueError("Missing host switches")
    return {key: not re.search(r"(?:, |initial: )false\b", rest) for key, rest in rows}
