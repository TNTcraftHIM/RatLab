namespace RatLab.Advanced;

// 锁定阶段仍在餐厅里自由行动。只给目标鼠本人提示，不改身份、按键或决斗阶段。
internal static class DuelWarning
{
    private static (uint Epoch, double Until) _latest;

    internal static void Receive(ulong actor, double until)
    {
        uint epoch = Session.Epoch;
        var game = GameManager.instance;
        if (epoch == 0 || !Session.Roles || !game || game.InTestModeVar.Value ||
            (_latest.Epoch == epoch && until <= _latest.Until))
            return;

        // 和警觉一样，允许本地服务器时钟稍慢。截止时刻已过就不补播。
        double now = game.NetworkManager.ServerTime.Time;
        if (!(until > now && until <= now + BeamRules.Seconds + .1d) ||
            game.GetControlledPlayerController() is not RatController rat || !rat || !rat.IsOwner ||
            !LocalView.TryGetActorFrame(rat, out var state) || rat.NetworkObjectId != actor ||
            state.Job is Job.Chef or Job.Ghost || Duel.Contains(rat))
            return;

        _latest = (epoch, until);
        DuelWarningFlash.Play(rat, until, SharedGameSettings.Current.ThunderEnabled);
    }
}
