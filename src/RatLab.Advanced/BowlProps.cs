using HarmonyLib;
using Unity.Netcode;

namespace RatLab.Advanced;

// 三只碗只由本次赌局创建和回收。房主登记双方，客机只按通知里的网络编号绑定本地实物。
[HarmonyPatch]
internal static partial class BowlProps
{
    private static readonly (RatEnterable Bowl, PickUpInteractable Pickup)[] Slots =
        new (RatEnterable, PickUpInteractable)[3];
    private static ChefController _chef;
    private static RatController _rat;
    private static RatEnterable _entering, _leaving, _lifting;
    private static PickUpInteractable _dropping;
    private static (PickUpInteractable Pickup, RatController Rat, double At) _lift;

    internal static double LiftedAt => _lift.At;
    internal static RatEnterable At(int slot) => slot is >= 1 and <= 3 ? Slots[slot - 1].Bowl : null;
    internal static PickUpInteractable Item(int slot) => slot is >= 1 and <= 3 ? Slots[slot - 1].Pickup : null;
    internal static bool Contains(PickUpInteractable item) =>
        item && (item == Item(1) || item == Item(2) || item == Item(3));
    internal static bool Contains(RatEnterable bowl) =>
        bowl && (bowl == At(1) || bowl == At(2) || bowl == At(3));

    internal static bool Entering(RatEnterable bowl, RatController rat) =>
        _entering && bowl == _entering && rat == _rat;
    internal static bool Dropping(PickUpInteractable item) => _dropping && item == _dropping;

    internal static bool Enter(RatController rat, int slot)
    {
        var bowl = At(slot);
        if (!rat || rat != _rat || !rat.IsSpawned || !rat.IsServer || rat.IsStunnedOrDead() || rat.IsHeldByChef ||
            rat.EnteredObject || rat.HeldObject || !bowl || !bowl.IsSpawned || bowl.EnteredBy ||
            bowl.OwnerClientId != NetworkManager.ServerClientId || !bowl.CanBeInteractedBy(rat))
            return false;
        Align(rat, slot);
        _entering = bowl;
        try
        {
            bowl.LetRatEnterServerRpc(new(rat));
            return bowl && bowl.IsSpawned && bowl == At(slot) && rat.EnteredObject == bowl &&
                bowl.EnteredBy == rat && bowl.OwnerClientId == rat.OwnerClientId;
        }
        finally
        {
            _entering = null;
        }
    }

    internal static bool Leave(RatController rat)
    {
        if (!rat || !rat.IsSpawned || !rat.IsServer)
            return false;
        var bowl = rat.EnteredObject;
        if (!bowl)
            return true;
        if (!bowl.IsSpawned || bowl.EnteredBy != rat || !Contains(bowl))
            return false;
        _leaving = bowl;
        try
        {
            bowl.LetRatLeaveServerRpc();
            return !rat.EnteredObject && !bowl.EnteredBy && bowl.OwnerClientId == NetworkManager.ServerClientId;
        }
        finally
        {
            _leaving = null;
        }
    }

    // 原版拾取先调用退碗，再写厨师与碗的双向持有。除此之外只有房主收场能退碗。
    [HarmonyPrefix, HarmonyPatch(typeof(RatEnterable), nameof(RatEnterable.LetRatLeaveServerRpc))]
    private static bool AllowLeave(RatEnterable __instance) =>
        !Contains(__instance) || __instance == _lifting || __instance == _leaving;

    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static bool BeforeLift(PickUpInteractable __instance, NetworkBehaviourReference player, ulong clientId,
        bool __runOriginal, out (RatEnterable Bowl, RatController Rat, double At) __state)
    {
        __state = default;
        if (!__runOriginal || !__instance.IsServer || !Contains(__instance))
            return __runOriginal;
        if (_lift.Pickup || !__instance.IsSpawned || __instance.HeldBy ||
            !player.TryGet(out ChefController chef) || !chef || chef != _chef || chef.OwnerClientId != clientId ||
            chef.IsHoldingItem || !Gamble.CanLift(chef, __instance) || !__instance.CanBeInteractedBy(chef) ||
            !InReach(chef, __instance))
            return false;

        var bowl = __instance == Item(1) ? At(1) : __instance == Item(2) ? At(2) : At(3);
        if (!Contains(bowl) || !bowl.IsSpawned)
            return false;
        var rat = bowl.EnteredBy;
        if (rat ? rat != _rat || rat.EnteredObject != bowl || bowl.OwnerClientId != rat.OwnerClientId :
            bowl.OwnerClientId != NetworkManager.ServerClientId)
            return false;
        __state = (bowl, rat, chef.NetworkManager.ServerTime.Time);
        _lifting = bowl;
        return true;
    }

    // 房主自己的 RPC 会嵌套两次。内层确认后只记一次，其他前缀拒绝或原版抛错也要撤销退碗授权。
    [HarmonyFinalizer, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static void AfterLift(PickUpInteractable __instance, System.Exception __exception,
        (RatEnterable Bowl, RatController Rat, double At) __state)
    {
        var (bowl, rat, at) = __state;
        if (ReferenceEquals(bowl, null))
            return;
        if (_lifting == bowl)
            _lifting = null;
        if (__exception == null && !_lift.Pickup && Contains(bowl) && !bowl.EnteredBy &&
            (!rat || !rat.EnteredObject) && PropPickup.Held(_chef, __instance) && !_chef.HeldRat)
            _lift = (__instance, rat, at);
    }

    internal static int HeldBy(ChefController chef)
    {
        if (chef && chef.IsSpawned && !chef.HeldRat && chef.HeldObject)
            for (int slot = 1; slot <= Slots.Length; slot++)
                if (PropPickup.Held(chef, Item(slot)))
                    return slot;
        return 0;
    }

    internal static bool Revealed(ChefController chef, RatController rat, int slot) =>
        rat && rat.IsSpawned && _lift.Rat == rat && At(slot) && _lift.Pickup == Item(slot) &&
        HeldBy(chef) == slot && !At(slot).EnteredBy && !rat.EnteredObject;

    internal static bool Drop(ChefController chef)
    {
        int slot = HeldBy(chef);
        if (slot == 0 || chef != _chef || !chef.IsServer || _lift.Pickup != Item(slot) ||
            !PutDown(chef, Item(slot)))
            return false;
        // 放下和撤销同帧完成，既不砸到跑出的鼠，也不占用下一次抓取的准星。
        Remove(slot - 1);
        return true;
    }

    private static bool PutDown(PlayerController holder, PickUpInteractable item)
    {
        _dropping = item;
        try
        {
            item.Drop(holder);
            return !holder.HeldObject && !item.HeldBy && item.OwnerClientId == NetworkManager.ServerClientId;
        }
        finally
        {
            _dropping = null;
        }
    }

    private static void Remove(int index)
    {
        var (bowl, item) = Slots[index];
        try
        {
            if (!bowl)
                return;
            var net = bowl.NetworkManager;
            bool server = bowl.IsSpawned && bowl.IsServer && net && net.IsListening && !net.ShutdownInProgress;
            if (server)
            {
                var rat = bowl.EnteredBy;
                if (rat && rat.IsSpawned && rat.EnteredObject == bowl)
                    Leave(rat);
                var holder = item ? item.HeldBy : null;
                if (holder && holder.IsSpawned && holder.HeldObject == item)
                    PutDown(holder, item);
            }
            if (GameManager.instance)
                foreach (var actor in GameManager.instance.AllPlayerControllers)
                {
                    if (!actor || !actor.IsSpawned)
                        continue;
                    actor.PossibleInteractables.Remove(item);
                    actor.PossibleInteractables.Remove(bowl);
                    actor.LastInteractedInteractables.Remove(item);
                    actor.LastInteractedInteractables.Remove(bowl);
                }
            if (server && bowl && bowl.IsSpawned)
                Despawn(bowl);
        }
        finally
        {
            Slots[index] = default;
        }
    }

    internal static void Clear()
    {
        for (int i = 0; i < Slots.Length; i++)
            Remove(i);
        _chef = null;
        _rat = null;
        _entering = _leaving = _lifting = null;
        _dropping = null;
        _lift = default;
    }
}
