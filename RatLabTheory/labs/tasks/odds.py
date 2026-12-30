"""Rat Lab v45 餐厅任务抽签试算。Python 3.10+ 标准库，直接运行向标准输出写 JSON。

按 [星数][笼位][勾选掩码][优先 0 或 1] 读取。每行依次为任一扩展、双炉、
双厕、戒指和预订牌、回头点灯。每项给开局两位和整单两种概率。整单含末位。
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
# other 为咬线、电脑、酒瓶、啤酒、服务铃。原版吹蜡烛单列，它会排除回头点灯。
STOCK = Counter(toilet=2, bath_sink=1, kitchen_sink=1, pill=1, tape=1, gas=1,
                safe=1, theft=2, phone_alarm=2, candle=1, other=5)
COMMON = ({"toilet", "bath_sink"}, {"bath_sink", "kitchen_sink"}, {"pill", "tape"})
CAGES = {"main": ({"phone_alarm"},), "kitchen": ({"pill", "gas", "kitchen_sink"},), "storage": ()}
# 仅用于本页勾选索引。联机的两件同窝和回头点灯分别占 64 和 128。
OVENS, TOILETS, HEIST, RELIGHT = BITS = (1, 2, 4, 8)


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
            # 末位只有保险箱可能受保护。普通扩展能抽到可换的末位，回头点灯不能。
            reserve = int(safe + front != turn)
            ready = OVENS
            if "toilet" not in taken and "bath_sink" not in taken:
                ready |= TOILETS
            if "theft" not in taken:
                ready |= HEIST
            if "candle" not in taken:
                ready |= RELIGHT
            cases[protected, opening, reserve, ready] += weight
        assert sum(cases.values()) == 1
        result[turn - 1] = cases
    return result


@cache
def chances(stars, protected, opening, reserve, enabled, priority):
    """给定原清单的可换位置和本局可用候选，计算替换后的概率。"""
    m = enabled.bit_count()
    values = [F(0)] * 10
    if not m:
        return tuple(values)
    # ServiceTask.DrawCore 先让普通扩展依次尝试覆盖，再尝试点灯。
    # k 个普通扩展等价于在 n 个位置不放回抽取。最后抽到备用位的点灯会落空，
    # 原先在备用位的扩展仍保留，不能把这个位置当成与主线同样的覆盖机会。
    lamp = int(bool(enabled & RELIGHT))
    k = m - lamp
    n = sum(STOCK.values()) - protected + k

    def miss(slots, spare):
        earlier = F(comb(n - slots, k), comb(n, k))
        return earlier * (1 - F(lamp * (slots - spare), n + 1))

    def one(bit, slots, spare, skipped=0):
        main = F(slots - spare, n + lamp - skipped)
        return main if bit == RELIGHT else main + F(spare, n - skipped)

    # 开局没扩展才会优先补一项。此时开局位置都已排除，被提到开局的同一项只算一次。
    boost = miss(opening, 0) / m if priority and opening else F(0)
    for i, (slots, spare) in enumerate(((opening, 0), (stars + 1 - protected, reserve))):
        values[i] = F(1) if boost else 1 - miss(slots, spare)
        for j, bit in enumerate(BITS, start=1):
            if enabled & bit:
                values[2*j + i] = one(bit, slots, spare)
                if boost:
                    values[2*j + i] += boost * (1 - one(bit, slots - opening, spare, opening))
    return tuple(values)


@cache
def odds(stars, cage, mask, priority):
    """返回十个精确分数，依次为总计和 BITS 中各任务的开局与整单概率。"""
    if stars not in range(3, 7) or mask not in range(16) or priority not in (0, 1):
        raise ValueError((stars, mask, priority))
    if cage == "all":
        rows = [odds(stars, key, mask, priority) for key in CAGES]
        return tuple(sum(col) / len(rows) for col in zip(*rows))
    values = [F(0)] * 10
    for (protected, opening, reserve, ready), weight in stock_cases(cage)[stars].items():
        row = chances(stars, protected, opening, reserve, ready & mask, priority)
        for i, value in enumerate(row):
            values[i] += weight * value
    return tuple(values)


def table():
    return {stars: {cage: [[[float(round(x, 7)) for x in odds(stars, cage, mask, p)]
                            for p in (0, 1)] for mask in range(16)]
                    for cage in (*CAGES, "all")} for stars in range(3, 7)}


if __name__ == "__main__":
    data = json.dumps(table(), separators=(",", ":"))
    path = Path(__file__).with_name("tasks.html")
    if sys.argv[1:] == ["--check"]:
        from check_draw import verify
        verify(odds)
        if path.read_text(encoding="utf-8").count("const DATA = " + data + ";") != 1:
            raise SystemExit("请用 odds.py --write 更新 tasks.html 中的 DATA。")
        print("Checked 5,120 draw probabilities against the offline page.")
    elif sys.argv[1:] == ["--write"]:
        page = path.read_text(encoding="utf-8")
        if page.count("const DATA = ") != 1:
            raise SystemExit("任务页必须只有一个 DATA 段。")
        head, tail = page.split("const DATA = ")
        path.write_text(head + "const DATA = " + data + ";" + tail.split(";", 1)[1], encoding="utf-8", newline="\n")
    elif sys.argv[1:]:
        raise SystemExit("Usage: python odds.py [--check | --write]")
    else:
        print(data)
