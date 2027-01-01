using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 任务和重练都走换场入口。餐厅重建实物，ServiceTask.Reset 统一收回进度、补纸和面粉效果。
internal static class TestTasks
{
    private static readonly (GameGoal Goal, PracticeEntry Entry)[] Entries = TestCatalog.TaskKeys
        .Select(task => (task.Key, new PracticeEntry(task.Value.Key, () => TestCatalog.TaskTitle(task.Key),
            () => IsCurrent(task.Key), () => Enter(task.Key)))).ToArray();
    private static (GameManager Game, GameGoal Goal, int[] Original) _current;

    internal static bool Active => _current.Game && _current.Game == GameManager.instance;
    internal static bool IsCurrent(GameGoal goal) => Active && _current.Goal == goal;
    internal static string Title => TestCatalog.TaskTitle(_current.Goal);
    internal static string Hint => TestCatalog.TaskHint(_current.Goal);
    internal static bool IsEntry(PracticeEntry entry) => Array.Exists(Entries, task => task.Entry == entry);
    internal static bool Enter(GameGoal goal) => Room.ChangeMap(Array.Find(Entries, task => task.Goal == goal).Entry);
    internal static void Retry() => Enter(_current.Goal);

    internal static bool Start(PracticeEntry entry)
    {
        var game = GameManager.instance;
        if (!Room.Ready || !game.InTestModeVar.Value || game.CurrentLevel.Id != LevelId.Restaurant ||
            game.GoalCountVar.Value != 3 || game.RestaurantRatingVar.Value != 3)
            return false;

        var goal = Entries.Single(task => task.Entry == entry).Goal;
        Room.Select(Course.TestTask);
        _current = (game, goal, PracticeGoals.Snapshot());
        try
        {
            // 三星加一张备用。给正式抽签留下两个可换的开局位置，不预填扩展任务或完成标记。
            game.InTestModeVar.Value = false;
            PracticeGoals.Replace((int)GameGoal.RingBell, (int)GameGoal.ChewCables,
                (int)GameGoal.HackComputer, (int)GameGoal.PushBottle);
            ServiceTask.Draw(game, TestCatalog.TaskKeys[goal].Pool | GoalPool.Priority);
            if (!ServiceTask.Revealed(goal))
                throw new InvalidOperationException($"The restaurant cannot offer {entry.Id}.");
            ServiceTask.Tick();
            FaceTask(goal);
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

    private static void FaceTask(GameGoal goal)
    {
        var rat = Exercises.Mice[0];
        var target = ServiceTask.FindNearest(goal, rat.CharacterController.bounds.center);
        if (!target)
            return;
        // 侦察点指向袋子或火源。空手开局先找附近能拿的刀或纸团，拾取仍由玩家完成。
        bool kitchen = goal is ServiceTask.Flour or ServiceTask.Napkins;
        if (kitchen)
        {
            var station = target.transform.position;
            string itemId = goal == ServiceTask.Flour ? "knife" : "paper";
            target = UnityEngine.Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
                .Where(item => item.ItemId == itemId && item.IsSpawned && item.isActiveAndEnabled && !item.HeldBy &&
                    item.HoldableByRat && (goal == ServiceTask.Flour || item.TryGetComponent<Cloggable>(out _)))
                .OrderBy(item => (item.transform.position - station).sqrMagnitude).FirstOrDefault();
            if (!target)
                return;
        }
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
            if (!Physics.Raycast(from, Vector3.down, out var floor, .36f, Physics.DefaultRaycastLayers,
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
        var (game, _, original) = _current;
        if (ReferenceEquals(game, null))
            return;
        try
        {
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
