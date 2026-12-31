"""One wordmark, one palette and one list of host defaults for every offline page."""
import re
from pathlib import Path
from urllib.parse import quote
from xml.etree import ElementTree

HERE = Path(__file__).resolve().parent
WORDMARK = HERE.parent / "release/wordmark.svg"
ICON = HERE.parent / "release/icon-small.svg"
ROLE_ART = HERE / "roles"
OPTIONS = HERE.parent / "src/RatLab.Advanced/Settings/HostOptions.cs"
SVG = "http://www.w3.org/2000/svg"


def inline(art):
    ElementTree.register_namespace("", SVG)
    return ElementTree.tostring(art, encoding="unicode").replace(f' xmlns="{SVG}"', "").strip()


def wordmark():
    mark = ElementTree.parse(WORDMARK).getroot()
    mark.attrib.update({"class": "logo", "role": "img", "aria-label": "Rat Lab"})
    return inline(mark)


def reject_spare_art(roles):
    """A missing drawing already fails to open in role_art. This catches what a renamed or removed role leaves behind."""
    spare = {path.name for path in ROLE_ART.iterdir()} - {role + ".svg" for role in roles}
    if spare:
        raise ValueError(f"No role card uses these files in guide/roles: {sorted(spare)}")


def role_id(role):
    return "icon-" + role.replace(".", "-")


def role_art(roles):
    """One hidden drawing per role. Names point to it with role_mark, so a page never carries a second copy."""
    drawings = []
    for role in roles:
        art = ElementTree.parse(ROLE_ART / f"{role}.svg").getroot()
        art.tag = f"{{{SVG}}}symbol"
        art.set("id", role_id(role))
        drawings.append(inline(art))
    return "<svg hidden>" + "".join(drawings) + "</svg>"


def role_mark(role):
    """The visible name next to it already says the role, so screen readers skip the picture."""
    return f'<svg class="role-icon" aria-hidden="true"><use href="#{role_id(role)}"/></svg>'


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
