"""用同一模板构建 v25 r9 存档和 v28 今晚职业评分。"""
import argparse
import json
import re
from collections import Counter
from copy import deepcopy
from pathlib import Path


ROOT = Path(__file__).resolve().parent
SLOT = "__RATINGS__"
AXES = {"regular": "平时贡献", "clutch": "关键一手", "fun": "节目效果", "timing": "时机难度"}
ADDED = {"scout": {"警觉"}, "hunter": {"分析脚印"}, "wisp": {"淡影"},
         "gunslinger": {"开局配枪", "发起决斗", "决斗射击"}}
VARIANTS = re.compile(r"<!--v25-->(.*?)<!--v28-->(.*?)<!--end-->", re.S)


def validate(data, current):
    roles = data["roles"]
    groups = Counter(r["side"] for r in roles)
    version, rats, chefs, count = ("v28", 10, 6, 49) if current else ("v25 r9", 9, 5, 43)
    if data["version"] != version or groups != {"rat": rats, "chef": chefs, "mole": 1}:
        raise ValueError(f"请核对 {version} 的版本与身份分组")
    if len({r["id"] for r in roles}) != len(roles) or sum(len(r["skills"]) for r in roles) != count:
        raise ValueError("职业编号重复或技能数不符")
    trials = {"exile", "duel"} if current else {"exile", "foreman", "duel"}
    if data["trials"].keys() != trials:
        raise ValueError("请核对试招样例菜单")
    samples = [data["idea"], *data["trials"].values()]
    for sample in samples:
        if sample.keys() != data["idea"].keys() or sample["reasons"].keys() != set(AXES):
            raise ValueError("试招样例须沿用幽影鼠的字段和四项理由")
    rows = [*roles, *samples]
    for role in roles:
        skills = role["skills"]
        if not skills or len({s["name"] for s in skills}) != len(skills):
            raise ValueError(f'{role["name"]} 的技能缺失或重名')
        if not all(role.get(k) for k in ("id", "name", "duty", "action", "why", "risk", "setting",
                                         "adjust", "signal", "basis")) or not all(s.get("note") for s in skills):
            raise ValueError(f'{role["name"]} 缺少评分依据')
        rows.extend(skills)
    for row in rows:
        for axis in AXES:
            if type(row.get(axis)) is not int or not 1 <= row[axis] <= 5:
                raise ValueError(f'{row.get("name", "新点子")} 的 {axis} 须为 1～5 的整数')


def score_delta(old, new, name):
    if not old:
        return ""
    scores = [f"{label} {old[k]}→{new[k]}" for k, label in AXES.items() if old[k] != new[k]]
    return name + "的" + "、".join(scores) + "。" if scores else ""


def tonight(base):
    # 按职业 ID 和技能名继承原表。没变的职业、技能、分项不在补充表里再抄一遍。
    changes = json.loads((ROOT / "v28.json").read_text(encoding="utf-8"))
    samples = changes.pop("trials")
    previous = {r["id"]: r for r in base["roles"]}
    if changes.keys() - previous.keys() != {"wisp", "gunslinger"}:
        raise ValueError("请核对新增职业或旧职业的 ID")
    roster = list(previous)
    roster.insert(roster.index("shaman"), "wisp")
    roster.insert(roster.index("mole"), "gunslinger")
    data = deepcopy(base)
    data.update(version="v28", roles=[])
    for key in roster:
        original = previous.get(key, {})
        patch = changes.get(key, {})
        original_skills = {s["name"]: s for s in original.get("skills", [])}
        edits = patch.get("skills", {})
        if edits.keys() - original_skills.keys() != ADDED.get(key, set()):
            raise ValueError(f"{key} 的新增技能或技能名不符")
        role = {**original, **patch, "id": key, "skills": []}
        delta = score_delta(original, role, "职业")
        names = list(original_skills | edits)
        if key == "hunter":
            names.remove("分析脚印")
            names.insert(1, "分析脚印")
        for name in names:
            old = original_skills.get(name, {})
            skill = {**old, **edits.get(name, {}), "name": name}
            role["skills"].append(skill)
            delta += score_delta(old, skill, name)
        if delta:
            if not role.get("change"):
                raise ValueError(f"{key} 缺少改分理由")
            role["change"] += "　" + delta
        data["roles"].append(role)
    data["idea"]["change"] = data["idea"]["change"].replace("v27", "v28")
    data["trials"] = {key: data["trials"][key] for key in samples}
    for key, patch in samples.items():
        sample = data["trials"][key]
        sample["reasons"].update(patch.pop("reasons", {}))
        sample.update(patch)
    return data


def assemble(data, current):
    template = (ROOT / "ratings.html.in").read_text(encoding="utf-8")
    template = VARIANTS.sub(lambda m: m[2 if current else 1], template)
    template = template.replace("__PAGE_TITLE__", "今晚职业评分" if current else "职业体感")
    if template.count(SLOT) != 1 or f"const data = {SLOT};" not in template:
        raise ValueError("模板须保留唯一的评分插入点")
    inline = json.dumps(data, ensure_ascii=False, separators=(",", ":")).replace("<", r"\u003c")
    return template.replace(SLOT, inline).encode("utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=ROOT / ".artifacts", help="成品目录")
    parser.add_argument("--edition", choices=("v25", "v28"), help="只生成或核对指定版本")
    parser.add_argument("--check", action="store_true", help="只核对成品，不写文件")
    args = parser.parse_args()
    base = json.loads((ROOT / "职业评分.json").read_text(encoding="utf-8"))
    validate(base, False)
    files = {}
    if args.edition != "v28":
        files["职业评分.html"] = assemble(base, False)
        files["职业评分.json"] = (ROOT / "职业评分.json").read_bytes()
    if args.edition != "v25":
        data = tonight(base)
        validate(data, True)
        files["今晚职业评分.html"] = assemble(data, True)
        files["今晚职业评分.json"] = (json.dumps(data, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    if not args.check:
        args.out.mkdir(parents=True, exist_ok=True)
    for name, content in files.items():
        target = args.out / name
        if not args.check and (not target.is_file() or target.read_bytes() != content):
            target.write_bytes(content)
        if not target.is_file() or target.read_bytes() != content:
            raise SystemExit(f"{target} 缺失或与当前基线、模板不符")
        print(target)
