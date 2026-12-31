using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

// 只将一次独立按下交给房主。绘制沿用当前设备的方向键和放逐方向题的箭头。
internal sealed class BreakFree
{
    internal const int Count = 4;
    private static readonly TextTable Copy = new(typeof(BreakFree), "traps");
    private static RectTransform _activeRoot;
    internal static bool Visible => _activeRoot && _activeRoot.gameObject.activeInHierarchy;
    private bool _released;
    private RectTransform _root, _arrow;
    private TextMeshProUGUI _key, _progress, _time;
    private string _language;
    private (int Index, int Direction, bool Released) _shown;
    private int _seconds;

    internal int Tick(bool playing, float remaining, int index, int direction)
    {
        var input = InputController.instance;
        if (!playing || remaining <= 0 || !input || !input.PlayerInput ||
            !GameCanvas.instance || GameCanvas.instance.CurrentScreen is not GameScreen screen)
        {
            Hide();
            return -1;
        }
        if (!_root)
            OrdersInput.Bind(input);
        var (pressed, held) = OrdersInput.ReadMove(input);
        // 进场和切回时先等全松。错键、叠按、斜推和摇杆直接转向都不跳过当前题。
        int answer = _released ? pressed : -1;
        _released = !held;
        Draw(screen, Mathf.CeilToInt(remaining), index, direction);
        return answer;
    }

    private void Build(GameScreen screen)
    {
        Clear();
        _root = HudArt.Rect(screen.transform, "RatLab Break Free", HudArt.CheckPrompt, 0, 0, 332, 84);
        HudArt.Ribbon(screen, _root, HudArt.Milk);
        var cap = HudArt.Rect(_root, "Cap", HudArt.Mid, -96, 0, 120, 70);
        HudArt.Paint(cap, screen.SprintBar.sprite, HudArt.Ink);
        _arrow = OrdersView.MakeArrow(_root, -96, 16);
        _key = HudArt.SingleLine(HudArt.Rect(_root, "Key", HudArt.Mid, -96, -17, 114, 30),
            24, 11, Color.white, TextAlignmentOptions.Center);
        _key.overflowMode = TextOverflowModes.Ellipsis;
        _progress = HudArt.SingleLine(HudArt.Rect(_root, "Progress", HudArt.Mid, 60, 14, 186, 32),
            24, 15, HudArt.Ink, TextAlignmentOptions.Center);
        _time = HudArt.SingleLine(HudArt.Rect(_root, "Time", HudArt.Mid, 60, -15, 186, 30),
            22, 14, HudArt.Ink, TextAlignmentOptions.Center);

        _language = TextTable.Language;
        _shown = (-1, -1, false);
        _seconds = -1;
    }

    private void Draw(GameScreen screen, int seconds, int index, int direction)
    {
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        if (screen.transform is RectTransform canvas)
            _root.localScale = Vector3.one * HudArt.FitWidthScale(canvas.rect, 332f);
        HudArt.Visible(_root, true);
        _activeRoot = _root;
        HudArt.Set(_key, OrdersInput.Labels[direction]);
        if (_shown != (index, direction, _released))
        {
            _shown = (index, direction, _released);
            OrdersView.PointArrow(_arrow, direction);
            HudArt.Set(_progress, Copy.Format(_released ? "breakfree.press" : "breakfree.release", index, Count));
        }
        if (_seconds != seconds)
        {
            _seconds = seconds;
            HudArt.Set(_time, Copy.Format("breakfree.time", seconds));
        }
    }

    internal void Hide()
    {
        if (_activeRoot == _root)
            _activeRoot = null;
        HudArt.Visible(_root, false);
        _released = false;
    }

    internal void Clear()
    {
        if (_activeRoot == _root)
            _activeRoot = null;
        HudArt.DestroyOwned(_root);
        _root = null;
    }
}
