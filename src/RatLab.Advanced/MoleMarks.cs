using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    private static readonly List<(ulong Actor, AlertMessageElement Pin)> MoleMarks = new();
    private static string _moleResult;
    private static double _moleDeadline, _moleMissDeadline;

    // 同一轮报点共用截止时间。只给报点的内鬼回显，不走厨师的警报声、标记加速或网络广播。
    public static void MoleMark(Cast cast)
    {
        var game = GameManager.instance;
        var canvas = GameCanvas.instance;
        if (cast.Kind != EffectKind.MoleMark || !game || !canvas || canvas.ShowLoadingScreen ||
            canvas.CurrentScreen is not GameScreen screen ||
            game.GetControlledPlayerController() is not RatController me || !me || !me.IsOwner ||
            !LocalView.TryGetState(me, out var state) || state.Job != Job.Mole ||
            !Shepherd.IsMole(Plugin.Seat(me)) || me.RatStateVar.Value == RatController.RatState.Dead)
            return;
        bool miss = cast.Yaw == 1;
        double now = me.NetworkManager.ServerTime.Time;
        if ((!miss && cast.Yaw != 0) || miss != (cast.Actor == me.NetworkObjectId) ||
            !(cast.Start > now && cast.Start < double.PositiveInfinity))
            return;
        if (miss)
        {
            if (cast.Start <= _moleMissDeadline)
                return;
            _moleMissDeadline = cast.Start;
            _moleResult = MoleRole.Text["mole.empty"];
            Say(_moleResult, Mathf.Min(Left(cast.Start, now), 1.4f));
            return;
        }
        if (cast.Start < _moleDeadline)
            return;
        if (cast.Start > _moleDeadline)
        {
            ClearMoleMarks();
            _moleDeadline = cast.Start;
        }
        foreach (var shown in MoleMarks)
            if (shown.Actor == cast.Actor)
                return;

        var pin = NewPoint(screen, "ratlab-mole-" + cast.Actor);
        pin.WorldPos = new Vector3(cast.X, cast.Y, cast.Z);
        pin.MaxTime = Mathf.Min((float)(cast.Start - now), ShepherdJump.MarkerSeconds);
        Fade(pin);
        MoleMarks.Add((cast.Actor, pin));
        _moleResult = MoleRole.Text.Format("mole.reported", MoleMarks.Count);
        Say(_moleResult, Left(cast.Start, now));
    }

    private static void TickMoleMarks(bool mole, double server)
    {
        if (_moleDeadline == 0 && _moleMissDeadline == 0)
            return;
        if (!mole)
        {
            ClearMoleMarks();
            return;
        }
        if (_moleDeadline > 0 && server >= _moleDeadline)
            ClearMoleMarks();
        // 走近也不提前收走，和左下的结果一起留到这一轮截止。
        foreach (var (_, pin) in MoleMarks)
            if (pin)
                pin.ResetTime();
    }

    private static void ClearMoleMarks()
    {
        foreach (var (_, pin) in MoleMarks)
            HudArt.DestroyOwned(pin);
        MoleMarks.Clear();
        // 换身份、下一轮报点或房主时限到达时，只移除自己的回显，保留更新的技能结果。
        if (_moleResult != null && _pending == _moleResult)
        {
            _pending = null;
            _until = 0;
        }
        _moleResult = null;
        _moleDeadline = 0;
        _moleMissDeadline = 0;
    }
}
