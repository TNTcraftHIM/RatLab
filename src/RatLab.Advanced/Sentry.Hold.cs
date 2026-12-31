using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static partial class Sentry
{
    private static RatController _held;
    private static ulong _heldActor;
    private static RatPickupInteractable _handoff;

    internal static bool Holding => Held(_held);

    // 机器人没有自己的玩家席位。只锁住原身体，真人接手后立即让原版持有关系接管。
    internal static bool Held(RatController rat) =>
        _held is not null && rat && rat == _held && rat.IsSpawned && rat.NetworkObjectId == _heldActor &&
        !rat.IsHeldByChef && rat.RatStateVar.Value != RatController.RatState.Dead && _chef && _chef.IsSpawned &&
        rat.NetworkManager.ServerTime.Time < _start + Warden.DurationFor(_chef.OwnerClientId);

    // 原版 ChefBot 按水平距离伸手。眼位已通过两点视线检查，还要保证手到鼠身之间没有柜板和墙。
    private static bool InReach(RatController rat)
    {
        var offset = rat.CharacterController.transform.position - _eye;
        offset.y = 0;
        float reach = _chef.Bot.InteractDistance;
        if (!(offset.sqrMagnitude <= reach * reach))
            return false;
        var hand = FieldEffects.WardenHand(_chef.NetworkObjectId);
        if (!hand)
            return false;
        var body = rat.CharacterController.bounds;
        var endpoint = hand.position + (body.center - rat.CharacterController.transform.position);
        return Mathf.Abs(body.center.y - endpoint.y) <= reach &&
            !Physics.Linecast(body.center, endpoint, _walls, QueryTriggerInteraction.Ignore) &&
            !Physics.CheckSphere(endpoint, body.extents.x, _walls, QueryTriggerInteraction.Ignore);
    }

    private static bool TryHold(RatController rat)
    {
        var chef = _chef;
        var pickup = rat.GetComponentInChildren<RatPickupInteractable>();
        if (!pickup || !pickup.IsSpawned || !pickup.isActiveAndEnabled || pickup.Rat != rat ||
            Capture.BlockSecondsLeft(chef.OwnerClientId) > 0)
            return false;
        // 与真人抓取相同，先让鼠松开嘴里的物品。放下的回调可能换局或改变目标状态。
        if (rat.HeldObject && (!RatStatus.DropForMove(rat) || !Plugin.Active || !chef || chef != _chef ||
            !_anchor || !rat || !RatStatus.CurrentBody(rat) || !RatStatus.CanLocate(rat) || !InReach(rat)))
            return false;
        _held = rat;
        _heldActor = rat.NetworkObjectId;
        Target = null;
        _seen.Clear();
        _scan.Clear();
        var point = _anchor.position;
        Session.Emit(new Cast
        {
            Kind = EffectKind.Alert,
            Actor = chef.NetworkObjectId,
            Start = _start,
            X = point.x,
            Y = point.y,
            Z = point.z,
            Yaw = _anchor.eulerAngles.y
        });
        Session.Emit(new Cast { Kind = EffectKind.WardenHold, Actor = _heldActor, Start = _start });
        Follow();
        return true;
    }

    // FieldEffects 已核对原厨师和放置时刻。各端在同一个停步姿态上绑定同一只鼠。
    internal static void Hold(ChefController chef, Cast cast)
    {
        if (!chef || _held is not null)
            return;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!rat || !rat.IsSpawned || rat.NetworkObjectId != cast.Actor)
                continue;
            _chef = chef;
            _start = cast.Start;
            _held = rat;
            _heldActor = cast.Actor;
            Follow();
            return;
        }
    }

    internal static void Follow()
    {
        if (!Holding)
            return;
        var hand = FieldEffects.WardenHand(_chef.NetworkObjectId);
        if (!hand)
            return;
        _held.CharacterController.transform.position = hand.position;
        if (_held.AllVisuals)
            _held.AllVisuals.SetPositionAndRotation(hand.position, hand.rotation);
    }

    // 原版持有同步有可能先于折返落地消息到达。客机只认同一对身体，不再发起抓取。
    internal static bool TakeOnReturn(ulong actor)
    {
        var chef = _chef;
        var rat = _held;
        if (!chef || !chef.IsSpawned || chef.NetworkObjectId != actor || !rat || !rat.IsSpawned ||
            rat.NetworkObjectId != _heldActor)
            return false;
        if (!chef.IsServer)
            return chef.HeldRat == rat && !chef.HeldObject;
        if (!Plugin.Active || !Holding || chef.IsHoldingItem || rat.EnteredObject || rat.HeldObject ||
            !RatStatus.CurrentBody(rat) || Round.ControlledPlayer(chef.OwnerClientId) != chef)
            return false;
        var pickup = rat.GetComponentInChildren<RatPickupInteractable>();
        if (!pickup || !pickup.IsSpawned || pickup.Rat != rat || !pickup.isActiveAndEnabled)
            return false;
        // 房主已校验落点。远端厨师的眼位还在出发处，只有此次同步交接免去手动瞄准。
        _handoff = pickup;
        try
        {
            pickup.PickUpRatServerRpc(new(rat), new(chef));
            return chef && rat && chef.HeldRat == rat && rat.HeldByVar.Value.TryGet(out ChefController holder) &&
                holder == chef;
        }
        finally
        {
            _handoff = null;
        }
    }

    internal static bool CanTake(RatPickupInteractable pickup, NetworkBehaviourReference rat, ChefController chef)
    {
        if (!chef || chef != _chef || chef.IsHoldingItem || Round.ControlledPlayer(chef.OwnerClientId) != chef ||
            !rat.TryGet(out RatController mouse) || mouse != _held || !RatStatus.CurrentBody(mouse) ||
            !pickup.isActiveAndEnabled || !pickup.IsSpawned || !pickup.CanBeInteractedBy(chef))
            return false;
        if (pickup == _handoff)
            return true;
        var bounds = mouse.CharacterController.bounds;
        return CloakGuard.InReach(chef, bounds.center, bounds.extents.magnitude);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatPickupInteractable), nameof(RatPickupInteractable.PickUpRatServerRpc))]
    private static void Taken(RatPickupInteractable __instance, bool __runOriginal)
    {
        if (__runOriginal && __instance != _handoff && _held && __instance.IsServer && __instance.Rat == _held &&
            _chef && _chef.HeldRat == _held && _held.HeldByVar.Value.TryGet(out ChefController cook) && cook == _chef)
            Release();
    }

    internal static bool Release()
    {
        if (_held is null || !_chef || !_chef.IsServer)
            return false;
        FieldEffects.DismissWarden(_chef.NetworkObjectId);
        return true;
    }
}
