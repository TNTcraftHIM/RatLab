using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

internal static class Swap
{
    private static readonly SwapRules Rules = new();
    public static void Reset() => Rules.Reset();

    public static bool Try(RatController rat)
    {
        if (!rat || !rat.IsServer || rat.ControllingClientIdVar.Value != rat.OwnerClientId ||
            !SwapRules.CanPay(rat.HungerAmountVar.Value) || !Available(rat))
            return false;

        var game = GameManager.instance;
        var origin = rat.CharacterController.transform.position;
        bool inside = rat.IsInCage();
        var candidates = new List<RatController>();
        foreach (var other in game.RatControllers)
        {
            if (!other || other == rat || !Available(other))
                continue;
            // 原版单人陪练没有玩家接管，仍可作换位目标。
            if (!game.InTestModeVar.Value && other.ControllingClientIdVar.Value != other.OwnerClientId)
                continue;
            var point = other.CharacterController.transform.position;
            if (SwapRules.CanTrade(inside, other.IsInCage(), (point - origin).sqrMagnitude) &&
                Fits(rat, point) && Fits(other, origin))
                candidates.Add(other);
        }
        if (candidates.Count == 0)
        {
            Session.Emit(new Cast { Kind = EffectKind.NoSwap, Actor = rat.NetworkObjectId }, rat.OwnerClientId);
            return false;
        }

        var target = candidates[Random.Range(0, candidates.Count)];
        // 此原版 RPC 只通知角色拥有者传送，连带手中物品。不执行送笼计分或关门。
        rat.MoveToCageClientRpc(target.CharacterController.transform.position, rat.FirstPersonCameraPosition.rotation);
        target.MoveToCageClientRpc(origin, target.FirstPersonCameraPosition.rotation);
        // 原版进食 RPC 还会清除醉意。饱食度本身由房主写入。
        rat.HungerAmountVar.Value -= SwapRules.Cost;
        // 给两名当事人留出辨认新地点的时间，避免多只鼠同帧反复交换。
        Rules.Protect(rat.NetworkObjectId, target.NetworkObjectId, Time.time);
        Session.Emit(new Cast { Kind = EffectKind.Swapped, Actor = rat.NetworkObjectId }, target.ControllingClientIdVar.Value);
        Session.Emit(new Cast { Kind = EffectKind.Swapping, Actor = target.NetworkObjectId }, rat.OwnerClientId);
        return true;
    }

    private static bool Available(RatController rat) =>
        rat.IsSpawned && Rules.Available(rat.NetworkObjectId, Time.time) &&
        rat != Projection.Body && !rat.IsStunnedOrDead() && !rat.IsHeldByChef &&
        !rat.EnteredObject && !rat.GetCurrentTeleport() && !rat.GetCurrentDeathZone();

    private static bool Fits(RatController rat, Vector3 destination)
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
