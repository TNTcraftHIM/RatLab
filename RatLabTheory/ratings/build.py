"""用 v25 r9 估分和模板生成离线职业评分页。"""
import argparse
import json
from collections import Counter
from pathlib import Path


ROOT = Path(__file__).resolve().parent
SLOT = "__RATINGS__"
AXES = ("regular", "clutch", "fun", "timing")


def assemble():
    data = json.loads((ROOT / "职业评分.json").read_text(encoding="utf-8"))
    roles = data["roles"]
    groups = Counter(r["side"] for r in roles)
    if data["version"] != "v25 r9" or groups != {"rat": 9, "chef": 5, "mole": 1}:
        raise ValueError("请核对 v25 r9 的版本与身份分组")
    if len({r["id"] for r in roles}) != len(roles) or sum(len(r["skills"]) for r in roles) != 43:
        raise ValueError("职业编号重复或技能数不符")
    if data["trials"].keys() != {"exile", "foreman", "duel"}:
        raise ValueError("请核对单机试招菜单")
    samples = [data["idea"], *data["trials"].values()]
    for sample in samples:
        if sample.keys() != data["idea"].keys() or sample["reasons"].keys() != set(AXES):
            raise ValueError("试招样例须沿用幽影鼠的字段和四项理由")
    rows = [*roles, *samples]
    for role in roles:
        skills = role["skills"]
        if not skills or len({s["name"] for s in skills}) != len(skills):
            raise ValueError(f'{role["name"]} 的技能缺失或重名')
        rows.extend(skills)
    for row in rows:
        for axis in AXES:
            if type(row.get(axis)) is not int or not 1 <= row[axis] <= 5:
                raise ValueError(f'{row.get("name", "新点子")} 的 {axis} 须为 1～5 的整数')

    template = (ROOT / "ratings.html.in").read_text(encoding="utf-8")
    if template.count(SLOT) != 1 or f"const data = {SLOT};" not in template:
        raise ValueError("模板须保留唯一的评分插入点")
    inline = json.dumps(data, ensure_ascii=False, separators=(",", ":")).replace("<", r"\u003c")
    return template.replace(SLOT, inline).encode("utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=ROOT / ".artifacts", help="成品目录")
    parser.add_argument("--check", action="store_true", help="只核对成品，不写文件")
    args = parser.parse_args()
    target = args.out / "职业评分.html"
    page = assemble()
    if not args.check:
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(page)
    if not target.is_file() or target.read_bytes() != page:
        raise SystemExit(f"{target} 缺失或与当前基线、模板不符")
    print(target)
