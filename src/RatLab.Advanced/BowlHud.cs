using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

// 只看本人收到的阶段与剩余时间。厨师端没有查找藏鼠碗的入口。
internal static partial class BowlHud
{
    internal static readonly TextTable Copy = new(typeof(BowlHud), "gamble");
    private static RectTransform _root, _cover;
    private static TextMeshProUGUI _action, _clock, _hint;
    private static string _language, _use;
    private static float _nextBinding;
    private static bool _pad;
    private static int _tenths;
    private static (GambleResult? Phase, bool Rat, int Answer, string Use, string Practice, string Release) _shown;

    internal static bool Visible => _root && _root.gameObject.activeInHierarchy &&
        _shown.Phase is GambleResult.Preparing or GambleResult.Pending or GambleResult.Lifting or GambleResult.Chasing;

    private static void Build(GameScreen screen)
    {
        Reset();
        _language = TextTable.Language;
        _root = HudArt.Rect(screen.transform, "RatLab Bowl", HudArt.Top, 0, -16, 600, 76);
        TextMeshProUGUI Line(string name, float y, float width, float size, Color color) =>
            HudArt.SingleLine(HudArt.Rect(_root, name, HudArt.Top, 0, y, width, 40), size, 18, color,
                TextAlignmentOptions.Center, outlined: true);
        _action = Line("Action", 0, 470, 28, Color.white);
        _clock = Line("Clock", 0, 112, 28, HudArt.Gold);
        _hint = Line("Hint", -36, 600, 22, HudArt.Milk);
    }

    // 厨师可能先到，不能让入碗前的模型或落点从过场中漏出来。
    private static void Cover(GameScreen screen, bool preparing)
    {
        if (!preparing)
        {
            HudArt.Visible(_cover, false);
            return;
        }
        if (!_cover)
        {
            _cover = HudArt.Rect(screen.transform, "RatLab Bowl Cover", HudArt.Mid, 0, 0, 0, 0);
            _cover.anchorMin = Vector2.zero;
            _cover.anchorMax = Vector2.one;
            HudArt.Paint(_cover, null, HudArt.Ink);
        }
        HudArt.Visible(_cover, true);
        if (_root.GetSiblingIndex() < _cover.GetSiblingIndex())
            _root.SetAsLastSibling();
    }

    internal static void Draw(in GambleNotice state)
    {
        var game = GameManager.instance;
        var actor = game ? game.GetControlledPlayerController() : null;
        bool rat = state.Side == GambleSide.Rat;
        if (state.Turn == 0 || !actor || !actor.IsSpawned || !actor.IsControlled ||
            actor.NetworkObjectId != state.Actor || (rat ? actor is not RatController :
                state.Side != GambleSide.Chef || actor is not ChefController))
        {
            Hide();
            return;
        }
        // 选碗阶段只有鼠的本地副本带有开场时收到的编号。换手、结算都清空。
        int answer = rat && state.Result == GambleResult.Pending ? state.Bowl : 0;
        Present(state.Result, actor as RatController, answer, state.Until - game.NetworkManager.ServerTime.Time);
    }

    private static void Present(GambleResult? phase, RatController mouse, int answer, double left,
        string practice = null, string note = "")
    {
        bool preparing = phase == GambleResult.Preparing;
        var input = InputController.instance;
        if (!GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen ||
            (!preparing && (!input || left <= 0 || input.GetShowTodo())))
        {
            Hide();
            return;
        }
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        bool rat = mouse;
        Cover(screen, preparing);
        if (!preparing && (_use == null || _pad != input.CurrentSchemeIsController || Time.unscaledTime >= _nextBinding))
        {
            _pad = input.CurrentSchemeIsController;
            _nextBinding = Time.unscaledTime + .2f;
            _use = HudArt.Binding("Interact_Use");
        }
        bool timed = phase is GambleResult.Pending or GambleResult.Chasing;
        bool release = rat && phase == GambleResult.Pending && GambleView.WaitForRelease(mouse);
        string releaseKey = !release ? null : input && input.CurrentSchemeIsController
            ? "bowl.release-stick" : "bowl.release-keys";
        var current = (phase, rat, answer, _use, practice, releaseKey);
        if (_shown != current)
        {
            _shown = current;
            string action = practice ?? Instruction(phase.Value, rat, answer);
            string hint = release ? Copy[releaseKey] : rat && preparing ? Copy["bowl.secret"] :
                rat && phase == GambleResult.Pending ? Copy["bowl.move"] : "";
            _action.fontSizeMax = preparing ? 34 : 28;
            _action.color = preparing ? HudArt.Gold : Color.white;
            _hint.fontSizeMax = release ? 27 : 22;
            _hint.color = release ? Color.white : HudArt.Milk;
            if (!release && note.Length > 0)
                hint = hint.Length == 0 ? note : hint + " · " + note;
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
        int tenths = timed ? Mathf.Max(1, Mathf.CeilToInt((float)left * 10f)) : 0;
        if (_tenths != tenths)
        {
            _tenths = tenths;
            HudArt.Set(_clock, timed ? Copy.Format("bowl.clock", tenths / 10f) : "");
        }
        if (screen.transform is RectTransform canvas)
        {
            float scale = Mathf.Clamp01((canvas.rect.width - 24) / _root.sizeDelta.x);
            _root.localScale = Vector3.one * scale;
            float top = preparing ? 16 : HudArt.TransientTop(screen, _root.sizeDelta.x * scale);
            _root.anchoredPosition = new Vector2(0, -Mathf.Min(top, Mathf.Max(16, canvas.rect.height * .5f - 104)));
        }
        HudArt.Visible(_root, true);
    }

    private static string Instruction(GambleResult phase, bool rat, int answer)
    {
        string Use(string key) => _use == NativeHud.Unbound ? NativeHud.MissingBinding : Copy.Format(key, _use);
        return phase switch
        {
            GambleResult.Preparing => Copy[rat ? "bowl.warn-rat" : "bowl.warn-chef"],
            GambleResult.Pending when !rat => Use("bowl.choose"),
            GambleResult.Pending => Copy[answer switch
            {
                1 => "bowl.rat-left",
                2 => "bowl.rat-middle",
                3 => "bowl.rat-right",
                _ => "bowl.hidden"
            }],
            GambleResult.Lifting => Copy["bowl.lifting"],
            GambleResult.Chasing => rat ? Copy["bowl.run"] : Use("bowl.chase"),
            GambleResult.Hit => Copy[rat ? "rat.hit" : "chef.hit"],
            GambleResult.Miss => Copy[rat ? "rat.miss" : "chef.miss"],
            GambleResult.Timeout => Copy[rat ? "rat.timeout" : "chef.timeout"],
            GambleResult.Escaped => Copy[rat ? "rat.escaped" : "chef.escaped"],
            _ => Copy["cancel"]
        };
    }

    internal static void Hide()
    {
        HudArt.Visible(_cover, false);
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
        HudArt.DestroyOwned(_cover);
        HudArt.DestroyOwned(_root);
        _root = _cover = null;
        _action = _clock = _hint = null;
        _use = null;
    }
}
