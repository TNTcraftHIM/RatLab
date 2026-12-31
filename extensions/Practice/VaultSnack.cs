using System.Collections.Generic;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

// 只在本课记住原版密室货架上的实物。进出课程和重练均重载餐厅，机关与食物由场景复原。
internal static class VaultSnack
{
    private static readonly Dictionary<PickUpInteractable, ulong> Stock = new();
    private static BookInteractable _book;
    private static RatEatable _bite;
    private static RatController Rat => Exercises.Mice[0];

    internal static bool Active => Room.Current == Course.VaultSnack && _book && _book.IsSpawned;
    internal static bool Opened => Active && _book.IsOpenVar.Value;
    internal static bool Completed => Active && _bite && !_bite.IsSpawned && !_bite.gameObject.activeSelf;
    internal static bool Carrying => Active && Registered(Rat.HeldObject) && Rat.HeldObject.HeldBy == Rat;
    internal static bool WrongCheese => Active && Rat.HeldObject && Rat.HeldObject.ItemId == "cheese" && !Carrying;
    internal static bool InNest => Carrying && !Rat.GetCurrentTeleport() && Rat.GetRatLocation() == RatLocation.InNest;
    internal static bool Exhausted
    {
        get
        {
            if (!Active || Completed)
                return false;
            foreach (var item in Stock.Keys)
                if (Registered(item) && (item.HeldBy || item.transform.position.y >= -1f))
                    return false;
            return true;
        }
    }

    internal static bool Registered(PickUpInteractable item) =>
        item && item.IsSpawned && item.isActiveAndEnabled && Stock.TryGetValue(item, out var id) && item.NetworkObjectId == id;

    internal static bool Begin()
    {
        End();
        var game = GameManager.instance;
        if (!Room.Ready || Room.Current != Course.VaultSnack || !game.InTestModeVar.Value ||
            game.CurrentLevel.Id != LevelId.Restaurant || Restaurant.Layout != 0 || !Rat.IsControlled || Rat.HeldObject)
            return false;
        var book = Object.FindAnyObjectByType<BookInteractable>();
        var feet = new Vector3(-7.69f, 0, -1.98f);
        if (!book || !book.IsSpawned || book.IsOpenVar.Value || !book.BookCaseTransform || !book.BookCaseTarget ||
            !LayoutDrills.Supported(Rat, feet, book.transform))
            return false;

        // 六块搁板前的三排三角酪都是独立场景根。厨房三角酪和方酪也叫 cheese，不能按编号认货。
        foreach (var food in Object.FindObjectsByType<RatEatable>(FindObjectsSortMode.None))
        {
            var item = food.PickupInteractable;
            if (!item || !item.IsSpawned || item.HeldBy || item.LastHeldBy || item.ItemId != "cheese" ||
                !item.name.StartsWith("CheeseTriangle (", System.StringComparison.Ordinal) || food.InstantlyEat)
                continue;
            var p = item.transform.position;
            if (p.x is < -9.52f or > -6.41f || p.z is < 8.25f or > 8.92f || p.y is < .65f or > 2f)
                continue;
            Stock.Add(item, item.NetworkObjectId);
            food.FillAmountVar.OnValueChanged += Eating;
        }
        if (Stock.Count == 0)
            return false;
        _book = book;
        var body = Rat.CharacterController;
        var start = feet + Vector3.up * (body.transform.position.y - body.bounds.min.y + .012f);
        Rat.TeleportTo(start, Quaternion.LookRotation(book.transform.position - start));
        Physics.SyncTransforms();
        Exercises.SnapView();
        Room.Trace($"Vault snack stock={Stock.Count} book={book.transform.position:F3}");
        return true;
    }

    // 原版 LateUpdate 先写满读条，再由 FinishEating 松口并撤下食物。此刻才能同时核对吃的人、货和窝。
    // 完成还要求这块食物真的退场，放下、取消或厨师扔掉都不能单独触发。
    private static void Eating(float before, float after)
    {
        if (after < 1f || !Opened || Completed || !InNest || !Rat.IsControlled || Rat.IsHeldByChef || Rat.IsStunnedOrDead())
            return;
        var food = Rat.HeldObject.GetComponent<RatEatable>();
        if (food && food.IsTimingVar.Value && food.InteractingPlayer == Rat && food.FillAmountVar.Value >= 1f)
            _bite = food;
    }

    internal static void End()
    {
        foreach (var item in Stock.Keys)
            if (item && item.TryGetComponent<RatEatable>(out var food))
                food.FillAmountVar.OnValueChanged -= Eating;
        Stock.Clear();
        _book = null;
        _bite = null;
    }
}
