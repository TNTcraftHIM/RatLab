using System.Collections.Generic;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class BreathTests
{
    private static readonly Breath.Chef Down = new(11, true, true);
    private static readonly Breath.Chef Standing = new(11, false, true);
    private static readonly Breath.Chef Blocked = new(11, true, false);
    private static readonly Breath.Chef Replacement = new(12, true, true);
    private readonly List<(ulong Actor, double Until)> _casts = new();

    private Breath NewClock() => new((actor, until) => _casts.Add((actor, until)));

    [Fact]
    public void OnlyProneCanMaintainBreathUntilTheDeadline()
    {
        var clock = NewClock();
        Assert.False(clock.Tick(0, Standing));
        Assert.True(clock.Tick(1, Down));
        Assert.Equal(0.5f, clock.Charge(1.3));
        Assert.False(clock.Tick(1.599, Down));
        Assert.Empty(_casts);
        Assert.True(clock.Tick(1.6, Down));
        Assert.Equal(0f, clock.Charge(1.6));
        Assert.Equal(6.6, clock.HiddenUntil);
        Assert.False(clock.Tick(2, Down));
        Assert.False(clock.Tick(6.599, Down));
        Assert.True(clock.Tick(6.6, Down));
        Assert.Equal(0d, clock.HiddenUntil);
        Assert.Equal(20f, clock.Remaining(6.6));
        Assert.Equal([(11ul, 6.6), (11ul, 0d)], _casts);
    }

    [Fact]
    public void IneligibleStartRequiresANewProneTransition()
    {
        var clock = NewClock();
        Assert.False(clock.Tick(0, Blocked));
        Assert.False(clock.Tick(1, Down));
        Assert.False(clock.Tick(2, Standing));
        Assert.True(clock.Tick(3, Down));
        Assert.Empty(_casts);
    }

    [Fact]
    public void InterruptedWindupCostsNothingAndCannotCarryPartialProgress()
    {
        var clock = NewClock();
        clock.Tick(0, Down);
        Assert.True(clock.Tick(0.5, Standing));
        Assert.Equal(0f, clock.Remaining(0.5));
        Assert.True(clock.Tick(1, Down));
        Assert.False(clock.Tick(1.1, Down));
        Assert.Equal(0d, clock.HiddenUntil);
        Assert.True(clock.Break(1.2));
        Assert.Equal(0f, clock.Remaining(1.2));
        Assert.False(clock.Tick(2, Down));
        Assert.Empty(_casts);
    }

    [Fact]
    public void StandingHoldingOrLosingTheBodyEndsBreath()
    {
        Breath.Chef[] changes = [Standing, Blocked, default, Replacement];
        foreach (var change in changes)
        {
            _casts.Clear();
            var clock = NewClock();
            clock.Tick(0, Down);
            clock.Tick(0.6, Down);
            Assert.True(clock.Tick(1, change));
            Assert.Equal(0d, clock.HiddenUntil);
            Assert.Equal(20f, clock.Remaining(1));
            Assert.False(clock.Break(3));
            Assert.Equal(18f, clock.Remaining(3));
            Assert.Equal([(11ul, 5.6), (11ul, 0d)], _casts);
        }
    }

    [Fact]
    public void UsingTheMainSkillStartsPersonalCooldownAndHoldingProneDoesNotRestart()
    {
        var clock = NewClock();
        clock.Tick(0, Down);
        clock.Tick(0.6, Down);
        Assert.True(clock.Break(2));
        Assert.Equal(20f, clock.Remaining(2));
        // 敲锅预警和标记期间，屏息冷却从出手时刻连续计算。
        Assert.Equal(19.5f, clock.Remaining(2 + Listen.Windup), 4);
        Assert.False(clock.Break(3));
        Assert.Equal(19f, clock.Remaining(3));
        Assert.Equal(18f, clock.Remaining(2 + Listen.Windup + Listen.MarkerSeconds), 4);
        Assert.Equal([(11ul, 5.6), (11ul, 0d)], _casts);
        Assert.False(clock.Tick(22, Down));
        Assert.False(clock.Tick(22.1, Standing));
        Assert.True(clock.Tick(22.2, Down));
    }

    [Fact]
    public void LateFramesDoNotExtendCooldownAndNewRoundsStartReady()
    {
        var clock = NewClock();
        clock.Tick(0, Down);
        clock.Tick(0.6, Down);
        Assert.True(clock.Tick(7.6, Down));
        Assert.Equal(18f, clock.Remaining(7.6));
        Assert.True(NewClock().Tick(7.6, Down));
    }

    [Fact]
    public void ReplacementMustChargeFromScratchAndKeepsTheOwnersCooldown()
    {
        var clock = NewClock();
        clock.Tick(0, Down);
        clock.Tick(0.5, Replacement);
        Assert.False(clock.Tick(0.6, Replacement));
        Assert.Empty(_casts);
        Assert.True(clock.Tick(1.1, Replacement));
        Assert.True(clock.Tick(2, Down));
        Assert.Equal([(12ul, 6.1), (12ul, 0d)], _casts);
        Assert.Equal(20f, clock.Remaining(2));
        Assert.False(clock.Tick(3, Standing));
        Assert.False(clock.Tick(4, Down));
        Assert.False(clock.Tick(22, Down));
    }
}
