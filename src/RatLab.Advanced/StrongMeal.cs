using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>每次只消耗眼前的身体。原版转鬼和法阵复活仍由原玩家完成。</summary>
internal static class StrongMeal
{
    // 远端拥有者确认死亡、原版交出控制是两件事。等待期间同一具身体不能再结算。
    private static readonly List<(RatController Body, ulong Id, ulong Owner)> Pending = new();

    internal static bool Consumed(RatController target)
    {
        if (!target || !target.IsSpawned)
            return false;
        foreach (var entry in Pending)
            if (entry.Body == target && entry.Id == target.NetworkObjectId)
                return true;
        return false;
    }

    internal static bool Consume(RatController target)
    {
        if (!Plugin.Active || !target || !target.IsSpawned || !target.IsServer || Consumed(target) ||
            target == Projection.Body || Puppet.IsShell(target) || !RatStatus.Free(target))
            return false;

        Pending.Add((target, target.NetworkObjectId, target.OwnerClientId));
        DropItem(target);
        if (target.RatStateVar.Value != RatController.RatState.Dead)
            target.KillMeServerRpc();
        return true;
    }

    internal static void Tick()
    {
        // 单人练习的陪练也用 999，但身体由练习房跨课程复用，换课时统一复原。
        if (Pending.Count == 0 || !Plugin.Active || GameManager.instance.InTestModeVar.Value)
            return;
        for (int i = Pending.Count - 1; i >= 0; i--)
        {
            var (body, id, owner) = Pending[i];
            if (!body || !body.IsSpawned || body.NetworkObjectId != id || !body.IsServer || body.OwnerClientId != owner)
            {
                Pending.RemoveAt(i);
                continue;
            }

            if (body.RatStateVar.Value != RatController.RatState.Dead ||
                body.ControllingClientIdVar.Value != RatStatus.Parked || body == Projection.Body ||
                Puppet.IsShell(body) || !RatStatus.Free(body))
                continue;

            // 原版先停放旧鼠再生成幽灵。确认原主已接手幽灵或复活后的新鼠，才能移除旧身体。
            var current = Round.ControlledPlayer(owner);
            if (current == body || current is not (GhostController or RatController))
                continue;

            DropItem(body);
            body.NetworkObject.Despawn();
            Pending.RemoveAt(i);
        }
    }

    private static void DropItem(RatController body)
    {
        var item = body.HeldObject;
        if (item && item.IsSpawned && item.HeldBy == body)
            item.Drop(body);
    }

    internal static void Reset() => Pending.Clear();
}
