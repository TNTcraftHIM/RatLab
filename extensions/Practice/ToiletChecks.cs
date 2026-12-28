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
            var copy = new TextTable(typeof(TaskBook), "tasks");
            bool NativeUnchanged() => stars == game.RestaurantRatingVar.Value && score == Score() && scores.SequenceEqual(Scores()) &&
                goals.SequenceEqual(game.GetCurrentGoals()) && cards.SequenceEqual(Cards()) &&
                text.SequenceEqual(screen.PlanParent.GetComponentsInChildren<PlanElement>().Select(p => p.GoalText.text)) &&
                screen.TodoText.text == screen.GetGoalsText() &&
                bowls.All(b => !game.GoalIsActive(b.GameGoal) && b.ClogAmountVar.Value == 0 && !b.IsCompleted);
            bool Progress(int male, int female)
            {
                var goal = screen.transform.Find("Room practice/Goal")?.GetComponent<TextMeshProUGUI>();
                var hint = screen.transform.Find("Room practice/Action")?.GetComponent<TextMeshProUGUI>();
                var lesson = Exercises.ToiletLesson;
                string key = (male, female) switch
                {
                    (4, 4) => "toilets.ready",
                    (4, _) => "toilets.female",
                    (_, 4) => "toilets.male",
                    _ => "toilets.plan"
                };
                return BonusOvens.ToiletStatus == TaskProgress.ToiletCode(male, female) &&
                    BonusOvens.CanDrop == (male + female < 8) && !Room.ShowSkills &&
                    goal && goal.isActiveAndEnabled && goal.text == copy.Format(key, male, female, 4) &&
                    hint && hint.isActiveAndEnabled && hint.text == lesson.Hint;
            }
            Check("toilets practice uses the local rat and both real bowls", Round.Active && TestingBonus &&
                !game.InTestModeVar.Value && ServiceTask.Progress == 0 && rat.IsControlled && Jobs.State(rat).Job == Job.None &&
                bowls.Length == 2 && bowls[0].IsMaleToilet != bowls[1].IsMaleToilet && supply.Length is 8 or 9 &&
                TaskProgress.PerToilet == 4 && !rat.HeldObject && Progress(0, 0));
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

            IEnumerator Drop(bool male, int men, int women, bool duplicate = false)
            {
                var bowl = bowls.Single(b => b.IsMaleToilet == male);
                int before = BonusOvens.ToiletStatus;
                var live = Paper();
                Exercises.ToiletG();
                yield return Delay(.22f);
                var paper = rat.HeldObject;
                Check($"G picks up paper for {bowl.GameGoal} without credit", Present(paper) &&
                    supply.Contains(paper) && paper.HeldBy == rat && paper.LastHeldBy == rat &&
                    !bowl.CanBeInteractedBy(rat) && before == BonusOvens.ToiletStatus && live.All(Present));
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
                    before == BonusOvens.ToiletStatus;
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
                Room.Trace($"Toilet {bowl.GameGoal} paper={id} above={above} duplicate={duplicate} overlap={touched} " +
                    $"present={Present(paper)} status={BonusOvens.ToiletStatus} men={men} women={women} stars={game.RestaurantRatingVar.Value} score={Score()}");
                Check(duplicate ? "a fifth drop in a full bowl stays unconsumed" :
                    $"only the released paper is consumed at {bowl.GameGoal}", above && touched &&
                    (duplicate ? live.All(Present) : !Present(paper) && live.Count(Present) == live.Length - 1) &&
                    Progress(men, women) && NativeUnchanged());
            }

            for (int i = 1; i <= 4; i++)
            {
                yield return Drop(true, i, 0);
                if (_failed != initialFailures)
                    yield break;
            }
            Snapshot("toilets-male");
            yield return Drop(true, 4, 0, duplicate: true);
            if (_failed != initialFailures)
                yield break;
            Exercises.ToiletT();
            for (int i = 1; i <= 4; i++)
            {
                yield return Drop(false, 4, i);
                if (_failed != initialFailures)
                    yield break;
            }
            Exercises.ToiletG();
            Exercises.ToiletT();
            yield return Delay(.3f);
            Check("only eight drops count and practice changes neither rating nor rat score", !rat.HeldObject &&
                stock.All(Present) && supply.Count(Present) == supply.Length - 8 && Progress(4, 4) &&
                NativeUnchanged() && (!TestingBonusScore || ToiletScoreProbe.Reads > 0));
            Snapshot("toilets-done");

            Room.Select(Course.Toilets);
            yield return Delay();
            Check("R clears the duplicate and restores a fresh pair", supply.All(p => !Present(p)) &&
                stock.All(Present) && Progress(0, 0) && NativeUnchanged());
            supply = Paper().Except(stock).ToArray();
            Exercises.ToiletT();
            for (int i = 1; i <= 4; i++)
            {
                yield return Drop(false, 0, i);
                if (_failed != initialFailures)
                    yield break;
            }
            Exercises.ToiletT();
            Exercises.ToiletG();
            yield return Delay(.2f);
            Check("can change courses while still holding the next paper", Present(rat.HeldObject));

            if (TestingBonusScore && cards.Length > 2)
            {
                bool Ovens() => BonusOvens.ToiletStatus == 0 && BonusOvens.State is OvenProgress.Idle or OvenProgress.Kitchen or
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
            BonusOvens.ToiletStatus == 0 && BonusOvens.State == OvenProgress.Off && original.SequenceEqual(Cards()) &&
            Paper().Length == stock.Length && stock.All(Present) && stars == game.RestaurantRatingVar.Value &&
            score == Score() && scores.SequenceEqual(Scores()));
    }
}
