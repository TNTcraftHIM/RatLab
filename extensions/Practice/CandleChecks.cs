using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 沿用独立计分自检的隔离入口。正常单机练习和任何联机房不开启。
    internal static void EnableCandleScoring() => TestingGoalLock = true;

    private static IEnumerator CheckCandles()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var original = Object.FindAnyObjectByType<ExtinguishCandlesGoal>();
        var tea = Object.FindObjectsByType<WaxineInteractable>(FindObjectsSortMode.None);
        var flames = tea.Select(c => c.IsOnVar.Value).ToArray();
        bool longFirst = Room.HasArg("-ratlab-long-first");
        var first = longFirst ? DiningTable.Long : DiningTable.Small;
        var other = longFirst ? DiningTable.Small : DiningTable.Long;
        bool finished = false;
        try
        {
            if (_failed != 0)
                yield break;
            Check("candle local stock and two table groups", original && tea.Length == 5 && rat.IsControlled &&
                Round.ControlledPlayer(rat.OwnerClientId) == rat && CandleLesson.Begin(hidden: true));
            if (_failed != 0)
                yield break;
            var lesson = CandleLesson.Active;
            int raw = original.CandlesExtinguishedVar.Value;
            bool Score(int n) => game.ScoreDatas.Count == 1 && !game.ScoreDatas[0].IsChefData &&
                game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted) == n && game.RestaurantRatingVar.Value == 3 - n;
            PlanElement Page() => screen.PlanParent.GetComponentsInChildren<PlanElement>()
                .SingleOrDefault(p => p.MyGoal == CandleLesson.Goal);
            bool Caption(string count) => Page() && Page().GoalText.text.Contains(count) &&
                screen.TodoText.text.Contains(count) && screen.TodoText.text == screen.GetGoalsText();
            bool Selected(CandleInteractable c)
            {
                var key = InputController.instance.GetActionDisplayString(c.InteractionKey);
                return LayoutDrills.Selected(rat, c) && !string.IsNullOrEmpty(key) &&
                    screen.InteractElements.Any(e => e && e.Enable && e.isActiveAndEnabled &&
                        e.ControlText.text == key && e.InteractText.text == c.GetText(rat));
            }
            void Send(CandleInteractable c) => c.ExtinguishServerRpc(new NetworkBehaviourReference(rat));
            LayoutInput.Book = true;
            yield return Delay(.55f);
            var sample = lesson.Targets.First(kv => kv.Value == first).Key;
            sample.StartInteract(rat);
            Send(sample);
            yield return Delay(.1f);
            Check("hidden card preserves the flame, even on direct native dispatch",
                Page() && Page().GoalText.text.Contains("???") && !screen.TodoText.gameObject.activeSelf &&
                !sample.CanBeInteractedBy(rat) &&
                sample.IsOnVar.Value && Score(0) && original.CandlesExtinguishedVar.Value == raw);
            var bell = Object.FindAnyObjectByType<BellInteractable>();
            int rings = GameDifficultySettings.Current.BellRingAmount;
            float deadline = Time.realtimeSinceStartup + rings + 5;
            for (int i = 0; i < rings; i++)
            {
                while (bell && !bell.CanBeInteractedBy(rat) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                if (!bell || !bell.CanBeInteractedBy(rat))
                {
                    Check("service bell ready for stock reveal", false);
                    yield break;
                }
                bell.StartInteract(rat);
            }
            yield return Delay(.35f);
            sample.StartInteract(rat);
            Send(sample);
            Check("newly revealed candle survives lock and late delivery", GoalLock.Until > 0 && Score(1) &&
                sample.IsOnVar.Value && original.CandlesExtinguishedVar.Value == raw && Caption("0/2"));
            Snapshot("candles-locked");
            LayoutInput.Book = false;
            deadline = Time.realtimeSinceStartup + 6;
            while (GoalLock.Until > 0 && Time.realtimeSinceStartup < deadline)
                yield return null;
            if (_failed != 0)
                yield break;
            Check($"candle focus {first}", lesson.Focus(first));
            yield return Delay(.45f);
            var a = lesson.Focused;
            Check($"native aim and prompt for {first}", a && Selected(a) &&
                screen.TodoText.gameObject.activeSelf && Caption("0/2"));
            if (_failed != 0)
                yield break;
            Snapshot("candles-aim");
            a.StartInteract(rat);
            yield return Delay(.25f);
            var same = lesson.Targets.First(kv => kv.Key != a && kv.Value == first).Key;
            Send(a);
            Send(same);
            LayoutInput.Book = true;
            yield return Delay(.35f);
            Check("same candle, same group and repeated callbacks do not count twice",
                !a.IsOnVar.Value && same.IsOnVar.Value && original.CandlesExtinguishedVar.Value == raw + 1 &&
                lesson.Pair.Needs(other) && !lesson.Pair.Needs(first) && !lesson.IsCompleted && Score(1) && Caption("1/2"));
            Snapshot("candles-half");
            LayoutInput.Book = false;
            lesson.Next(true);
            yield return Delay(.45f);
            var b = lesson.Focused;
            Check($"native aim and prompt for {other}", b && b != a && lesson.Targets[b] == other && Selected(b));
            if (_failed != 0)
                yield break;
            b.StartInteract(rat);
            yield return Delay(.4f);
            Send(b);
            LayoutInput.Book = true;
            yield return Delay(.35f);
            Check("one native star, one credited action, both rows updated, all five altar lights untouched",
                !b.IsOnVar.Value && lesson.Pair.Done && lesson.CompletedBy == rat && Score(2) &&
                original.CandlesExtinguishedVar.Value == raw + 2 && game.GoalCompleted(CandleLesson.Goal) &&
                Page() && Page().GoalText.text.Contains("<s>") && Page().GoalText.text.Contains("2/2") &&
                !screen.TodoText.text.Contains("2/2") && screen.TodoText.text == screen.GetGoalsText() &&
                tea.Select(c => c.IsOnVar.Value).SequenceEqual(flames));
            Snapshot("candles-done");
            finished = true;
        }
        finally
        {
            if (!finished && _failed == 0)
                Check("candle check interrupted", false);
            LayoutInput.Book = false;
            Room.Trace($"CANDLES {first} CHECKS COMPLETE failures={_failed}");
            Application.Quit();
        }
    }
}
