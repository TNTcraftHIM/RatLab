using UnityEngine;

namespace RatLab.Advanced;

internal static class EscapeNotice
{
    internal static void Show(in Cast cast, RatController rat)
    {
        if (!LocalView.CurrentRound || !GameCanvas.instance || GameCanvas.instance.ShowLoadingScreen ||
            GameCanvas.instance.CurrentScreen is not GameScreen)
            return;
        var game = GameManager.instance;
        var viewer = game.GetControlledPlayerController();
        if (!Tarot.CanView(viewer))
            return;
        bool self = rat && rat.IsOwner && viewer == rat;
        bool slip = cast.Kind == EffectKind.LuckySlip;
        string text;
        if (self)
            text = Words.Events[slip ? "slip.self" : "escape.self"];
        else if (slip)
        {
            // 姓名只从事件指向的鼠身取。离场后不用座位号去找后来的人。
            string name = SwapRules.DisplayName(rat ? rat.UserNameVar.Value.ToString() : null);
            text = Words.Events.Format("slip.others", name ?? Words.Events["slip.rat"]);
        }
        else
            return;

        // 与放逐回场提示一样，按服务器时刻扣掉途中耗时，容许半秒时钟差。
        float age = (float)(game.NetworkManager.ServerTime.Time - cast.Start);
        float duration = HudCueRules.ReadSeconds(text, 1.5f);
        if (age < -.5f || age >= duration)
            return;
        float left = duration - Mathf.Max(0f, age);
        if (self)
            // 刚被换进厨师手里又挣脱时，别让「你被抓着」盖住新的结果。
            NativeHud.Announce(text, urgent: !slip, duration: left, whenFree: true);
        else
            NativeHud.Notify(text, left);
    }
}
