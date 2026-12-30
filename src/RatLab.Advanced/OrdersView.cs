using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Advanced;

internal static class OrdersView
{
    private const float HeaderWidth = 612, Height = 172, Inset = 28;
    private const float KeyWidth = 100, Pitch = KeyWidth + 14;
    private static readonly Color Blank = new Color32(214, 197, 172, 255);
    private static readonly Color Correct = new Color32(150, 220, 171, 255);
    private static readonly Color Miss = new Color32(255, 148, 106, 255);
    private static readonly Step[] Steps = new Step[OrdersRound.MaxCount];
    private static RectTransform _root, _track, _fill;
    private static TextMeshProUGUI _group, _stage, _time, _mistakes;
    private static string _language;
    private static int _lastGroup, _lastSecond, _lastErrors;

    internal static bool Visible => _root && _root.gameObject.activeInHierarchy;

    // 箭头和键名共用一个判断。回忆时连已按对的方向也只留对勾。
    internal static int Direction(OrdersRound game, int slot) =>
        !game.Ended && !game.Retrying && slot >= 0 && slot < game.Count &&
        (game.Showing || !game.Memory && slot == game.Index) ? game.Sequence[slot] : -1;

    // 用笔画拼箭头和对勾，切换原版字库也不依赖特殊字符。
    private static void Stroke(Transform parent, float x, float y, float length, float angle, Color color)
    {
        var line = HudArt.Rect(parent, "Stroke", HudArt.Mid, x, y, length, 7);
        HudArt.Paint(line, null, color);
        line.localRotation = Quaternion.Euler(0, 0, angle);
    }

    internal static RectTransform MakeArrow(Transform parent, float x, float y)
    {
        var arrow = HudArt.Rect(parent, "Arrow", HudArt.Mid, x, y, 34, 34);
        Stroke(arrow, 0, -2, 30, 90, HudArt.Gold);
        Stroke(arrow, -6, 7, 21, 45, HudArt.Gold);
        Stroke(arrow, 6, 7, 21, -45, HudArt.Gold);
        return arrow;
    }

    internal static void PointArrow(RectTransform arrow, int direction) =>
        arrow.localRotation = Quaternion.Euler(0, 0, direction switch { 1 => 180, 2 => 90, 3 => -90, _ => 0 });

    private sealed class Step
    {
        private readonly RectTransform _cap, _arrow, _check;
        private readonly TextMeshProUGUI _key, _mark;
        private readonly Image _paper;

        internal Step(GameScreen screen, int slot)
        {
            _cap = HudArt.Rect(_root, "Step " + (slot + 1), HudArt.Mid, 0, 0, KeyWidth, 78);
            _paper = HudArt.Paint(_cap, screen.SprintBar.sprite, Blank);
            _key = Label(_cap, "Key", 0, -18, 94, 36, 29);
            _mark = Label(_cap, "Mark", 0, 0, 84, 60, 42);
            _key.color = Color.white;

            _arrow = MakeArrow(_cap, 0, 16);
            _check = HudArt.Rect(_cap, "Check", HudArt.Mid, 0, 0, 40, 40);
            Stroke(_check, -9, -4, 18, -45, HudArt.Ink);
            Stroke(_check, 7, 1, 32, 48, HudArt.Ink);
        }

        internal void Draw(OrdersRound game, int slot, string[] keys)
        {
            HudArt.Visible(_cap, slot < game.Count);
            if (slot >= game.Count)
                return;
            int direction = Direction(game, slot);
            bool done = slot < game.Index;
            bool current = !game.Showing && slot == game.Index;
            bool wrong = current && (game.Retrying || game.Failed);
            _cap.anchoredPosition = new Vector2((slot - (game.Count - 1) * .5f) * Pitch, current ? -8 : -13);
            _paper.color = done ? Correct : wrong ? Miss : direction >= 0 ? HudArt.Ink : current ? HudArt.Gold : Blank;
            HudArt.Visible(_check, done);
            HudArt.Visible(_arrow, direction >= 0);
            if (direction >= 0)
                PointArrow(_arrow, direction);
            HudArt.Set(_key, direction >= 0 ? keys[direction] : "");
            HudArt.Set(_mark, done || direction >= 0 ? "" : wrong ? "X" : current ? "?" : "-");
        }
    }

    private static TextMeshProUGUI Label(Transform parent, string name, float x, float y, float w, float h, int size)
    {
        var rect = HudArt.Rect(parent, name, HudArt.Mid, x, y, w, h);
        var label = HudArt.SingleLine(rect, size, name == "Key" ? 11 : 16, HudArt.Ink, TextAlignmentOptions.Center);
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }

    // 保留原版纸边和进度条两端的留白。换组时只拉宽纸面，不缩小键帽或重建文字。
    private static void Stretch(RectTransform rect)
    {
        float width = rect.sizeDelta.x;
        rect.anchorMin = new Vector2(0, .5f);
        rect.anchorMax = new Vector2(1, .5f);
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, width);
    }

    private static void Build(GameScreen screen)
    {
        Clear();
        _root = HudArt.Rect(screen.transform, "RatLab Orders", HudArt.Mid, 0, 0, HeaderWidth, Height);
        HudArt.Ribbon(screen, _root, HudArt.Milk);
        Stretch((RectTransform)_root.Find("Paper"));
        _group = Label(_root, "Group", 78, 53, 126, 38, 23);
        _group.rectTransform.anchorMin = _group.rectTransform.anchorMax = new Vector2(0, .5f);
        _stage = Label(_root, "Stage", 0, 53, 320, 42, 29);
        Stretch(_stage.rectTransform);
        _time = Label(_root, "Time", -78, 53, 126, 38, 23);
        _time.rectTransform.anchorMin = _time.rectTransform.anchorMax = new Vector2(1, .5f);
        for (int i = 0; i < Steps.Length; i++)
            Steps[i] = new Step(screen, i);
        const float span = HeaderWidth - 2 * Inset;
        _mistakes = HudArt.SingleLine(HudArt.Rect(_root, "Mistakes", HudArt.Mid, 0, -109, span, 38),
            24, 16, Color.white, TextAlignmentOptions.Center, true);
        _track = HudArt.Rect(_root, "Window", HudArt.Mid, 0, -65, span, 8);
        HudArt.Paint(_track, null, Blank);
        _fill = HudArt.Rect(_track, "Left", new Vector2(0, .5f), 0, 0, span, 8);
        HudArt.Paint(_fill, null, HudArt.Ink);
        Stretch(_fill);
        Stretch(_track);
        _language = TextTable.Language;
        _lastGroup = _lastSecond = _lastErrors = -1;
    }

    private static string Stage(OrdersRound game)
    {
        if (game.Ended)
            return "orders.card-return";
        if (!game.Retrying)
            return game.Showing ? "orders.card-watch" : game.Memory ? "orders.card-recall" : "orders.card-follow";
        if (game.Memory)
            return "orders.card-replay";
        if (game.Late)
            return "orders.card-late";
        return game.Index > 0 ? "orders.card-back" : "orders.card-wrong";
    }

    internal static void Draw(OrdersRound game, float now, string[] keys, float remaining, float left = 0,
        bool showMistakes = true)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        // 中央警告在中心上方 132。展开课程表时把纸条挪进右侧空位。
        var area = ((RectTransform)screen.transform).rect;
        float width = Mathf.Max(HeaderWidth, KeyWidth + (game.Count - 1) * Pitch + 2 * Inset);
        float scale = Mathf.Clamp01((area.width - left - 32) / width);
        float offset = Mathf.Max(0, left + 16 + (width * scale - area.width) / 2);
        _root.anchoredPosition = new Vector2(offset, -10);
        _root.localScale = Vector3.one * scale;
        HudArt.Visible(_root, true);
        if (_lastGroup != game.Group)
        {
            _lastGroup = game.Group;
            _root.sizeDelta = new Vector2(width, Height);
            HudArt.Set(_group, NativeHud.Text.Format("orders.card-group", game.Group, OrdersRound.Groups));
        }
        int seconds = Mathf.CeilToInt(remaining);
        if (_lastSecond != seconds)
        {
            _lastSecond = seconds;
            HudArt.Set(_time, NativeHud.Text.Format("orders.card-time", seconds));
        }
        HudArt.Set(_stage, NativeHud.Text[Stage(game)]);
        HudArt.Visible(_mistakes, showMistakes);
        if (showMistakes && _lastErrors != game.Errors)
        {
            _lastErrors = game.Errors;
            HudArt.Set(_mistakes, NativeHud.Text.Format("orders.card-mistakes", game.Errors, OrdersRound.Limit,
                Tuning.Current.ExileMissCost));
        }
        for (int i = 0; i < Steps.Length; i++)
            Steps[i].Draw(game, i, keys);

        // 只有展示、跟按、错键停顿有单独期限。记忆作答只看纸条右上方的总秒数。
        HudArt.Visible(_track, game.Window > 0);
        if (game.Window > 0)
            _fill.localScale = new Vector3(Mathf.Clamp01((game.Deadline - now) / game.Window), 1, 1);
    }

    internal static void Hide() => HudArt.Visible(_root, false);

    internal static void Clear()
    {
        HudArt.DestroyOwned(_root);
        _root = _track = _fill = null;
        _group = _stage = _time = _mistakes = null;
        System.Array.Clear(Steps, 0, Steps.Length);
    }
}
