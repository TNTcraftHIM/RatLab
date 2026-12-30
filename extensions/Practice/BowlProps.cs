using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

// 只管理这张桌上新生成的三只网络碗，不借餐厅里的碗，也不按名字查找回收对象。
[HarmonyPatch]
internal static class BowlProps
{
    private const float Diameter = .50f;
    private static readonly (RatEnterable Bowl, PickUpInteractable Pickup)[] Slots =
        new (RatEnterable, PickUpInteractable)[3];
    private static (PickUpInteractable Pickup, RatController Rat) _lift;

    [HarmonyPrepare]
    private static bool Prepare() => BowlRound.Requested;

    internal static RatEnterable At(int slot) => slot is >= 1 and <= 3 ? Slots[slot - 1].Bowl : null;
    internal static PickUpInteractable Item(int slot) => slot is >= 1 and <= 3 ? Slots[slot - 1].Pickup : null;
    internal static Vector3 RatFoot(int slot) => DuelView.Spawn(Exercises.Mice[0], BowlStage.Point(slot));

    internal static bool Build()
    {
        Clear();
        if (!BowlRound.Enabled || !BowlStage.Root || !Round.Active || !GameManager.instance.InTestModeVar.Value)
            return false;
        var source = GameManager.instance.NetworkManager.NetworkConfig.Prefabs.Prefabs.FirstOrDefault(entry =>
            entry.Prefab && entry.Prefab.TryGetComponent<PickUpInteractable>(out var pickup) &&
            pickup.ItemId == "bowl" && pickup.HoldableByChef && pickup.GetComponent<RatEnterable>() &&
            pickup.GetComponent<Rigidbody>());
        if (source == null)
            return false;

        bool ready = false;
        try
        {
            var prefab = source.Prefab.GetComponent<RatEnterable>();
            var rotation = Quaternion.Euler(prefab.EnteredEulerAngles);
            for (int i = 0; i < Slots.Length; i++)
            {
                var point = BowlStage.Point(i + 1);
                var bowl = Object.Instantiate(prefab, point, rotation);
                var item = bowl.GetComponent<PickUpInteractable>();
                Slots[i] = (bowl, item);
                var body = bowl.GetComponent<Rigidbody>();
                var box = bowl.GetComponentInChildren<BoxCollider>();
                if (!box || !box.enabled || box.isTrigger || box.attachedRigidbody != body)
                    return false;
                // 原碗是实心盒碰撞。三只都允许鼠身进入，厨师的普通拾取射线仍打到原碰撞体。
                box.excludeLayers = LayerMask.GetMask("Rat", "Ghost");
                body.useGravity = false;
                body.constraints = RigidbodyConstraints.FreezeAll;
                var size = box.bounds.size;
                float width = Mathf.Max(size.x, size.z);
                if (!(width > 0))
                    return false;
                bowl.transform.localScale *= Diameter / width;
                Physics.SyncTransforms();
                var bounds = box.bounds;
                bowl.transform.position += point - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                body.position = bowl.transform.position;
                bowl.NetworkObject.Spawn(destroyWithScene: true);
                if (!bowl.IsSpawned || !item.IsSpawned || item.HeldBy || bowl.EnteredBy)
                    return false;
                body.interpolation = RigidbodyInterpolation.None;
            }
            Physics.SyncTransforms();
            ready = true;
            return true;
        }
        finally
        {
            if (!ready)
                Clear();
        }
    }

    internal static bool Enter(RatController rat, int slot)
    {
        var bowl = At(slot);
        if (!rat || !rat.IsSpawned || !rat.IsServer || rat.IsStunnedOrDead() || rat.IsHeldByChef ||
            rat.EnteredObject || !bowl || !bowl.IsSpawned || bowl.EnteredBy || !bowl.CanBeInteractedBy(rat))
            return false;
        // 放大后的碗底仍要和另外两只齐平。只在钻入时校准一次，后续移动与摆动全交回 RatEnterable。
        bowl.HoldOffset = bowl.transform.position - rat.AllVisuals.position;
        _lift = default;
        bowl.StartInteract(rat);
        return rat.EnteredObject == bowl && bowl.EnteredBy == rat && bowl.OwnerClientId == rat.OwnerClientId;
    }

    internal static bool Leave(RatController rat)
    {
        if (!rat || !rat.IsSpawned)
            return false;
        var bowl = rat.EnteredObject;
        if (!bowl)
            return true;
        if (!bowl.IsSpawned || bowl.EnteredBy != rat || (bowl != At(1) && bowl != At(2) && bowl != At(3)))
            return false;
        _lift = default;
        bowl.LetRatLeaveServerRpc();
        return !bowl.EnteredBy && !rat.EnteredObject;
    }

    // 厨师按 E 时原版先退碗再写持有人。只记录按下前真正盖住的鼠，不在这里执行拾取。
    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.CompleteInstantInteraction))]
    private static void BeforeLift(PickUpInteractable __instance, PlayerController po)
    {
        if (BowlRound.Phase != BowlPhase.Choosing || po is not ChefController chef ||
            !chef.IsControlled || chef.IsHoldingItem)
            return;
        for (int slot = 1; slot <= Slots.Length; slot++)
        {
            if (Item(slot) != __instance)
                continue;
            var bowl = At(slot);
            var rat = bowl.EnteredBy;
            _lift = rat && rat.EnteredObject == bowl ? (__instance, rat) : default;
            return;
        }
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
        if (slot == 0)
            return false;
        var item = Item(slot);
        item.Drop(chef);
        if (chef.IsHoldingItem || item.HeldBy)
            return false;
        // 放下和撤销同帧完成，既不砸到跑出的鼠，也不占用下一次抓取的准星。
        Remove(slot - 1);
        return true;
    }

    private static void Remove(int index)
    {
        var (bowl, item) = Slots[index];
        Slots[index] = default;
        if (!bowl)
            return;
        if (_lift.Pickup == item)
            _lift = default;
        if (!bowl.IsSpawned)
        {
            Object.Destroy(bowl.gameObject);
            return;
        }
        var net = bowl.NetworkManager;
        if (!net || !net.IsListening || net.ShutdownInProgress || !bowl.IsServer)
            return;
        var rat = bowl.EnteredBy;
        if (rat && rat.EnteredObject == bowl)
            bowl.LetRatLeaveServerRpc();
        var holder = item.HeldBy;
        if (holder && holder.HeldObject == item)
            item.Drop(holder);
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
        bowl.NetworkObject.Despawn();
    }

    internal static void Clear()
    {
        _lift = default;
        for (int i = 0; i < Slots.Length; i++)
            Remove(i);
    }
}
