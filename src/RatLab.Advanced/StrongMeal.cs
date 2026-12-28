using System.Collections.Generic;

namespace RatLab.Advanced;

/// <summary>每次只消耗眼前的身体。原版转鬼和法阵复活仍由原玩家完成。</summary>
internal static class StrongMeal
{
    // 远端拥有者确认死亡、原版交出控制是两件事。等待期间同一具身体不能再结算。
    private static readonly List<(RatController Body, ulong Id)> Pending = new();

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

        Pending.Add((target, target.NetworkObjectId));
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
            var (body, id) = Pending[i];
            if (!body || !body.IsSpawned || body.NetworkObjectId != id || !body.IsServer)
            {
                Pending.RemoveAt(i);
                continue;
            }

            // 原版死亡约三秒后才请求创建幽灵。不要提前移除玩家正在控制的鼠，
            // 也不要替拥有者写死或再生成一个幽灵。厨师拿起尸体时等原版松手。
            if (body.RatStateVar.Value != RatController.RatState.Dead ||
                body.ControllingClientIdVar.Value != RatStatus.Parked || body == Projection.Body ||
                Puppet.IsShell(body) || !RatStatus.Free(body))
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
