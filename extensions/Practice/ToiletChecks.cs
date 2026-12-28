using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    internal static bool TestingBonus { get; set; }
    internal static bool TestingBonusScore { get; private set; }

    // 专项进程允许原版检查胜负。只观察主线被实际查询，避免在禁止计分时误报通过。
    [HarmonyPatch]
    private static class ToiletScoreProbe
    {
        internal static int Reads;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-toilets-check");

        [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.GoalIsCompleteNow))]
        private static void Read()
        {
            if (TestingBonusScore)
                Reads++;
        }
    }

    private static IEnumerator CheckToilets()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        int initialFailures = _failed;
        int[] Cards() => Enumerable.Range(0, game.ChosenGoals.Count).Select(i => game.ChosenGoals[i]).ToArray();
        // 前一课用过鼠夹时，原版会给同一个本机玩家另增厨师计分行。
        // 按身份和所有者唯一定位鼠行，同时核对整张计分表没有被本课改写。
        ScoreData[] Scores() => Enumerable.Range(0, game.ScoreDatas.Count).Select(i => game.ScoreDatas[i]).ToArray();
        int Score()
        {
            int result = -1;
            for (int i = 0; i < game.ScoreDatas.Count; i++)
            {
                var row = game.ScoreDatas[i];
                if (row.IsChefData || row.ClientId != rat.OwnerClientId)
                    continue;
                if (result >= 0)
                    return -1;
                result = row.GetValue(ScoreDataField_Rat.GoalsCompleted);
            }
            return result;
        }
        static bool Present(PickUpInteractable item) => item && item.IsSpawned;
        static PickUpInteractable[] Paper() => Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(p => Present(p) && p.ItemId == "paper" && p.GetComponent<Cloggable>()).ToArray();
        var original = Cards();
        var stock = Paper();
        var scores = Scores();
        int stars = game.RestaurantRatingVar.Value, score = Score();
        var bowls = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None);
        try
        {
            Room.Select(Course.Toilets);
            TestingBonusScore = Room.HasArg("-ratlab-toilets-check");
            ToiletScoreProbe.Reads = 0;
            yield return Delay();
            var cards = Cards();
            var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>();
            var text = pages.Select(p => p.GoalText.text).ToArray();
            var goals = game.GetCurrentGoals().ToArray();
            var supply = Paper().Except(stock).ToArray();
            bool NativeUnchanged() => stars == game.RestaurantRatingVar.Value && score == Score() && scores.SequenceEqual(Scores()) &&
                goals.SequenceEqual(game.GetCurrentGoals()) && cards.SequenceEqual(Cards()) &&
                text.SequenceEqual(screen.PlanParent.GetComponentsInChildren<PlanElement>().Select(p => p.GoalText.text)) &&
                screen.TodoText.text == screen.GetGoalsText() &&
                bowls.All(b => !game.GoalIsActive(b.GameGoal) && b.ClogAmountVar.Value == 0 && !b.IsCompleted);
            bool Progress(OvenProgress state, string fraction)
            {
                var goal = screen.transform.Find("Room practice/Goal")?.GetComponent<TextMeshProUGUI>();
                var hint = screen.transform.Find("Room practice/Action")?.GetComponent<TextMeshProUGUI>();
                var lesson = Exercises.ToiletLesson;
                return BonusOvens.State == state && !Room.ShowSkills &&
                    goal && goal.isActiveAndEnabled && goal.text == lesson.Goal && goal.text.Contains(fraction) &&
                    hint && hint.isActiveAndEnabled && hint.text == lesson.Hint &&
                    (state != OvenProgress.Male || goal.text.Contains("女厕")) &&
                    (state != OvenProgress.Female || goal.text.Contains("男厕"));
            }
            Check("toilets practice uses the local rat and both real bowls", Round.Active && TestingBonus &&
                !game.InTestModeVar.Value && ServiceTask.Progress == 0 && rat.IsControlled && Jobs.State(rat).Job == Job.None &&
                bowls.Length == 2 && bowls[0].IsMaleToilet != bowls[1].IsMaleToilet && supply.Length == 3 &&
                !rat.HeldObject && Progress(OvenProgress.Toilets, "0/2"));
            Room.Trace($"Toilet cards={string.Join(",", cards)} pages={string.Join(",", pages.Select(p => (int)p.MyGoal))} " +
                $"goals={string.Join(",", goals)} stars={stars} score={score} rows={scores.Length} " +
                $"chefRows={scores.Count(s => s.IsChefData)} todo={screen.TodoText.text == screen.GetGoalsText()}");
            Check("native cards and stars stay separate from practice progress", stars > 0 && score >= 0 &&
                cards.Length == (original.Length == 0 ? 3 : original.Length) &&
                pages.Select(p => (int)p.MyGoal).SequenceEqual(cards) &&
                goals.Length == 2 && !game.ChosenGoalsContains(GameGoal.OverflowSinkToilet) &&
                bowls.All(b => !game.ChosenGoalsContains(b.GameGoal)) && NativeUnchanged());
            if (_failed != initialFailures)
                yield break;
            Snapshot("toilets");

            IEnumerator Drop(bool male, OvenProgress expected, bool duplicate = false)
            {
                var bowl = bowls.Single(b => b.IsMaleToilet == male);
                var before = BonusOvens.State;
                var live = Paper();
                Exercises.ToiletG();
                yield return Delay(.22f);
                var paper = rat.HeldObject;
                Check($"G picks up paper for {bowl.GameGoal} without credit", Present(paper) &&
                    supply.Contains(paper) && paper.HeldBy == rat && paper.LastHeldBy == rat &&
                    !bowl.CanBeInteractedBy(rat) && before == BonusOvens.State && live.All(Present));
                if (_failed != initialFailures)
                    yield break;
                string key = InputController.instance.GetActionDisplayString(paper.InteractionKey);
                Check("the native prompt offers to release the held paper", rat.PossibleInteractables.Contains(paper) &&
                    !string.IsNullOrEmpty(key) && screen.InteractElements.Any(e => e && e.isActiveAndEnabled && e.Enable &&
                        e.ControlText.text == key && e.InteractText.text == paper.GetText(rat)));
                ulong id = paper.NetworkObjectId;
                Exercises.ToiletG();
                var area = bowl.ClogCheckCollider.bounds;
                bool above = Present(paper) && !paper.HeldBy && !rat.HeldObject && paper.LastHeldBy == rat &&
                    paper.GetComponent<Collider>().bounds.min.y > area.max.y &&
                    before == BonusOvens.State;
                // 协程若等到普通帧尾才看，房主已经在 Update 中收走了纸团。
                var step = new WaitForFixedUpdate();
                var hits = new Collider[32];
                bool touched = false;
                float until = Time.time + 1.2f;
                while (Present(paper) && !touched && Time.time < until)
                {
                    yield return step;
                    int count = PhysicsExtensions.OverlapBoxNonAlloc(bowl.ClogCheckCollider, hits, bowl.ClogCheckMask);
                    for (int i = 0; i < count; i++)
                        touched |= hits[i] && hits[i].GetComponent<PickUpInteractable>() == paper;
                }
                yield return Delay(.35f);
                string fraction = expected == OvenProgress.ToiletsDone ? "2/2" : "1/2";
                Room.Trace($"Toilet {bowl.GameGoal} paper={id} above={above} duplicate={duplicate} overlap={touched} " +
                    $"present={Present(paper)} state={BonusOvens.State} stars={game.RestaurantRatingVar.Value} score={Score()}");
                Check(duplicate ? "another real drop in the same bowl stays unconsumed" :
                    $"only the released paper is consumed at {bowl.GameGoal}", above && touched &&
                    (duplicate ? live.All(Present) : !Present(paper) && live.Count(Present) == live.Length - 1) &&
                    Progress(expected, fraction) && NativeUnchanged());
            }

            yield return Drop(true, OvenProgress.Male);
            if (_failed != initialFailures)
                yield break;
            Snapshot("toilets-male");
            yield return Drop(true, OvenProgress.Male, duplicate: true);
            if (_failed != initialFailures)
                yield break;
            Exercises.ToiletT();
            yield return Drop(false, OvenProgress.ToiletsDone);
            if (_failed != initialFailures)
                yield break;
            Exercises.ToiletG();
            Exercises.ToiletT();
            yield return Delay(.3f);
            Check("two drops stay complete without changing native rating or rat score", !rat.HeldObject &&
                stock.All(Present) && supply.Count(Present) == 1 && Progress(OvenProgress.ToiletsDone, "2/2") &&
                NativeUnchanged() && (!TestingBonusScore || ToiletScoreProbe.Reads > 0));
            Snapshot("toilets-done");

            Room.Select(Course.Toilets);
            yield return Delay();
            Check("R clears the duplicate and restores a fresh pair", supply.All(p => !Present(p)) &&
                stock.All(Present) && Progress(OvenProgress.Toilets, "0/2") && NativeUnchanged());
            supply = Paper().Except(stock).ToArray();
            Exercises.ToiletT();
            yield return Drop(false, OvenProgress.Female);
            if (_failed != initialFailures)
                yield break;
            Exercises.ToiletG();
            yield return Delay(.2f);
            Check("can change courses while still holding the next paper", Present(rat.HeldObject));

            if (TestingBonusScore && cards.Length > 2)
            {
                bool Ovens() => BonusOvens.State is OvenProgress.Idle or OvenProgress.Kitchen or
                    OvenProgress.Storage or OvenProgress.Done;
                // 冲突卡尚未揭晓。房主必须检查整本任务书，并且本局只回退一次。
                try
                {
                    game.ChosenGoals[2] = (int)GameGoal.OverflowSinkToilet;
                    yield return Delay(.3f);
                    Check("even a hidden bathroom goal sends the unfinished pair back to ovens",
                        !game.GoalIsActive(GameGoal.OverflowSinkToilet) && goals.SequenceEqual(game.GetCurrentGoals()) &&
                        Ovens() && Present(rat.HeldObject) && stars == game.RestaurantRatingVar.Value && score == Score());
                }
                finally
                {
                    game.ChosenGoals[2] = cards[2];
                }
                BonusOvens.Draw();
                yield return Delay(.3f);
                Check("removing a conflict cannot redraw this round", Ovens() && NativeUnchanged());
            }
        }
        finally
        {
            TestingBonusScore = false;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.3f);
        Check("changing lessons restores all cards, paper supply and practice mode", Round.Active &&
            !TestingBonus && ServiceTask.Progress == 0 && game.InTestModeVar.Value && !rat.HeldObject &&
            BonusOvens.State == OvenProgress.Off && original.SequenceEqual(Cards()) &&
            Paper().Length == stock.Length && stock.All(Present) && stars == game.RestaurantRatingVar.Value &&
            score == Score() && scores.SequenceEqual(Scores()));
    }
}
