using UnityEngine;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    private static (string Key, string Message) _shepherdCue;
    internal static string ShepherdCueKey => _shepherdCue.Key;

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
        string binding = HudArt.Binding("Sprint");
        bool ready = !interacting && chef.CanControlCharacter() && Shepherd.CanJump(chef);
        if (ready && binding != Unbound)
        {
            // 客机没有房主的策反记录，按牧羊人的个人帧找当前内鬼。
            var mole = chef.IsServer ? Shepherd.Recruit :
                LocalView.TryGetState(chef, out var frame) && frame.MoleOwnerPlusOne != 0
                    ? GameManager.instance.GetControlledPlayerControllerForClient(frame.MoleOwnerPlusOne - 1) as RatController
                    : null;
            if (!mole || !mole.IsSpawned)
            {
                ClearShepherdTarget();
                return;
            }
            if (!Shepherd.CanFundJump(mole))
            {
                _shepherdCue = ("shepherd.callout-hungry", null);
                return;
            }
        }
        bool found = ChefMovement.NearestReport(chef, server, out _);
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
        _warning.color = Color.white;
        _callout.localScale = Vector3.one;
        return true;
    }

    private static void ClearShepherdTarget() => _shepherdCue = default;
}
