"""核对评分成品、v39 的时机算例和旧版练习的饱食消耗，不模拟玩家操作。"""
import hashlib
import json
import math

from build import ROOT, build


# 旧版仍用于读取当时的个人文件。共用模板的改动不能悄悄改变这些页面和数据。
ARCHIVE = {
    "职业评分.html": "dfc7e0486f6613fa020c5201438ce6960e6daea6bd092fbc0f4c0fb80c52a044",
    "职业评分.json": "cd886e6774afd65ae363c7e64ce9fce6a865cddd2dc751a7c765d5cded9a6afe",
    "今晚职业评分.html": "33ba6bcb6b7c391c0414f042bc01e96ed3e0c14797e7b13deb063c9b49e5a344",
    "今晚职业评分.json": "bda3f09f047dd12d1ab56ae70dfb909b0a34c50f5f2e0c49c186b901cfd7effc",
    "v31职业评分.html": "29466704313a89b69176a14cbfecf2b1e7dd6642882e7006ee6f0e7fe024c0d0",
    "v31职业评分.json": "40598e06b703360fa5c46bedbce62530276014622a7e88a6b5c0137c67d353b5",
}


def check_pages():
    files = build()
    for name, expected in ARCHIVE.items():
        assert hashlib.sha256(files[name]).hexdigest() == expected, f"{name} 与归档不符"
    current = build("v39")
    assert len(current) == 2 and all(files[k] == v for k, v in current.items())
    page = current["v39职业评分.html"].decode()
    embedded, _ = json.JSONDecoder().raw_decode(page.split("const data = ", 1)[1])
    assert embedded == json.loads(current["v39职业评分.json"])
    assert "RatLab-v39-我的体感-1v7.json" in page and "对照 v31 → v39" in page
    source = json.loads((ROOT / "v39.json").read_text(encoding="utf-8"))
    assert all("scoreDelta" not in r for r in source["roles"])
    old = {r["id"]: r for r in json.loads(files["v31职业评分.json"])["roles"]}
    for r in embedded["roles"]:
        before = old[r["id"]]
        skills = {s["name"]: s for s in before["skills"]}
        rows = [(before, r)] + [(skills[s["name"]], s) for s in r["skills"] if s["name"] in skills]
        edits = sum(a[k] != b[k] for a, b in rows for k in ("regular", "clutch", "fun", "timing"))
        assert edits == r.get("scoreDelta", "").count("→"), r["name"]
    print("v25 r9、v28、v31 的六个归档成品未变。v39 完整构建、单独构建、内嵌数据和改分箭头一致。")


def payable_until(start, cost, hunger_time=240):
    """饱食度与费用均用百分点。恰好够付时仍可用。"""
    return (start - cost) * hunger_time / 100 if start >= cost else None


def wait_after_cast(elapsed, cooldown):
    return max(0, cooldown - elapsed)


def refill_wait(left, minimum, pause, seconds_per_unit):
    return 0 if left >= minimum else pause + (minimum - left) * seconds_per_unit


def check_v39():
    # 饱食和换位费用百分点。示例中不进食、不离笼，忽略帧间误差。
    rates = (1, 2, 4, 6)
    times = [payable_until(20, 15) / n for n in rates]
    assert times == [12, 6, 3, 2]
    assert [payable_until(20, 0) / n for n in rates] == [48, 24, 12, 8]
    assert times[2] < 4 < times[1]
    print("v39 剩 20% 饱食，换位费 15。普通和前三次送笼后能等约 12、6、3、2 秒。")
    assert refill_wait(4 - 2 * 1.5, 1.5, 6, 6) == 9
    assert refill_wait(0, 1.5, 6, 6) == 15
    assert [refill_wait(16 - t, 4, 0, 3) for t in (12, 13)] == [0, 3]
    assert [round(100 * math.sqrt(t / 5)) for t in (1.25, 2.5)] == [50, 71]
    assert 0.5 + 2.5 + 0.4 < 3.5 < 1.8 + 1.5 + 0.4
    assert 7 + 1 < 8.5 < 8 + 1
    print("v39 侦察、离体、救援显形、第二声定身与决斗回场的假设时序通过。以下为旧版例题。")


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
    check_pages()
    check_v39()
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
