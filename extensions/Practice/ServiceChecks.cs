using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 单独启动，末星交给原版直至计分板。这里只排任务顺序，不写完成状态或个人分数。
    private static IEnumerator CheckService()
    {
        var game = GameManager.instance;
        bool finished = false;
        try
        {
            if (_failed != 0 || !Round.Active || !Room.HasArg("-ratlab-verify") || !Room.HasArg("-ratlab-service-check"))
                yield break;

            var order = new[] { ServiceTask.Ovens, ServiceTask.Toilets, ServiceTask.Doors, GameGoal.RingBell };
            var rat = Exercises.Mice[0];
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            var copy = new TextTable(typeof(TaskBook), "tasks");
            var ovens = OvenPair.Find();
            var doors = ServiceGoals.FindDoors();
            var bowls = Object.FindObjectsByType<ClogToiletInteractable>(FindObjectsSortMode.None)
                .OrderByDescending(bowl => bowl.IsMaleToilet).ToArray();
            Check("service starts with a local rat, two microwaves, two bowls and three closed doors",
                Round.ControlledPlayer(rat.OwnerClientId) == rat && OvenPair.Ready(ovens) &&
                bowls.Length == 2 && bowls[0].IsMaleToilet && !bowls[1].IsMaleToilet &&
                doors is { Length: 3 } && doors.All(door => !door.IsOpenVar.Value));
            if (_failed != 0)
                yield break;

            // 首次揭晓会登记可用纸团的网络编号，要先生成再开局。
            var paper = new PickUpInteractable[2 * TaskProgress.PerToilet];
            Check("eight paper balls are available before reveal", paper.Length == 8 && Exercises.SpawnPaper(paper));
            if (_failed != 0)
                yield break;
            // 借用锁定专项的本机开关，恢复 CheckWinConditions 和原版两张揭晓上限。
            TestingGoalLock = true;
            game.InTestModeVar.Value = false;
            game.GoalCountVar.Value = game.RestaurantRatingVar.Value = 3;
            game.ChosenGoals.Clear();
            foreach (var goal in order)
                game.ChosenGoals.Add((int)goal);
            ServiceTask.DrawExperimental(game, GoalPool.All | GoalPool.Doors);
            LayoutInput.Book = true;
            game.LevelStartClientRpc();
            yield return Delay(.55f);

            var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>();
            var targets = AccessTools.FieldRefAccess<GameManager, Dictionary<GameGoal, IGameGoalObject>>(game, "goalToObject");
            bool Score(int done) => game.RestaurantRatingVar.Value == 3 - done && game.ScoreDatas.Count == 1 &&
                !game.ScoreDatas[0].IsChefData && game.ScoreDatas[0].ClientId == rat.OwnerClientId &&
                game.ScoreDatas[0].GetValue(ScoreDataField_Rat.GoalsCompleted) == done;
            bool Pair(int first) => game.GetCurrentGoals().SequenceEqual(order.Skip(first).Take(2)) &&
                pages.Skip(first).Take(2).All(page => page.GoalText.text.Contains(PlanElement.GetGoalText(page.MyGoal))) &&
                pages.Skip(first + 2).All(page => page.GoalText.text.Contains("???") &&
                    !screen.TodoText.text.Contains(PlanElement.GetGoalText(page.MyGoal, true, true))) &&
                screen.TodoText.text == screen.GetGoalsText() && !screen.TodoText.text.Contains("---MISSING---");
            bool Credit(int done, string key) => Score(done) && game.GoalCompleted(order[done - 1]) &&
                pages[done - 1].GoalText.text.Contains("<s>") &&
                screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>()
                    .Count(row => row.MessageText.text == copy.Format(key, rat.UserNameVar.Value.ToString())) == 1;
            Check("InitGoals registers all three new IDs and opens only the first pair", Round.Active &&
                order.Take(3).All(g => targets.TryGetValue(g, out var item) && item is ServiceTask && item.GameGoal == g) &&
                pages.Select(p => p.MyGoal).SequenceEqual(order) && screen.TodoList.localScale.x > .5f &&
                Pair(0) && Score(0) && pages[0].GoalText.text.Contains(copy.Format("ovens.goal", 0)) &&
                pages[1].GoalText.text.Contains(copy.Format("toilets.goal", 0, 0, 4)) &&
                screen.TodoText.text.Contains(copy.Format("toilets.goal", 0, 0, 4)));
            Check("both toilets have their own supply and need no material hint",
                TaskViews(screen, ServiceTask.Toilets, copy.Format("toilets.goal", 0, 0, 4), Location.RestRoom.TranslateEnum()));
            Check("both idle microwaves are emphasized", ovens.All(Emphasized));
            Check("both empty toilets and all eight loose paper balls are emphasized",
                bowls.All(Emphasized) && paper.All(Emphasized));
            Check("scouting chooses the closest microwave and toilet",
                ovens.All(o => ServiceTask.FindNearest(ServiceTask.Ovens, o.transform.position) == o) &&
                bowls.All(b => ServiceTask.FindNearest(ServiceTask.Toilets, b.transform.position) == b));
            if (_failed != 0)
                yield break;
            Snapshot("service-book");

            doors[0].StartInteract(rat);
            doors[1].StartInteract(rat);
            ovens[0].StartInteract(rat);
            yield return Delay();
            Check("one microwave points to storage while the two gaps stay hidden", Pair(0) && Score(0) &&
                ServiceTask.Status(ServiceTask.Ovens) == (int)OvenProgress.Kitchen && ServiceTask.Status(ServiceTask.Doors) == 0 &&
                pages[0].GoalText.text.Contains(copy["ovens.start-storage"]) &&
                screen.TodoText.text.Contains(copy["ovens.start-storage"]));
            Check("starting one microwave removes only its outline",
                !Emphasized(ovens[0]) && Emphasized(ovens[1]) && bowls.All(Emphasized));
            ovens[1].StartInteract(rat);
            yield return Delay();
            Check("microwaves score once and reveal the existing gaps without credit", Credit(1, "ovens.complete") &&
                Pair(1) && ServiceTask.Status(ServiceTask.Doors) == 8 && pages[2].GoalText.text.Contains(copy["doors.close"]));
            Check("finishing both microwaves clears their outlines and keeps both toilets",
                !ovens.Any(Emphasized) && bowls.All(Emphasized));
            if (_failed != 0)
                yield break;
            doors[1].StartInteract(rat);

            for (int i = 0; i < paper.Length; i++)
            {
                var item = paper[i];
                var facing = Quaternion.LookRotation(new Vector3(0, -.75f, -1));
                rat.TeleportTo(item.transform.position + new Vector3(0, .04f, .19f), facing);
                item.StartInteract(rat);
                yield return Delay(.22f);
                Check($"paper {i} is held before release", item.HeldBy == rat && item.LastHeldBy == rat && Score(1));
                if (i == 0)
                    Check("holding paper leaves both toilets emphasized without any paper",
                        bowls.All(Emphasized) && !paper.Any(Emphasized));
                if (_failed != 0)
                    yield break;
                // 只对齐持纸鼠。走原版松手、重力落入检测区和房主消耗。
                var area = bowls[i / TaskProgress.PerToilet].ClogCheckCollider.bounds;
                var target = new Vector3(area.center.x, area.max.y + .32f, area.center.z);
                var pos = target + new Vector3(0, .04f, .18f);
                rat.TeleportTo(pos, facing);
                Physics.SyncTransforms();
                rat.TeleportTo(pos + target - item.transform.position, facing);
                Physics.SyncTransforms();
                item.Drop(rat);
                yield return Delay(.75f);
                Check($"paper {i} is consumed without advancing the original single bowls",
                    (!item || !item.IsSpawned) && bowls.All(bowl => bowl.ClogAmountVar.Value == 0));
                if (i + 1 < paper.Length)
                {
                    int male = Mathf.Min(i + 1, 4), female = i + 1 - male;
                    string goal = male == 4 ? "toilets.female" : "toilets.goal";
                    Check($"toilet progress {male} and {female} updates both lists with no early score",
                        Pair(1) && Score(1) && !game.GoalCompleted(ServiceTask.Toilets) &&
                        ServiceTask.Status(ServiceTask.Toilets) == TaskProgress.ToiletCode(male, female) &&
                        TaskViews(screen, ServiceTask.Toilets, copy.Format(goal, male, female, 4), Location.RestRoom.TranslateEnum()));
                    Check($"toilet progress {male} and {female} emphasizes only unfinished bowls and remaining paper",
                        Emphasized(bowls[0]) == (male < TaskProgress.PerToilet) && Emphasized(bowls[1]) &&
                        paper.Skip(i + 1).All(Emphasized));
                    if (i == 3)
                        Snapshot("service-next");
                }
                if (_failed != 0)
                    yield break;
            }
            Check("the eighth paper scores once and exposes the stock reserve", Credit(2, "toilets.complete") &&
                pages[1].GoalText.text.Contains(copy.Format("toilets.goal", 4, 4, 4)) &&
                Pair(2) && ServiceTask.Status(ServiceTask.Doors) == 1);
            Check("finishing both toilets clears their outlines", !bowls.Any(Emphasized));
            if (_failed != 0)
                yield break;

            doors[1].StartInteract(rat);
            yield return Delay();
            Check("two gaps start the timer without immediate credit", Score(2) &&
                ServiceTask.Status(ServiceTask.Doors) is > 30 and <= TaskProgress.DoorMax);
            doors[1].StartInteract(Exercises.Chef);
            yield return Delay(.25f);
            Check("widening one gap cancels the hold", doors[1].IsFullyOpen && Score(2) &&
                ServiceTask.Status(ServiceTask.Doors) == 1 && Pair(2));
            if (_failed != 0)
                yield break;
            double start = game.NetworkManager.ServerTime.Time;
            doors[2].StartInteract(rat);
            yield return Delay(1.1f);
            Check("one second cannot finish the kitchen doors", Score(2) && !game.GoalCompleted(ServiceTask.Doors) &&
                ServiceTask.Status(ServiceTask.Doors) is > 30 and <= TaskProgress.DoorMax);
            float timeout = Time.realtimeSinceStartup + TaskProgress.DoorSeconds + 3;
            while (game.CurrentGameState.Value == GameState.InGame && Time.realtimeSinceStartup < timeout)
                yield return null;
            double elapsed = game.NetworkManager.ServerTime.Time - start;
            yield return Delay(.2f);
            Room.Trace($"Service final hold={elapsed:F3}s rating={game.RestaurantRatingVar.Value} result={game.CurrentGameResult.Value}");
            Check("eight fresh seconds win with the stock reserve unused", elapsed >= TaskProgress.DoorSeconds &&
                Credit(3, "doors.complete") &&
                !game.GoalCompleted(GameGoal.RingBell) && game.CurrentGameState.Value == GameState.GameEnd &&
                game.CurrentGameResult.Value == GameResult.RatsCompletedGoals);
            if (_failed != 0)
                yield break;
            LayoutInput.Book = false;
            // EnterScreen 先 Destroy 旧行再添加新行，旧物件到帧尾才销毁。等原版转场结束再数可见行。
            var canvas = GameCanvas.instance;
            bool Ready() => game.CurrentGameState.Value == GameState.ScoreScreen &&
                canvas.CurrentScreen is ScoreScreen && !canvas.ShowLoadingScreen && !TransitionScreen.instance.InTransition;
            timeout = Time.realtimeSinceStartup + 35;
            while (!Ready() && Time.realtimeSinceStartup < timeout)
                yield return null;
            yield return null;
            var rows = canvas.GetScreen<ScoreScreen>().RatsScoreBoard.RowsParent.GetComponentsInChildren<ScoreRow>();
            var cells = rows.Select(row => row.GetComponentsInChildren<TextMeshProUGUI>().Select(cell => cell.text).ToArray()).ToArray();
            Room.Trace($"Service scoreboard state={game.CurrentGameState.Value} screen={canvas.CurrentScreen?.GetType().Name} " +
                $"ready={Ready()} score={Score(3)} rows={rows.Length} cells={string.Join(" / ", cells.Select(row => string.Join("|", row)))}");
            Check("native scoreboard shows three completed goals for the local rat",
                Ready() && Score(3) && rows.Length == 1 && cells[0].ElementAtOrDefault(1) == "3");
            finished = true;
        }
        finally
        {
            if (!finished && _failed == 0)
                Check("service check interrupted", false);
            LayoutInput.Book = false;
            if (TestingGoalLock && game && game.IsSpawned)
                game.InTestModeVar.Value = true;
            TestingGoalLock = false;
            ServiceTask.Reset();
            Room.Trace($"SERVICE CHECKS COMPLETE failures={_failed}");
            Application.Quit();
        }
    }
}
