"""只读 balance-trials.csv 副本。每对只换一项，差值为改动减基线。"""
import argparse
import csv
import re
from collections import Counter, defaultdict
from decimal import Decimal
from statistics import median

FACTORS = "支援 厨师流派 先锋 游侠 组队方式 地图布局编号".split()
METRICS = "首项任务秒 成功抱鼠次数 禁抓区间并集秒 最长连续禁抓秒".split()
CONDITIONS = "版本 玩家组 房规 笼位 厨师代号 鼠数 主要假设 观察终点 观察窗".split() + FACTORS
ARMS = ("基线", "改动")


def value(raw, metric, line):
    if raw in ("", "缺失", "观察中断", "未完成", "不适用"):
        return raw or "缺失"
    if re.fullmatch(r"[0-9]+(?:\.[0-9]+)?", raw):
        x = Decimal(raw)
        if (metric != "首项任务秒" or x > 0) and (not metric.endswith("次数") or x == int(x)):
            return x
    raise ValueError(f"第 {line} 行的{metric}无效")


def read_pairs(stream, metric):
    rows = csv.DictReader(stream, strict=True)
    names = rows.fieldnames or []
    required = {*CONDITIONS, "配对编号", "基线或改动", "局序", metric}
    if len(names) != len(set(names)) or not required.issubset(names):
        raise ValueError("表头重复或缺列，请使用 balance-trials.csv 副本")
    pairs = defaultdict(dict)
    for row in rows:
        n = rows.line_num
        if None in row or None in row.values():
            raise ValueError(f"第 {n} 行列数与表头不符")
        r = {k: s.strip() for k, s in row.items()}
        key, arm = r["配对编号"], r["基线或改动"]
        if not key or arm not in ARMS or arm in pairs[key]:
            raise ValueError(f"第 {n} 行配对编号或分组无效，或重复录入同一组")
        if r["局序"] not in ("1", "2") or r["观察终点"] != metric:
            raise ValueError(f"第 {n} 行局序应为 1 或 2，观察终点应为{metric}")
        if missing := [k for k in CONDITIONS if not r[k]]:
            raise ValueError(f"第 {n} 行缺少 " + "、".join(missing))
        pairs[key][arm] = r, value(r[metric], metric, n)
    return pairs


def compare(stream, factor, metric):
    pairs = read_pairs(stream, metric)
    if not pairs:
        return ["无样本，不估计影响"]
    fixed = [k for k in CONDITIONS if k != factor]
    groups = defaultdict(list)
    lines = []
    for key, arms in pairs.items():
        if len(arms) != 2:
            missing = next(k for k in ARMS if k not in arms)
            lines.append(f"{key} 缺{missing}局")
            continue
        (a, x), (b, y) = (arms[k] for k in ARMS)
        drift = [k for k in fixed if a[k] != b[k]]
        if drift or a[factor] == b[factor]:
            raise ValueError(f"{key} 固定条件改变或未形成对照，检查 " + "、".join(drift or [factor]))
        if a["局序"] == b["局序"]:
            raise ValueError(f"{key} 局序重复")
        order = "AB" if a["局序"] == "1" else "BA"
        group = tuple(a[k] for k in fixed) + (a[factor], b[factor], order)
        delta = y - x if isinstance(x, Decimal) and isinstance(y, Decimal) else None
        states = "/".join("有值" if isinstance(z, Decimal) else z for z in (x, y))
        diff = f"差 {delta:+f}" if delta is not None else "不作差"
        groups[group].append((delta, states, f"{key} {order} 基线 {x} 改动 {y} {diff}"))

    incomplete = sum(len(arms) < 2 for arms in pairs.values())
    lines.append(f"共 {len(pairs)} 对，缺局 {incomplete} 对。{metric}按改动减基线计算")
    for group, data in groups.items():
        *conditions, base, change, order = group
        lines.append(f"\n{factor} {base} → {change} | {order} | " + " | ".join(conditions))
        lines.extend(row for _, _, row in data)
        values = [d for d, _, _ in data if d is not None]
        counts = Counter(s for _, s, _ in data)
        lines.append("，".join(f"{s} {n} 对" for s, n in counts.items()))
        if values:
            lines.append(f"可作差 {len(values)}/{len(data)} 对，中位差 {median(values):+f}，"
                         f"负 {sum(d < 0 for d in values)}，零 {values.count(0)}，正 {sum(d > 0 for d in values)}")
        else:
            lines.append("无可作差的对照")
    return lines


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("csv", help="UTF-8 对照表副本")
    cli.add_argument("--factor", choices=FACTORS, required=True, help="唯一变化列")
    cli.add_argument("--metric", choices=METRICS, required=True, help="观察终点的列名")
    args = cli.parse_args()
    try:
        with open(args.csv, encoding="utf-8-sig", newline="") as source:
            print(*compare(source, args.factor, args.metric), sep="\n")
    except (ValueError, csv.Error, OSError) as error:
        cli.error(str(error))
