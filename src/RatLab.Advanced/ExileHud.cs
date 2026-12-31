using RatLab.API;
using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

// 跳缝只显示进度与开场操作。开口高度和起跳时机由玩家观察场景判断。
internal static class ExileHud
{
    private static RectTransform _ribbon;
    private static TextMeshProUGUI _score, _hint;
    private static string _language;
    private static (int Wave, int Misses, int Seconds, string Jump) _last;

    private static void Build(GameScreen screen)
    {
        HudArt.DestroyOwned(_ribbon);
        _ribbon = HudArt.Rect(screen.transform, "RatLab Rope", HudArt.Top, 0, -16, 490, 56);
        HudArt.Ribbon(screen, _ribbon, HudArt.Gold);
        _score = HudArt.SingleLine(HudArt.Rect(_ribbon, "Score", HudArt.Mid, 0, 0, 458, 49),
            32, 22, HudArt.Ink, TextAlignmentOptions.Center);
        _hint = HudArt.Row(HudArt.Rect(_ribbon, "Hint", HudArt.Mid, 0, -54, 800, 40), TextAlignmentOptions.Center);
        _language = TextTable.Language;
        _last = default;
    }

    internal static void Draw()
    {
        var canvas = GameCanvas.instance;
        if (!canvas || canvas.ShowLoadingScreen || canvas.CurrentScreen is not GameScreen screen)
        {
            HudArt.Visible(_ribbon, false);
            OrdersView.Hide();
            return;
        }
        if (ExileCourse.Orders is { } orders)
        {
            OrdersView.Draw(orders, ExileCourse.Now, ExileCourse.Labels, ExileCourse.Remaining);
            return;
        }

        var game = ExileCourse.Rope;
        if (!_ribbon || _ribbon.parent != screen.transform || _language != TextTable.Language)
            Build(screen);
        if (screen.transform is RectTransform area)
            _ribbon.localScale = Vector3.one * Mathf.Clamp01((area.rect.width - 24) / 800f);
        HudArt.Visible(_ribbon, true);
        int wave = game.Resolved + (!game.Fell && game.Resolved < RopeRound.Count ? 1 : 0);
        int seconds = Mathf.CeilToInt(ExileCourse.Remaining);
        string jump = game.Resolved == 0 ? HudArt.Binding("Jump", true) : null;
        var current = (wave, game.Misses, seconds, jump);
        if (_last == current)
            return;
        _last = current;
        var text = Exiler.Text;
        HudArt.Set(_score, text.Format("exile.rope", wave, RopeRound.Count, seconds));
        // 第一跳之前教怎么跳，之后只在失误过才写还能错几次。
        HudArt.Set(_hint, jump == NativeHud.Unbound ? NativeHud.MissingBinding :
            jump != null ? text.Format("exile.jump", HudArt.Binding("Jump")) :
            game.Misses > 0 ? text.Format("exile.misses", game.Misses, RopeRound.Limit, Exiler.MissPercent) : "");
    }

    internal static void Clear()
    {
        OrdersView.Clear();
        HudArt.DestroyOwned(_ribbon);
        _ribbon = null;
        _score = _hint = null;
    }
}
