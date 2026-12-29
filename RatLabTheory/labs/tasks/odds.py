"""Rat Lab v40 餐厅任务抽签试算。Python 3.10+ 标准库，直接运行向标准输出写 JSON。

按 [星数][笼位][勾选掩码][优先 0 或 1] 读取。每行依次为任一扩展、双炉、
双厕、戒指和预订牌，每项给开局两位和整单两种概率。整单含末位。
假设普通对抗，全员同版，任务增强和扩展池开启，场景检查和补纸成功。
结果不涵盖提前结束、揭晓时机、完成率或地图挑战。
"""
from collections import Counter
from fractions import Fraction as F
from functools import cache
from math import comb
from pathlib import Path
import json
import sys


# 原版 PickGoals 从 18 项抽星数加一项。同组成员有相同的互斥和保护规则。
# other 为咬线、电脑、酒瓶、啤酒、服务铃、桌烛。原版改池或互斥时更新此处。
STOCK = Counter(toilet=2, bath_sink=1, kitchen_sink=1, pill=1, tape=1, gas=1,
                safe=1, theft=2, phone_alarm=2, other=6)
COMMON = ({"toilet", "bath_sink"}, {"bath_sink", "kitchen_sink"}, {"pill", "tape"})
CAGES = {"main": ({"phone_alarm"},), "kitchen": ({"pill", "gas", "kitchen_sink"},), "storage": ()}


@cache
def stock_cases(cage):
    # 相同已抽集合与保险箱位次的分支相加。每步按剩余实际张数分配概率。
    states = {((), 0): F(1)}
    result = {}
    for turn in range(1, 8):
        following = Counter()
        for (taken, safe), weight in states.items():
            pool = STOCK - Counter(taken)
            for group in COMMON + CAGES[cage]:
                if group.intersection(taken):
                    for goal in group:
                        pool.pop(goal, None)
            unit = weight / sum(pool.values())
            for goal, count in pool.items():
                # 药或带抽到后移至首位。先记录保险箱在其余任务中的位次。
                rank = turn - ("pill" in taken or "tape" in taken) if goal == "safe" else safe
                following[tuple(sorted((*taken, goal))), rank] += unit * count
        states = following
        if turn < 4:
            continue
        cases = Counter()
        for (taken, safe), weight in states.items():
            front = int("pill" in taken or "tape" in taken)
            protected = front + bool(safe)
            opening = 2 - front - (0 < safe <= 2 - front)
            # ToiletPair 和 ServiceHeist 查替换前的整单，连末位也会排除候选。
            ready = 1 | (2 if "toilet" not in taken and "bath_sink" not in taken else 0)
            if "theft" not in taken:
                ready |= 4
            cases[protected, opening, ready] += weight
        assert sum(cases.values()) == 1
        result[turn - 1] = cases
    return result


def odds(stars, cage, mask, priority):
    """返回八个精确分数。本页索引中双炉占 1、双厕占 2、戒指和预订牌占 4。勿作联机标志用。"""
    if stars not in range(3, 7) or mask not in range(8) or priority not in (0, 1):
        raise ValueError((stars, mask, priority))
    if cage == "all":
        rows = [odds(stars, key, mask, priority) for key in CAGES]
        return tuple(sum(col) / len(rows) for col in zip(*rows))
    values = [F(0)] * 8
    for (protected, a, ready), weight in stock_cases(cage)[stars].items():
        enabled = ready & mask
        m = enabled.bit_count()
        if not m:
            continue
        # ServiceTask.DrawCore 依次给每个候选一次覆盖机会。可换槽被第 i 项
        # 占据且未被后续覆盖的概率约去中间因子后为 1/n。m 项在 n 个位置
        # 上不放回，故 q 个可换槽全未命中的概率是 C(n-q,m)/C(n,m)。
        n = sum(STOCK.values()) - protected + m
        ways = comb(n, m)
        for i, q in enumerate((a, stars + 1 - protected)):
            any_hit = 1 - F(comb(n - q, m), ways)
            one = F(q, n)
            if priority and a:
                # 开局 a 个可换槽都没有扩展才优先。指定候选以 1/m 被选中，仅当它原在
                # 所考察的 q 槽外才增加命中率。提前后归还旧位，不能重复算。
                any_hit = F(1)
                one += F(comb(n - a, m), ways) * F(n - q, m * (n - a))
            values[i] += weight * any_hit
            for j, bit in enumerate((1, 2, 4), start=1):
                if enabled & bit:
                    values[2*j + i] += weight * one
    return tuple(values)


def table():
    return {stars: {cage: [[[float(round(x, 7)) for x in odds(stars, cage, mask, p)]
                            for p in (0, 1)] for mask in range(8)]
                    for cage in (*CAGES, "all")} for stars in range(3, 7)}


if __name__ == "__main__":
    data = json.dumps(table(), separators=(",", ":"))
    if sys.argv[1:] == ["--check"]:
        page = Path(__file__).with_name("tasks.html").read_text(encoding="utf-8")
        if page.count("const DATA = " + data + ";") != 1:
            raise SystemExit("请用 odds.py 的输出更新 tasks.html 中的 DATA。")
        print("Checked 2,048 draw probabilities against the offline page.")
    elif sys.argv[1:]:
        raise SystemExit("Usage: python odds.py [--check]")
    else:
        print(data)
