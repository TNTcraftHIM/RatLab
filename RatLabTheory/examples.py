"""RatLabTheory 纸上演算。运行 python -X utf8 examples.py 即可复算。"""
from decimal import Decimal as D
from fractions import Fraction
from itertools import permutations, product


def scores():
    print("\n第 03 章  七鼠局旧分，按未舍入值比较")
    shaman = (5, 3, 3, 1, 1, 3)
    magician = (1, 4, 3, 2, 1, 5)

    def score(axes, x):
        weights = (x, D("1.8") - x, D(".1"), D(".1"), D(".2"), D(".2"))
        total = sum(a * w for a, w in zip(axes, weights))
        return D("12.5") * (D("10.4") - total)

    def gap(x):
        return score(magician, x) - score(shaman, x)

    # 分差随交锋权重 x 线性变化。用两点求斜率，再求分差为零的交点。
    slope = gap(1) - gap(0)
    cross = -gap(0) / slope
    for x in (1, D(".8"), cross, D(".4")):
        print(f"x = {x}  魔术师 {score(magician, x):.2f}  萨满 {score(shaman, x):.2f}"
              f"  分差 {gap(x):+.2f}")
    print(f"交点 x = {cross}，双方同得 {score(shaman, cross):.2f} 分")
    assert gap(1) == D("33.75") and cross == D(".46")
    assert score(shaman, cross) == score(magician, cross) == 36


def scouting():
    guard_near = 40
    print(f"\n第 07 章  按时开笼率，厨师守近路的概率为 {guard_near}%")

    # 两条路分别用时 8 秒、10 秒。厨师只守一路，恰好到期算赶上。
    def routes(seconds):
        return (100 - guard_near if seconds >= 8 else 0, guard_near if seconds >= 10 else 0)

    results = []
    for t in (11.5, 10.5, 8.5):
        # 看准后可以按守路情况选路，两条路成功的情形互斥。
        direct, free, wait = max(routes(t)), sum(routes(t)), sum(routes(t - 1))
        results.append((direct, free, wait))
        print(f"剩 {t} 秒  立即走 {direct}%  立刻看准 {free}%  等一秒看准 {wait}%")
        print(f"  相比立即走，免费信息增益 {free - direct:+d} 个百分点，"
              f"等待净增益 {wait - direct:+d} 个百分点")
    assert results == [(60, 100, 100), (60, 100, 60), (60, 60, 0)]


def draws():
    print("\n第 16 章  五鼠、九职、三个技能名额，均匀抽签且各局独立")
    pair = Fraction(1, 3) * Fraction(1, 3)
    for event, p in (("格斗家和魔术师同场", pair), ("同场且固定玩鼠的你当魔术师", pair / 5)):
        print(f"{event}  单局 {p}，九局都没有的概率约 {float((1 - p) ** 9):.1%}")
    # 预定换两次，首次无历史目标，四名队友始终合格。0 号为格斗家。
    outcomes = list(permutations(range(4), 2))
    hits = sum(0 in order for order in outcomes)
    chance = Fraction(hits, len(outcomes))
    print("事先约定换两次，四人始终合格，第二次避开首次人选。")
    print(f"{len(outcomes)} 种等可能顺序有 {hits} 种换到格斗家，概率 {chance}")
    assert pair == Fraction(1, 9) and chance == Fraction(1, 2)


def paired_trials():
    print("\n第 21 章  教学四格依次为仅 B 守、仅 A 守、同守、同失")
    cells = {"AB": (2, 0, 1, 1), "BA": (0, 2, 1, 1)}
    counts, net = {}, {}
    for order, row in cells.items():
        counts[order] = sum(row)
        net[order] = row[0] - row[1]
        diff = 100 * net[order] / counts[order]
        print(f"{order}  {row}  共 {counts[order]} 对，B 减 A 为 {diff:+g} 个百分点")
    total, delta = sum(counts.values()), sum(net.values())
    assert net == {"AB": 2, "BA": -2}
    print(f"合计 {total} 对，净多守 {delta} 次，差 {100 * delta / total:g} 个百分点")

    # AB 缺失对的 A 已知守住，BA 两局未知。枚举三个未知结果的全部填法。
    bounds = []
    for b9, a10, b10 in product((0, 1), repeat=3):
        ab, ba = net["AB"] + b9 - 1, net["BA"] + b10 - a10
        assert ab > 0 > ba
        bounds.append(100 * (ab + ba) / (total + 2))
    low, high = min(bounds), max(bounds)
    print(f"若补齐到 {total + 2} 对，合计差在 {low:+g} 至 {high:+g} 个百分点之间，两个局序方向仍相反")
    assert (total, delta, low, high) == (8, 0, -20, 10)


if __name__ == "__main__":
    print("RatLabTheory  假设数据，仅作演算，未经真人对局校准。")
    scores()
    scouting()
    draws()
    paired_trials()
