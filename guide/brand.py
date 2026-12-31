"""One wordmark, one palette and one list of host defaults for every offline page."""
import re
from pathlib import Path
from urllib.parse import quote
from xml.etree import ElementTree

HERE = Path(__file__).resolve().parent
WORDMARK = HERE.parent / "release/wordmark.svg"
ICON = HERE.parent / "release/icon-small.svg"
OPTIONS = HERE.parent / "src/RatLab.Advanced/Settings/HostOptions.cs"
SVG = "http://www.w3.org/2000/svg"


def wordmark():
    ElementTree.register_namespace("", SVG)
    mark = ElementTree.parse(WORDMARK).getroot()
    mark.attrib.update({"class": "logo", "role": "img", "aria-label": "Rat Lab"})
    return ElementTree.tostring(mark, encoding="unicode").replace(f' xmlns="{SVG}"', "").strip()


def favicon():
    """The tab icon travels inside the page, so it also shows when the file is opened from disk."""
    return f'<link rel="icon" href="data:image/svg+xml,{quote(ICON.read_text(encoding="utf-8").strip(), safe=" =:/,()")}">'


def palette():
    return (HERE / "brand.css").read_text(encoding="utf-8").rstrip()


def theme(page):
    for token, value in (("__BRAND__", palette()), ("__LOGO__", wordmark()), ("__ICON__", favicon())):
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
