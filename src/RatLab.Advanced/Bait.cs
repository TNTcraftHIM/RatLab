using Unity.Collections;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>给原版奶酪临时挂铃。全厨共用一个冷却，触发后奶酪仍可正常拿放和食用。</summary>
internal static class Bait
{
    private const double Duration = 30;
    private const double Cooldown = 45;
    private static PickUpInteractable _item;
    private static double _until, _readyAt;
    private static double Now => GameManager.instance.NetworkManager.ServerTime.Time;

    public static void Reset()
    {
        Disarm();
        _until = _readyAt = 0;
    }

    public static bool HoldingCheese(ChefController chef) =>
        chef && chef.HeldObject && chef.HeldObject.ItemId == "cheese";

    public static bool TryPlace(ChefController chef)
    {
        if (!Plugin.Active || !HoldingCheese(chef) || !chef.IsServer || !chef.IsSpawned || Now < _readyAt)
            return false;
        var food = chef.HeldObject;
        if (!food.IsSpawned || food.HeldBy != chef)
            return false;

        food.Drop(chef);
        if (food.HeldBy || chef.HeldObject)
            return false;

        _item = food;
        _until = Now + Duration;
        _readyAt = Now + Cooldown;
        food.HeldByVar.OnValueChanged += PickedUp;
        return true;
    }

    // 直接观察持有者变化，方块奶酪即使被马上吃掉也不会漏响。
    private static void PickedUp(NetworkBehaviourReference previous, NetworkBehaviourReference current)
    {
        if (!current.TryGet(out PlayerController holder))
            return;
        var food = _item;
        Disarm();
        if (Plugin.Active && Now < _until && holder is RatController or GhostController)
            GameManager.instance.ShowAlertWithIdClientRpc(food.transform.position, new FixedString64Bytes("ratlab_bait"));
    }

    private static void Disarm()
    {
        if (_item)
            _item.HeldByVar.OnValueChanged -= PickedUp;
        _item = null;
    }

    public static bool Tick()
    {
        if (_until == 0 || (_item && _item.IsSpawned && Now < _until))
            return false;
        Disarm();
        _until = 0;
        return true;
    }

    public static void Write(ref Frame frame)
    {
        frame.BaitItem = _item ? _item.NetworkObjectId : 0;
        frame.BaitUntil = _item ? _until : 0;
        frame.BaitWait = (float)System.Math.Max(0, _readyAt - Now);
    }

    public static bool IsMarked(PickUpInteractable item, Frame frame) =>
        item && item.IsSpawned && frame.BaitUntil > Now && frame.BaitItem == item.NetworkObjectId && !item.HeldBy;
}
