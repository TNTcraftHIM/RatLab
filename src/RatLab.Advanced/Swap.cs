using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

internal static class Swap
{
    private static readonly Dictionary<ulong, float> Recent = new();
    public static void Reset() => Recent.Clear();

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
            return false;

        var target = candidates[Random.Range(0, candidates.Count)];
        // 此原版 RPC 只通知角色拥有者传送，连带手中物品。不执行送笼计分或关门。
        rat.MoveToCageClientRpc(target.CharacterController.transform.position, rat.FirstPersonCameraPosition.rotation);
        target.MoveToCageClientRpc(origin, target.FirstPersonCameraPosition.rotation);
        // 原版进食 RPC 还会清除醉意。饱食度本身由房主写入。
        rat.HungerAmountVar.Value -= SwapRules.Cost;
        // 给两名当事人留出辨认新地点的时间，避免多只鼠同帧反复交换。
        Recent[rat.NetworkObjectId] = Recent[target.NetworkObjectId] = Time.time + 3f;
        Session.Emit(new Cast { Kind = EffectKind.Swapped, Actor = target.NetworkObjectId });
        return true;
    }

    private static bool Available(RatController rat) =>
        rat.IsSpawned && (!Recent.TryGetValue(rat.NetworkObjectId, out var until) || until <= Time.time) &&
        rat != Projection.Body && !rat.IsStunnedOrDead() && !rat.IsHeldByChef &&
        !rat.EnteredObject && !rat.GetCurrentTeleport() && !rat.GetCurrentDeathZone();

    private static bool Fits(RatController rat, Vector3 destination)
    {
        var item = rat.HeldObject;
        if (!item)
            return true;
        // 沿用原版鼠手的碰撞半径，同时检查身体到物品的路径，避免把物品送过薄墙。
        var offset = rat.GetItemPosition() - rat.CharacterController.transform.position;
        return !Physics.CheckCapsule(destination, destination + offset, Mathf.Min(.05f, item.HoldRadius),
            LayerMask.GetMask("Default", "Cage", "DontPush"), QueryTriggerInteraction.Ignore);
    }
}
