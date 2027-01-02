#if !RATLAB_PRACTICE
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal static class CageSlipView
{
    private const string Use = "Interact_Use";
    private static readonly SpareActionRow Row = new();
    private static (RatController Rat, GameScreen Screen, uint Epoch, double Start,
        int Attempt, string Language, string Text) _hold;

    internal static void Draw(bool playing)
    {
        var input = InputController.instance;
        if (!playing || !LocalView.HasRoles || !TimingCheck.Ready ||
            GameManager.instance.GetControlledPlayerController() is not RatController rat ||
            !rat.IsOwner || !rat.CanControlCharacter() || !CageSlip.CanHold(rat) || Busy(rat, input) ||
            GameCanvas.instance.CurrentScreen is not GameScreen screen || !BarFree(screen) ||
            _hold.Rat is not null && (_hold.Rat != rat || _hold.Screen != screen || _hold.Epoch != Session.Epoch))
        {
            Reset();
            return;
        }

        string key = HudArt.Binding(Use);
        bool pressed = input.PlayerInput.actions[Use].IsPressed() && !input.GetInteractionEndTriggered(InteractionKey.Use);
        // 按住填数独或捡东西后再移开准星，必须先松手，不能接着钻缝。
        if (key == NativeHud.Unbound || pressed && _hold.Rat is null && !input.GetInteractionStartTriggered(InteractionKey.Use))
        {
            Reset();
            return;
        }
        Row.Show(screen, CageHint.HoldKey(key), NativeHud.Text["cage.slip"]);
        if (!pressed)
        {
            Stop();
            return;
        }

        // 只认本机连续按住的时间。满条试一次，仍按住就从头再读，不补发卡顿期间的次数。
        double now = Time.unscaledTimeAsDouble;
        bool first = _hold.Rat is null;
        if (first || now - _hold.Start >= CageSlip.Seconds)
        {
            Session.RequestSlip(rat.NetworkObjectId, first ? SlipAction.Start : SlipAction.Try);
            // 房主可能已在请求内钻出或换局。保留原文字到清完旧条，别先画下一轮。
            if (!first && (_hold.Epoch != Session.Epoch || !rat || !rat.IsInCage()))
            {
                Reset();
                return;
            }
            _hold = (rat, screen, Session.Epoch, now, _hold.Attempt + 1, null, null);
        }
        if (_hold.Text is null || _hold.Language != TextTable.Language)
        {
            _hold.Language = TextTable.Language;
            _hold.Text = NativeHud.Text.Format("cage.slipping", _hold.Attempt);
        }
        screen.StatusBarText.text = _hold.Text;
        screen.StatusBar.fillAmount = (float)((now - _hold.Start) / CageSlip.Seconds);
        screen.StatusBar.transform.parent.localScale = Vector3.one;
    }

    private static bool Busy(RatController rat, InputController input)
    {
        if (SelfCare.Active || rat.LastInteractedInteractables.Count != 0)
            return true;
        foreach (var action in rat.PossibleInteractables)
            if (action && (action.InteractionKey == InteractionKey.Use || input.GetInteractionStartTriggered(action.InteractionKey)))
                return true;
        return false;
    }

    private static bool BarFree(GameScreen screen) => screen && screen.StatusBar && screen.StatusBarText &&
        (string.IsNullOrEmpty(screen.StatusBarText.text) || screen == _hold.Screen && screen.StatusBarText.text == _hold.Text);

    private static void Stop()
    {
        var (rat, screen, epoch, _, _, _, _) = _hold;
        if (rat is null)
            return;
        // 原版每帧先清文字。若其他交互已接手，保留它的进度和提示。
        var actor = GameManager.instance ? GameManager.instance.GetControlledPlayerController() : null;
        if (BarFree(screen) && (!actor || !actor.GetCurrentInteractable()))
        {
            screen.StatusBarText.text = string.Empty;
            screen.StatusBar.fillAmount = 0f;
            screen.StatusBar.transform.parent.localScale = Vector3.zero;
        }
        _hold = default;
        if (rat && rat.IsSpawned && epoch == Session.Epoch)
            Session.RequestSlip(rat.NetworkObjectId, SlipAction.Stop);
    }

    internal static void Reset()
    {
        Row.Release();
        Stop();
    }
}
#endif
