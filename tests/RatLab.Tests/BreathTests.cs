using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class BreathTests
{
    private static readonly Breath.Chef Down = new(11, true, true, 4);
    private static readonly Breath.Chef Standing = new(11, false, true, 4);
    private static readonly Breath.Chef Second = new(12, true, true, 4);

    [Fact]
    public void OnlyProneCanMaintainBreathUntilTheDeadline()
    {
        var clock = new Breath();
        Assert.False(clock.Tick(0, [Standing]));
        Assert.True(clock.Tick(1, [Down]));
        Assert.Equal(0.5f, clock.Charge(11, 1.3));
        Assert.Equal(0f, clock.Charge(12, 1.3));
        Assert.False(clock.Tick(1.599, [Down]));
        Assert.Null(clock.HiddenActor);
        Assert.True(clock.Tick(1.6, [Down]));
        Assert.Equal(11ul, clock.HiddenActor);
        Assert.Equal(6.6, clock.HiddenUntil);
        Assert.False(clock.Tick(2, [Down]));
        Assert.False(clock.Tick(3, [Down]));
        Assert.False(clock.Tick(6.599, [Down]));
        Assert.True(clock.Tick(6.6, [Down]));
        Assert.Null(clock.HiddenActor);
        Assert.Equal(20f, clock.Remaining(6.6));
    }

    [Theory]
    [InlineData(true, 3f)]
    [InlineData(true, 1f)]
    [InlineData(false, 4f)]
    public void IneligibleStartRequiresANewProneTransition(bool emptyHands, float distance)
    {
        var clock = new Breath();
        Assert.False(clock.Tick(0, [new(11, true, emptyHands, distance)]));
        Assert.False(clock.Tick(1, [Down]));
        Assert.False(clock.Tick(2, [Standing]));
        Assert.True(clock.Tick(3, [new(11, true, true, 3.01f)]));
    }

    [Fact]
    public void InterruptedWindupCostsNothingAndCannotCarryPartialProgress()
    {
        var clock = new Breath();
        clock.Tick(0, [Down]);
        Assert.True(clock.Tick(0.5, [Standing]));
        Assert.Equal(0f, clock.Remaining(0.5));
        Assert.True(clock.Tick(1, [Down]));
        Assert.False(clock.Tick(1.1, [Down]));
        Assert.Null(clock.HiddenActor);
        Assert.True(clock.Break(1.2));
        Assert.Equal(0f, clock.Remaining(1.2));
    }

    [Fact]
    public void StandingHoldingEnteringCageRangeOrDespawnEndsBreath()
    {
        Breath.Chef[][] changes =
        [
            [Standing],
            [new(11, true, false, 4)],
            [new(11, true, true, 3)],
            [],
            [Second]
        ];
        foreach (var change in changes)
        {
            var clock = Started();
            Assert.True(clock.Tick(1, change));
            Assert.Null(clock.HiddenActor);
            Assert.Equal(0d, clock.HiddenUntil);
            Assert.Equal(20f, clock.Remaining(1));
            Assert.False(clock.Break(3));
            Assert.Equal(18f, clock.Remaining(3));
        }
    }

    [Fact]
    public void PotBreakAndCooldownAreSharedAndHoldingProneCannotAutoRepeat()
    {
        var clock = Started();
        Assert.True(clock.Break(2));
        Assert.False(clock.Tick(2.01, [Down, Second]));
        Assert.False(clock.Tick(22.01, [Down, Second]));
        Assert.Null(clock.HiddenActor);
        Assert.False(clock.Tick(23, [Down, new(12, false, true, 4)]));
        Assert.True(clock.Tick(24, [Down, Second]));
        Assert.True(clock.Tick(24.6, [Down, Second]));
        Assert.Equal(12ul, clock.HiddenActor);
    }

    [Fact]
    public void SimultaneousChefsShareOneSlotAndLateFramesDoNotExtendTheDeadline()
    {
        var clock = new Breath();
        clock.Tick(0, [Down, Second]);
        clock.Tick(0.6, [Second, Down]);
        Assert.Equal(11ul, clock.HiddenActor);
        Assert.True(clock.Tick(7.6, [Down, Second]));
        Assert.Equal(18f, clock.Remaining(7.6));
        Assert.False(clock.Tick(26, [Down, Second]));
        Assert.True(new Breath().Tick(26, [Down, Second]));
    }

    private static Breath Started()
    {
        var clock = new Breath();
        clock.Tick(0, [Down]);
        clock.Tick(0.6, [Down]);
        return clock;
    }
}
