"""复算 v25 r9 的时间示例和单机放逐的饱食消耗，未模拟玩家操作。"""


def payable_until(start, cost, hunger_time=240):
    """饱食度与费用均用百分点。恰好够付时仍可用。"""
    return (start - cost) * hunger_time / 100 if start >= cost else None


def wait_after_cast(elapsed, cooldown):
    return max(0, cooldown - elapsed)


def sprint_seconds(caged, extra_percent):
    # 满体普通鼠连续冲刺，期间追猎有效、关押数不变。
    return 5 / (1 + min(caged, 3) * extra_percent / 100)


def rope_hunger(start, hits, give_up=False):
    """从跳绳开始时的饱食度算。放弃只补到三次。"""
    charges = 3 if give_up else min(hits, 3)
    return max(0, start - 20 * charges)


def order_hunger(start, success):
    return 100 if success else max(0, start - 35)


if __name__ == "__main__":
    current, trial = (payable_until(20, cost) for cost in (15, 14))
    assert payable_until(14.9, 15) is None and payable_until(15, 15) == 0
    assert current == 12 < 13 < trial == 14.4
    print(f"第 13 秒换位冷却结束。入笼后约 {current:g} 秒仍付得起，减费后约 {trial:g} 秒。")
    current, trial = (wait_after_cast(85, cd) for cd in (90, 85))
    assert (current, trial) == (5, 0)
    print(f"第 85 秒经过洞口。落雷还差 {current} 秒，缩短后还差 {trial} 秒。")
    current, trial = (sprint_seconds(3, p) for p in (15, 10))
    assert current < 3.6 < trial < 4 < sprint_seconds(3, 0)
    assert current == sprint_seconds(4, 15) < sprint_seconds(2, 15)
    print(f"三只持续在笼。可连冲约 {current:.2f} 秒，改用旧比例约 {trial:.2f} 秒。")
    remaining = [rope_hunger(65, n) for n in range(4)]
    assert remaining == [65, 45, 25, 5] and rope_hunger(15, 1) == 0
    assert rope_hunger(65, 1, give_up=True) == 5
    assert rope_hunger(100, 1, give_up=True) == rope_hunger(100, 3) == 40
    assert rope_hunger(100, 2) + 40 == 100 and rope_hunger(100, 3) + 50 == 90
    print("单机跳绳每挨一下扣 20 点。练习饱食度依次为 " + " → ".join(f"{n}%" for n in remaining) + "。")
    assert order_hunger(65, True) == 100 and order_hunger(65, False) == 30 and order_hunger(30, False) == 0
    print("单机记单和跟按过关补满，超时扣 35 点。两种练习都可以扣到 0。")
