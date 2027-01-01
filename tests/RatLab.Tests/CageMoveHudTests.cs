using System;
using RatLab.Advanced;
using RatLab.API;
using Xunit;

namespace RatLab.Tests;

[Collection("Network transport")]
public sealed class CageMoveHudTests : IDisposable
{
    public CageMoveHudTests() =>
        SokLoc.instance = new SokLoc { CurrentLanguage = "Chinese (Simplified)" };

    public void Dispose() => SokLoc.instance = null;

    [Fact]
    public void MoveCageBarIsHiddenWhenDisabledOrOutsideChefPlay()
    {
        Assert.False(HudCueRules.CageMoveBar(playing: true, chef: true, moveWait: -1f, age: 0f,
            cooldown: 60f, holding: false, cloaked: false).Visible);
        Assert.False(HudCueRules.CageMoveBar(playing: false, chef: true, moveWait: 0f, age: 0f,
            cooldown: 60f, holding: false, cloaked: false).Visible);
        Assert.False(HudCueRules.CageMoveBar(playing: true, chef: false, moveWait: 0f, age: 0f,
            cooldown: 60f, holding: false, cloaked: false).Visible);
    }

    [Fact]
    public void MoveCageBarShowsReadyWhenEmptyHandedAndKeyBound()
    {
        var ready = HudCueRules.CageMoveBar(playing: true, chef: true, moveWait: 0f, age: 0f,
            cooldown: 60f, holding: false, cloaked: false, keyBound: true);
        Assert.True(ready.Visible);
        Assert.True(ready.Ready);
        Assert.Equal(1f, ready.Fill);
        Assert.Equal("cage.ready", ready.StatusKey);
        Assert.Equal(0, ready.CooldownSeconds);

        var unbound = HudCueRules.CageMoveBar(playing: true, chef: true, moveWait: 0f, age: 0f,
            cooldown: 60f, holding: false, cloaked: false, keyBound: false);
        Assert.True(unbound.Visible);
        Assert.False(unbound.Ready);
        Assert.Equal(0f, unbound.Fill);
        Assert.Equal("cage.ready", unbound.StatusKey);
    }

    [Theory]
    [InlineData(60f, 0f, 60f, 0f, 60)]
    [InlineData(42f, 0.25f, 60f, 18.25f / 60f, 42)]
    [InlineData(15f, 0f, 30f, 0.5f, 15)]
    [InlineData(0.2f, 0f, 60f, 59.8f / 60f, 1)]
    public void MoveCageBarFillsGraduallyWhileCoolingDownAndTakesPrecedenceOverHandsAndCloak(
        float moveWait, float age, float cooldown, float expectedFill, int expectedSeconds)
    {
        foreach (bool holding in new[] { false, true })
            foreach (bool cloaked in new[] { false, true })
            {
                var state = HudCueRules.CageMoveBar(playing: true, chef: true, moveWait, age,
                    cooldown, holding, cloaked);
                Assert.True(state.Visible);
                Assert.False(state.Ready);
                Assert.Equal(expectedFill, state.Fill, 4);
                Assert.Equal("meter.cooldown", state.StatusKey);
                Assert.Equal(expectedSeconds, state.CooldownSeconds);
            }
    }

    [Theory]
    [InlineData(0.25f)]
    [InlineData(0.3f)]
    public void MoveCageBarTransitionsToReadyOnceAgeReachesMoveWait(float age)
    {
        var ready = HudCueRules.CageMoveBar(playing: true, chef: true, moveWait: 0.25f, age,
            cooldown: 60f, holding: false, cloaked: false);
        Assert.True(ready.Visible);
        Assert.True(ready.Ready);
        Assert.Equal(1f, ready.Fill);
        Assert.Equal("cage.ready", ready.StatusKey);
        Assert.Equal(0, ready.CooldownSeconds);
    }

    [Fact]
    public void MoveCageBarShowsHandsFullOrUnavailableWhenNotCoolingDown()
    {
        var holding = HudCueRules.CageMoveBar(playing: true, chef: true, moveWait: 0f, age: 0f,
            cooldown: 60f, holding: true, cloaked: false);
        Assert.True(holding.Visible);
        Assert.False(holding.Ready);
        Assert.Equal(0f, holding.Fill);
        Assert.Equal("blocked.hands", holding.StatusKey);
        Assert.Equal(0, holding.CooldownSeconds);

        var cloaked = HudCueRules.CageMoveBar(playing: true, chef: true, moveWait: 0f, age: 0f,
            cooldown: 60f, holding: true, cloaked: true);
        Assert.True(cloaked.Visible);
        Assert.False(cloaked.Ready);
        Assert.Equal(0f, cloaked.Fill);
        Assert.Equal("blocked.unavailable", cloaked.StatusKey);
    }

    [Fact]
    public void HudAndSettingsDropRetiredBreathAndDuplicateCageHintKeysAndLocalizeMoveCageBar()
    {
        var hud = new TextTable(typeof(CageMoveHudTests), "hud");
        var settings = new TextTable(typeof(CageMoveHudTests), "settings");

        foreach (string retired in new[]
        {
            "breath.name", "breath.cloaked", "breath.decoy", "breath.charging", "breath.ready",
            "chef.breath", "chef.breath-empty", "cage.cooldown", "cage.hands"
        })
            Assert.False(hud.Contains(retired), $"Retired HUD key still present: {retired}");

        foreach (string retired in new[] { "host.breath", "chef.breath", "skill.breath", "skill.breath-cd" })
            Assert.False(settings.Contains(retired), $"Retired settings key still present: {retired}");

        foreach (bool chinese in new[] { true, false })
        {
            SokLoc.instance.CurrentLanguage = chinese ? "Chinese (Simplified)" : "English";
            Assert.Equal(chinese ? "搬笼子" : "Move cage", hud["cage.name"]);
            Assert.Equal(chinese ? "长按空笼" : "Hold on empty cage", hud["cage.ready"]);
            Assert.Equal(chinese ? "冷却 42 秒" : "Cooldown 42s", hud.Format("meter.cooldown", 42));
            Assert.Equal(chinese ? "需要空手" : "Hands full", hud["blocked.hands"]);
            foreach (string kept in new[] { "cage.occupied", "cage.open", "cage.busy", "cage.closer", "cage.no-site" })
                Assert.True(hud.Contains(kept) && hud[kept] != kept && hud[kept].Length > 0);
        }
    }
}
