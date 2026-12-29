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
    private static (uint Epoch, ulong Actor, double Start) _lastExileFailure;

    internal static void DuelMiss()
    {
        Denied();
        Say(Text["duel.miss"], 1f);
    }

    internal static void ExileFailed(in Cast cast)
    {
        var game = GameManager.instance;
        if (!game || game.GetControlledPlayerController() is not ChefController chef ||
            !LocalView.TryGetState(chef, out var state) || !chef.IsOwner || chef.IsBotVar.Value ||
            state.Style != ChefStyle.Exile || state.Actor != cast.Actor || !GameCanvas.instance ||
            GameCanvas.instance.ShowLoadingScreen || GameCanvas.instance.CurrentScreen is not GameScreen screen)
            return;

        // 原版重复收到同名警报会重置计时。只在结算时标一次原回场点。
        double age = chef.NetworkManager.ServerTime.Time - cast.Start;
        if (age is < -.5 or >= 3 || (_lastExileFailure.Epoch == Session.Epoch &&
            _lastExileFailure.Actor == cast.Actor && _lastExileFailure.Start >= cast.Start))
            return;
        _lastExileFailure = (Session.Epoch, cast.Actor, cast.Start);
        float left = (float)Math.Min(3, 3 - age);
        Alert(screen, new Vector3(cast.X, cast.Y, cast.Z), $"ratlab-exile-{cast.Actor}-{cast.Start:R}", left);
        Say(Text["exile.failed"], left);
    }

    private static void DrawChallenge(ChefStyle style, bool busy, bool cooling, string value, bool ongoing, bool gunRecall)
    {
        bool exile = style == ChefStyle.Exile;
        string action = null;
        string hint = exile && ongoing ? Text["exile.active"] : "";
        if (gunRecall)
        {
            hint = Text.Format("duel.recall", Tuning.Current.GunRecallCd);
            if (!cooling)
                action = Text["action.gun-recall"];
        }
        else if (!cooling)
        {
            // 房主可把冷却调得比挑战还短。结束前不能再发起下一场。
            if (ongoing)
                value = Text["blocked.unavailable"];
            else if (busy)
            {
                value = Text[exile ? "blocked.hands" : "blocked.unavailable"];
                hint = Text[exile ? "chef.empty-hands" : "duel.equip"];
            }
            else
            {
                action = Text[exile ? "action.exile" : "action.duel"];
                hint = Text[exile ? "exile.aim" : "duel.aim"];
            }
        }
        string key = ActionPrompt("Sprint", action);
        string label = cooling && !exile ? Text[gunRecall ? "action.gun-recall" : "action.duel"] : StyleName(style);
        _primary.Label(label, key == null ? value : action, key);
        HudArt.Set(_hint, key == Unbound ? MissingBinding : hint);
    }

    private static void BuildDuel()
    {
        HudArt.DestroyOwned(_duelRibbon);
        _duelRibbon = HudArt.Rect(_screen.transform, "RatLab Duel", HudArt.Top, 0, -16, 490, 56);
        HudArt.Ribbon(_screen, _duelRibbon, HudArt.Gold);
        _duelScore = HudArt.SingleLine(HudArt.Rect(_duelRibbon, "Score", HudArt.Mid, 0, 0, 458, 49),
            32, 22, HudArt.Ink, TextAlignmentOptions.Center);
        _duelHint = HudArt.SingleLine(HudArt.Rect(_duelRibbon, "Hint", HudArt.Mid, 0, -54, 800, 40),
            25, 16, Color.white, TextAlignmentOptions.Center, true);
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
            ? Math.Min(active ? DuelState.Seconds : DuelState.StunSeconds,
                Math.Ceiling(Math.Max(0d, duel.Until - server) * 10) / 10d) : 0;
        string control = active && chef ? HudArt.Binding("Interact_LMB", true) : null;
        var current = (duel.Phase, chef, left, duel.Ammo, control);
        if (_lastDuel == current)
            return duel.Phase;
        _lastDuel = current;
        HudArt.Set(_duelScore, active ? Text.Format("duel.active", left, duel.Ammo) : Text["duel.back"]);
        string hint = duel.Phase switch
        {
            DuelPhase.Active when left == 0 => Text["duel.wait"],
            DuelPhase.Active when !chef => Text["duel.dodge"],
            DuelPhase.Active => control == Unbound ? MissingBinding : Text.Format("duel.shoot", HudArt.Binding("Interact_LMB")),
            DuelPhase.Won => Text[chef ? "duel.win" : "duel.hit"],
            DuelPhase.Lost => Text.Format(!chef ? "duel.escape" : duel.Ammo == 0 ? "duel.empty" : "duel.timeout", left),
            _ => Text["duel.cancelled"]
        };
        HudArt.Set(_duelHint, hint);
        return duel.Phase;
    }
}
