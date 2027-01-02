using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 从本局实际牌序和原物开始。第三张先于第二张完成，末星由原版送到计分板。
    private static IEnumerator CheckCircuitGoals()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        Room.Trace($"Circuit staged checks hungerTime={game.HungerTimeVar.Value} hunger={rat.HungerAmountVar.Value:F4}");
        ulong player = rat.OwnerClientId;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>(true);
        var ovens = OvenPair.Find();
        var ring = Ring();
        var sign = Object.FindObjectsByType<StealInteractable>(FindObjectsSortMode.None)
            .Single(item => item.GameGoal == GameGoal.StealReservedSign);
        var tubes = Object.FindObjectsByType<TeleportTube>(FindObjectsSortMode.None).Where(t =>
            !t.IsNestTeleporter && t.IsSpawned && t.LinkedTeleporter && t.LinkedTeleporter.IsNestTeleporter).ToArray();
        var bowls = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None)
            .OrderByDescending(bowl => bowl.IsMaleToilet).ToArray();
        bool Score(int done) => game.RestaurantRatingVar.Value == 3 - done && game.ScoreDatas.Count == 1 &&
            !game.ScoreDatas[0].IsChefData && game.ScoreDatas[0].ClientId == player &&
            game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted) == done;

        Check("circuit starts in scoring mode with the hidden pair unavailable", ReorderLab.CircuitActive &&
            !game.InTestModeVar.Value && Round.ControlledPlayer(player) == rat && !rat.HeldObject &&
            ring.IsSpawned && sign.IsSpawned && !ring.CanBeInteractedBy(rat) && !sign.CanBeInteractedBy(rat) &&
            OvenPair.Ready(ovens) && tubes.Length == 2 && bowls.Length == 2 && bowls[0].IsMaleToilet &&
            !bowls[1].IsMaleToilet && TaskProgress.PerToilet == 4);
        if (_failed != 0)
            yield break;

        // 不另补纸。只取本局两厕附近的可用实物，第五团投错后还要捡回。
        var paper = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(p => p.IsSpawned && p.isActiveAndEnabled && p.HoldableByRat && p.ItemId == "paper" &&
                p.GetComponent<Cloggable>() && p.TryGetComponent<Collider>(out var hit) && hit.enabled && !p.HeldBy &&
                bowls.Any(b => LayoutDrills.Flat(p.transform.position - b.ClogCheckCollider.bounds.center).sqrMagnitude <= 36f))
            .Take(8).ToArray();
        Check("circuit supplies eight papers before the first interaction", paper.Length == 8 &&
            ServiceTask.Status(ServiceTask.Toilets) == TaskProgress.ToiletCode(0, 0));
        if (_failed != 0)
            yield break;

        ovens[0].StartInteract(rat);
        yield return Delay();
        Check("kitchen alone points to storage without scoring", OvenPair.Running(ovens[0]) &&
            ServiceTask.Status(ServiceTask.Ovens) == (int)OvenProgress.Kitchen &&
            ServiceTask.Ovens.GetGoalLocation() == Location.StorageRoom && Score(0));
        ovens[0].MicrowaveDoor.StartInteract(rat);
        yield return Delay();
        Check("interrupting the kitchen timer emphasizes both idle ovens again",
            !ovens.Any(OvenPair.Running) && ovens.All(Emphasized));
        ovens[1].StartInteract(rat);
        yield return Delay();
        Check("running both clocks in succession leaves the third card hidden", !OvenPair.Running(ovens[0]) &&
            OvenPair.Running(ovens[1]) && ServiceTask.Status(ServiceTask.Ovens) == (int)OvenProgress.Storage &&
            !ring.CanBeInteractedBy(rat) && !sign.CanBeInteractedBy(rat));
        Check("hidden heist leaves both pickups unmarked", !Emphasized(ring) && !Emphasized(sign));
        HubFixedBook(CircuitGoals, 0);
        if (_failed != 0)
            yield break;
        ovens[0].MicrowaveDoor.StartInteract(rat);
        yield return Delay();
        if (!OvenPair.Running(ovens[0]))
            ovens[0].StartInteract(rat);
        yield return Delay();
        Check("overlap unlocks both pickups and neither single-item task", ovens.All(OvenPair.Running) &&
            ring.CanBeInteractedBy(rat) && sign.CanBeInteractedBy(rat) &&
            !game.GoalIsActive(GameGoal.StealRing) && !game.GoalIsActive(GameGoal.StealReservedSign));
        Check("revealed heist emphasizes both pickups and clears both ovens",
            Emphasized(ring) && Emphasized(sign) && !ovens.Any(Emphasized));
        Check("heist scout points only to the nearer pickup from either side",
            TaskStep.Destination(ServiceTask.Heist, ring.transform.position, rat.HeldObject) == ring &&
            TaskStep.Destination(ServiceTask.Heist, sign.transform.position, rat.HeldObject) == sign);
        HubFixedBook(CircuitGoals, 1);
        if (_failed != 0)
            yield break;

        // 首次送达后把戒指带离鼠窝。此后仅预订牌入窝仍应只算一件。
        yield return CircuitCarry(rat, ring, sign, tubes[0]);
        Check("ring alone points to the sign", ring.IsInNest() && !sign.IsInNest() && Score(1) &&
            ServiceTask.Status(ServiceTask.Heist) == 1 && ServiceTask.Heist.GetGoalLocation() == Location.MainRestaurant);
        if (_failed != 0)
            yield break;
        ReorderPosition(rat, new Vector3(-3, 0, -8.5f), Vector3.forward);
        yield return Delay(.25f);
        ring.Drop(rat);
        yield return Delay();
        Check("removing the ring clears the first delivery", !ring.HeldBy && !ring.IsInNest() &&
            ServiceTask.Status(ServiceTask.Heist) == 0 && Score(1));
        Check("dropping the ring outside restores both heist highlights", Emphasized(ring) && Emphasized(sign));
        if (_failed != 0)
            yield break;
        yield return CircuitCarry(rat, sign, ring, tubes[1]);
        if (_failed != 0)
            yield break;
        sign.Drop(rat);
        yield return Delay();
        Check("successive deliveries leave only the sign in the nest", !sign.HeldBy && sign.IsInNest() &&
            !ring.IsInNest() && ServiceTask.Status(ServiceTask.Heist) == 2 &&
            ServiceTask.Heist.GetGoalLocation() == Location.BackOffice);
        Check("only the undelivered ring remains emphasized", Emphasized(ring) && !Emphasized(sign));
        HubFixedBook(CircuitGoals, 1);
        if (_failed != 0)
            yield break;
        yield return CircuitCarry(rat, ring, sign, tubes[0]);
        Check("only simultaneous presence earns the second point and leaves the toilets", sign.IsInNest() &&
            ring.IsInNest() && Score(2) && game.GoalCompleted(ServiceTask.Heist) && pages[2].GoalText.text.Contains("<s>") &&
            game.GetCurrentGoals().SequenceEqual(new[] { ServiceTask.Toilets }) && screen.TodoText.text == screen.GetGoalsText());
        if (_failed != 0)
            yield break;
        ring.Drop(rat);
        yield return Delay();
        Check("completed heist clears both pickups and leaves both toilets emphasized",
            !Emphasized(ring) && !Emphasized(sign) && bowls.All(Emphasized));

        for (int i = 0; i < paper.Length; i++)
        {
            if (i == 4)
            {
                yield return CircuitDrop(rat, paper[i], bowls[0], full: true);
                Check("the fifth paper earns nothing in the full men's bowl", Score(2) &&
                    ServiceTask.Status(ServiceTask.Toilets) == TaskProgress.ToiletCode(4, 0));
                if (_failed != 0)
                    yield break;
            }
            yield return CircuitDrop(rat, paper[i], bowls[i / 4], full: false);
            if (i < 7)
            {
                int male = Mathf.Min(4, i + 1), female = i + 1 - male;
                int expected = TaskProgress.ToiletCode(male, female);
                Check($"circuit paper {male}/{female} updates both lists without early credit", Score(2) &&
                    !game.GoalCompleted(ServiceTask.Toilets) && ServiceTask.Status(ServiceTask.Toilets) == expected &&
                    pages[1].GoalText.text.Contains(TaskBook.Toilets(expected)) &&
                    screen.TodoText.text.Contains(TaskBook.Toilets(expected)));
            }
            if (_failed != 0)
                yield break;
        }
        Check("four papers per side finish all three goals with zero stars", Score(3) &&
            bowls.All(b => b.ClogAmountVar.Value == 0) && CircuitGoals.All(game.GoalCompleted) &&
            game.CurrentGameState.Value == GameState.GameEnd && game.CurrentGameResult.Value == GameResult.RatsCompletedGoals);
        if (_failed != 0)
            yield break;

        var canvas = GameCanvas.instance;
        bool Ready() => game.CurrentGameState.Value == GameState.ScoreScreen && canvas.CurrentScreen is ScoreScreen &&
            !canvas.ShowLoadingScreen && !TransitionScreen.instance.InTransition;
        float timeout = Time.realtimeSinceStartup + 35f;
        while (!Ready() && Time.realtimeSinceStartup < timeout)
            yield return null;
        yield return null; // 旧计分行到帧尾才销毁。
        var rows = canvas.GetScreen<ScoreScreen>().RatsScoreBoard.RowsParent.GetComponentsInChildren<ScoreRow>();
        Check("circuit scoreboard credits the local rat with three goals", Ready() && Score(3) && rows.Length == 1 &&
            rows[0].GetComponentsInChildren<TextMeshProUGUI>().ElementAtOrDefault(1)?.text == "3");
    }

    // 只把持物鼠摆到本局外管口，靠向前输入入窝。单件任务的 CarryRingHome 要求测试模式及零分。
    private static IEnumerator CircuitCarry(RatController rat, StealInteractable item, StealInteractable other, TeleportTube tube)
    {
        ReorderPosition(rat, item.transform.position + Vector3.forward * .19f, Vector3.back);
        if (item.CanBeInteractedBy(rat))
            item.StartInteract(rat);
        yield return Delay(.25f);
        // 同一件实物还在第一只鼠嘴里时，切到空手队友看粗边和侦察，再还给持物者走管道。
        var teammate = Exercises.Mice[1];
        PaperControl(teammate);
        try
        {
            yield return Delay();
            bool pending = !other.IsInNest();
            Check($"circuit {item.GameGoal} teammate sees only the loose undelivered pickup",
                teammate.IsControlled && !teammate.HeldObject && item.HeldBy == rat && !Emphasized(item) &&
                Emphasized(other) == pending && TaskStep.Destination(ServiceTask.Heist,
                    teammate.CharacterController.transform.position, teammate.HeldObject) == (pending ? other : null));
        }
        finally
        {
            PaperControl(rat);
        }
        rat.TeleportTo(tube.StartPoint.position, Quaternion.LookRotation(tube.EndPoint.position - tube.StartPoint.position));
        Physics.SyncTransforms();
        yield return Delay(.2f);
        Check($"circuit {item.GameGoal} pickup outside the nest cannot score", item.HeldBy == rat &&
            rat.HeldObject == item && !item.IsInNest() && !GameManager.instance.GoalCompleted(ServiceTask.Heist));
        Check($"circuit {item.GameGoal} carrier has no heist emphasis or scout target",
            rat.IsControlled && !Emphasized(item) && !Emphasized(other) &&
            !TaskStep.Destination(ServiceTask.Heist, rat.CharacterController.transform.position, rat.HeldObject));
        if (_failed != 0)
            yield break;
        yield return WalkThroughTube(tube, $"circuit {item.GameGoal} via {tube.MyLocation}");
        try
        {
            DrillInput.Move = Vector2.up;
            for (int i = 0; i < 42 && !item.IsInNest(); i++)
                yield return new WaitForFixedUpdate();
        }
        finally
        {
            DrillInput.Move = Vector2.zero;
        }
        yield return Delay();
        Check($"circuit {item.GameGoal} enters while still carried", rat.HeldObject == item &&
            item.HeldBy == rat && item.IsInNest());
    }
}
