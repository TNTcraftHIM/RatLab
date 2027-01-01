using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

internal static partial class NativeHud
{
    // 远处事件可能先于第一帧职业信息到达。只在当前游戏画布显示，过场不补播。
    internal static void Notify(string text, float duration = 1.4f)
    {
        if (GameCanvas.instance && !GameCanvas.instance.ShowLoadingScreen &&
            GameCanvas.instance.CurrentScreen is GameScreen screen)
            HudArt.Notice(screen, text, duration);
    }

    private static void Feedback(in Frame state, bool chef, float chefStun, Cue cue, float signal, bool refresh, float calloutScale, bool drawn)
    {
        // 赌徒的圈只亮半秒，排在所有红字前面。逐帧看会不会被抽到，跑出去、躲到后面或圈灭了就撤下。
        if (drawn)
        {
            HudArt.Visible(_callout, true);
            HudArt.Set(_warning, Gambler.Text["gambler.hide"]);
            _warning.color = HudArt.Danger;
            _callout.localScale = Vector3.one * calloutScale;
            _nextText = 0f;
            return;
        }
        // 机器厨师看见就追，追到手边才抓得住。按当前视线逐帧显示。视线中断或报警后立即撤下，不走敲锅的响铃和延时消息。
        if (cue == Cue.Watched)
        {
            HudArt.Visible(_callout, true);
            if (refresh)
            {
                HudArt.Set(_warning, Text["sentry.chasing"]);
                _warning.color = HudArt.Danger;
            }
            _callout.localScale = Vector3.one * calloutScale;
            return;
        }
        bool winding = cue is Cue.Windup or Cue.FollowWindup;
        bool listening = cue == Cue.Listening;
        if (cue != Cue.None && (_lastSequence != state.Sequence || _lastCue != cue))
        {
            _lastSequence = state.Sequence;
            _lastCue = cue;
            if (winding)
            {
                var bell = Object.FindAnyObjectByType<BellInteractable>();
                if (bell)
                    bell.BellSound.Play();
            }
            if (chef && cue == Cue.MoleDown)
            {
                if (_pending == Text["round.recruited"])
                    _pending = null;
                RatLab.API.Panel.Notify(Text["shepherd.down"]);
            }
            if (chef && cue == Cue.Heard)
                Say(Text["listen.heard"], Mathf.Min(signal, 1f));
            if (chef && cue == Cue.Rooted)
            {
                MarkSound(state, signal);
                Say(Text["listen.hit"], Mathf.Min(signal, 1f));
            }
            if (cue == Cue.Miss)
                Say(Text["listen.miss"]);
            if (cue == Cue.Detected)
                Announce(Text["listen.detected"], urgent: true);
            if (cue == Cue.Quiet)
                Say(Text["listen.quiet"]);
        }
        if (chefStun > 0f)
        {
            HudArt.Visible(_callout, true);
            if (refresh)
            {
                HudArt.Set(_warning, Text.Format(ChefStun.Reason, Mathf.CeilToInt(chefStun * 10f) / 10f));
                _warning.color = HudArt.Danger;
            }
            _callout.localScale = Vector3.one * calloutScale;
            return;
        }
        // 厨师的施放进度已经在技能条上。正中只写鼠现在能躲开的预警，和突然被定住。
        bool rooted = cue == Cue.Rooted;
        bool visible = !chef && (winding || listening || rooted);
        if (visible)
        {
            HudArt.Visible(_callout, true);
            if (refresh)
                HudArt.Set(_warning, rooted ? Text["listen.rooted"] : cue == Cue.FollowWindup ? Text["listen.follow-rat"] :
                    Text[listening ? "listen.rat" : "listen.warn-rat"]);
            float pulse = winding ? Mathf.Abs(Mathf.Sin(signal * 12f)) : 0f;
            _warning.color = winding ? Color.Lerp(HudArt.Danger, Color.white, pulse) : HudArt.Danger;
            _callout.localScale = Vector3.one * ((1f + .07f * pulse) * calloutScale);
            return;
        }
        bool banner = Time.unscaledTime < _bannerUntil && !string.IsNullOrEmpty(_bannerText);
        HudArt.Visible(_callout, banner);
        if (!banner)
            return;
        HudArt.Set(_warning, _bannerText);
        _warning.color = _bannerUrgent ? HudArt.Danger : Color.white;
        _callout.localScale = Vector3.one * calloutScale;
    }
}
