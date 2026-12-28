using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal static class RatStatus
{
    public const ulong Parked = 999; // 原版交出身体控制权后的标记
    public const float Reach = .75f;
    private static readonly RaycastHit[] PathHits = new RaycastHit[16];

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

    // 交互候选只在各自本机更新。房主从机关上核对谁正在长按读条。
    internal static bool Interacting(PlayerController actor, Interactable[] actions = null)
    {
        foreach (var action in actions ?? Object.FindObjectsByType<Interactable>(FindObjectsSortMode.None))
            if (action.IsTimingVar.Value && action.InteractionType == InteractionType.Status_RequireInteraction &&
                action.InteractingPlayer == actor)
                return true;
        return false;
    }

    internal static bool ClearPath(PlayerController source, RatController body)
    {
        // 跳过玩家时仍要核对后面的墙。缓冲区满时无法确认路径畅通。
        var start = source.CharacterController.transform.position;
        var path = body.CharacterController.transform.position - start;
        int count = Physics.RaycastNonAlloc(start, path, PathHits, path.magnitude,
            body.VisibilityCheckMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
        {
            var hit = PathHits[i].collider;
            if (!hit.GetComponentInParent<PlayerController>() &&
                !(hit.GetComponentInParent<TrapRatInteractable>() && body.IsInCage()))
                return false;
        }
        return count < PathHits.Length;
    }

    public static bool Free(RatController rat) =>
        !rat.IsHeldByChef && !rat.EnteredObject && !rat.GetCurrentTeleport();

    // 原版 IsInCage 已排除被抱住的鼠，格斗者在厨师手上仍能挣脱。
    public static bool CageBlocks(RatController rat, Job job) =>
        !SkillRules.CanUseInCage(job) && rat.IsInCage();

    public static bool CanLocate(RatController rat) =>
        rat && rat.IsSpawned && !Puppet.IsShell(rat) && !rat.IsStunnedOrDead() && Free(rat) && !rat.IsInCage();
}
