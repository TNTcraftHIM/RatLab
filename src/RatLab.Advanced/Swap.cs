using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

internal static class Swap
{
    // 每局至多一名魔术师。按玩家记录上一次成功换位，复活换身体不影响抽签。
    private static ulong? _lastTarget;

    public static void Reset() => _lastTarget = null;

    // 被抱时技能和拉扯共用嘲讽键。提示只判断是否有人可换，不抽人，也不改变上次人选。
    internal static bool CanSwapHeld(RatController rat)
    {
        if (!Tug.CanPull(rat) || !SwapRules.CanPay(rat.HungerAmountVar.Value) || !Available(rat))
            return false;
        var origin = rat.CharacterController.transform.position;
        foreach (var other in GameManager.instance.RatControllers)
            if (Candidate(rat, other, origin, held: true, inside: false))
                return true;
        return false;
    }

    private static bool Candidate(RatController rat, RatController other, Vector3 origin, bool held, bool inside)
    {
        if (!other || other == rat || Puppet.IsShell(other) || !Available(other))
            return false;
        // 客机只能预判控制权，房主再核对在线名单。离体中的活鼠仍是合法目标。
        if (rat.IsServer ? !RatStatus.CurrentBody(other, includeProjection: true) :
            other.ControllingClientIdVar.Value != other.OwnerClientId && !Projection.IsBody(other))
            return false;
        var point = other.CharacterController.transform.position;
        return SwapRules.CanTrade(inside, other.IsInCage(), (point - origin).sqrMagnitude) &&
            (other.IsHeldByChef || Fits(rat, point)) && (held || Fits(other, origin));
    }

    public static bool Try(RatController rat)
    {
        if (!rat || !rat.IsServer || rat.ControllingClientIdVar.Value != rat.OwnerClientId ||
            !SwapRules.CanPay(rat.HungerAmountVar.Value) || !Available(rat))
            return false;

        var game = GameManager.instance;
        var origin = rat.CharacterController.transform.position;
        bool held = rat.IsHeldByChef;
        bool inside = rat.IsInCage();
        var candidates = new List<RatController>();
        foreach (var other in game.RatControllers)
            if (Candidate(rat, other, origin, held, inside))
                candidates.Add(other);
        if (candidates.Count == 0)
        {
            if (!held)
                Session.Emit(new Cast { Kind = EffectKind.NoSwap, Actor = rat.NetworkObjectId }, rat.OwnerClientId);
            return false;
        }

        int previous = candidates.FindIndex(other => other.OwnerClientId == _lastTarget);
        int index = SwapRules.Draw(candidates.Count, previous, n => Random.Range(0, n));
        var target = candidates[index];
        if (Puppet.IsActor(target))
            Puppet.Release();
        Exchange(rat, target);
        _lastTarget = target.OwnerClientId;
        // 原版进食 RPC 还会清除醉意。饱食度本身由房主写入。
        rat.HungerAmountVar.Value -= SwapRules.Cost;
        if (target.OwnerClientId != rat.OwnerClientId)
            Session.Emit(new Cast { Kind = EffectKind.Swapped, Actor = rat.NetworkObjectId }, target.OwnerClientId);
        Session.Emit(new Cast { Kind = EffectKind.Swapping, Actor = target.NetworkObjectId }, rat.OwnerClientId);
        return true;
    }

    internal static void Exchange(RatController rat, RatController target)
    {
        // 交换座位，不交换玩家或网络对象。进手的鼠由原版跟随厨师，只有落地的一方需要传送。
        var origin = rat.CharacterController.transform.position;
        var destination = target.CharacterController.transform.position;
        (rat.HeldByVar.Value, target.HeldByVar.Value) = (target.HeldByVar.Value, rat.HeldByVar.Value);
        Move(rat, destination);
        Move(target, origin);
    }

    private static void Move(RatController rat, Vector3 position)
    {
        if (rat.HeldByVar.Value.TryGet(out ChefController chef))
        {
            chef.HeldRatVar.Value = rat;
            // 新乘客沿用原版厨师放手计时，不影响格斗者按键。
            var grip = rat.GetComponentInChildren<RatPickupInteractable>();
            AccessTools.FieldRefAccess<RatPickupInteractable, float>(grip, "timer") = 0;
            grip.CanDropVar.Value = false;
            if (rat.HeldObject)
                rat.HeldObject.Drop(rat);
        }
        else
            rat.MoveToCageClientRpc(position, rat.FirstPersonCameraPosition.rotation);
    }

    private static bool Available(RatController rat) =>
        rat.IsSpawned && !Shepherd.IsMole(Plugin.Seat(rat)) && Free(rat) &&
        (!rat.HeldByVar.Value.TryGet(out ChefController chef) || chef.HeldRat == rat);

    public static bool Free(RatController rat) =>
        !rat.IsStunnedOrDead() &&
        !rat.EnteredObject && !rat.GetCurrentTeleport() && !rat.GetCurrentDeathZone();

    internal static bool Fits(RatController rat, Vector3 destination)
    {
        var item = rat.HeldObject;
        if (!item)
            return true;
        // TeleportTo 会消除鼠眼的跟随滞后，随后 HardSetPosition 按物品握点重新定位。
        var eye = destination + (rat.TargetFirstPersonCameraPosition.position - rat.CharacterController.transform.position);
        var end = eye + (rat.GetItemPosition() - rat.FirstPersonCameraPosition.position) + item.holdOffset;
        if (item.HoldPosition)
            end -= item.transform.TransformVector(item.HoldPosition.localPosition);
        return !Physics.CheckCapsule(destination, end, Mathf.Min(.05f, item.HoldRadius),
            LayerMask.GetMask("Default", "Cage", "DontPush"), QueryTriggerInteraction.Ignore);
    }
}
