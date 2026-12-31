using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class Swap
{
    // 客机可能已收到物权转移和传送，手里的旧引用还没清。原版首传和延后重传都会重新对齐。
    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.HardSetPosition))]
    private static bool AlignItem(PickUpInteractable __instance)
    {
        if (__instance.IsServer || !LocalView.HasRoles)
            return true;
        var player = GameManager.instance.GetControlledPlayerController();
        if (!player || !player.IsOwner || player.HeldObject != __instance)
            return true;
        if (player is ChefController chef)
        {
            // 回场传送会在启用控制器前对齐手持物。旧引用不能把掉落的原枪从地上拉回去。
            if (!__instance.TryGetComponent<GunInteractable>(out _))
                return true;
            if (Duel.Stunned(chef))
                return false;
        }
        else if (player is not RatController rat)
            return true;
        else if (Duel.Contains(rat))
            return false;
        return __instance.IsOwner && __instance.HeldBy == player;
    }

    // 每局至多一名魔术师。按玩家记录上一次成功换位，复活换身体不影响抽签。
    private static ulong? _lastTarget;

    public static void Reset() => _lastTarget = null;

    // 被抱时技能和拉扯共用嘲讽键。提示只判断是否有人可换，不抽人，也不改变上次人选。
    internal static bool CanSwapHeld(RatController rat, float cost)
    {
        if (!Tug.CanPull(rat) || !SwapRules.CanPay(rat.HungerAmountVar.Value, cost) || !Free(rat) || !Available(rat))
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
            (!held || HasGrip(other)) && (!other.IsHeldByChef || HasGrip(rat));
    }

    private static bool HasGrip(RatController rat)
    {
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        return grip && grip.IsSpawned && grip.Rat == rat;
    }

    // cost 是占满格的比例。
    public static bool Try(RatController rat, float cost)
    {
        if (!rat || !rat.IsServer || rat.ControllingClientIdVar.Value != rat.OwnerClientId ||
            !SwapRules.CanPay(rat.HungerAmountVar.Value, cost) || !Free(rat) || !Available(rat))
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
        if (!Exchange(rat, target))
            return false;
        _lastTarget = target.OwnerClientId;
        // 原版进食 RPC 还会清除醉意。饱食度本身由房主写入。
        rat.HungerAmountVar.Value -= cost;
        if (target.OwnerClientId != rat.OwnerClientId)
            Session.Emit(new Cast { Kind = EffectKind.Swapped, Actor = rat.NetworkObjectId, Yaw = target.IsHeldByChef ? 1f : 0f },
                target.OwnerClientId);
        Session.Emit(new Cast { Kind = EffectKind.Swapping, Actor = target.NetworkObjectId }, rat.OwnerClientId);
        return true;
    }

    internal static bool Exchange(RatController rat, RatController target)
    {
        if (!RatStatus.DropForMove(rat, target))
            return false;
        // 碗只认一个主人。被换的鼠先按原版出碗，碗空出来，发起者到了再钻进去。
        var bowl = target.EnteredObject;
        if (Puppet.IsActor(target))
            Puppet.Release();
        if (bowl)
            bowl.LetRatLeaveServerRpc();

        // 交换座位，不交换玩家或网络对象。进手的鼠由原版跟随厨师，只有落地的一方需要传送。
        var origin = rat.CharacterController.transform.position;
        var destination = target.CharacterController.transform.position;
        // 原版管道看镜头方向决定送不送走。落在管口时沿用队友的朝向，免得一到就被送进去。
        var facing = (target.GetCurrentTeleport() ? target : rat).FirstPersonCameraPosition.rotation;
        (rat.HeldByVar.Value, target.HeldByVar.Value) = (target.HeldByVar.Value, rat.HeldByVar.Value);
        Move(rat, destination, facing);
        Move(target, origin, target.FirstPersonCameraPosition.rotation);
        if (bowl && bowl.CanBeInteractedBy(rat))
            bowl.LetRatEnterServerRpc(new(rat));
        WarpFx.Between(origin, destination);
        return true;
    }

    private static void Move(RatController rat, Vector3 position, Quaternion facing)
    {
        if (rat.HeldByVar.Value.TryGet(out ChefController chef))
        {
            chef.HeldRatVar.Value = rat;
            // 新乘客沿用原版厨师放手计时，不影响格斗者按键。
            var grip = rat.GetComponentInChildren<RatPickupInteractable>();
            AccessTools.FieldRefAccess<RatPickupInteractable, float>(grip, "timer") = 0;
            grip.CanDropVar.Value = false;
        }
        else
        {
            rat.MoveToCageClientRpc(position, facing);
            TrapSnare.Swapped(rat, position);
        }
    }

    private static bool Available(RatController rat) =>
        rat.IsSpawned && Movable(rat) &&
        (!rat.IsServer || RatStatus.CanDropForMove(rat)) &&
        (!rat.HeldByVar.Value.TryGet(out ChefController chef) || (chef && chef.IsSpawned && chef.HeldRat == rat));

    // 换位的发起者，以及要挪动身体的塔罗牌，都不能躲在碗下或站在管口。
    public static bool Free(RatController rat) =>
        Movable(rat) && !rat.EnteredObject && !rat.GetCurrentTeleport();

    // 被魔术师选中的队友可以在碗下或管口。两只鼠抢着钻同一只碗时，只有碗登记的那只出得来。
    private static bool Movable(RatController rat) =>
        !Duel.Contains(rat) && !Gamble.Contains(rat) && !rat.IsStunnedOrDead() && !RatStatus.Restrained(rat) &&
        !rat.GetCurrentDeathZone() &&
        (!rat.EnteredObject || (rat.EnteredObject.EnteredBy == rat && !rat.IsHeldByChef));
}
