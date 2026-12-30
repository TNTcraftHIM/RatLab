using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

internal static class RatStatus
{
    public const ulong Parked = 999; // 原版交出身体控制权后的标记
    public const float Reach = .75f;
    private static RaycastHit[] _pathHits = new RaycastHit[16];

    // 房主按玩家当前控制的身体排除断线、换身后尚未销毁的旧鼠。
    // 练习陪练共用网络所有者。临时关闭测试标志时由练习房的席位适配器解析。
    internal static bool CurrentBody(RatController rat, bool includeProjection = false)
    {
        if (!rat || !rat.IsSpawned || !GameManager.instance)
            return false;
        if (GameManager.instance.InTestModeVar.Value)
            return true;
        if (includeProjection && rat == Projection.Body)
            return rat.NetworkManager.ConnectedClients.ContainsKey(rat.OwnerClientId);
        return Round.ControlledPlayer(Plugin.Seat(rat)) == rat;
    }

    // 原版交付有时只销毁物品，手中引用仍留着旧编号。按 HeldObject 解析到的实物核对。
    internal static bool CanDropForMove(RatController rat, bool preview = false)
    {
        var item = rat.HeldObject;
        return (rat.IsServer || preview) && (!item || (item.IsSpawned && item.IsServer == rat.IsServer &&
            item.HeldBy == rat && item.OwnerClientId == rat.OwnerClientId));
    }

    // 两边都通过才松口。房主的原版 Drop 同步解绑、消除速度并收回物权。
    internal static bool DropForMove(RatController rat, RatController other = null)
    {
        if (!CanDropForMove(rat) || (other && !CanDropForMove(other)))
            return false;
        return Drop(rat) && (!other || Drop(other));

        static bool Drop(RatController holder)
        {
            var item = holder.HeldObject;
            if (!item)
                return true;
            item.Drop(holder);
            if (holder.HeldObject || item.HeldBy || item.OwnerClientId != NetworkManager.ServerClientId)
                return false;
            // 魔术师能在进食中换位。原版读满时不会再核对食物是否还在嘴里。
            if (item.TryGetComponent<RatEatable>(out var food) && food.IsTimingVar.Value && food.InteractingPlayer == holder)
                food.StopInteract(holder);
            return true;
        }
    }

    // 交互候选只在各自本机更新。房主从机关上核对谁正在长按读条。
    internal static bool Interacting(PlayerController actor, IReadOnlyList<Interactable> actions = null)
    {
        actions ??= Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None);
        for (int i = 0; i < actions.Count; i++)
        {
            var action = actions[i];
            if (action.IsTimingVar.Value && action.InteractionType == InteractionType.Status_RequireInteraction &&
                action.InteractingPlayer == actor)
                return true;
        }
        return false;
    }

    internal static bool ClearPath(PlayerController source, RatController body)
    {
        // 跳过玩家时仍要核对后面的墙。
        var start = source.CharacterController.transform.position;
        var path = body.CharacterController.transform.position - start;
        int count = HitQuery.Cast(start, path, ref _pathHits, path.magnitude,
            body.VisibilityCheckMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = _pathHits[i].collider;
            if (!hit.GetComponentInParent<PlayerController>() &&
                !(hit.GetComponentInParent<TrapRatInteractable>() && body.IsInCage()))
                return false;
        }
        return true;
    }

    // 穿管只认当前碰撞。原版的渐显进度只在拥有端更新，其他玩家看不到。
    // 挑战者仍是餐厅里的活鼠。只在技能、治疗和定位时排除，胜负判定继续查 CurrentBody。
    public static bool Free(RatController rat) =>
        !Duel.Contains(rat) && !Gamble.Contains(rat) && !rat.IsHeldByChef && !rat.EnteredObject && !rat.GetCurrentTeleport();

    // 原版 IsInCage 已排除被抱住的鼠，格斗者在厨师手上仍能挣脱。
    public static bool CageBlocks(RatController rat, Job job) =>
        !SkillRules.CanUseInCage(job) && rat.IsInCage();

    public static bool CanLocate(RatController rat) =>
        rat && rat.IsSpawned && !Puppet.IsShell(rat) && !rat.IsStunnedOrDead() && Free(rat) && !rat.IsInCage();
}
