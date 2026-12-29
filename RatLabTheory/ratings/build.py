"""从独立版本数据生成离线评分页，历史版本保留原来的入口和存储键。"""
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
VARIANTS = re.compile(r"<!--v\d+-->.*?<!--end-->", re.S)
MARKER = re.compile(r"<!--(v\d+)-->")
V39_ADDED = {"puppeteer": {"脱身加速"}, "gunslinger": {"召回手枪"},
             "exile": {"回场报点"}, "shepherd": {"报点传送"}}
V39_REMOVED = {"shepherd": {"与内鬼换位"}}
EDITIONS = {
    "v25": ("v25 r9", "职业评分", "职业体感", 9, 5, 43),
    "v28": ("v28", "今晚职业评分", "今晚职业评分", 10, 6, 49),
    "v31": ("v31", "v31职业评分", "职业评分", 10, 7, 53),
    "v39": ("v39", "v39职业评分", "职业评分", 10, 7, 56),
}


def validate(data, edition):
    roles = data["roles"]
    groups = Counter(r["side"] for r in roles)
    version, _, _, rats, chefs, count = EDITIONS[edition]
    if data["version"] != version or groups != {"rat": rats, "chef": chefs, "mole": 1}:
        raise ValueError(f"请核对 {version} 的版本与身份分组")
    if len({r["id"] for r in roles}) != len(roles) or sum(len(r["skills"]) for r in roles) != count:
        raise ValueError("职业编号重复或技能数不符")
    trials = {"exile", "duel"} if edition != "v25" else {"exile", "foreman", "duel"}
    if data["trials"].keys() != trials:
        raise ValueError("请核对试招样例菜单")
    samples = [data["idea"], *data["trials"].values()]
    for sample in samples:
        if sample.keys() != data["idea"].keys() or sample["reasons"].keys() != set(AXES):
            raise ValueError("试招样例须沿用幽影鼠的字段和四项理由")
        if edition == "v39":
            if sample["risk"] not in {"unknown", "stuck", "late", "same", "party", "cooldown", "fair"}:
                raise ValueError("试招的风险选项不在菜单中")
            for key in ("change", "scene", "alternative", "cost", "setting", "stop"):
                if not sample[key].strip() or len(sample[key]) > (80 if key == "change" else 100):
                    raise ValueError(f"请核对试招字段 {key} 的内容与长度")
            if any(not reason.strip() or len(reason) > 80 for reason in sample["reasons"].values()):
                raise ValueError("试招的四项理由须各用 1～80 字")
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


def archive_v28(base):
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


def archive_v31(previous):
    data = json.loads((ROOT / "v31.json").read_text(encoding="utf-8"))
    before = {r["id"]: r for r in previous["roles"]}
    if {r["id"] for r in data["roles"]} != before.keys() | {"exile"}:
        raise ValueError("v31 身份清单与 v28 和新增放逐者不符")
    for role in data["roles"]:
        old = before.get(role["id"])
        if not old:
            continue
        skills = {s["name"]: s for s in old["skills"]}
        changes = score_delta(old, role, "职业")
        for skill in role["skills"]:
            name = skill["name"]
            former = skill.pop("previous", name)
            changes += score_delta(skills.pop(former, None), skill, name)
        if skills:
            raise ValueError(f'{role["name"]} 缺少旧招式的对应项 {list(skills)}')
        if changes:
            if not role.get("change"):
                raise ValueError(f'{role["name"]} 缺少改分依据')
            role["change"] += "　" + changes
    return data


def compare_v39(data, previous):
    """只比较同一身份的同一招。换了用途的动作按退场和新增分列。"""
    before = {r["id"]: r for r in previous["roles"]}
    if {r["id"] for r in data["roles"]} != before.keys():
        raise ValueError("v39 须逐一核对 v31 的全部身份")
    for role in data["roles"]:
        old = before[role["id"]]
        if role.keys() != old.keys() or any(old[k] != role[k] for k in ("side", "duty", "name")):
            raise ValueError(f'{old["name"]} 的身份或职责不符')
        skills = {s["name"]: s for s in old["skills"]}
        delta = score_delta(old, role, "职业")
        actions = []
        added = set()
        for skill in role["skills"]:
            name = skill["name"]
            former = skill.pop("previous", name)
            original = skills.pop(former, None)
            if not original:
                if name != former:
                    raise ValueError(f'{role["name"]} 的旧招式 {former} 无法对应')
                added.add(name)
                actions.append(f"新增「{name}」")
            else:
                if name != former:
                    actions.append(f"「{former}」改名为「{name}」")
                delta += score_delta(original, skill, name)
        if added != V39_ADDED.get(role["id"], set()) or skills.keys() != V39_REMOVED.get(role["id"], set()):
            raise ValueError(f'{role["name"]} 的新增或停用招式与 v31 对照不符')
        actions.extend(f"停用「{name}」" for name in skills)
        if (actions or delta) and not role["change"].strip():
            raise ValueError(f'{role["name"]} 的招式或评分有变，请补上依据')
        if actions:
            role["change"] += "　" + "，".join(actions) + "。"
        if delta:
            role["scoreDelta"] = delta
    return data


def assemble(data, edition):
    template = (ROOT / "ratings.html.in").read_text(encoding="utf-8")
    # 每段只写有变动的版本。沿用最近的前版，最早标记之前留空。
    versions = list(EDITIONS)

    def select(match):
        values = MARKER.split(match[0].removesuffix("<!--end-->"))
        tags = values[1::2]
        if tags != [v for v in versions if v in tags]:
            raise ValueError(f"模板版本标记错误 {tags}")
        choices = dict(zip(tags, values[2::2]))
        return next((choices[v] for v in reversed(versions[:versions.index(edition) + 1]) if v in choices), "")

    template = VARIANTS.sub(select, template)
    if MARKER.search(template) or "<!--end-->" in template:
        raise ValueError("模板版本标记不完整")
    template = template.replace("__PAGE_TITLE__", EDITIONS[edition][2])
    if template.count(SLOT) != 1 or f"const data = {SLOT};" not in template:
        raise ValueError("模板须保留唯一的评分插入点")
    inline = json.dumps(data, ensure_ascii=False, separators=(",", ":")).replace("<", r"\u003c")
    return template.replace(SLOT, inline).encode("utf-8")


def build(only=None):
    data = json.loads((ROOT / "职业评分.json").read_text(encoding="utf-8"))
    files = {}
    for edition, (_, name, *_) in EDITIONS.items():
        if edition == "v28":
            data = archive_v28(data)
        elif edition == "v31":
            data = archive_v31(data)
        if edition == "v39":
            current = json.loads((ROOT / "v39.json").read_text(encoding="utf-8"))
            validate(current, edition)
            data = compare_v39(current, data)
        else:
            validate(data, edition)
        if not only or only == edition:
            files[name + ".html"] = assemble(data, edition)
            files[name + ".json"] = ((ROOT / "职业评分.json").read_bytes() if edition == "v25"
                                    else (json.dumps(data, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
        if only == edition:
            break
    return files


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=ROOT / ".artifacts", help="成品目录")
    parser.add_argument("--edition", choices=EDITIONS, help="只生成或核对指定版本")
    parser.add_argument("--check", action="store_true", help="只核对成品，不写文件")
    args = parser.parse_args()
    files = build(args.edition)
    if not args.check:
        args.out.mkdir(parents=True, exist_ok=True)
    for name, content in files.items():
        target = args.out / name
        if not args.check and (not target.is_file() or target.read_bytes() != content):
            target.write_bytes(content)
        if not target.is_file() or target.read_bytes() != content:
            raise SystemExit(f"{target} 缺失或与当前基线、模板不符")
        print(target)
