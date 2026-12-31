using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string RetiredApply = "skill.rebalance", RetiredScope = "skill.rebalance-scope", RetiredCurrent = "skill.rebalance-current";

    private static string[] ExpectedBalanceWrites()
    {
        string gamblerCd = RoleConfigWriteKey("gambler", "cooldown", "Skills", "GambleCooldown");
        string gamblerTime = RoleConfigWriteKey("gambler", "time", "Skills", "GambleSeconds");
        string wardenDur = RoleConfigWriteKey("scarecrow", "duration", "Skills", "Scarecrow");
        string fighterEsc = RoleConfigWriteKey("fighter", "escape", "Skills", "FighterTugs");
        string duelStun = RoleConfigWriteKey("gunslinger", "stun", "Skills", "DuelStunTenths");
        return new[]
        {
            gamblerCd, gamblerTime, gamblerTime, gamblerCd,
            wardenDur, wardenDur, wardenDur,
            fighterEsc, fighterEsc,
            duelStun
        }.Concat(Enumerable.Repeat(duelStun, 15)).ToArray();
    }

    private static bool RetiredBalanceRow(Transform row) => Texts(row).Any(text =>
        text == Catalog[RetiredApply].Chinese || text == Catalog[RetiredApply].English ||
        text == Catalog[RetiredScope].Chinese || text == Catalog[RetiredScope].English ||
        text == Catalog[RetiredCurrent].Chinese || text == Catalog[RetiredCurrent].English);

    private static bool NoRetiredBalance()
    {
        EnsureCatalog();
        string[] retired =
        {
            "D\t" + Catalog[RetiredScope].Chinese,
            "D\t" + Catalog[RetiredCurrent].Chinese,
            "D\t" + Catalog[RetiredApply].Chinese
        };
        return !retired.Any(line => SnapshotRows.Contains(line)) && !VisibleRows.Any(RetiredBalanceRow);
    }

    private static bool GambleDetails(int seconds, int cooldown)
    {
        if (!OnListPane("chef", RoleTitle("gambler", rat: false)))
            return false;
        string cdTitle = RoleStepLabel("gambler", "cooldown", "gamble-cd");
        string timeTitle = RoleStepLabel("gambler", "time", "gamble-time");
        bool changed = seconds != 6 || cooldown != 30;
        return NoteFromCatalog("gambler:gambler.note") &&
            RoleSkillSteps("gambler", false,
                ("cooldown", "gamble-cd", cooldown, 1),
                ("range", "gamble-range", 6, 1),
                ("time", "gamble-time", seconds, 1)) &&
            HasPaneReset(changed) &&
            RowPinState(cdTitle, cooldown != 30, "30") &&
            RowPinState(timeTitle, seconds != 6, "6");
    }

    private static bool WardenPage(int seconds) =>
        OnListPane("chef", RoleTitle("scarecrow", rat: false)) &&
        NoteFromCatalog("scarecrow:scarecrow.note") &&
        RoleSkillSteps("scarecrow", false,
            ("duration", "scarecrow", seconds, 1),
            ("patrol-speed", "patrol-speed", 16, 10),
            ("patrol-chase", "patrol-chase", 28, 10),
            ("watch", "chef.watch", 6, 10),
            ("recall-windup", "recall-windup", 8, 10)) &&
        HasPaneReset(seconds != 15) &&
        RowPinState(RoleStepLabel("scarecrow", "duration", "scarecrow"), seconds != 15, "15");

    private static bool GunslingerPage(int tenths)
    {
        if (!OnListPane("chef", RoleTitle("gunslinger", rat: false)))
            return false;
        bool noteOk = IsRolePorted("gunslinger")
            ? NoteFromCatalog("gunslinger:gunslinger.note")
            : NoteFromCatalog("chef.gunslinger", 10, 3, tenths / 10f);
        return noteOk &&
            RoleSkillSteps("gunslinger", false,
                ("time", "duel-time", 10, 1),
                ("shots", "duel-shots", 3, 1),
                ("stun", "duel-stun", tenths, 10),
                ("recall-cd", "gun-recall-cd", 90, 1)) &&
            RowPinState(RoleStepLabel("gunslinger", "stun", "duel-stun"), tenths != 15, "1.5");
    }

    private static bool FighterPage(int presses) =>
        OnListPane("rats", RoleTitle("fighter", rat: true)) &&
        NoteFromCatalog("fighter:fighter.note") &&
        RoleSkillSteps("fighter", true,
            ("cooldown", "fighter-cd", 45, 1),
            ("stamina", "stamina", 4, 1),
            ("escape", "escape", presses, 1),
            ("stun", "fighter-stun", 10, 10)) &&
        HasPaneReset(presses != 8) &&
        RowPinState(RoleStepLabel("fighter", "escape", "escape"), presses != 8, "8");

    private static IEnumerable<Func<bool>> BalanceStep(string labelChinese, int value, int initial, Func<bool> visible,
        string arrow = "+", int scale = 1)
    {
        string stage = $"balance-step-{value}";
        yield return Gate("ready-" + stage);
        if (Host)
            Click(Arrow(FindRow("Step", labelChinese), arrow).transform);
        yield return Until(stage, () => visible() &&
            SnapshotRows.Contains($"N\t{labelChinese}\t{value}\t{scale}\td={initial}"));
        NavigationOnly(true);
    }

    private static IEnumerable<Func<bool>> RecordBalanceStage(string stage, Func<bool> condition, bool picture = false)
    {
        yield return Until(stage, () => condition() && NoRetiredBalance());
        NavigationOnly(true);
        Dump(stage);
        if (picture)
            Picture(stage);
        yield return Gate(stage, RecordSnapshot(stage));
        Require(PeerData(stage) == Digest(Snapshot), "matching balance " + stage);
    }

    private static IEnumerable<Func<bool>> ExerciseBalance()
    {
        int start = _writes;
        string original = Snapshot;
        Require(NoRetiredBalance(), "board resets replace retired balance button");

        string gamblerCd = RoleStepLabel("gambler", "cooldown", "gamble-cd");
        string gamblerTime = RoleStepLabel("gambler", "time", "gamble-time");
        string wardenDur = RoleStepLabel("scarecrow", "duration", "scarecrow");
        string fighterEsc = RoleStepLabel("fighter", "escape", "escape");
        string duelStun = RoleStepLabel("gunslinger", "stun", "duel-stun");

        // 1. Modify Gambler cooldown + guess time, then test row-level reset (preserves cooldown)
        //    and pane-level reset (restores Gambler without touching unrelated roles).
        yield return OpenTab("chef", () => Chefs(false));
        yield return PickItem(RoleTitle("gambler", rat: false), () => GambleDetails(6, 30));
        foreach (var wait in BalanceStep(gamblerCd, 31, 30, () => GambleDetails(6, 31)))
            yield return wait;
        foreach (var wait in BalanceStep(gamblerTime, 7, 6, () => GambleDetails(7, 31)))
            yield return wait;
        foreach (var wait in RecordBalanceStage("balance-guess", () => GambleDetails(7, 31)))
            yield return wait;

        yield return Gate("ready-balance-row-reset");
        if (Host)
            Click(RowReset(FindRow("Step", gamblerTime)));
        foreach (var wait in RecordBalanceStage("balance-row-reset", () => GambleDetails(6, 31) &&
            SnapshotRows.Contains($"N\t{gamblerTime}\t6\t1\td=6") &&
            SnapshotRows.Contains($"N\t{gamblerCd}\t31\t1\td=30"), picture: true))
            yield return wait;

        yield return Gate("ready-balance-entry-reset");
        if (Host)
            Click(PaneReset);
        foreach (var wait in RecordBalanceStage("balance-entry-reset", () => GambleDetails(6, 30) &&
            SnapshotRows.Contains($"N\t{gamblerCd}\t30\t1\td=30") &&
            SnapshotRows.Contains($"N\t{wardenDur}\t13\t1\td=15") &&
            SnapshotRows.Contains($"N\t{fighterEsc}\t10\t1\td=8") &&
            SnapshotRows.Contains($"N\t{duelStun}\t30\t10\td=15")))
            yield return wait;

        // 2. Pane reset on Warden (13 -> 15), then restore host preset (15 -> 14 -> 13).
        yield return PickItem(RoleTitle("scarecrow", rat: false), () => WardenPage(13));
        yield return Gate("ready-balance-warden-default");
        if (Host)
            Click(PaneReset);
        foreach (var wait in RecordBalanceStage("balance-warden-default", () => WardenPage(15) &&
            SnapshotRows.Contains($"N\t{wardenDur}\t15\t1\td=15")))
            yield return wait;
        foreach (int seconds in new[] { 14, 13 })
            foreach (var wait in BalanceStep(wardenDur, seconds, 15, () => WardenPage(seconds), MinusCaption))
                yield return wait;

        // 3. Row reset on Brawler (10 -> 8), then restore host preset (8 -> 10).
        yield return OpenTab("rats", () => Rats());
        yield return PickItem(RoleTitle("fighter", rat: true), () => FighterPage(10));
        yield return Gate("ready-balance-fighter-default");
        if (Host)
            Click(RowReset(FindRow("Step", fighterEsc)));
        foreach (var wait in RecordBalanceStage("balance-fighter-default", () => FighterPage(8) &&
            SnapshotRows.Contains($"N\t{fighterEsc}\t8\t1\td=8")))
            yield return wait;
        foreach (var wait in BalanceStep(fighterEsc, 10, 8, () => FighterPage(10)))
            yield return wait;

        // 4. Row reset on Gunslinger duel stun (3.0 -> 1.5, leaving Gunslinger disabled), then restore (1.6..3.0).
        yield return OpenTab("chef", () => Chefs(false));
        yield return PickItem(RoleTitle("gunslinger", rat: false), () => GunslingerPage(30));
        yield return Gate("ready-balance-gunslinger-default");
        if (Host)
            Click(RowReset(FindRow("Step", duelStun)));
        foreach (var wait in RecordBalanceStage("balance-gunslinger-default", () => GunslingerPage(15) &&
            Chefs(false) && SnapshotRows.Contains($"N\t{duelStun}\t15\t10\td=15")))
            yield return wait;
        for (int tenths = 16; tenths <= 30; tenths++)
            foreach (var wait in BalanceStep(duelStun, tenths, 15, () => GunslingerPage(tenths), scale: 10))
                yield return wait;

        // 5. Return to Match tab and confirm full restoration.
        yield return OpenTab("match", () => MatchView(true, true));
        foreach (var wait in RecordBalanceStage("balance-restored", () => MatchView(true, true)))
            yield return wait;
        Require(ConfigDefaults() && original == Snapshot && (Host
            ? Changed.Skip(start).SequenceEqual(ExpectedBalanceWrites())
            : _writes == 0), "balance preset restored");
    }
}
