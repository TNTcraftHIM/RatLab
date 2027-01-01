using System.Collections;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    // 初次进入走到原版扣星。菜单按 R 重新载入后，检查同一项已重新揭晓，实物和个人分都已复位。
    private static IEnumerable<object> CheckTask(string id, bool retry)
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        bool ovens = id == "twinovens";
        var goal = ovens ? ServiceTask.Ovens : ServiceTask.Toilets;
        int initial = ovens ? (int)OvenProgress.Idle : TaskProgress.ToiletCode(0, 0);
        bool Score(int count) => game.RestaurantRatingVar.Value == 3 - count && game.ScoreDatas.Count == 1 &&
            !game.ScoreDatas[0].IsChefData && game.ScoreDatas[0].ClientId == rat.OwnerClientId &&
            game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted) == count &&
            game.GoalCompleted(goal) == (count == 1);

        yield return new WaitForSecondsRealtime(.55f);
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var page = screen.PlanParent.GetComponentsInChildren<PlanElement>(true).Single(p => p.MyGoal == goal);
        bool Progress(int status) => ServiceTask.Status(goal) == status &&
            TestTasks.Hint.Contains(PlanElement.GetGoalText(goal, true, false)) &&
            page.GoalText.text.Contains(PlanElement.GetGoalText(goal));
        Require(TestTasks.IsCurrent(goal) && !game.InTestModeVar.Value && ServiceTask.IsCustom(goal) &&
            ServiceTask.Revealed(goal) && game.GetCurrentGoals().Contains(goal) &&
            Round.ControlledPlayer(rat.OwnerClientId) == rat && !rat.HeldObject && rat.CharacterController.isGrounded &&
            Score(0) && Progress(initial), $"{id} fresh live goal, book, empty hands and zero credit (retry={retry})");

        if (ovens)
        {
            var pair = OvenPair.Find();
            Require(OvenPair.Ready(pair) && pair.All(oven => !oven.IsOnVar.Value) &&
                rat.PossibleInteractables.Contains(pair[0]), "both timers idle and the kitchen dial is reachable");
            if (retry)
                yield break;
            pair[0].StartInteract(rat);
            yield return new WaitForSecondsRealtime(.35f);
            Require(OvenPair.Running(pair[0]) && !OvenPair.Running(pair[1]) &&
                goal.GetGoalLocation() == Location.StorageRoom && Progress((int)OvenProgress.Kitchen) &&
                Score(0), "the kitchen timer alone points to storage without scoring");
            TestTasks.FaceOven(pair[1], kitchen: false);
            yield return new WaitForSecondsRealtime(.6f);
            Require(rat.PossibleInteractables.Contains(pair[1]) && pair[1].CanBeInteractedBy(rat),
                "the rat can use the storage dial");
            pair[1].StartInteract(rat);
        }
        else
        {
            var bowls = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None)
                .OrderByDescending(bowl => bowl.IsMaleToilet).ToArray();
            const int each = TaskProgress.PerToilet;
            var paper = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                .Where(p => p.IsSpawned && p.isActiveAndEnabled && !p.HeldBy && p.HoldableByRat &&
                    p.ItemId == "paper" && p.GetComponent<Cloggable>() && p.TryGetComponent<Collider>(out var hit) &&
                    hit.enabled && bowls.Any(b => LayoutDrills.Flat(p.transform.position -
                        b.ClogCheckCollider.bounds.center).sqrMagnitude <= 36f))
                .Take(2 * each).ToArray();
            Require(bowls.Length == 2 && bowls[0].IsMaleToilet && !bowls[1].IsMaleToilet &&
                paper.Length == 2 * each && game.ChosenGoalsContains(ServiceTask.Toilets),
                "two original bowls with a full supply of paper");
            if (retry)
                yield break;
            for (int i = 0; i < paper.Length; i++)
            {
                var drop = RoomChecks.TestTaskDrop(rat, paper[i], bowls[i / each]);
                while (drop.MoveNext())
                    yield return drop.Current;
                int male = Mathf.Min(each, i + 1);
                int female = i + 1 - male;
                Require(!rat.HeldObject && (!paper[i] || !paper[i].IsSpawned) &&
                    bowls.All(b => b.ClogAmountVar.Value == 0) && Progress(TaskProgress.ToiletCode(male, female)) &&
                    Score(i + 1 == paper.Length ? 1 : 0), $"one real paper consumed, men {male}, women {female}");
            }
        }

        float deadline = Time.realtimeSinceStartup + 3f;
        while ((!Score(1) || !page.GoalText.text.Contains("<s>")) && Time.realtimeSinceStartup < deadline)
            yield return null;
        Require(Score(1) && !ServiceTask.Revealed(goal) && page.GoalText.text.Contains("<s>") &&
            Progress(ovens ? (int)OvenProgress.Done : TaskProgress.ToiletsDone),
            $"{id} marked complete, one star removed and the rat credited once");
    }
}

internal static partial class RoomChecks
{
    // 双廊验收已有拿纸、松口和等待纸团落入检测区的动作。
    internal static IEnumerator TestTaskDrop(RatController rat, PickUpInteractable item, ClogToiletInteractable bowl) =>
        CircuitDrop(rat, item, bowl, full: false);
}
