"""Synthetic rounds only. Run with python -B eng/test_trials.py."""
import csv
import io
import unittest
from pathlib import Path

if __package__:
    from . import trials
else:
    import trials

DOCS = Path(__file__).resolve().parents[1] / "docs"
TEMPLATE = (DOCS / "balance-trials.csv").read_text(encoding="utf-8-sig")
HEADER = next(csv.reader(io.StringIO(TEMPLATE)))


def pair(key, a, b, **changes):
    base = dict(版本="模拟", 玩家组="G1", 房规="Q1", 地图布局编号="0", 笼位="厨房",
                厨师代号="C1", 厨师流派="敲锅听声", 鼠数="5", 先锋="诈骗师+格斗者", 游侠="侦察员+飞鼠",
                组队方式="熟人语音", 主要假设="通灵师加快首项", 观察终点="首项任务秒", 观察窗="整局", 配对编号=key)
    base.update(changes)
    return [dict(base, 局序="1", 基线或改动="基线", 支援="魔术师", 首项任务秒=a),
            dict(base, 局序="2", 基线或改动="改动", 支援="通灵师", 首项任务秒=b)]


def report(rows, factor="支援", metric="首项任务秒"):
    buf = io.StringIO()
    writer = csv.DictWriter(buf, fieldnames=HEADER)
    writer.writeheader()
    writer.writerows(rows)
    buf.seek(0)
    return "\n".join(trials.compare(buf, factor, metric))


class TrialTests(unittest.TestCase):
    def test_empty_templates(self):
        self.assertIn("无样本", trials.compare(io.StringIO(TEMPLATE), "支援", "首项任务秒")[0])
        with (DOCS / "playtest.csv").open(encoding="utf-8-sig", newline="") as source:
            rows = csv.DictReader(source)
            self.assertTrue({"trial_id", "trial_arm"}.issubset(rows.fieldnames))
            self.assertEqual([], list(rows))

    def test_differences_before_median(self):
        rows = pair("P", 52, 45) + pair("Q", 34, 35) + pair("R", 42, 70)
        self.assertIn("中位差 +1", report(rows[::-1]))  # 两列中位数直接相减会得到 +3

    def test_order_and_matchup_stay_separate(self):
        a, b = pair("R", "1.2", "1.1")
        rows = pair("P", 52, 45) + pair("Q", 51, 56, 厨师流派="隐身鬼") + [dict(b, 局序=1), dict(a, 局序=2)]
        text = report(rows)
        for fragment in ("支援 魔术师 → 通灵师", "R BA", "中位差 -7", "中位差 +5", "中位差 -0.1"):
            self.assertIn(fragment, text)

    def test_missing_and_incomplete(self):
        rows = pair("P", 51, "未完成") + pair("Q", "观察中断", "") + pair("R", "不适用", 52)
        text = report(rows + pair("S", 43, 44)[:1] + pair("T", 47, 45)[1:])
        for fragment in ("有值/未完成", "观察中断/缺失", "不适用/有值", "S 缺改动局", "T 缺基线局"):
            self.assertIn(fragment, text)
        self.assertNotIn("中位差", text)

    def test_zero_count_and_alternate_factor(self):
        a, b = pair("P", "", "", 观察终点="成功抱鼠次数")
        a.update(成功抱鼠次数=0)
        b.update(成功抱鼠次数=1, 厨师流派="隐身鬼", 支援=a["支援"])
        self.assertIn("差 +1", report([a, b], "厨师流派", "成功抱鼠次数"))
        with self.assertRaises(ValueError):
            report([a, dict(b, 成功抱鼠次数="1.5")], "厨师流派", "成功抱鼠次数")

    def test_reject_invalid_pairs(self):
        a, b = pair("P", 55, 45)
        for bad in (a, dict(b, 支援=a["支援"]), dict(b, 局序="1"), dict(b, 厨师代号="C2"),
                    dict(b, 笼位="餐厅"), dict(b, 配对编号=""), dict(b, 房规=""), dict(b, 观察终点="胜方")):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                report([a, bad])

    def test_validate_even_without_partner(self):
        for bad in ("0", "-1", "NaN", "Infinity", "四秒"):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                report(pair("P", bad, 44)[:1])
        for raw in ("", TEMPLATE.strip() + ",支援\n", TEMPLATE + "X,基线\n"):
            with self.assertRaises(ValueError):
                trials.compare(io.StringIO(raw), "支援", "首项任务秒")


if __name__ == "__main__":
    unittest.main()
