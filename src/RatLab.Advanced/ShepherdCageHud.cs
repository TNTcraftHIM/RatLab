using TMPro;
using UnityEngine;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    private static (uint Epoch, int Multiplier) _announcedCage;
    private static GameMessageElement _cageNotice;
    private static AlertMessageElement _nearestReport;
    private static TextMeshProUGUI _nearestReportLabel;
    private static (string Key, string Message) _shepherdCue;
    internal static string ShepherdCueKey => _shepherdCue.Key;

    private static void ObserveCageHunger(int multiplier)
    {
        bool announce = HudCueRules.ShouldAnnounceCageHunger(Session.Epoch, multiplier, ref _announcedCage);
        if (multiplier <= 0 || Session.Epoch == 0)
        {
            ClearNotice(ref _cageNotice);
            return;
        }
        if (!announce)
            return;
        string message = Text.Format(multiplier == 6 ? "cage.hunger-cap-notice" : "cage.hunger-notice",
            multiplier / 2, multiplier);
        ShortNotice(ref _cageNotice, message, 2.8f);
    }

    // 只在技能文案刷新时试落点。原生图标每帧都可能移动，标签跟着同一个图标走。
    private static void TickShepherdTarget(ChefController chef, float left, double server, bool refresh, bool interacting)
    {
        if (!chef || left <= 0f)
        {
            ClearShepherdTarget();
            return;
        }
        if (refresh)
        {
            bool found = ChefMovement.NearestReport(chef, server, out _nearestReport);
            string binding = HudArt.Binding("Sprint");
            bool ready = !interacting && chef.CanControlCharacter() && Shepherd.CanJump(chef);
            string key = HudCueRules.ShepherdCalloutKey(ready, chef.HeldRat, binding != Unbound, found).Key;
            // 抱鼠、操作中、无绑定或无落点时，左下技能栏已说明原因。
            _shepherdCue = (key, key == "shepherd.callout-ready"
                ? Text.Format(key, Mathf.CeilToInt(left * 10f) / 10f, binding) : null);
        }
        if (!_nearestReport || !_nearestReport.isActiveAndEnabled ||
            _nearestReport.transform.parent != _screen.AlertMessageParent)
        {
            HudArt.Visible(_nearestReportLabel, false);
            return;
        }

        // 和内鬼的报点名共用避让规则。若只能排在远处，宁可保留单独的方向图标。
        var panel = (RectTransform)_screen.transform;
        var area = panel.rect;
        var bar = _screen.StatusBar ? _screen.StatusBar.transform.parent as RectTransform : null;
        bool reading = bar && bar.localScale.x > .01f;
        Vector2 origin = (Vector2)panel.InverseTransformPoint(_nearestReport.transform.position) - area.center;
        Vector2 barCenter = reading ? (Vector2)panel.InverseTransformPoint(bar.position) - area.center : default;
        if (!TryMoleCaption(origin, area, barCenter, reading ? bar.sizeDelta : default, out var position) ||
            Mathf.Abs(position.x - origin.x) > MoleLabelWidth / 2 || Mathf.Abs(position.y - origin.y) > 80)
        {
            HudArt.Visible(_nearestReportLabel, false);
            return;
        }
        if (!_nearestReportLabel)
        {
            _nearestReportLabel = HudArt.SingleLine(
                HudArt.Rect(panel, "Shepherd nearest report", HudArt.Mid, 0, 0, MoleLabelWidth, 32),
                20, 14, Speed, TextAlignmentOptions.Center, outlined: true);
            HudArt.Set(_nearestReportLabel, ShepherdRole.Text["shepherd.nearest"]);
        }
        _nearestReportLabel.rectTransform.anchoredPosition = position;
        HudArt.Visible(_nearestReportLabel, true);
    }

    private static bool TryDrawShepherdCallout(Cue cue)
    {
        if (_shepherdCue.Message == null || cue != Cue.None)
            return false;
        HudArt.Visible(_callout, true);
        HudArt.Set(_warning, _shepherdCue.Message);
        _warning.color = Speed;
        _callout.localScale = Vector3.one;
        return true;
    }

    private static void ClearShepherdTarget()
    {
        _shepherdCue = default;
        _nearestReport = null;
        HudArt.DestroyOwned(_nearestReportLabel);
        _nearestReportLabel = null;
    }

    // 换语言或离体时重建显示，保留同次入笼的去重记录。
    private static void ClearShepherdCageHud()
    {
        ClearNotice(ref _cageNotice);
        ClearShepherdTarget();
    }
}
