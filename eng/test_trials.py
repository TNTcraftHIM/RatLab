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


def hold_pair(key, a, b, order="AB"):
    base, change = pair(key, "", "", 主要假设="放逐后更容易守住目标", 观察终点="窗口内守住目标", 观察窗="30秒")
    base.update(处置方式="送笼", 窗口内守住目标=a, 局序=order.index("A") + 1)
    change.update(处置方式="放逐", 窗口内守住目标=b, 支援=base["支援"], 局序=order.index("B") + 1)
    return [base, change]


def report(rows, factor="支援", metric="首项任务秒", header=HEADER):
    buf = io.StringIO()
    writer = csv.DictWriter(buf, fieldnames=header)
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

    def test_hold_results_by_order(self):
        rows = (hold_pair("A", 0, 1) + hold_pair("B", 0, 1) + hold_pair("C", 1, 0) +
                hold_pair("D", 1, 1) + hold_pair("E", 0, 0) + hold_pair("F", 0, "未完成") +
                hold_pair("G", 1, 0, "BA"))
        text = report(rows[::-1], "处置方式", "窗口内守住目标")
        for fragment in ("处置方式 送笼 → 放逐 | AB", "改好 2，改坏 1，同守住 1，同失守 1，有效对 5/6，净多守比例 +20.0%",
                         "处置方式 送笼 → 放逐 | BA", "G BA 基线 1 改动 0 改坏", "有效对 1/1，净多守比例 -100.0%"):
            self.assertIn(fragment, text)
        self.assertNotIn("中位差", text)

    def test_no_hold_estimate_for_missing_observations(self):
        rows = (hold_pair("A", "观察中断", 1) + hold_pair("B", "", 0) +
                hold_pair("C", "中断", "无样本") + hold_pair("D", 0, 1)[:1])
        text = report(rows, "处置方式", "窗口内守住目标")
        for fragment in ("观察中断/有值", "缺失/有值", "中断/无样本", "D 缺改动局", "有效对 0/3", "不估计净多守比例"):
            self.assertIn(fragment, text)
        self.assertNotIn("%", text)
        self.assertIn("无有效对", report(rows[-1:], "处置方式", "窗口内守住目标"))
        self.assertIn("无样本", report([], "处置方式", "窗口内守住目标"))

    def test_hold_validation_and_legacy_columns(self):
        a, b = hold_pair("A", 0, 1)
        for bad in (dict(b, 窗口内守住目标="0.5"), dict(b, 窗口内守住目标=2), dict(b, 处置方式=""), dict(b, 支援="无")):
            with self.subTest(bad=bad), self.assertRaises(ValueError):
                report([a, bad], "处置方式", "窗口内守住目标")
        self.assertEqual(["处置方式", "窗口内守住目标"], HEADER[-2:])
        self.assertIn("中位差 -7", report(pair("P", 52, 45), header=HEADER[:-2]))
        a, b = pair("P", 52, 45, 处置方式="送笼")
        with self.assertRaisesRegex(ValueError, "处置方式"):
            report([a, dict(b, 处置方式="放逐")])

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
