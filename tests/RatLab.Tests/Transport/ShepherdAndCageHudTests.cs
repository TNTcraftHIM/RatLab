using System;
using RatLab.Advanced;
using RatLab.API;
using Xunit;

namespace RatLab.Tests.Transport;

[Collection("Network transport")]
public sealed class ShepherdAndCageHudTests : IDisposable
{
    public ShepherdAndCageHudTests() =>
        SokLoc.instance = new SokLoc { CurrentLanguage = "Chinese (Simplified)" };

    public void Dispose() => SokLoc.instance = null;

    [Fact]
    public void NearestReportUsesTheSameThreeDimensionalFloatDistanceAndActorOrderAsTheJump()
    {
        Assert.Equal(-1, HudCueRules.SelectNearestReportIndex(null));
        Assert.Equal(-1, HudCueRules.SelectNearestReportIndex(Array.Empty<(float, float, float, ulong)>()));
        Assert.Equal(0, HudCueRules.SelectNearestReportIndex(new[] { (3f, 0f, 4f, 42UL) }));
        Assert.Equal(1, HudCueRules.SelectNearestReportIndex(new[]
        {
            (1f, 10f, 0f, 1UL),
            (3f, 0f, 4f, 99UL)
        }));
        Assert.Equal(2, HudCueRules.SelectNearestReportIndex(new[]
        {
            (3f, 0f, 4f, 30UL),
            (5f, 0f, 0f, 20UL),
            (0f, 4f, 3f, 10UL)
        }));
        // Unity rounds both squared distances to 1f. Double precision would choose the first marker.
        Assert.Equal(1, HudCueRules.SelectNearestReportIndex(new[]
        {
            (1f, 0f, 0f, 1UL),
            (1f, .0001f, 0f, 0UL)
        }));
        Assert.Equal(-1, HudCueRules.SelectNearestReportIndex(new[]
        {
            (float.NaN, 0f, 0f, 1UL),
            (0f, float.PositiveInfinity, 0f, 2UL)
        }));
    }

    [Theory]
    [InlineData(3f, 1f)]
    [InlineData(10f, 4.7f)]
    [InlineData(10f, 10f)]
    public void OldVisibleReportsDoNotBelongToTheNewJump(float markerSeconds, float jumpSeconds)
    {
        const double start = 12345.6789;
        double marker = start + markerSeconds, jump = start + jumpSeconds;
        Assert.True(HudCueRules.SameReportWindow(marker, jump, markerSeconds, jumpSeconds));
        Assert.False(HudCueRules.SameReportWindow(marker, jump + .05, markerSeconds, jumpSeconds));
        Assert.False(HudCueRules.SameReportWindow(marker, 0, markerSeconds, jumpSeconds));
    }

    [Theory]
    [InlineData(true, false, true, true, "ready", false)]
    [InlineData(true, false, true, false, "blocked", true)]
    [InlineData(true, true, true, true, "hands", false)]
    [InlineData(false, true, true, true, "hands", false)]
    [InlineData(false, false, true, true, "busy", true)]
    [InlineData(false, false, false, true, "unbound", true)]
    [InlineData(true, false, false, true, "unbound", true)]
    [InlineData(true, true, false, true, "unbound", true)]
    [InlineData(false, true, false, true, "unbound", true)]
    public void CalloutOnlyOffersAnAvailableAction(bool canJump, bool holding, bool bound, bool landing,
        string state, bool urgent) =>
        Assert.Equal(("shepherd.callout-" + state, urgent), HudCueRules.ShepherdCalloutKey(canJump, holding, bound, landing));

    [Fact]
    public void DeathAndTaskOnlyRoundsSuppressTheCageCueButAnActiveMediumKeepsIt()
    {
        var frame = new Frame { Phase = Phase.Match, Job = Job.Medium, CageMultiplier = 4 };
        Assert.Equal(4, HudCueRules.CageMultiplier(frame, true));
        Assert.Equal(4, HudCueRules.CageMultiplier(frame with { Job = Job.None }, true));
        Assert.Equal(0, HudCueRules.CageMultiplier(frame, false));
        Assert.Equal(0, HudCueRules.CageMultiplier(frame with { Phase = Phase.Tasks }, true));
        Assert.Equal(0, HudCueRules.CageMultiplier(frame with { Phase = Phase.Off }, true));
        foreach (var job in new[] { Job.Ghost, Job.Chef })
            Assert.Equal(0, HudCueRules.CageMultiplier(frame with { Job = job }, true));
    }

    [Fact]
    public void TheMoleSeesTheSameThreeCageHungerTiersAsOtherRats()
    {
        var mole = new Frame { Phase = Phase.Match, Job = Job.Mole, MoleOwnerPlusOne = 1 };
        for (int raw = 0; raw <= byte.MaxValue; raw++)
        {
            mole.CageMultiplier = (byte)raw;
            Assert.Equal(raw is 2 or 4 or 6 ? raw : 0, HudCueRules.CageMultiplier(mole, true));
            Assert.Equal(0, HudCueRules.CageMultiplier(mole, false));
        }
    }

    [Fact]
    public void HudUsesTheCurrentBindingAndLanguageForEachPromptAndCageTier()
    {
        var hud = new TextTable(typeof(ShepherdAndCageHudTests), "hud");
        var shepherd = new TextTable(typeof(ShepherdAndCageHudTests), "shepherd");
        var mole = new TextTable(typeof(ShepherdAndCageHudTests), "mole");
        Assert.False(shepherd.Contains("shepherd.food"));
        Assert.False(shepherd.Contains("shepherd.jump"));
        Assert.False(shepherd.Contains("shepherd.nearest"));
        Assert.False(mole.Contains("mole.mark"));
        foreach (bool chinese in new[] { true, false })
        {
            SokLoc.instance.CurrentLanguage = chinese ? "Chinese (Simplified)" : "English";
            string seconds = chinese ? "2.5 秒" : "2.5s";
            string ready = hud.Format("shepherd.callout-ready", "RT");
            Assert.Equal(chinese ? "按 RT 传送" : "Press RT to teleport", ready);
            Assert.Equal(chinese ? "剩 2.5 秒" : "2.5s left", hud.Format("meter.remaining", 2.5f));
            Assert.Equal(chinese ? "报了 3 只" : "Pinged 3", mole.Format("mole.reported", 3));
            Assert.Equal(chinese ? "已报出你的位置" : "Pinged your location.", mole["mole.empty"]);
            Assert.Contains("50%", mole["mole.hungry"]);
            foreach (string suffix in new[] { "jump-hands", "jump-busy" })
                Assert.Contains(seconds, shepherd.Format("shepherd." + suffix, 2.5f));
            Assert.Equal(chinese ? "碰运气钻缝" : "Try your luck squeezing out", hud["cage.slip"]);
            Assert.Equal(chinese ? "正在钻缝……（第 12 次）" : "Squeezing through... (try 12)", hud.Format("cage.slipping", 12));
            foreach (int rate in new[] { 2, 4, 6 })
                Assert.Contains("×" + rate, hud.Format("cage.hunger", rate));
        }
    }
}
