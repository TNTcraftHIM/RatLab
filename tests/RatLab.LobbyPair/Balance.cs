using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string Apply = "skill.rebalance", Scope = "skill.rebalance-scope", Current = "skill.rebalance-current";
    private static readonly string[] BalanceWrites = new[]
    {
        "FighterTugs", "Scarecrow", "DuelStunTenths",
        "GambleCooldown", "GambleSeconds", "GambleSeconds", "GambleCooldown"
    }.Concat(Enumerable.Repeat("DuelStunTenths", 15))
        .Concat(new[] { "FighterTugs", "Scarecrow", "Scarecrow", "Scarecrow" }).ToArray();

    private static bool BalanceRow(Transform row) => Texts(row).Any(text =>
        text == Catalog[Apply].Chinese || text == Catalog[Apply].English ||
        text == Catalog[Scope].Chinese || text == Catalog[Scope].English ||
        text == Catalog[Current].Chinese || text == Catalog[Current].English);

    private static bool BalanceSnapshot(string[] rows, bool current)
    {
        int root = Array.IndexOf(rows, "P\tratlab.advanced\t" + RulesTitle);
        string note = "D\t" + Catalog[current ? Current : Scope].Chinese;
        return root >= 0 && root + 1 < rows.Length && rows[root + 1] == note &&
            rows.Count(r => r == note) == 1 && !rows.Contains("D\t" + Catalog[current ? Scope : Current].Chinese) &&
            !rows.Contains("D\t" + Catalog[Apply].Chinese);
    }

    private static bool BalanceView(bool current)
    {
        string key = current ? Current : Scope;
        if (!NoteFromCatalog(key) || !BalanceSnapshot(SnapshotRows, current))
            return false;
        var rows = VisibleRows.ToArray();
        int title = Array.IndexOf(rows, FindRow("Title", RulesTitle));
        int note = Array.IndexOf(rows, FindRow("Note", Catalog[key].Chinese));
        bool editable = Host && !current;
        return title >= 0 && note == title + (editable ? 2 : 1) &&
            (!editable || rows[title + 1] == FindRow("Button", "应用本版平衡（14 项）")) &&
            rows.Count(BalanceRow) == (editable ? 2 : 1) &&
            Array.FindIndex(rows, r => r.name == FeatureKind) > note;
    }

    private static bool GambleDetails(int seconds, int cooldown) =>
        SkillSteps(("skill.gamble-range", 6, 1), ("skill.gamble-time", seconds, 1), ("skill.gamble-cd", cooldown, 1)) &&
        NoteFromCatalog("chef.gambler", 6, seconds);

    private static bool WardenPage(int seconds) => NoteFromCatalog("chef.scarecrow") && NoteFromCatalog("chef.return") &&
        SkillSteps(("skill.scarecrow", seconds, 1), ("skill.patrol-speed", 16, 10), ("skill.patrol-chase", 28, 10),
            ("chef.watch", 6, 10), ("skill.recall-windup", 8, 10));

    private static bool GunslingerPage(int tenths) =>
        SkillSteps(("skill.duel-time", 10, 1), ("skill.duel-shots", 3, 1), ("skill.duel-stun", tenths, 10),
            ("skill.gun-recall-cd", 90, 1)) && NoteFromCatalog("chef.gunslinger", 10, 3, tenths / 10f);

    private static IEnumerable<Func<bool>> BalanceStep(string key, int value, Func<bool> visible, string arrow = "+", int scale = 1)
    {
        string stage = $"balance-{key}-{value}";
        yield return Gate("ready-" + stage);
        if (Host)
            Click(Arrow(FindRow("Step", Catalog[key].Chinese), arrow).transform);
        yield return Until(stage, () => visible() && SnapshotRows.Contains($"N\t{Catalog[key].Chinese}\t{value}\t{scale}"));
        NavigationOnly(true);
    }

    private static IEnumerable<Func<bool>> CheckBalance(string stage, int warden, int guess, int cooldown, bool apply)
    {
        yield return Gate("ready-" + stage);
        if (Host && apply)
            Click(FindRow("Button", Catalog[Apply].Chinese));
        bool restored = stage == "balance-restored";
        yield return Until(stage, () => RulePage(true, true, current: apply) &&
            SnapshotRows.Contains($"N\t{EscapeTitle}\t{(restored ? 10 : 8)}\t1") &&
            SnapshotRows.Contains($"N\t{Catalog["skill.duel-stun"].Chinese}\t{(restored ? 30 : 15)}\t10") &&
            SnapshotRows.Contains($"N\t{Catalog["skill.scarecrow"].Chinese}\t{warden}\t1") &&
            SnapshotRows.Contains($"N\t{Catalog["skill.gamble-time"].Chinese}\t{guess}\t1") &&
            SnapshotRows.Contains($"N\t{Catalog["skill.gamble-cd"].Chinese}\t{cooldown}\t1"));
        NavigationOnly(true);
        Dump(stage);
        if (stage == "balance-applied")
            Picture(stage);
        yield return Gate(stage, RecordSnapshot(stage));
        Require(PeerData(stage) == Digest(Snapshot), "matching balance " + stage);
    }

    private static IEnumerable<Func<bool>> ExerciseBalance()
    {
        int start = _writes;
        string original = Snapshot;
        foreach (var wait in CheckBalance("balance-current", 10, 6, 30, true))
            yield return wait;
        yield return OpenDetails(RoleTitle, RulesTitle, RolesEnabled);
        Dump("advanced-current");
        yield return Back(RulesTitle, () => RulePage(true, true, current: true));

        // Guess time is now the only out-of-date balance setting. Preserve the hand-tuned cooldown.
        yield return Open("厨师流派", () => Chefs(false));
        yield return OpenDetails(Gambler, "厨师流派", () => GambleDetails(6, 30));
        foreach (var wait in BalanceStep("skill.gamble-cd", 31, () => GambleDetails(6, 31)))
            yield return wait;
        foreach (var wait in BalanceStep("skill.gamble-time", 7, () => GambleDetails(7, 31)))
            yield return wait;
        yield return Back("厨师流派", () => Chefs(false));
        yield return Back(RulesTitle, Combined);
        foreach (var wait in CheckBalance("balance-guess", 10, 7, 31, false))
            yield return wait;
        foreach (var wait in CheckBalance("balance-applied", 10, 6, 31, true))
            yield return wait;

        yield return Open("厨师流派", () => Chefs(false));
        yield return OpenDetails(Gambler, "厨师流派", () => GambleDetails(6, 31));
        foreach (var wait in BalanceStep("skill.gamble-cd", 30, () => GambleDetails(6, 30), "-"))
            yield return wait;
        yield return Back("厨师流派", () => Chefs(false));

        // Confirm the defaults on each detail page, then restore the host's original preset with real steps.
        yield return OpenDetails("枪手", "厨师流派", () => GunslingerPage(15));
        Dump("gunslinger-balanced");
        for (int tenths = 16; tenths <= 30; tenths++)
            foreach (var wait in BalanceStep("skill.duel-stun", tenths, () => GunslingerPage(tenths), scale: 10))
                yield return wait;
        Dump("gunslinger-restored");
        yield return Back("厨师流派", () => Chefs(false));
        yield return Back(RulesTitle, Combined);
        yield return Open("老鼠职业", Rats);
        yield return OpenDetails("格斗家", "老鼠职业", () => FighterPage(8));
        Dump("fighter-balanced");
        foreach (var wait in BalanceStep("skill.escape", 10, () => FighterPage(10)))
            yield return wait;
        Dump("fighter-restored");
        yield return Back("老鼠职业", Rats);
        yield return Back(RulesTitle, Combined);

        yield return Open("厨师流派", () => Chefs(false));
        yield return OpenDetails("守望者", "厨师流派", () => WardenPage(10));
        for (int seconds = 11; seconds <= 13; seconds++)
            foreach (var wait in BalanceStep("skill.scarecrow", seconds, () => WardenPage(seconds)))
                yield return wait;
        yield return Back("厨师流派", () => Chefs(false));
        yield return Back(RulesTitle, Combined);
        foreach (var wait in CheckBalance("balance-restored", 13, 6, 30, false))
            yield return wait;
        Require(ConfigDefaults() && original == Snapshot && (Host
            ? Changed.Skip(start).SequenceEqual(BalanceWrites.Select(key => "ratlab.advanced/Skills/" + key))
            : _writes == 0), "balance preset restored");
    }
}
