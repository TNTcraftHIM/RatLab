using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

internal static class TimingCheckHud
{
    private const float Span = 356;
    private static readonly TextTable Text = new(typeof(TimingCheckHud), "timing");
    private static readonly Color Green = new Color32(129, 232, 148, 255);
    private static RectTransform _root, _prompt, _cursor, _zone;
    private static TextMeshProUGUI _key, _hint, _feedback;
    private static Image _cap;
    private static string _language;
    private static bool? _ready;
    private static float _until;
    private static bool _hit, _healing;
    internal static bool Visible => _root && _root.gameObject.activeInHierarchy;

    private static void Build(GameScreen screen)
    {
        HudArt.DestroyOwned(_root);
        // 判定条放在准星上方，留出下方的读条和长按键。
        _root = HudArt.Rect(screen.transform, "RatLab Bottle Check", HudArt.CheckPrompt, 0, 0, 396, 92);
        _prompt = HudArt.Rect(_root, "Prompt", HudArt.Mid, 0, 0, 396, 92);
        HudArt.Ribbon(screen, _prompt, HudArt.Milk);
        var cap = HudArt.Rect(_prompt, "Keycap", HudArt.Mid, -112, 14, 132, 40);
        _cap = HudArt.Paint(cap, screen.SprintBar.sprite, HudArt.Ink);
        _key = HudArt.SingleLine(HudArt.Rect(cap, "Key", HudArt.Mid, 0, 0, 124, 38),
            26, 11, Color.white, TextAlignmentOptions.Center);
        _key.overflowMode = TextOverflowModes.Ellipsis;
        _hint = HudArt.SingleLine(HudArt.Rect(_prompt, "Action", HudArt.Mid, 70, 14, 216, 38),
            25, 16, HudArt.Ink, TextAlignmentOptions.Center);

        var track = HudArt.Rect(_prompt, "Track", HudArt.Mid, 0, -21, Span + 8, 20);
        HudArt.Paint(track, screen.SprintBar.sprite, HudArt.Ink);
        _zone = HudArt.Rect(track, "Target", HudArt.Mid, 0, 0, 0, 14);
        HudArt.Paint(_zone, null, Green);
        _cursor = HudArt.Rect(track, "Cursor", HudArt.Mid, 0, 0, 12, 30);
        HudArt.Paint(_cursor, null, HudArt.Ink);
        HudArt.Paint(HudArt.Rect(_cursor, "Needle", HudArt.Mid, 0, 0, 6, 24), null, HudArt.Gold);

        _feedback = HudArt.SingleLine(HudArt.Rect(_root, "Result", HudArt.Mid, 0, 0, 388, 48),
            28, 17, Color.white, TextAlignmentOptions.Center, outlined: true);
        _language = TextTable.Language;
        _ready = null;
    }

    private static bool Display(bool prompt)
    {
        var canvas = GameCanvas.instance;
        if (!canvas || canvas.CurrentScreen is not GameScreen screen)
        {
            Hide();
            return false;
        }
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        if (screen.transform is RectTransform view)
            _root.localScale = Vector3.one * HudArt.FitWidthScale(view.rect, 396f);
        HudArt.Visible(_prompt, prompt);
        HudArt.Visible(_feedback, !prompt);
        HudArt.Visible(_root, true);
        return true;
    }

    internal static void Show(TimingWindow window, string key)
    {
        _until = 0;
        if (!Display(true))
            return;
        float progress = window.Progress;
        _zone.anchoredPosition = new Vector2(((window.GreenStart + window.GreenEnd) * .5f - .5f) * Span, 0);
        _zone.sizeDelta = new Vector2((window.GreenEnd - window.GreenStart) * Span, 14);
        _cursor.anchoredPosition = new Vector2((Mathf.Clamp01(progress) - .5f) * Span, 0);
        HudArt.Set(_key, key);
        bool now = progress >= window.GreenStart && progress < window.GreenEnd;
        if (_ready == now)
            return;
        _ready = now;
        _cap.color = now ? Green : HudArt.Ink;
        _key.color = now ? HudArt.Ink : Color.white;
        HudArt.Set(_hint, Text[now ? "bottle.tap" : "bottle.wait"]);
    }

    internal static void Result(bool hit, bool healing)
    {
        _hit = hit;
        _healing = healing;
        _until = Time.unscaledTime + 1.6f;
        DrawResult();
    }

    private static void DrawResult()
    {
        if (!Display(false))
            return;
        _feedback.color = _hit ? Color.white : HudArt.Danger;
        string key = _healing ? (_hit ? "heal.hit" : "heal.miss") : (_hit ? "cage.hit" : "cage.miss");
#if RATLAB_PRACTICE
#if RATLAB_TEST_ROOM
        if (!_healing && !CageCheck.CageLesson)
#else
        if (!_healing && RatLab.Practice.Room.Current != RatLab.Practice.Course.Rescue)
#endif
            key = _hit ? "bottle.hit" : "bottle.miss";
#endif
        HudArt.Set(_feedback, Text[key]);
    }

    internal static void Tick()
    {
        if (_until <= 0)
            return;
        if (Time.unscaledTime >= _until)
            Hide();
        else if (_language != TextTable.Language)
            DrawResult();
        else if (_root && _root.gameObject.activeSelf && _root.parent is RectTransform canvas)
            _root.localScale = Vector3.one * HudArt.FitWidthScale(canvas.rect, 396f);
    }

    internal static void Hide()
    {
        _until = 0;
        HudArt.Visible(_root, false);
    }
}
