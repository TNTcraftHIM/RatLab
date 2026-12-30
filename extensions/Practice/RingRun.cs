using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static class RingRun
{
    private const GameGoal Goal = GameGoal.StealRing;
    private static PickUpInteractable _ring;

    internal static int Site => TrainingRules.RingSite(Room.Current, Restaurant.Layout);
    internal static bool Completed => Room.Current == Course.Ring && GameManager.instance.GoalCompleted(Goal);
    internal static bool Scoring => Room.Current == Course.Ring && Room.Ready && !Completed;
    internal static bool Carrying => _ring && Exercises.Mice[0].HeldObject == _ring;
    internal static bool Dropped => _ring && _ring.LastHeldBy && !_ring.HeldBy;

    internal static bool Begin(bool kitchen)
    {
        var game = GameManager.instance;
        if (!Room.Ready || Room.Current != Course.Ring || !game.InTestModeVar.Value ||
            game.CurrentLevel.Id != LevelId.Restaurant || Restaurant.Layout != 0 ||
            game.RestaurantRatingVar.Value <= 1 || Completed)
            return false;

        var rat = Exercises.Mice[0];
        var ring = GameObject.Find("RingInteractable")?.GetComponent<PickUpInteractable>();
        var box = GameObject.Find("ring_box");
        int layout = TrainingRules.RingLayout(kitchen);
        int site = TrainingRules.RingSite(Room.Current, layout);
        if (!rat.IsControlled || rat.HeldObject || !box || !ring || !ring.IsSpawned || !ring.IsOwner ||
            ring.HeldBy || ring.LastHeldBy is not null || ring is not IGameGoalObject { GameGoal: Goal } ||
            Seating.Uses(layout, site))
            return false;

        var feet = kitchen ? new Vector3(-.55f, 0, -12.055f) : new Vector3(4.16f, 0, -9.02f);
        if (!LayoutDrills.Supported(rat, feet, box.transform))
            return false;
        Restaurant.Apply(layout);
        if (Restaurant.Layout != layout || Vector3.Distance(ring.transform.position, Restaurant.Place(site)) > .15f)
            return false;

        // 只在新局空手站上地面。上柜、拾取和钻管全部交给原版。
        var cc = rat.CharacterController;
        float height = cc.transform.position.y - cc.bounds.min.y;
        rat.TeleportTo(feet + Vector3.up * (height + .012f), Quaternion.LookRotation(kitchen ? Vector3.right : Vector3.back));
        Physics.SyncTransforms();
        Exercises.SnapView();

        // 保留原版初始星数。唯一一张卡由 CheckWinConditions 扣星、计分并划掉，送达后仍可重练。
        PracticeGoals.Replace((int)Goal);
        _ring = ring;
        return true;
    }
}
