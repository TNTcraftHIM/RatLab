using System.Collections.Generic;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

internal static class TarotAngel
{
    internal static RatController Revive(RatController recipient)
    {
        if (!Plugin.Active || !recipient || !recipient.IsServer || !recipient.IsSpawned ||
            recipient.RatStateVar.Value == RatController.RatState.Dead || !RatStatus.CurrentBody(recipient, true))
            return null;

        var game = GameManager.instance;
        var candidates = new List<GhostController>();
        foreach (ulong id in game.NetworkManager.ConnectedClientsIds)
            if (id != recipient.OwnerClientId && Jobs.OpeningRat(id) && Round.ControlledPlayer(id) is GhostController ghost &&
                ghost != Projection.Spirit && !HasLivingRat(id))
                candidates.Add(ghost);
        if (candidates.Count == 0)
            return null;

        return ReviveGhost(candidates[Random.Range(0, candidates.Count)]);
    }

    // 普通天使救队友，首死天使只救自己。两条路径都只调用原版复活。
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
                target.HeldObject || HasLivingRat(owner))
                return null;
        }

        // 原版在幽灵位置生成新鼠，再销毁该幽灵。这里只调用复活本身，不操作法阵或旧尸体。
        game.ReviveGhostRatServerRpc(new NetworkBehaviourReference(target));
        if (!Plugin.Active || round != Round.Id || (target && target.IsSpawned))
            return null;
        foreach (var rat in game.RatControllers)
            if (rat && rat.IsSpawned && rat.OwnerClientId == owner && rat.ControllingClientIdVar.Value == owner &&
                rat.RatStateVar.Value != RatController.RatState.Dead)
                return rat;
        return null;
    }

    // 借尸会移除原主的遗体。原版复活先生成新鼠，再移除幽灵，所以只查本人是否已有活鼠。
    internal static bool HasLivingRat(ulong id)
    {
        var game = GameManager.instance;
#if RATLAB_PRACTICE
        // 单人课的陪练与玩家共用网络所有者。
        if (game.InTestModeVar.Value)
            return false;
#endif
        foreach (var rat in game.RatControllers)
            if (rat && rat.IsSpawned && rat.OwnerClientId == id && rat.RatStateVar.Value != RatController.RatState.Dead)
                return true;
        return false;
    }
}
