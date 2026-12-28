using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static double _beforePause, _resumedUntil;
    private static int GapMask() => (Gap(_doors[0]) ? 1 : 0) | (Gap(_doors[1]) ? 2 : 0) | (Gap(_doors[2]) ? 4 : 0);
    private static object ActiveGoals => Read(_task, "_goals");
    private static double Deadline => (double)Read(ActiveGoals, "DoorUntil");
    private static int TrackedPair => (int)Read(ActiveGoals, "_pair");
    private static int Ms(double value) => (int)Math.Round(value * 1000);
    private static bool Countdown(int points)
    {
        if (!CurrentFrame() || !Score(points) || DoorCode is < 11 or > 90)
            return false;
        string seconds = ((DoorCode - 10) / 10f).ToString("F1", CultureInfo.InvariantCulture);
        string text = "保持这两扇门的缝隙，还差 " + seconds + " 秒";
        return Pages[2].GoalText.text.Contains(text) && Screen.TodoText.text.Contains(text);
    }

    private static IEnumerable<Func<bool>> StartHold()
    {
        yield return Gate("hold-arm");
        Require(GapMask() == 1 && !_doors[1].IsOpenVar.Value && LockUntil == 0 && Score(1), "fresh first pair");
        if (!IsChef)
            Use(_doors[1], Rat);
        yield return Until("first east north countdown", () => Countdown(1) && GapMask() == 3, 4);
        if (Host)
        {
            _beforePause = Deadline;
            Require(TrackedPair == 3 && _beforePause - Server is > 7 and <= 8, "east north starts with eight seconds");
        }
        Log($"TIMER phase=first mask=3 code={DoorCode} points=1");
        int before = DoorCode;
        yield return Until("first countdown advances", () => Countdown(1) && DoorCode <= before - 8, 3);
        yield return Gate("hold-running");
        Require(CountdownSlice(1, 3) && DoorCode > 50, "first pair not yet scored");
    }

    private static bool CountdownSlice(int done, int mask) =>
        CurrentFrame() && Score(done) && GapMask() == mask && DoorCode is >= 11 and <= 90;

    private static IEnumerable<Func<bool>> CheckLock(int done)
    {
        yield return Until("receive lock " + done, () => CurrentFrame() && LockUntil > Server && Score(done) &&
            (done == 1 || (Countdown(2) && ToiletCode == (PaperRound ? 25 : 0) &&
                (!PaperRound || Pages[1].GoalText.text.Contains("男 4/4 女 4/4")))), 3);
        double until = LockUntil;
        int code = DoorCode;
        double remaining = Host && done == 2 ? (double)Read(ActiveGoals, "DoorRemaining") : 0;
        Require(until - Server > 1.8 && until - Server <= 3.2 && GapMask() == 3 &&
            (!Host || Math.Abs(until - Awards[done - 1].At - 3) < .001), "lock tied to native star " + done);
        if (done == 2)
        {
            if (Host)
                Require(TrackedPair == 3 && Deadline == 0 && remaining > 0 &&
                    Math.Abs(remaining - (_beforePause - Awards[1].At)) < .001, "positive saved door budget");
            if (PaperRound)
                Require(Pages[1].GoalText.text.Contains("男 4/4 女 4/4") &&
                    Pages[1].GoalText.text.Contains("<s>"), "all eight papers credited on the book");
        }
        string lockId = $"{Stamp(until)}|{code}|{Progress}";
        yield return Gate("locked-" + done, lockId, 4);
        Require(PeerData("locked-" + done) == lockId, "same lock deadline and progress " + done);
        if (done == 1 && !PaperRound && !IsChef)
        {
            Require(_bell.CanBeInteractedBy(Rat), "original bell otherwise accepts");
            Use(_bell, Rat);
        }
        double began = Server;
        yield return Until("hold frozen inside lock " + done, () =>
        {
            if (LockUntil != until || Server >= until || !Score(done) || DoorCode != code || GapMask() != 3 ||
                (done == 1 && !PaperRound && _bell.RingTimesVar.Value != 0) ||
                (done == 2 && Host && (Deadline != 0 || (double)Read(ActiveGoals, "DoorRemaining") != remaining)))
                throw new InvalidOperationException("state changed inside task lock " + done);
            return Server - began >= 1.05;
        }, 3);
        Log($"LOCK n={done} until={Stamp(until)} code={code} packed={Progress} frozenMs={Ms(Server - began)} points={Points()} stars={Game.RestaurantRatingVar.Value}");
        if (done == 1 && !PaperRound)
            Require(_bell.RingTimesVar.Value == 0, "original bell blocked by lock");
        yield return Until("unlock " + done, () => CurrentFrame() && LockUntil == 0 && Score(done) &&
            (done == 1 ? DoorCode == 8 : Countdown(2)), 6);
        Require(Server >= until - .1 && GapMask() == 3, "lock ends on server clock " + done);
        if (done == 2)
        {
            Require(DoorCode <= code && DoorCode >= code - 8, "same pair resumes saved budget");
            if (Host)
            {
                _resumedUntil = Deadline;
                Require(TrackedPair == 3 && _resumedUntil - _beforePause is >= 2.999 and < 3.3,
                    "only active time counts toward eight seconds");
                Log($"RESUME pauseMs={Ms(_resumedUntil - _beforePause)} preservedMs={Ms(remaining)}");
            }
        }
        yield return Gate("unlocked-" + done, seconds: 4);
    }

    private static IEnumerable<Func<bool>> FinishDoors()
    {
        int resumeCode = DoorCode;
        yield return Until("resumed hold decreases", () => Countdown(2) && DoorCode < resumeCode - 5, 3);
        Log($"TIMER phase=resume mask={GapMask()} code={DoorCode} points={Points()}");
        if (PaperRound)
        {
            // Add the west door before widening north. The pair identity changes without any
            // interval with fewer than two gaps. Only the actor who opened west can get credit.
            if (!IsChef)
                Use(_doors[2], Rat);
            yield return Until("west joins existing pair", () => GapMask() == 7 && Countdown(2), 3);
            Require(!Host || (TrackedPair == 3 && Deadline == _resumedUntil),
                "third gap does not restart active pair");
            Log($"THIRD mask=7 code={DoorCode} points={Points()}");
        }
        yield return Gate("interrupt", seconds: 4);
        if (IsChef)
            Use(_doors[1], Chef);
        if (!PaperRound)
        {
            yield return Until("chef cancels hold", () => GapMask() == 1 && _doors[1].IsFullyOpen && DoorCode == 1, 4);
            Require(!Host || (Deadline == 0 && TrackedPair == 0), "widening north cancels pending pair");
            yield return Delay(8.15f);
            Require(Score(2) && DoorCode == 1 && GapMask() == 1, "no credit past abandoned deadline");
            foreach (var wait in Book("cancel", 2, 4, 0, 1, "再开一扇厨房门留缝 1/2", "再开一扇厨房门留缝 1/2"))
                yield return wait;
            if (!IsChef)
                Use(_doors[2], Rat);
        }
        yield return Until("new east west countdown", () => GapMask() == 5 && _doors[1].IsFullyOpen &&
            Countdown(2) && DoorCode >= 80, 4);
        double deadline = Host ? Deadline : 0;
        if (Host)
            Require(TrackedPair == 5 && deadline > _resumedUntil + .5 &&
                deadline - Server is > 7 and <= 8, "new pair receives a full eight seconds");
        Log($"TIMER phase=finish mask={GapMask()} code={DoorCode} points={Points()}");
        int previous = DoorCode, samples = 0;
        double started = Server;
        yield return Until("full east west timer, no early award", () =>
        {
            if (Game.GoalCompleted(Doors) || Game.CurrentGameState.Value != GameState.InGame)
                return true;
            if (GapMask() != 5 || (Host && Server + .0001 < deadline &&
                (TrackedPair != 5 || Deadline != deadline || !Score(2))))
                throw new InvalidOperationException("pair changed or scored early");
            if (DoorCode is >= 11 and <= 90)
            {
                if (DoorCode > previous)
                    throw new InvalidOperationException("countdown increased");
                if (DoorCode != previous)
                    samples++;
                previous = DoorCode;
            }
            return false;
        }, 12);
        Require(samples >= 15 && previous <= 18 && Server - started > 6.8,
            "both peers receive a decreasing eight-second countdown");
        Log($"COUNTDOWN samples={samples} last={previous} observedMs={Ms(Server - started)}");
        yield return Until("final native award", () => Score(3) && Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals, 5);
        yield return Delay(.25f);
        Require(Pages[2].GoalText.text.Contains("<s>") && Pages[2].GoalText.text.Contains("已连续留缝 8 秒") &&
            !Game.GoalCompleted(GameGoal.HackComputer) && (!Host || Awards[2].At >= deadline) && Score(3),
            "final credit after full fresh timer, reserve unused");
        if (Host)
            Log($"HOLD milliseconds={Ms(Awards[2].At - deadline + 8)}");
    }
}
