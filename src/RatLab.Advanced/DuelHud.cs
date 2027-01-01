using System;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    private static RectTransform _duelRibbon;
    private static TextMeshProUGUI _duelScore, _duelHint;
    private static string _duelLanguage;
    private static (DuelPhase Phase, bool Chef, double Left, byte Ammo, string Control) _lastDuel;
    private static (uint Epoch, ulong Actor, double Start) _lastExileReturn;

    internal static void DuelMiss()
    {
        Denied();
        Say(Text["duel.miss"], 1f);
    }

    internal static void ExileReturned(in Cast cast)
    {
        var game = GameManager.instance;
        if (!game || game.GetControlledPlayerController() is not ChefController chef ||
            !LocalView.TryGetState(chef, out var state) || !chef.IsOwner || chef.IsBotVar.Value ||
            state.Style != ChefStyle.Exile || state.Actor != cast.Actor || !GameCanvas.instance ||
            GameCanvas.instance.ShowLoadingScreen || GameCanvas.instance.CurrentScreen is not GameScreen screen)
            return;

        // 同次结算只提示一次。通关的消息没有坐标，也不播放地点警报。
        double age = chef.NetworkManager.ServerTime.Time - cast.Start;
        if (age is < -.5 or >= 3 || (_lastExileReturn.Epoch == Session.Epoch &&
            _lastExileReturn.Actor == cast.Actor && _lastExileReturn.Start >= cast.Start))
            return;
        _lastExileReturn = (Session.Epoch, cast.Actor, cast.Start);
        float left = (float)Math.Min(3, 3 - age);
        bool failed = cast.Kind == EffectKind.ExileFailed;
        if (failed)
            ReportPoint(screen, cast.Actor, new Vector3(cast.X, cast.Y, cast.Z), $"ratlab-exile-{cast.Actor}-{cast.Start:R}", left);
        Notify(Exiler.Text[failed ? "exile.failed" : "exile.returned"], left);
    }

    private static void BuildDuel()
    {
        HudArt.DestroyOwned(_duelRibbon);
        _duelRibbon = HudArt.Rect(_screen.transform, "RatLab Duel", HudArt.Top, 0, -16, 490, 56);
        HudArt.Ribbon(_screen, _duelRibbon, HudArt.Gold);
        _duelScore = HudArt.SingleLine(HudArt.Rect(_duelRibbon, "Score", HudArt.Mid, 0, 0, 458, 49),
            32, 22, HudArt.Ink, TextAlignmentOptions.Center);
        _duelHint = HudArt.Row(HudArt.Rect(_duelRibbon, "Hint", HudArt.Mid, 0, -54, 800, 40), TextAlignmentOptions.Center);
        _duelLanguage = _language;
        _lastDuel = default;
    }

    // 身体编号可以为零。旁观者照常看自己的技能，结果只留到房主下发的截止时刻。
    private static DuelPhase DrawDuel(in Frame state, double server)
    {
        var duel = state.Duel;
        bool chef = state.Actor == duel.Chef;
        bool active = duel.Phase == DuelPhase.Active;
        if (state.Phase != Phase.Match || duel.Phase == DuelPhase.None || (!chef && state.Actor != duel.Rat) ||
            (!active && duel.Until <= server))
        {
            HudArt.Visible(_duelRibbon, false);
            return DuelPhase.None;
        }

        if (!_duelRibbon || _duelRibbon.parent != _screen.transform || _duelLanguage != _language)
            BuildDuel();
        if (_screen.transform is RectTransform canvas)
            _duelRibbon.localScale = Vector3.one * Mathf.Clamp01((canvas.rect.width - 24) / 800f);
        HudArt.Visible(_duelRibbon, true);

        // 个人帧可能稍迟于截止时刻。倒计时到零后等判定，末发命中仍可赢。
        double left = active || duel.Phase == DuelPhase.Lost
            ? Math.Min(active ? Gunslinger.Seconds : Gunslinger.StunSeconds,
                Math.Ceiling(Math.Max(0d, duel.Until - server) * 10) / 10d) : 0;
        string control = active && chef ? HudArt.Binding("Interact_LMB", true) : null;
        var current = (duel.Phase, chef, left, duel.Ammo, control);
        if (_lastDuel == current)
            return duel.Phase;
        _lastDuel = current;
        var words = Gunslinger.Text;
        HudArt.Set(_duelScore, active ? words.Format("gunslinger.active", left, duel.Ammo) :
            duel.Phase == DuelPhase.Hit ? Text["orders.card-return"] : words["gunslinger.back"]);
        string hint = duel.Phase switch
        {
            DuelPhase.Active when left == 0 => words["gunslinger.wait"],
            DuelPhase.Active when !chef => words.Format("gunslinger.dodge", Words.StyleName(ChefStyle.Gunslinger)),
            DuelPhase.Active => control == Unbound ? MissingBinding : words.Format("gunslinger.shoot", HudArt.Binding("Interact_LMB")),
            DuelPhase.Hit or DuelPhase.Won => words.Format(chef ? "gunslinger.win" : "gunslinger.hit", DuelSupply.RewardRounds),
            DuelPhase.Lost => words.Format(!chef ? "gunslinger.escape" : duel.Ammo == 0 ? "gunslinger.empty" : "gunslinger.timeout", left),
            _ => words["gunslinger.cancelled"]
        };
        HudArt.Set(_duelHint, hint);
        return duel.Phase;
    }
}
