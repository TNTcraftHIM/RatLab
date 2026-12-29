"""复算 v25 r9 评分说明中的时间。只算连续消耗和冷却，未模拟玩家操作。"""


def payable_until(start, cost, hunger_time=240):
    """饱食度与费用均用百分点。恰好够付时仍可用。"""
    return (start - cost) * hunger_time / 100 if start >= cost else None


def wait_after_cast(elapsed, cooldown):
    return max(0, cooldown - elapsed)


def sprint_seconds(caged, extra_percent):
    # 满体普通鼠连续冲刺，期间追猎有效、关押数不变。
    return 5 / (1 + min(caged, 3) * extra_percent / 100)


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
