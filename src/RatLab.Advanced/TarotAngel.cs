using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

internal static class TarotAngel
{
    internal static GhostController Reviving { get; private set; }

    internal static RatController Revive(RatController recipient)
    {
        if (!Plugin.Active || !recipient || !recipient.IsServer || !recipient.IsSpawned ||
            recipient.RatStateVar.Value == RatController.RatState.Dead || !RatStatus.CurrentBody(recipient, true))
            return null;

        var game = GameManager.instance;
        var candidates = new List<GhostController>();
        foreach (ulong id in game.NetworkManager.ConnectedClientsIds)
            if (id != recipient.OwnerClientId && Round.ControlledPlayer(id) is GhostController ghost &&
                ghost && ghost.IsSpawned && ghost != Projection.Spirit && ghost.ControllingClientIdVar.Value == id &&
                DeadTeammate(id))
                candidates.Add(ghost);
        if (candidates.Count == 0)
            return null;

        return ReviveGhost(candidates[Random.Range(0, candidates.Count)]);
    }

    // 普通天使救队友，首死天使只救自己。两条路径共用原版复活与免费标记。
    internal static RatController ReviveGhost(GhostController target)
    {
        var game = GameManager.instance;
        ulong owner = target.OwnerClientId;
        int round = Round.Id;
        var item = target.HeldObject;
        if (item && item.HeldBy == target)
        {
            item.Drop(target);
            if (!Plugin.Active || round != Round.Id || !target || Round.ControlledPlayer(owner) != target ||
                target.HeldObject || !DeadTeammate(owner))
                return null;
        }

        // 原版在幽灵位置生成新鼠，再销毁该幽灵。这里只调用复活本身，不操作法阵或旧尸体。
        Reviving = target;
        try
        {
            game.ReviveGhostRatServerRpc(new NetworkBehaviourReference(target));
        }
        finally
        {
            Reviving = null;
        }
        if (!Plugin.Active || round != Round.Id || (target && target.IsSpawned))
            return null;
        foreach (var rat in game.RatControllers)
            if (rat && rat.IsSpawned && rat.OwnerClientId == owner && rat.ControllingClientIdVar.Value == owner &&
                rat.RatStateVar.Value != RatController.RatState.Dead)
                return rat;
        return null;
    }

    // 中途加入的旁观幽灵没有遗体。通灵师旧尸尚在时，也要排除同一玩家仍存活的原身。
    private static bool DeadTeammate(ulong id)
    {
        var game = GameManager.instance;
#if RATLAB_PRACTICE
        // 单人课的陪练与玩家共用网络所有者，首死翻牌后松口只需复核本人仍是死亡幽灵。
        if (game.InTestModeVar.Value)
            return Round.ControlledPlayer(id) is GhostController ghost && ghost != Projection.Spirit;
#endif
        bool dead = false;
        foreach (var rat in game.RatControllers)
        {
            if (!rat || !rat.IsSpawned || rat.OwnerClientId != id)
                continue;
            if (rat.RatStateVar.Value != RatController.RatState.Dead)
                return false;
            dead |= rat.ControllingClientIdVar.Value == RatStatus.Parked;
        }
        return dead;
    }
}
