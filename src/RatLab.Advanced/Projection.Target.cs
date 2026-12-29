using UnityEngine;

namespace RatLab.Advanced;

internal static partial class Projection
{
    private static bool IsBodyOf(GhostController ghost, RatController body) =>
        body && body.IsSpawned && body.NetworkManager == ghost.NetworkManager && body.OwnerClientId == ghost.OwnerClientId &&
        body.ControllingClientIdVar.Value == RatStatus.Parked && body.RatStateVar.Value != RatController.RatState.Dead;

    private static bool Projecting(GhostController ghost, RatController body) =>
        ghost && ghost.IsSpawned && IsBodyOf(ghost, body) && ghost.ControllingClientIdVar.Value == body.OwnerClientId;

    // 原版控制权和个人帧可能先后抵达。死亡幽灵和离体已到期的旧帧都不能看见鼠尸。
    internal static bool CanSeeVessels(GhostController ghost, RatController body) =>
        Projecting(ghost, body) && ghost.IsOwner && LocalView.TryGetActorFrame(ghost, out var state) &&
        state.Job == Job.Medium && state.BoostUntil > ghost.NetworkManager.ServerTime.Time;

    internal static bool IsCorpse(RatController rat) =>
        rat && rat.IsSpawned && rat.RatStateVar.Value == RatController.RatState.Dead && rat.CharacterController;

    // 剪影和房主共用鼠尸资格。距离和墙只限制按键，灵魂可以先看见目的地再飞过去。
    internal static bool CanInhabit(RatController rat, RatController body, Bounds? cleared = null)
    {
        if (!IsCorpse(rat) || rat == body || Puppet.IsShell(rat) || rat.IsHeldByChef ||
            rat.EnteredObject || rat.TeleporterFadeProgress > .05f)
            return false;
        // 正式局须等原主交出控制。单机练习的无人陪练沿用原版初始控制码。
        ulong control = rat.ControllingClientIdVar.Value;
        if (!(GameManager.instance.InTestModeVar.Value && control == 1200) &&
            (control != RatStatus.Parked || rat.OwnerClientId == body.OwnerClientId))
            return false;
        // 两个原版方法都查碰撞盒。只有剪影可复用本次采样中位置和大小没变的通过结果。
        return (cleared.HasValue && cleared.Value.Equals(rat.CharacterController.bounds)) ||
            (!rat.GetCurrentTeleport() && !rat.GetCurrentDeathZone());
    }

    private static RatController Destination(GhostController ghost, RatController body)
    {
        if (!Projecting(ghost, body))
            return null;

        var point = ghost.CharacterController.transform.position;
        if (!body.IsHeldByChef && Vector3.Distance(point, body.CharacterController.transform.position) <= RatStatus.Reach &&
            RatStatus.ClearPath(ghost, body))
            return body;

        // 同一按键优先回本体。多具尸体按距离选择，等距时用网络编号消除遍历顺序的影响。
        RatController nearest = null;
        float best = RatStatus.Reach * RatStatus.Reach;
        foreach (var rat in GameManager.instance.RatControllers)
        {
            if (!IsCorpse(rat))
                continue;
            float distance = (rat.CharacterController.transform.position - point).sqrMagnitude;
            if (!(distance <= best) || (nearest && distance == best && rat.NetworkObjectId > nearest.NetworkObjectId) ||
                !CanInhabit(rat, body) || !RatStatus.ClearPath(ghost, rat))
                continue;
            nearest = rat;
            best = distance;
        }
        return nearest;
    }
}
