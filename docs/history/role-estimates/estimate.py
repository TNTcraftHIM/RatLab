"""从五份 AI 推演复算职业估分，生成离线网页和汇总表。"""

import argparse
import csv
import json
import sys
from decimal import Decimal, ROUND_HALF_UP
from pathlib import Path
from statistics import median


HERE = Path(__file__).resolve().parent
FIELDS = "L M P A D C fun lowL lowM highL highM".split()
ROOMS = {"3": ("lowL", "lowM"), "7": ("L", "M"), "15": ("highL", "highM")}


def score(axes):
    # 先算 10W，避免二进制浮点数影响半分位的舍入。公式允许负分。
    local, macro, p, a, d, c = axes
    weight = 10 * local + 8 * macro + p + a + 2 * d + 2 * c
    points = Decimal(104 - weight) * Decimal("1.25")
    return float(points.quantize(Decimal("0.1"), rounding=ROUND_HALF_UP))


def estimate(votes):
    center = {k: median(v[k] for v in votes) for k in FIELDS}
    ratings = {}
    for size, pair in ROOMS.items():
        keys = (*pair, "P", "A", "D", "C")
        axes = [center[k] for k in keys]
        total = score(axes)
        spread = [total] + [score([v[k] for k in keys]) for v in votes]
        ratings[size] = {
            "score": total, "min": min(spread), "max": max(spread),
            "team": score([axes[1], axes[0], *axes[2:]]), "axes": axes,
        }
    return {"ratings": ratings, "fun": center["fun"]}


def read_votes(stream, ids):
    groups = {key: {} for key in ids}
    if len(groups) != len(ids) or not groups:
        raise ValueError("roles.json 的职业编号重复或列表为空")
    rows = csv.DictReader(stream)
    if rows.fieldnames != ["reviewer", "id", *FIELDS]:
        raise ValueError("votes.csv 表头与评分字段不一致")
    for row in rows:
        key, reviewer = row["id"], row["reviewer"]
        if key not in groups or not reviewer or reviewer in groups[key]:
            raise ValueError(f"votes.csv 第 {rows.line_num} 行职业或推演编号无效或重复")
        if None in row or any(row[k] not in {"1", "2", "3", "4", "5"} for k in FIELDS):
            raise ValueError(f"votes.csv 第 {rows.line_num} 行各项须为 1 至 5 的整数")
        groups[key][reviewer] = {k: int(row[k]) for k in FIELDS}
    reviewers = set(groups[ids[0]])
    for key, votes in groups.items():
        if len(votes) != 5 or votes.keys() != reviewers:
            raise ValueError(f"{key} 的评分须来自同一组五份推演")
    return groups


def build(folder):
    roles = json.loads((folder / "roles.json").read_text(encoding="utf-8-sig"))
    with (folder / "votes.csv").open(encoding="utf-8-sig", newline="") as stream:
        groups = read_votes(stream, [role["id"] for role in roles])
    for role in roles:
        role.update(estimate(groups[role["id"]].values()))
    return {"roles": roles}


def summary(stream, roles):
    writer = csv.writer(stream, lineterminator="\n")
    writer.writerow([
        "职业", "职责", "3 鼠估分", "7 鼠估分", "15 鼠估分", "复玩 / 5",
        "7 鼠 L 单次交锋", "7 鼠 M 全局影响", "P 同伴依赖", "A 地形依赖", "D 操作难度", "C 判断难度",
        "3 鼠 L", "3 鼠 M", "15 鼠 L", "15 鼠 M",
        *(f"{size} 鼠{label}" for size in ROOMS for label in ("分歧下限", "分歧上限", "互换 L、M 权重")),
        "理由", "风险",
    ])
    for role in roles:
        ratings = role["ratings"]
        writer.writerow([
            role["name"], role["duty"], *(ratings[n]["score"] for n in ROOMS), role["fun"],
            *ratings["7"]["axes"], *ratings["3"]["axes"][:2], *ratings["15"]["axes"][:2],
            *(ratings[n][k] for n in ROOMS for k in ("min", "max", "team")),
            role["why"], role["risk"],
        ])


def render(template, data):
    if template.count("__RATINGS__") != 1:
        raise ValueError("report.html.in 需要且只能有一个 __RATINGS__")
    payload = json.dumps(data, ensure_ascii=False, separators=(",", ":")).replace("<", r"\u003c")
    return template.replace("__RATINGS__", payload)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--out", type=Path, default=HERE, help="输出目录，默认与脚本同目录")
    parser.add_argument("--json", action="store_true", help="只向标准输出写入 JSON")
    args = parser.parse_args()
    data = build(HERE)
    if args.json:
        sys.stdout.reconfigure(encoding="utf-8")
        print(json.dumps(data, ensure_ascii=False))
        return
    html = render((HERE / "report.html.in").read_text(encoding="utf-8"), data)
    args.out.mkdir(parents=True, exist_ok=True)
    with (args.out / "report.html").open("w", encoding="utf-8", newline="") as stream:
        stream.write(html)
    with (args.out / "summary.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        summary(stream, data["roles"])


if __name__ == "__main__":
    main()
