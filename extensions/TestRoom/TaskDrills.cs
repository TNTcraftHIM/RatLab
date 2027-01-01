using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 任务和重练都走换场入口。餐厅重建实物，ServiceTask.Reset 统一收回进度、补纸和面粉效果。
internal static class TestTasks
{
    private static readonly Dictionary<GameGoal, PracticeEntry> Entries = new();
    private static (GameManager Game, GameGoal? Goal, int[] Original) _current;

    internal static bool Active => _current.Game && _current.Game == GameManager.instance;
    internal static bool IsSabotage => Active && !_current.Goal.HasValue;
    internal static bool IsCurrent(GameGoal goal) => Active && _current.Goal == goal;
    internal static string Title => _current.Goal is { } goal ? TestCatalog.TaskTitle(goal) : SabotageDrill.Title;
    internal static string Hint => _current.Goal is { } goal ? TestCatalog.TaskHint(goal) : SabotageDrill.Hint;
    internal static bool IsEntry(PracticeEntry entry) => entry == SabotageDrill.Entry || GoalOf(entry).HasValue;
    internal static GameGoal? PendingGoal => GoalOf(Room.PendingEntry);

    // 返厅和加载期间只查原来的换场请求。原版男厕的编号是 0。
    private static GameGoal? GoalOf(PracticeEntry entry)
    {
        if (entry == null)
            return null;
        foreach (var task in Entries)
            if (task.Value == entry)
                return task.Key;
        return null;
    }

    internal static bool Enter(GameGoal goal)
    {
        if (!Entries.TryGetValue(goal, out var entry))
        {
            entry = new PracticeEntry(TestCatalog.TaskId(goal), () => TestCatalog.TaskTitle(goal),
                () => IsCurrent(goal), () => Enter(goal));
            Entries.Add(goal, entry);
        }
        return Room.ChangeMap(entry);
    }

    internal static void Retry()
    {
        if (_current.Goal is { } goal)
            Enter(goal);
        else
            Room.ChangeMap(SabotageDrill.Entry);
    }

    internal static bool Start(PracticeEntry entry)
    {
        var game = GameManager.instance;
        if (!Room.Ready || !game.InTestModeVar.Value || game.CurrentLevel.Id != LevelId.Restaurant ||
            game.GoalCountVar.Value != 3 || game.RestaurantRatingVar.Value != 3)
            return false;

        var goal = GoalOf(entry);
        Room.Select(Course.TestTask);
        _current = (game, goal, PracticeGoals.Snapshot());
        try
        {
            game.InTestModeVar.Value = false;
            bool ready = goal is { } task ? Begin(game, task) : SabotageDrill.Start();
            if (!ready)
                throw new InvalidOperationException($"The restaurant cannot offer {entry.Id}.");
            Room.Refresh();
            return true;
        }
        catch (Exception error)
        {
            Room.Trace($"Could not start {entry.Id}: {error}");
            Reset();
            return false;
        }
    }

    private static bool Begin(GameManager game, GameGoal goal)
    {
        if (!TestCatalog.TaskKeys.TryGetValue(goal, out var task))
            return OriginalTasks.Start(goal);

        // 三星加一张备用。正式抽签检查实物和冲突，双厕入选时也由它补齐纸团。
        PracticeGoals.Replace((int)GameGoal.RingBell, (int)GameGoal.ChewCables,
            (int)GameGoal.HackComputer, (int)GameGoal.PushBottle);
        ServiceTask.DrawPractice(game, task.Pool);
        if (!ServiceTask.Revealed(goal))
            return false;
        ServiceTask.Tick();
        FaceTask(goal);
        return true;
    }

    private static void FaceTask(GameGoal goal)
    {
        var rat = Exercises.Mice[0];
        if (goal == ServiceTask.Ovens)
        {
            var ovens = OvenPair.Find();
            if (OvenPair.Ready(ovens))
                FaceOven(ovens[0], kitchen: true);
            return;
        }
        var target = ServiceTask.FindNearest(goal, rat.CharacterController.bounds.center);
        if (!target)
            return;
        // 侦察点指向袋子、火源或马桶。只把鼠摆在可用的刀或纸团附近，拾取交给玩家。
        bool pickup = goal is ServiceTask.Flour or ServiceTask.Napkins or ServiceTask.Toilets;
        if (pickup)
        {
            var station = target is ClogToiletInteractable bowl ? bowl.ClogCheckCollider.bounds.center : target.transform.position;
            string itemId = goal == ServiceTask.Flour ? "knife" : "paper";
            target = UnityEngine.Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                .Where(item => item.ItemId == itemId && item.IsSpawned && item.isActiveAndEnabled && !item.HeldBy &&
                    item.HoldableByRat && (goal == ServiceTask.Flour || item.TryGetComponent<Cloggable>(out _)))
                .OrderBy(item => (item.transform.position - station).sqrMagnitude).FirstOrDefault();
        }
        FaceTarget(target, pickup);
    }

    // 沿用 TwinOvens.Focus 的厨房操作台和储藏室箱沿。只定位，不开炉、关门或读取练习进度。
    internal static void FaceOven(MicrowaveTimerInteractable oven, bool kitchen)
    {
        var rat = Exercises.Mice[0];
        var point = oven.transform.position;
        var side = kitchen ? new Vector3(-.21f, 0, -.06f) : new Vector3(.037f, 0, .22f);
        if (!Physics.Raycast(point + side, Vector3.down, out var floor, .3f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore) || floor.normal.y < .8f)
            return;
        rat.TeleportTo(floor.point + Vector3.up * (rat.CharacterController.bounds.extents.y + .005f),
            Quaternion.LookRotation(-side));
        Physics.SyncTransforms();
        rat.FirstPersonCameraPosition.LookAt(point);
        Exercises.SnapView();
    }

    internal static void FaceTarget(Component target, bool kitchen = false)
    {
        if (!target)
            return;
        var rat = Exercises.Mice[0];
        var point = target.transform.position;
        void Stand(Vector3 feet)
        {
            // 与 ReorderPosition、Exercises.FaceRat 使用同一鼠身和眼高。
            var position = feet + Vector3.up * .125f;
            rat.TeleportTo(position, Quaternion.LookRotation(point - position - Vector3.up * .085f));
            Physics.SyncTransforms();
            Exercises.SnapView();
        }

        if (target is PaperDispenser)
        {
            // PaperChecks 的第二跳落点。只摆鼠，第一次抽纸仍须本人按交互键。
            point = target.GetComponentsInChildren<Collider>().First(shape => shape.enabled).bounds.center;
            Stand(new Vector3(6.39f, 1.31f, -13.32f));
            return;
        }

        // 沿用 RelightChecks 的台面探测。周围放不下鼠时，保留原出生点。
        foreach (var side in new[] { Vector3.left, Vector3.back, Vector3.forward, Vector3.right })
        {
            var from = point + side * .235f + Vector3.up * .15f;
            // 正式补出的纸团起初在地面上方 .28 米，留出它落地前的高度。
            if (!Physics.Raycast(from, Vector3.down, out var floor, kitchen ? .5f : .36f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore) || !LayoutDrills.Supported(rat, floor.point, target.transform))
                continue;
            // 货架可能有上下两层。沿用 KitchenRound 的净空检查，避免把鼠摆进隔板。
            if (kitchen && Physics.CheckSphere(floor.point + Vector3.up * .125f, rat.CharacterController.radius,
                    LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore))
                continue;
            Stand(floor.point);
            return;
        }
    }

    internal static void Reset()
    {
        var (game, goal, original) = _current;
        if (ReferenceEquals(game, null))
            return;
        try
        {
            if (!goal.HasValue)
                SabotageDrill.Reset();
            ServiceTask.Reset();
        }
        finally
        {
            _current = default;
            if (game && game == GameManager.instance && game.IsSpawned && game.IsHost && game.NetworkManagerReal &&
                game.NetworkManagerReal.NetworkConfig.NetworkTransport is LocalOnly)
            {
                game.InTestModeVar.Value = true;
                if (game.CurrentGameState.Value == GameState.InGame)
                    PracticeGoals.Replace(original);
            }
        }
    }
}
