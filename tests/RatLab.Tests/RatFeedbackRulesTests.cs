using System;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using RatLab.API;
using Xunit;

namespace RatLab.Tests;

[Collection("Network transport")]
public sealed class RatFeedbackRulesTests : IDisposable
{
    private static readonly TextTable ShamanText = new(typeof(RatFeedbackRulesTests), "shaman");
    private static readonly TextTable GliderText = new(typeof(RatFeedbackRulesTests), "glider");
    private static readonly TextTable TricksterText = new(typeof(RatFeedbackRulesTests), "trickster");
    private static readonly TextTable EventsText = new(typeof(RatFeedbackRulesTests), "events");
    private static readonly TextTable HudText = new(typeof(RatFeedbackRulesTests), "hud");
    private static readonly TextTable FighterText = new(typeof(RatFeedbackRulesTests), "fighter");

    public RatFeedbackRulesTests() => SokLoc.instance = new SokLoc { CurrentLanguage = "Chinese (Simplified)" };
    public void Dispose() => SokLoc.instance = null;

    [Fact]
    public void FrameWireSizeStaysUnchangedAt312Bytes()
    {
        Assert.Equal(312, Marshal.SizeOf<Frame>());
        Assert.Equal(3, Marshal.SizeOf<ThunderOutcome>());
    }

    [Fact]
    public void ShamanThunderOutcomeFormatsAllCasesInChineseAndEnglish()
    {
        string Describe(ThunderOutcome outcome) =>
            outcome.Describe(key => ShamanText[key], (key, count) => ShamanText.Format(key, count));

        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Assert.Equal("厨师空着手", Describe(new ThunderOutcome(false, false, 0, 0)));
        Assert.Equal("厨师松手了", Describe(new ThunderOutcome(true, false, 0, 0)));
        Assert.Equal("机器厨师松手了", Describe(new ThunderOutcome(false, true, 0, 0)));
        Assert.Equal("叫醒 1 只鼠", Describe(new ThunderOutcome(false, false, 1, 0)));
        Assert.Equal("叫醒 3 只鼠", Describe(new ThunderOutcome(false, false, 3, 0)));
        Assert.Equal("救下 1 只夹住的鼠", Describe(new ThunderOutcome(false, false, 0, 1)));
        Assert.Equal("救下 2 只夹住的鼠", Describe(new ThunderOutcome(false, false, 0, 2)));
        Assert.Equal("厨师松手了 · 机器厨师松手了 · 叫醒 2 只鼠 · 救下 1 只夹住的鼠",
            Describe(new ThunderOutcome(true, true, 2, 1)));

        SokLoc.instance.CurrentLanguage = "English";
        Assert.Equal("The chef's hands were empty.", Describe(new ThunderOutcome(false, false, 0, 0)));
        Assert.Equal("Chef dropped it", Describe(new ThunderOutcome(true, false, 0, 0)));
        Assert.Equal("Robot chef let go", Describe(new ThunderOutcome(false, true, 0, 0)));
        Assert.Equal("Woke 1 rat", Describe(new ThunderOutcome(false, false, 1, 0)));
        Assert.Equal("Woke 3 rats", Describe(new ThunderOutcome(false, false, 3, 0)));
        Assert.Equal("Freed 1 trapped rat", Describe(new ThunderOutcome(false, false, 0, 1)));
        Assert.Equal("Freed 2 trapped rats", Describe(new ThunderOutcome(false, false, 0, 2)));
        Assert.Equal("Chef dropped it · Robot chef let go · Woke 2 rats · Freed 1 trapped rat",
            Describe(new ThunderOutcome(true, true, 2, 1)));
    }

    [Fact]
    public void GliderOwnBarFallbackPrioritizesRealBlockReasons()
    {
        Assert.Equal("puppet.carried", HudCueRules.OwnBarFallbackKey(true, true, "blocked.hands-hint", "blocked.hands"));
        Assert.Equal("blocked.stunned", HudCueRules.OwnBarFallbackKey(false, true, null, "meter.caged"));
        Assert.Equal("blocked.hands-hint", HudCueRules.OwnBarFallbackKey(false, false, "blocked.hands-hint", "blocked.hands"));
        Assert.Equal("meter.caged", HudCueRules.OwnBarFallbackKey(false, false, null, "meter.caged"));
        Assert.Equal("blocked.unavailable", HudCueRules.OwnBarFallbackKey(false, false, null, "blocked.unavailable"));
        Assert.Null(HudCueRules.OwnBarFallbackKey(false, false, null, null));

        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Assert.Equal("落地后再滑翔或爬墙", GliderText["blocked.land"]);
        SokLoc.instance.CurrentLanguage = "English";
        Assert.Equal("Land before gliding or climbing again.", GliderText["blocked.land"]);
    }

    [Fact]
    public void FighterHintAndEscapeReadyAtCoverAllFreeStates()
    {
        Assert.Null(HudCueRules.FighterHintKey(active: true, burstCooling: true, escapeCooling: true));
        Assert.Equal("fighter.ready", HudCueRules.FighterHintKey(active: false, burstCooling: false, escapeCooling: false));
        Assert.Equal("fighter.escape-wait", HudCueRules.FighterHintKey(active: false, burstCooling: false, escapeCooling: true));
        Assert.Equal("fighter.escape-only", HudCueRules.FighterHintKey(active: false, burstCooling: true, escapeCooling: true));
        Assert.Equal("fighter.shared", HudCueRules.FighterHintKey(active: false, burstCooling: true, escapeCooling: false));

        var cooldowns = new Cooldowns();
        Assert.Equal(0d, cooldowns.EscapeReadyAt(7));
        Assert.True(cooldowns.TryEscape(7, now: 100d, cooldown: 45f, () => true));
        Assert.Equal(145d, cooldowns.EscapeReadyAt(7));
        Assert.Equal(45f, cooldowns.EscapeWait(7, 100d));
        Assert.Equal(20f, cooldowns.EscapeWait(7, 125d));

        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Assert.Contains("挣脱还要 12 秒", string.Format(System.Globalization.CultureInfo.InvariantCulture,
            FighterText["fighter.escape-wait"].Replace("{stamina}", "4"), 12));
        Assert.Equal("挣脱还要 12 秒", FighterText.Format("fighter.escape-only", 12));
        Assert.Equal("被挣脱了，1.5 秒不能动", HudText.Format("chef.stunned", 1.5f));
        Assert.Equal("这里放不下，换个宽敞的地方", TricksterText["trickster.no-room"]);
    }

    [Fact]
    public void MagicianSwappedKeyAndCenterBannerPriorityRespectDanger()
    {
        Assert.Equal("swap.other", HudCueRules.SwappedKey(spirit: false, held: false));
        Assert.Equal("swap.held", HudCueRules.SwappedKey(spirit: false, held: true));
        Assert.Equal("swap.body", HudCueRules.SwappedKey(spirit: true, held: false));
        Assert.Equal("swap.body-held", HudCueRules.SwappedKey(spirit: true, held: true));

        Assert.True(HudCueRules.CanShowBanner(incomingUrgent: true, now: 10f, currentUrgent: false, currentUntil: 12f));
        Assert.False(HudCueRules.CanShowBanner(incomingUrgent: false, now: 10f, currentUrgent: true, currentUntil: 12f));
        Assert.True(HudCueRules.CanShowBanner(incomingUrgent: false, now: 12f, currentUrgent: true, currentUntil: 12f));
        Assert.True(HudCueRules.CanShowBanner(incomingUrgent: false, now: 10f, currentUrgent: false, currentUntil: 12f));

        Assert.True(HudCueRules.ReadSeconds("这里放不下，换个宽敞的地方", 1.4f) >= 13f / 9f);
        Assert.True(HudCueRules.ReadSeconds("Not enough room here. Try a wider spot.", 1.4f) >= 39f / 20f);
        Assert.True(HudCueRules.ReadSeconds("Hi", 0.5f) >= 5f / 6f);

        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        Assert.Contains("你被抓着", EventsText.Format("swap.held", "队友"));
        Assert.Contains("你被抓着", EventsText.Format("swap.body-held", "队友"));
        SokLoc.instance.CurrentLanguage = "English";
        Assert.Contains("caught", EventsText.Format("swap.held", "a teammate"));
    }

    [Fact]
    public void WildcardWarnsOnceAtThreeSecondsAndAnnouncesOncePerRotation()
    {
        var state = default(WildcardCueState);

        // 首帧不报新技能。
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 30d, serverTime: 0d, ref state));
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 30d, serverTime: 26.9d, ref state));

        // 换招前 3 秒响一次，不重复。
        Assert.Equal((true, false), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 30d, serverTime: 27d, ref state));
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 30d, serverTime: 28d, ref state));
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 30d, serverTime: 29.9d, ref state));

        // 换招帧尚未抵达时，超时不误报。
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 30d, serverTime: 30.1d, ref state));

        // 换招完成报一次，后续同帧不刷屏。
        Assert.Equal((false, true), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 60d, serverTime: 30.1d, ref state));
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 60d, serverTime: 30.5d, ref state));

        // 下一轮 3 秒再响一次。
        Assert.Equal((true, false), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 60d, serverTime: 57d, ref state));
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 10, active: true, rotationAt: 60d, serverTime: 58d, ref state));

        // 死亡或变内鬼（active = false）时不响也不报。
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 10, active: false, rotationAt: 90d, serverTime: 87d, ref state));

        // 换局清零，新局首帧不误报。
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 11, active: true, rotationAt: 40d, serverTime: 10d, ref state));
        Assert.Equal((false, false), HudCueRules.ObserveWildcard(epoch: 0, active: false, rotationAt: 0d, serverTime: 10d, ref state));
    }
}
