namespace RatLab.Advanced;

internal static class Powers
{
    public static bool TryThunder(RatController rat, out ThunderOutcome outcome)
    {
        outcome = default;
        if (!Plugin.Active || !rat || !rat.IsServer || !rat.IsSpawned)
            return false;
        uint epoch = Session.Epoch;
        var game = GameManager.instance;
        game.ThunderClientRpc(); // 各玩家自己的雷电设置决定是否播放。
        bool robotDropped = Sentry.Release();
        if (robotDropped && (!Plugin.Active || Session.Epoch != epoch))
            return false;
        bool chefDropped = false;
        foreach (var chef in game.ChefControllers)
        {
            if (!chef || !chef.IsSpawned || Duel.Contains(chef))
                continue;
            bool dropped = DropHeld(chef);
            // 原版放手回调可能同步重开。旧局的脱手提示和个人帧都到此为止。
            if (!Plugin.Active || Session.Epoch != epoch)
                return false;
            if (!dropped)
                continue;
            chefDropped = true;
            double now = chef.NetworkManager.ServerTime.Time;
            ChefStun.Apply(chef, now, Shaman.StunSeconds, "chef.struck");
            var notice = new Cast { Kind = EffectKind.ThunderDrop, Actor = chef.NetworkObjectId, Start = now };
            Session.Emit(notice, chef.OwnerClientId);
        }
        var (woken, freed) = WakeStunned(game);
        if (!Plugin.Active || Session.Epoch != epoch)
            return false;
        outcome = new ThunderOutcome(chefDropped, robotDropped, woken, freed);
        return true;
    }

    // 落雷会提前结束原版眩晕。夹住的鼠先解除扣留，再恢复行动，伤势记录由 TrapSnare 保留。
    private static (int Woken, int Freed) WakeStunned(GameManager game)
    {
        int woken = 0, freed = 0;
        foreach (var mouse in game.RatControllers)
        {
            if (!mouse || !mouse.IsServer || !mouse.IsSpawned ||
                mouse.RatStateVar.Value != RatController.RatState.Stunned ||
                Duel.Contains(mouse) || !RatStatus.CurrentBody(mouse))
                continue;

            if (CaughtTrap.Held(mouse))
            {
                CaughtTrap.Free(mouse);
                freed++;
            }
            else
                woken++;
            mouse.ReviveServerRpc();
        }
        return (woken, freed);
    }

    // 只在施放成功的这一刻松手。随后重抓、捡回和原版天气均不会再次触发。
    private static bool DropHeld(ChefController chef)
    {
        if (chef.HeldRat is RatController held && held)
        {
            held.GetComponentInChildren<RatPickupInteractable>().DropRatServerRpc(new(held), new(chef));
            return !chef.HeldRat && !held.IsHeldByChef;
        }
        var item = chef.HeldObject;
        if (!item || !item.IsSpawned || item.HeldBy != chef)
            return false;
        item.Drop(chef);
        return !chef.HeldObject && !item.HeldBy;
    }
}
