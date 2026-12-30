"""用 18 张独立牌和逐项覆盖复核 odds.py。所有分支精确计权，不使用随机样本。"""
from collections import Counter
from fractions import Fraction
from functools import cache
from math import lcm


def stock(cage):
    # 各牌用独立位表示，按原版互斥关系直接删牌。原版触发鼠夹不在候选里。
    (male, female, wash, sink, pill, tape, gas, safe, ring, sign, phone, alarm,
     candle, wires, pc, bottle, taps, bell) = cards = tuple(1 << i for i in range(18))
    groups = [male | female | wash, wash | sink, pill | tape]
    if cage == "main":
        groups.append(phone | alarm)
    if cage == "kitchen":
        groups.append(pill | gas | sink)
    remove = {card: card for card in cards}
    for group in groups:
        for card in cards:
            if group & card:
                remove[card] |= group
    blocked = {male: 2, female: 2, wash: 2, ring: 4, sign: 4, candle: 8}

    # 每层统一扩分。初始分母 1，每抽一张乘一次 1～18 的最小公倍数。
    scale = lcm(*range(1, 19))
    states = {(sum(cards), 0, 15): 1}
    for index in range(7):
        after = Counter()
        for (pool, locked, eligible), ways in states.items():
            weight = ways * (scale // pool.bit_count())
            remaining = pool
            while remaining:
                card = remaining & -remaining
                remaining ^= card
                # 药与带一旦抽中，已抽的保险箱后移一格。
                if card in (pill, tape):
                    fixed = (locked << 1) | 1
                elif card == safe:
                    fixed = locked | (1 << index)
                else:
                    fixed = locked
                after[pool & ~remove[card], fixed, eligible & ~blocked.get(card, 0)] += weight
        states = after
        if index >= 3:
            by_slots = Counter()
            for (_, locked, eligible), ways in states.items():
                by_slots[locked, eligible] += ways
            assert sum(by_slots.values()) == scale ** (index + 1)
            yield index, by_slots


@cache
def replace(stars, locked, enabled):
    """清单中的每个可替换位按实际次序编号。返回优先关和开的命中率。"""
    slots = [i for i in range(stars + 1) if not locked & (1 << i)]
    candidates = [bit for bit in (1, 2, 4, 8) if enabled & bit]
    seen = 18 - locked.bit_count()
    hands = {(0,) * len(slots): 1}
    for bit in candidates:
        seen += 1
        after = Counter()
        for hand, ways in hands.items():
            # 除可替换位以外的抽签结果合并为一次未命中。点灯抽到末位也保留先前结果。
            after[hand] += ways * (seen - len(slots))
            for index, slot in enumerate(slots):
                if bit == 8 and slot == stars:
                    after[hand] += ways
                else:
                    after[hand[:index] + (bit,) + hand[index+1:]] += ways
        hands = after

    openings = sum(slot < 2 for slot in slots)
    forced = Counter()
    for hand, ways in hands.items():
        if not openings or not candidates:
            forced[hand] += ways
        elif any(hand[:openings]):
            forced[hand] += ways * len(candidates) * openings
        else:
            for bit in candidates:
                # 任务提前时原位恢复为原版，不多一张扩展牌。
                cards = [0 if item == bit else item for item in hand]
                for position in range(openings):
                    cards[position] = bit
                    forced[tuple(cards)] += ways
                    cards[position] = 0

    def rates(distribution):
        counts = [0] * 10
        for hand, ways in distribution.items():
            for i, subset in enumerate((hand[:openings], hand)):
                if any(subset):
                    counts[i] += ways
                for bit in subset:
                    if bit:
                        counts[bit.bit_length() * 2 + i] += ways
        total = sum(distribution.values())
        return tuple(Fraction(n, total) for n in counts)

    return rates(hands), rates(forced)


def verify(odds):
    totals = Counter()
    cages = ("main", "kitchen", "storage")
    for cage in cages:
        for stars, cases in stock(cage):
            for mask in range(16):
                for priority in (0, 1):
                    values = [0] * 10
                    for (locked, eligible), ways in cases.items():
                        row = replace(stars, locked, eligible & mask)[priority]
                        for i, value in enumerate(row):
                            values[i] += ways * value
                    result = tuple(number / sum(cases.values()) for number in values)
                    assert result == odds(stars, cage, mask, priority), (stars, cage, mask, priority)
                    for i, value in enumerate(result):
                        totals[stars, mask, priority, i] += value
    for (stars, mask, priority, i), total in totals.items():
        assert total / len(cages) == odds(stars, "all", mask, priority)[i], (stars, mask, priority, i)
    assert len(totals) * (1 + len(cages)) == 5120
    print("All 5,120 unrounded fractions match the independent draw.")
