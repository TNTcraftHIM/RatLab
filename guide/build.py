"""Build one offline guide from the catalog, no network access or Python dependencies."""
import json
from collections import Counter
from pathlib import Path
from xml.etree import ElementTree
from budget import render_budget

HERE = Path(__file__).resolve().parent
OUT = HERE.parent / ".artifacts" / "guide"
SECTIONS = {
    "actions": "场景交互", "items": "可拿物品", "goals": "任务与规则",
    "inputs": "输入与能力", "controls": "界面控件", "network": "联网预制体",
}


def load(name):
    return json.loads((HERE / "data" / (name + ".json")).read_text(encoding="utf-8"))


def build():
    rows = []
    for key, section in SECTIONS.items():
        entries = load(key)
        for row in entries:
            if not all(row.get(k) for k in ("name", "id", "kind", "roles", "detail", "source")):
                raise ValueError(f"Missing fields in {key}: {row}")
            rows.append(dict(row, group=section))
    actions = load("actions")
    if len({r["id"] for r in actions}) != len(actions):
        raise ValueError("Duplicate interactable class")
    ideas = load("ideas")
    jobs = [idea["job"] for idea in ideas if "job" in idea]
    if Counter(job["group"] for job in jobs) != {"先锋": 2, "游侠": 3, "支援": 3}:
        raise ValueError("Expected eight rat jobs across three teams")
    if sum(bool(idea.get("chefStyle")) for idea in ideas) != 3:
        raise ValueError("Expected three chef styles")
    for idea in ideas:
        if idea["status"] not in {"进阶", "QoL", "原版可试"}:
            raise ValueError(f"Unknown status in {idea['name']}")
        if not any(idea["query"] in " ".join(row.values()) for row in rows if row["group"] != "联网预制体"):
            raise ValueError(f"No catalog match for {idea['name']}")
    data = json.dumps({"rows": rows, "ideas": ideas}, ensure_ascii=False, separators=(",", ":"))
    html = (HERE / "template.html").read_text(encoding="utf-8")
    html = html.replace("__STYLE__", (HERE / "style.css").read_text(encoding="utf-8"))
    html = html.replace("__SCRIPT__", (HERE / "app.js").read_text(encoding="utf-8"))
    html = html.replace("__DATA__", data.replace("<", r"\u003c"))
    balance = render_budget(load("abilities"), ideas)
    card = (HERE / "card.html").read_text(encoding="utf-8")
    version = ElementTree.parse(HERE.parent / "Directory.Build.props").findtext(".//Version").removeprefix("0.0.")
    OUT.mkdir(exist_ok=True, parents=True)
    for name, page in (("Guide", html), ("Card", card), ("Balance", balance)):
        if "__VERSION__" not in page:
            raise ValueError(f"Missing version placeholder in {name}")
        (OUT / f"RatLab-{name}.html").write_text(page.replace("__VERSION__", version), encoding="utf-8", newline="\n")
    print(f"Validated {len(rows)} records and {len(ideas)} rules and ideas.")


if __name__ == "__main__":
    build()
