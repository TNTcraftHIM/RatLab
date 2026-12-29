"""咬线跳闸的纸面算例。时间单位为秒，路线和反应时间均为假设。"""

from fractions import Fraction
from itertools import permutations


KITCHEN, STORE, BELL = STATIONS = ("厨房炉", "储藏室炉", "办公室铃")
CYCLE = 20


def scores(bites, *cycles):
    """只输入原版依次判对的咬线时刻。每轮炉记作（启动，提前停止或 None）。"""
    if len(bites) < 4:
        return None, None, None
    fourth = bites[3]
    instant, full = [], []
    for start, stop in cycles:
        if stop is not None and not start < stop < start + CYCLE:
            raise ValueError("提前停止须发生在这一轮运转期间")
        end = start + CYCLE if stop is None else stop
        if fourth == end:
            raise ValueError("第四口与停机同刻，需实测结算顺序")
        if fourth < end:
            instant.append(max(fourth, start))
            if stop is None:
                full.append(end)
    return fourth, min(instant, default=None), min(full, default=None)


def routes(*, second=7, rings=0, via=10, approach=6, rush=False, omit=None):
    """每处最多拦一次。早到须等，晚到仍列出原定行程，便于找出哪一步来迟。"""
    # 普通节奏到站 0.6 秒后敲第一下。快敲到站即按，随后只需再等 n - 1 个间隔。
    ringing = (9 - rings) * Fraction(51, 100) if rush else (10 - rings) * Fraction(6, 10)
    start = {KITCHEN: 0, STORE: second, BELL: 11}
    end = {KITCHEN: CYCLE, STORE: second + CYCLE, BELL: 11 + ringing}
    walk = {(KITCHEN, STORE): 6, (KITCHEN, BELL): via, (STORE, BELL): 10}
    walk.update({(b, a): t for (a, b), t in walk.items()})
    for order in permutations(s for s in STATIONS if s != omit):
        times = []
        for i, station in enumerate(order):
            arrival = times[-1] + walk[order[i - 1], station] if i else approach
            times.append(max(arrival, start[station]))
        margin = min(end[s] - t for s, t in zip(order, times))
        yield margin, order, times


def best(**settings):
    return max(routes(**settings), key=lambda row: row[0])


def main():
    print("纸面推演。结算时刻依次为原版、有炉在转即过、自然转满，单位为秒。")
    bites = (1, 2, 3, 4)
    oven = (0, None)
    for name, times, cycles, expected in (
        ("只断三根", bites[:3], [oven], (None, None, None)),
        ("先开炉", bites, [oven], (4, 4, 20)),
        ("先咬线", bites, [(12, None)], (4, 12, 32)),
        ("提前开门或关机", bites, [(0, 19.9)], (4, 4, None)),
        ("关机后重开", bites, [(0, 5), (6, None)], (4, 4, 26)),
        ("另一台仍在转", bites, [(0, 19), (7, None)], (4, 4, 27)),
        ("两台同时到期", bites, [oven, oven], (4, 4, 20)),
        ("第四口晚一秒，第 29 秒重开", (18, 19, 20, 21), [oven, (29, None)], (21, 29, 49)),
    ):
        result = scores(times, *cycles)
        assert result == expected, (name, result)
        print(name, *("未完成" if t is None else t for t in result))

    print("\n厨师最优顺序及最小余量。正数能守住，负数守不全，零为同刻待验。")
    print("末三列分别去掉厨房炉、储藏室炉、办公室铃，再重新选路。")
    for name, settings, expected in (
        ("基准", {}, (1, 6, 1, 14)),
        ("第二炉第 5 秒", dict(second=5), (-1, 4, 1, 13)),
        ("第二炉第 6 秒", dict(second=6), (0, 5, 1, 14)),
        ("已敲 8 下", dict(rings=8), (-1, 1.2, -1, 14)),
        ("已敲 8 下，近路", dict(rings=8, via=8), (1, 1.2, 1, 14)),
        ("快敲", dict(rush=True), (-0.41, 4.59, -0.41, 14)),
        ("快敲，厨师早到", dict(rush=True, approach=5), (0.59, 4.59, 0.59, 15)),
    ):
        margin, order, times = best(**settings)
        route = " → ".join(f"{s} {t}" for s, t in zip(order, times))
        without = [best(omit=s, **settings)[0] for s in STATIONS]
        assert tuple(map(float, [margin, *without])) == expected, (name, margin, without)
        print(name, route, f"余量 {float(margin):+g}  |", *(f"{float(t):+g}" for t in without))


if __name__ == "__main__":
    main()
