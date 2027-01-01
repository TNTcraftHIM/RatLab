#if !RATLAB_PRACTICE
using UnityEngine;

namespace RatLab.Advanced;

// 原版先处理按键和候选。厨师只在使用键空闲时借用右下角的抓鼠提示和原生读条。
internal static class KickPrompt
{
    private const string Use = "Interact_Use";
    private static (InteractElement Row, string Key, string Original, string Hold, string Action) _hint;
    private static (ChefController Chef, Component Target, GameScreen Screen, uint Epoch, double Start, string Text) _hold;

    internal static void Draw(ChefController chef)
    {
        var input = InputController.instance;
        if (!chef || !chef.IsOwner || !KickAction.Eligible(chef) || Hunt.CanAnalyze ||
            !input || !input.PlayerInput || Busy(chef, input) ||
            GameCanvas.instance.CurrentScreen is not GameScreen screen || !screen.StatusBar || !screen.StatusBarText ||
            (!string.IsNullOrEmpty(screen.StatusBarText.text) && screen.StatusBarText.text != _hold.Text) ||
            CounterKick.Aim(chef) is not { } target || !CounterKick.CanKick(target))
        {
            Reset();
            return;
        }

        string key = input.GetActionDisplayString(InteractionKey.Use);
        if (string.IsNullOrWhiteSpace(key))
        {
            Reset();
            return;
        }
        // 移开、换机关或松手时取消。持续按着同一个键不会改踹另一个机关，也不会连踹。
        if (input.GetInteractionEndTriggered(InteractionKey.Use) || !input.PlayerInput.actions[Use].IsPressed())
        {
            Stop();
            Show(screen, key);
            return;
        }
        double now = chef.NetworkManager.ServerTime.Time;
        if (_hold.Chef is null)
        {
            if (!input.GetInteractionStartTriggered(InteractionKey.Use))
            {
                Hide();
                return;
            }
            _hold = (chef, target, screen, Session.Epoch, now, null);
            KickAction.Begin(chef, target);
        }
        else if (_hold.Chef != chef || _hold.Target != target || _hold.Screen != screen || _hold.Epoch != Session.Epoch)
        {
            Reset();
            return;
        }
        if (now >= _hold.Start + KickAction.Duration)
        {
            Hide();
            Stop(finish: true);
            return;
        }
        Show(screen, key);
        screen.StatusBarText.text = _hold.Text = Words.Events["kick.progress"];
        screen.StatusBar.fillAmount = Mathf.Clamp((float)(now - _hold.Start) / KickAction.Duration, 0f, 1f);
        screen.StatusBar.transform.parent.localScale = Vector3.one;
    }

    private static bool Busy(ChefController chef, InputController input)
    {
        if (chef.LastInteractedInteractables.Count != 0)
            return true;
        foreach (var action in chef.PossibleInteractables)
            if (action && (action.InteractionKey == InteractionKey.Use || input.GetInteractionStartTriggered(action.InteractionKey)))
                return true;
        return false;
    }

    private static bool DefaultUse(InteractElement row) =>
        string.Equals(row.ControlName, Use, System.StringComparison.OrdinalIgnoreCase) &&
        (string.IsNullOrEmpty(row.ControlDescriptionOverrideTerm) || row.ControlDescriptionOverrideTerm == "interact_pick_up_rat");

    private static void Show(GameScreen screen, string key)
    {
        foreach (var row in screen.InteractElements)
        {
            if (!row || !row.Enable || !DefaultUse(row) || !row.ControlText || !row.InteractText)
                continue;
            if (_hint.Row != row)
                Hide();
            string original = row.InteractText.text == _hint.Action ? _hint.Original : row.InteractText.text;
            _hint = (row, key, original, CageHint.HoldKey(key), Words.Events["kick.action"]);
            row.ControlText.text = _hint.Hold;
            row.InteractText.text = _hint.Action;
            return;
        }
        Hide();
    }

    private static void Hide()
    {
        // 同一行可能已被原版分给抓鼠、拿物或开门。只还原我们写过且仍在显示的字。
        var row = _hint.Row;
        if (row && (!row.Enable || DefaultUse(row)))
        {
            if (row.ControlText && row.ControlText.text == _hint.Hold)
                row.ControlText.text = _hint.Key;
            if (row.InteractText && row.InteractText.text == _hint.Action)
                row.InteractText.text = _hint.Original;
        }
        _hint = default;
    }

    private static void Stop(bool finish = false)
    {
        var (chef, target, screen, epoch, _, text) = _hold;
        if (chef is null)
            return;
        _hold = default;
        // 原版 Update 先清空文字，再把空闲的条逐渐缩小。已有读条接手时不动它。
        var player = GameManager.instance ? GameManager.instance.GetControlledPlayerController() : null;
        if (screen && screen.StatusBar && screen.StatusBarText && (!player || !player.GetCurrentInteractable()) &&
            (string.IsNullOrEmpty(screen.StatusBarText.text) || screen.StatusBarText.text == text))
        {
            screen.StatusBarText.text = string.Empty;
            screen.StatusBar.fillAmount = 0f;
            screen.StatusBar.transform.parent.localScale = Vector3.zero;
        }
        if (!chef || epoch != Session.Epoch)
            return;
        if (finish)
            KickAction.Finish(chef, target);
        else
            KickAction.Cancel(chef);
    }

    internal static void Reset()
    {
        Hide();
        Stop();
    }
}
#endif
