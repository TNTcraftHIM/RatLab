using UnityEngine;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    private static (uint Epoch, int Multiplier) _announcedCage;
    private static GameMessageElement _cageNotice;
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

    // 只在技能文案刷新时试落点。可传送时只在正中提示一次按键，叹号旁不再加字。
    private static void TickShepherdTarget(ChefController chef, float left, double server, bool refresh, bool interacting)
    {
        if (!chef || left <= 0f)
        {
            ClearShepherdTarget();
            return;
        }
        if (!refresh)
            return;
        bool found = ChefMovement.NearestReport(chef, server, out _);
        string binding = HudArt.Binding("Sprint");
        bool ready = !interacting && chef.CanControlCharacter() && Shepherd.CanJump(chef);
        string key = HudCueRules.ShepherdCalloutKey(ready, chef.HeldRat, binding != Unbound, found).Key;
        // 抱鼠、操作中、无绑定或无落点时，左下技能栏已说明原因。
        _shepherdCue = (key, key == "shepherd.callout-ready" ? Text.Format(key, binding) : null);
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

    private static void ClearShepherdTarget() => _shepherdCue = default;

    // 换语言或离体时重建显示，保留同次入笼的去重记录。
    private static void ClearShepherdCageHud()
    {
        ClearNotice(ref _cageNotice);
        ClearShepherdTarget();
    }
}
