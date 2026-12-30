using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class PropPickup
{
    private static (PickUpInteractable Item, PlayerController Holder, bool Drop) _request;
    private static (PickUpInteractable Item, NetworkBehaviourReference Holder, ulong Owner, bool Keep) _worn;
    private static readonly System.WeakReference<PickUpInteractable> Delivered = new(null);
    private static uint _lifts;

    // 戒指和偷窃任务物即使设置了 HoldableByChef，也会在各自的拾取判定中排除厨师。
    internal static bool CanWear(PickUpInteractable item) =>
        item.HoldableByRat && item.HoldableByChef && item is not (RingInteractable or StealInteractable);

    internal static bool Eligible(RatController actor, PickUpInteractable item) =>
        actor && actor.IsSpawned && !actor.HeldObject && !actor.EnteredObject && !actor.IsHeldByChef &&
        item && item.IsSpawned && item.isActiveAndEnabled && item.NetworkManager == actor.NetworkManager &&
        item.OwnerClientId == NetworkManager.ServerClientId && !item.HeldBy && CanWear(item) &&
        (!item.TryGetComponent<RatEnterable>(out var bowl) || !bowl.EnteredBy) &&
        (!item.TryGetComponent<RatEatable>(out var food) || !food.IsTimingVar.Value) &&
        item.TryGetComponent<Rigidbody>(out _) && item.CanBeInteractedBy(actor);

    internal static bool Held(PlayerController holder, PickUpInteractable item) =>
        holder && holder.IsSpawned && item && item.IsSpawned && holder.NetworkManager == item.NetworkManager &&
        holder.HeldObject == item && item.HeldBy == holder && item.OwnerClientId == holder.OwnerClientId;

    internal static bool TryEquip(RatController actor, PickUpInteractable item)
    {
        if (!Eligible(actor, item) || !actor.IsServer || !RatStatus.CurrentBody(actor) || !PickUp(actor, item))
            return false;

        // NGO 先回收断线者的物件，再发断线回调。只在披身期间保留原物和这一次的持有人引用。
        _worn = (item, item.HeldByVar.Value, actor.OwnerClientId, item.NetworkObject.DontDestroyWithOwner);
        item.NetworkObject.DontDestroyWithOwner = true;
        return true;
    }

    private static bool PickUp(PlayerController holder, PickUpInteractable item)
    {
        if (_request.Item || !item.IsServer)
            return false;
        _request = (item, holder, false);
        try
        {
            item.PickupServerRpc(new(holder), holder.OwnerClientId);
            return Held(holder, item);
        }
        finally
        {
            _request = default;
        }
    }

    private static bool Release(RatController actor, PickUpInteractable item, bool force = false)
    {
        if (_request.Item)
            return false;
        try
        {
            if (!Held(actor, item) || !actor.IsServer || !item.NetworkManager.IsListening ||
                item.NetworkManager.ShutdownInProgress)
                return false;
            // 换位、高塔也会要求解除伪装，不能再进入 RatStatus.DropForMove。
            _request = (item, actor, true);
            item.Drop(actor);
            if (!item || !item.IsSpawned || item.HeldBy || actor.HeldObject ||
                item.OwnerClientId != NetworkManager.ServerClientId)
                return false;
            if (item.TryGetComponent<Rigidbody>(out var body) && !body.isKinematic)
                body.linearVelocity = body.angularVelocity = Vector3.zero;
            return true;
        }
        finally
        {
            _request = default;
            if (force || !Held(actor, item))
                Finish(actor, item);
        }
    }

    private static void Finish(RatController actor, PickUpInteractable item)
    {
        if (!ReferenceEquals(item, _worn.Item))
            return;
        var worn = _worn;
        _worn = default;
        if (!item || !item.NetworkObject)
            return;
        item.NetworkObject.DontDestroyWithOwner = worn.Keep;
        if (!item.IsSpawned || !item.IsServer || !item.NetworkManager.IsListening ||
            item.NetworkManager.ShutdownInProgress || Held(actor, item))
            return;

        // 断线后原鼠可能已不可解析，或者物权已先退回房主。只清掉本次残留的引用，不能放开新主人的手。
        if (actor && actor.IsSpawned && actor.HeldObject == item)
            actor.HeldObject = null;
        if (item.HeldBy && item.HeldBy != actor)
            return;
        if (item.HeldByVar.Value.Equals(worn.Holder))
            item.HeldByVar.Value = default;
        if (item.OwnerClientId == worn.Owner && item.OwnerClientId != NetworkManager.ServerClientId &&
            item.HeldByVar.Value.Equals(default))
            item.NetworkObject.RemoveOwnership();
    }

    // 原版 RPC 会直接覆盖双方引用。披身期间只放行本次换手，不能用普通拾取或放下顶掉它。
    internal static bool AllowsPickup(PickUpInteractable item, NetworkBehaviourReference player, ulong clientId) =>
        !Reserved(item, player, drop: false) || (_request.Item == item && !_request.Drop && _request.Holder &&
            _request.Holder.OwnerClientId == clientId && player.Equals(new NetworkBehaviourReference(_request.Holder)) &&
            !_request.Holder.HeldObject && !item.HeldBy);

    internal static bool AllowsDrop(PickUpInteractable item, NetworkBehaviourReference player) =>
        !Reserved(item, player, drop: true) || (_request.Item == item && _request.Drop && Held(_request.Holder, item) &&
            player.Equals(new NetworkBehaviourReference(_request.Holder)));

    private static bool Reserved(PickUpInteractable item, NetworkBehaviourReference player, bool drop)
    {
        if (Puppet.Prop && (item == Puppet.Prop ||
            (player.TryGet(out RatController rat) && rat && rat == Puppet.PropActor)))
            return true;

        // 交接后旧鼠的放下仍可能迟到，厨师先前发出的其他拾取也会覆盖手中引用。
        // 只保护仍由厨师拿着的原物，允许他照常放下、投掷或交付。
        if (!item.IsServer || !Delivered.TryGetTarget(out var cargo))
            return false;
        if (!cargo || cargo.HeldBy is not ChefController chef || chef.HeldObject != cargo)
        {
            Delivered.SetTarget(null);
            return false;
        }
        bool hand = cargo.HeldByVar.Value.Equals(player);
        return drop ? hand != (item == cargo) : hand || item == cargo;
    }

    internal static bool Drop(RatController actor, PickUpInteractable item, bool force = false)
    {
        if (!Release(actor, item, force))
            return false;
        SetDown(actor, item);
        return true;
    }

    private static bool EmptyHand(ChefController chef, PickUpInteractable item) =>
        chef && chef.IsSpawned && chef.IsServer && chef.NetworkManager == item.NetworkManager &&
        !chef.IsHoldingItem && item.HoldableByChef && GameManager.instance &&
        (GameManager.instance.InTestModeVar.Value || Round.ControlledPlayer(Plugin.Seat(chef)) == chef);

    internal static bool TryTransfer(RatController actor, PickUpInteractable item, ChefController chef)
    {
        int round = Round.Id;
        if (!item || !EmptyHand(chef, item) || !Release(actor, item))
            return false;
        if (round == Round.Id && Plugin.Active && RatStatus.CurrentBody(actor) &&
            EmptyHand(chef, item) && item.CanBeInteractedBy(chef) && PickUp(chef, item) &&
            !chef.HeldRat && !actor.HeldObject && !actor.IsHeldByChef)
        {
            if (item.TryGetComponent<Rigidbody>(out var body))
                body.isKinematic = true;
            Delivered.SetTarget(item);
            item.HardSetPosition();
            return true;
        }
        // 其他补丁可能在放下后拒绝厨师拾取。只安置仍无人持有的原物，不能搬走新主人的物品。
        if (round == Round.Id && item && item.IsSpawned && !item.HeldBy &&
            item.OwnerClientId == NetworkManager.ServerClientId)
            SetDown(actor, item);
        return false;
    }

    private static void SetDown(RatController actor, PickUpInteractable item)
    {
        if (!actor || !actor.CharacterController || !item.TryGetComponent<Rigidbody>(out var body))
            return;
        var bounds = new Bounds();
        foreach (var part in item.GetComponentsInChildren<Collider>())
        {
            if (!part.enabled || part.isTrigger || part.attachedRigidbody != body || part.bounds.size == Vector3.zero)
                continue;
            if (bounds.size == Vector3.zero)
                bounds = part.bounds;
            else
                bounds.Encapsulate(part.bounds);
        }
        if (bounds.size == Vector3.zero)
            bounds = new Bounds(body.position, Vector3.one * Mathf.Max(.08f, item.HoldRadius * 4f));

        var point = Landing(actor.CharacterController, bounds.extents) - (bounds.center - body.position);
        body.position = point;
        item.transform.position = point;
        if (item.TryGetComponent<NetworkTransform>(out var sync) && sync.IsSpawned && sync.CanCommitToTransform)
            sync.Teleport(point, body.rotation, item.transform.localScale);
    }

    // 从脚边向四周找同层空地。贴墙时不把大件直接推到墙里，空中脱下就让它从脚下落下。
    private static Vector3 Landing(CharacterController actor, Vector3 extents)
    {
        var bounds = actor.bounds;
        var start = new Vector3(bounds.center.x, bounds.min.y + extents.y + .025f, bounds.center.z);
        int walls = LayerMask.GetMask("Default", "DontPush", "Cage");
        float gap = actor.radius + Mathf.Max(extents.x, extents.z) + .04f;
        for (int i = 0; i < 4; i++)
        {
            var point = start + Quaternion.Euler(0, actor.transform.eulerAngles.y + 90 * i, 0) * Vector3.forward * gap;
            if (!Physics.Linecast(start, point, walls, QueryTriggerInteraction.Ignore) &&
                !Physics.CheckBox(point, extents, Quaternion.identity, walls, QueryTriggerInteraction.Ignore) &&
                Physics.Raycast(point, Vector3.down, out var ground, extents.y + .16f, walls,
                    QueryTriggerInteraction.Ignore) && ground.normal.y > .7f)
                return point;
        }
        return start;
    }

    // 拾取原版碗时，先记住双向占用关系。幽灵拿碗、空碗或鼠自己离开都不产生候选。
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    [HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static void BeforePickup(PickUpInteractable __instance, NetworkBehaviourReference player, ulong clientId,
        bool __runOriginal, out (int Round, uint Lifts, RatEnterable Bowl, RatController Rat, ChefController Chef) __state)
    {
        __state = default;
        if (!__runOriginal || !__instance.IsServer || !__instance.IsSpawned || !Plugin.Active || __instance.HeldBy ||
            BowlProps.Contains(__instance) || !__instance.TryGetComponent<RatEnterable>(out var bowl) || !bowl.IsSpawned ||
            bowl.EnteredBy is not RatController rat || !rat || !rat.IsSpawned || rat.EnteredObject != bowl ||
            rat.OwnerClientId != __instance.OwnerClientId || !player.TryGet(out ChefController chef) ||
            !EmptyHand(chef, __instance) || chef.OwnerClientId != clientId || !__instance.CanBeInteractedBy(chef))
            return;
        __state = (Round.Id, _lifts, bowl, rat, chef);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static void AfterPickup(PickUpInteractable __instance, bool __runOriginal,
        (int Round, uint Lifts, RatEnterable Bowl, RatController Rat, ChefController Chef) __state)
    {
        var (round, lifts, bowl, rat, chef) = __state;
        if (!__runOriginal || !bowl || lifts != _lifts || !Plugin.Active || round != Round.Id ||
            !bowl.IsSpawned || bowl.EnteredBy || !rat || !rat.IsSpawned || rat.EnteredObject ||
            !Held(chef, __instance) || chef.HeldRat)
            return;
        // 房主发送和执行同一 RPC 时前后缀各进两次。内层确认后，外层的计数已过期。
        _lifts++;
        Puppet.BowlLifted(rat);
    }
}
