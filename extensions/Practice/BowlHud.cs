using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static class BowlHud
{
    private static RectTransform _root;
    private static TextMeshProUGUI _action, _clock, _hint;
    private static string _language, _use, _sprint;
    private static float _nextBinding;
    private static bool _pad;
    private static int _tenths;
    private static (BowlPhase Phase, BowlResult Result, bool Rat, bool Holding, int Answer, int Wait,
        string Use, string Sprint) _shown;

    private static void Build(GameScreen screen)
    {
        Reset();
        _language = TextTable.Language;
        _root = HudArt.Rect(screen.transform, "RatLab Bowl", HudArt.Top, 0, -18, 580, 76);
        TextMeshProUGUI Line(string name, float y, float width, float size, Color color) =>
            HudArt.SingleLine(HudArt.Rect(_root, name, HudArt.Top, 0, y, width, 40), size, 16, color,
                TextAlignmentOptions.Center, outlined: true);
        _action = Line("Action", 0, 460, 28, Color.white);
        _clock = Line("Clock", 0, 108, 28, HudArt.Gold);
        _hint = Line("Hint", -36, 580, 21, HudArt.Milk);
    }

    internal static void Draw()
    {
        var input = InputController.instance;
        var game = GameManager.instance;
        if (!BowlRound.Enabled || !Room.Ready || !game || !input || PracticeHub.Open || PracticeFocus.Blocked ||
            !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen || input.GetShowTodo())
        {
            Hide();
            return;
        }
        var chef = BowlRound.Chef;
        var viewer = game.GetControlledPlayerController();
        bool rat = viewer && viewer == BowlRound.Rat && viewer.IsControlled;
        if (!chef || !chef.IsSpawned || !viewer || !viewer.IsSpawned ||
            (rat ? chef.IsControlled : viewer != chef || !chef.IsControlled))
        {
            Hide();
            return;
        }

        double now = game.NetworkManager.ServerTime.Time;
        var phase = BowlRound.Active ? BowlRound.Phase : BowlPhase.None;
        var result = phase == BowlPhase.None && now < BowlRound.ResultUntil ? BowlRound.Result : BowlResult.None;
        bool timed = phase is BowlPhase.Choosing or BowlPhase.Chasing;
        if (timed && now >= BowlRound.Until)
        {
            Hide();
            return;
        }
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        if (screen.transform is RectTransform canvas)
            _root.localScale = Vector3.one * Mathf.Clamp01((canvas.rect.width - 24) / 580f);
        if (_use == null || _pad != input.CurrentSchemeIsController || Time.unscaledTime >= _nextBinding)
        {
            _pad = input.CurrentSchemeIsController;
            _nextBinding = Time.unscaledTime + .2f;
            _use = HudArt.Binding("Interact_Use");
            _sprint = HudArt.Binding("Sprint");
        }

        // 切回厨师时既不读底牌，也不保留上一帧鼠方的编号。
        int answer = rat && phase == BowlPhase.Choosing ? BowlRound.Answer : 0;
        bool holding = chef.IsHoldingItem;
        int wait = phase == BowlPhase.None && result == BowlResult.None && !holding && !rat &&
            LocalView.TryGetState(chef, out var state) ? Mathf.CeilToInt(state.Wait) : 0;
        var current = (phase, result, rat, holding, answer, wait, _use, _sprint);
        if (_shown != current)
        {
            _shown = current;
            var (action, hint) = Instruction();
            HudArt.Set(_action, action);
            HudArt.Set(_hint, hint);
            HudArt.Visible(_hint, hint.Length > 0);
            HudArt.Visible(_clock, timed);
            _action.rectTransform.anchoredPosition = new Vector2(timed ? -60 : 0, 0);
            if (timed)
            {
                float width = Mathf.Min(_action.rectTransform.sizeDelta.x, _action.GetPreferredValues(action).x);
                _clock.rectTransform.anchoredPosition = new Vector2(width / 2 + 6, 0);
            }
        }
        int tenths = timed ? Mathf.CeilToInt((float)(BowlRound.Until - now) * 10f) : 0;
        if (_tenths != tenths)
        {
            _tenths = tenths;
            HudArt.Set(_clock, timed ? Room.Lessons.Format("bowl.clock", tenths / 10f) : "");
        }
        HudArt.Visible(_root, true);
    }

    private static (string Action, string Hint) Instruction()
    {
        var text = Room.Lessons;
        if (_shown.Phase == BowlPhase.Lifting)
            return (text["bowl.lifting"], "");
        if (_shown.Phase == BowlPhase.Choosing)
            return _shown.Rat ? (text.Format("bowl.rat", _shown.Answer), text["bowl.move"]) :
                (text.Prompt("bowl.choose", _use), "");
        if (_shown.Phase == BowlPhase.Chasing)
            return _shown.Rat ? (text["bowl.run"], PracticeHud.Copy["gambler.chef"]) :
                (text.Prompt("bowl.chase", _use), "");
        if (_shown.Result != BowlResult.None)
            return (text["bowl." + _shown.Result.ToString().ToLowerInvariant()], text["retry"]);
        if (_shown.Holding)
            return (PracticeHud.Copy.Prompt("chef.drop", _use), text["retry"]);
        if (_shown.Wait > 0)
            return (NativeHud.Text.Format("meter.cooldown", _shown.Wait), text["retry"]);
        return (text.Prompt("bowl.start", _sprint), text["bowl.peek"]);
    }

    internal static void Hide()
    {
        if (!_root)
            return;
        HudArt.Visible(_root, false);
        HudArt.Set(_action, "");
        HudArt.Set(_hint, "");
        HudArt.Set(_clock, "");
        _shown = default;
        _tenths = 0;
    }

    internal static void Reset()
    {
        Hide();
        HudArt.DestroyOwned(_root);
        _root = null;
        _action = _clock = _hint = null;
        _use = _sprint = null;
    }
}
