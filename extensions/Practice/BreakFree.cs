using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

// 每次中夹只出一组。换人暂时收起键帽，进度由这次中夹保留。
internal sealed class BreakFree
{
    internal const int Count = 4;
    private readonly int[] _directions = { 0, 1, 2, 3 };
    private bool _released;
    private RectTransform _root, _arrow;
    private TextMeshProUGUI _key, _progress, _time;
    private string _language;
    private (int Index, bool Released) _shown;
    private int _seconds;

    internal int Index { get; private set; }

    internal BreakFree()
    {
        var random = new System.Random();
        for (int i = Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (_directions[i], _directions[j]) = (_directions[j], _directions[i]);
        }
    }

    internal bool Tick(bool playing, float remaining)
    {
        var input = InputController.instance;
        if (!playing || remaining <= 0 || Index == Count || !input || input.GetShowTodo())
        {
            Hide();
            return false;
        }

        if (!_root)
            OrdersInput.Bind(input);
        var (pressed, held) = OrdersInput.ReadMove(input);
        // 进场和切回时先等全松。错键、叠按、斜推和摇杆直接转向都不跳过当前题。
        bool correct = _released && pressed == _directions[Index];
        _released = !held;
        if (correct && ++Index == Count)
            return true;

        Draw(GameCanvas.instance.GetScreen<GameScreen>(), Mathf.CeilToInt(remaining));
        return false;
    }

    private void Build(GameScreen screen)
    {
        Clear();
        _root = HudArt.Rect(screen.transform, "RatLab Break Free", HudArt.Left, 24, -184, 332, 84);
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
            20, 14, HudArt.Ink, TextAlignmentOptions.Center);

        _language = TextTable.Language;
        _shown = (-1, false);
        _seconds = -1;
    }

    private void Draw(GameScreen screen, int seconds)
    {
        if (!_root || _root.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        HudArt.Visible(_root, true);
        // 接在左上练习快捷键下方，让出准星和下方的原版救援条。
        var position = new Vector2(24, PracticeHud.Hidden ? -116 : -184);
        if (_root.anchoredPosition != position)
            _root.anchoredPosition = position;
        int direction = _directions[Index];
        HudArt.Set(_key, OrdersInput.Labels[direction]);
        if (_shown != (Index, _released))
        {
            _shown = (Index, _released);
            OrdersView.PointArrow(_arrow, direction);
            HudArt.Set(_progress, PracticeHud.Copy.Format(_released ? "breakfree.press" : "breakfree.release", Index, Count));
        }
        if (_seconds != seconds)
        {
            _seconds = seconds;
            HudArt.Set(_time, PracticeHud.Copy.Format("breakfree.time", seconds));
        }
    }

    internal void Hide()
    {
        HudArt.Visible(_root, false);
        _released = false;
    }

    internal void Clear()
    {
        HudArt.DestroyOwned(_root);
        _root = null;
    }
}
