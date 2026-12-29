using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class CloakTests
{
    [Theory]
    [InlineData(1, 1.4999, 1)]
    [InlineData(1, 1.5, 2)]
    [InlineData(1, 1.5001, 2)]
    [InlineData(2, 3600, 2)]
    [InlineData(3, 1.4999, 3)]
    [InlineData(3, 1.5, 0)]
    [InlineData(3, 1.5001, 0)]
    public void TheLastPacketRemainsUsableAcrossTheTransition(int phase, double age, int expected) =>
        Assert.Equal((CloakPhase)expected, CloakRules.AtTime((CloakPhase)phase, age));

    [Fact]
    public void AZeroTimeStartIsValidAndTransitionsCannotBeRestarted()
    {
        var cloak = new CloakRules();
        Assert.True(cloak.Toggle(0));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
        Assert.False(cloak.Toggle(.6));
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(1.4999));
        Assert.True(cloak.Tick(1.5));
        Assert.Equal(CloakPhase.Hidden, cloak.Phase);
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(86400));
        Assert.Equal(CloakPhase.Hidden, cloak.Phase);

        Assert.True(cloak.Toggle(86401));
        Assert.Equal(CloakPhase.Leaving, cloak.Phase);
        Assert.False(cloak.Toggle(86402));
        Assert.Equal(86401, cloak.At);
        Assert.False(cloak.Tick(86402.4999));
        Assert.Equal(0f, cloak.Remaining(86402.4999));
        Assert.False(cloak.Bursting(86402.4999));
        Assert.Equal(8f, cloak.Remaining(86402.5), 5);
        Assert.True(cloak.Bursting(86402.5));
        Assert.True(cloak.Tick(86402.5));
        Assert.Equal(CloakPhase.None, cloak.Phase);
        Assert.Equal(86401, cloak.At);
        Assert.False(cloak.Tick(86402.5));
        Assert.Equal(8f, cloak.Remaining(86402.5), 5);
        Assert.False(cloak.Toggle(86402.5));
        Assert.True(cloak.Bursting(86403.4999));
        Assert.False(cloak.Bursting(86403.5));
        Assert.True(cloak.Tick(86403.5));
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(86403.5));
        Assert.Equal(7f, cloak.Remaining(86403.5));
        Assert.False(cloak.Toggle(86410.4999));
        Assert.Equal(0f, cloak.Remaining(86410.5));
        Assert.True(cloak.Toggle(86410.5));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
    }

    [Fact]
    public void LateLeavingFramesReleaseRestrictionsAtTheSameTimeAsTheHost()
    {
        Assert.False(CloakRules.Active(CloakPhase.None, 0));
        Assert.True(CloakRules.Active(CloakPhase.Entering, 0));
        Assert.True(CloakRules.Active(CloakPhase.Entering, 5));
        Assert.True(CloakRules.Active(CloakPhase.Hidden, 3600));
        Assert.True(CloakRules.Active(CloakPhase.Leaving, 1.4999));
        Assert.False(CloakRules.Active(CloakPhase.Leaving, CloakRules.ExitSeconds));
        Assert.False(CloakRules.Active(CloakPhase.Leaving, 1.5));
    }

    private static Frame ChefFrame(CloakPhase phase) => new()
    {
        Phase = Phase.Match,
        Job = Job.Chef,
        Style = ChefStyle.Cloak,
        Cloak = phase,
        CloakAt = 10
    };

    private static float Speed(CloakPhase phase, double elapsed) =>
        CloakRules.SpeedPercent(ChefFrame(phase), 10 + elapsed);

    [Fact]
    public void EntryPreservesNormalMovementUntilTheChefDisappears()
    {
        Assert.Equal(0f, Speed(CloakPhase.Entering, 0));
        Assert.Equal(0f, Speed(CloakPhase.Entering, 1.4999));
        Assert.Equal(30f, Speed(CloakPhase.Entering, 1.5));
        Assert.Equal(30f, Speed(CloakPhase.Hidden, 3600));
    }

    [Theory]
    [InlineData(0, 30f)]
    [InlineData(.225, -17.5f)]
    [InlineData(.45, -65f)]
    [InlineData(1.35, -65f)]
    [InlineData(1.425, -32.5f)]
    [InlineData(1.5, 0f)]
    public void RevealingSlowsAndThenRestoresNormalMovement(double elapsed, float expected) =>
        Assert.Equal(expected, Speed(CloakPhase.Leaving, elapsed), 5);

    [Theory]
    [InlineData(0, 0f)]
    [InlineData(.15, 25f)]
    [InlineData(.3, 50f)]
    [InlineData(.85, 50f)]
    [InlineData(.925, 25f)]
    [InlineData(1, 0f)]
    [InlineData(10, 0f)]
    public void LateAndCurrentFramesGiveTheSameBurstWithoutBlockingInteraction(double visible, float expected)
    {
        double elapsed = 1.5 + visible;
        Assert.False(CloakRules.Active(CloakPhase.Leaving, elapsed));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, elapsed));
        Assert.Equal(expected, Speed(CloakPhase.Leaving, elapsed), 5);
        Assert.Equal(expected, Speed(CloakPhase.None, elapsed), 5);
    }

    [Fact]
    public void AZeroBodyIdCanBurstButAnEmptyOrUnrelatedFrameCannot()
    {
        var state = ChefFrame(CloakPhase.None);
        Assert.Equal(50f, CloakRules.SpeedPercent(state, 12));
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 11));
        state.CloakAt = 0;
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 2));
        state.CloakAt = 10;
        state.Actor = 1;
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 12));
        state.CloakActor = 1;
        state.Style = ChefStyle.Shepherd;
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 12));
        state.Style = ChefStyle.Cloak;
        state.Job = Job.Scout;
        Assert.Equal(0f, CloakRules.SpeedPercent(state, 12));
    }

    [Fact]
    public void TwoChimesFadeOutAndThreeFadeBackIn()
    {
        Assert.Equal(1.5, CloakRules.EnterSeconds);
        Assert.Equal(1.5, CloakRules.ExitSeconds);
        Assert.Equal(8, CloakRules.Cooldown);
        AssertChimes(CloakPhase.Entering, 2, .75);
        AssertChimes(CloakPhase.Leaving, 3, .5);
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.None, 10));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Entering, -.1));
        Assert.Equal(.5f, CloakRules.Opacity(CloakPhase.Entering, .75), 5);
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Entering, 1.5), 5);
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Entering, CloakRules.EnterSeconds));
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Hidden, 600));
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Leaving, -.1));
        Assert.Equal(1f / 3, CloakRules.Opacity(CloakPhase.Leaving, .5), 5);
        Assert.Equal(2f / 3, CloakRules.Opacity(CloakPhase.Leaving, 1), 5);
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, 1.5));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, 2));
    }

    private static void AssertChimes(CloakPhase phase, int count, double interval)
    {
        int played = 0;
        for (int beat = 0; beat < count; beat++)
        {
            double at = beat * interval;
            Assert.False(CloakRules.TakeBeat(phase, at - .0001, ref played));
            Assert.True(CloakRules.TakeBeat(phase, at, ref played));
            Assert.Equal(beat + 1, played);
            Assert.False(CloakRules.TakeBeat(phase, at, ref played));
        }
        Assert.False(CloakRules.TakeBeat(phase, count * interval, ref played));
        played = 0;
        Assert.True(CloakRules.TakeBeat(phase, (count - .5) * interval, ref played));
        Assert.Equal(count, played);
        Assert.False(CloakRules.TakeBeat(phase, interval, ref played));
    }

    [Theory]
    [InlineData(4, 50, 90, 95, 100)]
    [InlineData(40, 6, 0, 0, 0)]
    [InlineData(17, 23, 7, 55, 20)]
    public void BothTransitionsFollowTheHostClock(byte enter, byte exit, byte cooldown, byte slow, byte speed)
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.CloakEnterTenths = enter;
            Tuning.Current.CloakExitTenths = exit;
            Tuning.Current.CloakCd = cooldown;
            Tuning.Current.CloakSlow = slow;
            Tuning.Current.CloakSpeed = speed;

            AssertChimes(CloakPhase.Entering, 2, enter / 20d);
            AssertChimes(CloakPhase.Leaving, 3, exit / 30d);
            Assert.Equal(0f, Speed(CloakPhase.Entering, enter / 20d));
            Assert.Equal((float)speed, Speed(CloakPhase.Hidden, 0));
            Assert.Equal((float)speed, Speed(CloakPhase.Leaving, 0));
            Assert.Equal((float)-slow, Speed(CloakPhase.Leaving, exit / 20d));
            Assert.Equal(50f, Speed(CloakPhase.Leaving, exit / 10d + .5));
            Assert.Equal(.5f, CloakRules.Opacity(CloakPhase.Entering, enter / 20d), 5);
            Assert.Equal(.5f, CloakRules.Opacity(CloakPhase.Leaving, exit / 20d), 5);

            var cloak = new CloakRules();
            double hidden = 1 + enter / 10d;
            double visible = hidden + exit / 10d;
            Assert.True(cloak.Toggle(1));
            Assert.False(cloak.Toggle(hidden - .0001));
            Assert.True(cloak.Toggle(hidden));
            Assert.True(CloakRules.Active(cloak.Phase, visible - .0001 - cloak.At));
            Assert.False(cloak.Toggle(visible - .0001));
            Assert.False(CloakRules.Active(cloak.Phase, visible - cloak.At));
            Assert.Equal(1f, CloakRules.Opacity(cloak.Phase, visible - cloak.At));
            Assert.Equal((float)cooldown, cloak.Remaining(visible), 5);
            Assert.False(cloak.Toggle(visible + cooldown - .0001));
            Assert.True(cloak.Toggle(visible + cooldown));
            Assert.Equal(CloakPhase.Entering, cloak.Phase);
            Assert.False(cloak.Bursting(visible + cooldown + .5));
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    [InlineData(86400)]
    public void InputBeforeTheNextUpdateRespectsVisibilityAndRecoveryDeadlines(double start)
    {
        var cloak = new CloakRules();
        double hidden = start + 1.5;
        double visible = hidden + 1.5;
        double ready = visible + 8;
        Assert.True(cloak.Toggle(start));
        Assert.False(cloak.Toggle(hidden - .0001));
        Assert.True(cloak.Toggle(hidden));
        Assert.Equal(CloakPhase.Leaving, cloak.Phase);
        Assert.False(cloak.Toggle(visible - .0001));
        Assert.False(cloak.Toggle(visible));
        Assert.Equal(CloakPhase.None, cloak.Phase);
        Assert.Equal(8f, cloak.Remaining(visible), 5);
        Assert.False(cloak.Toggle(ready - .0001));
        Assert.True(cloak.Toggle(ready));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
        Assert.Equal(ready, cloak.At);
        Assert.False(cloak.Toggle(ready));
    }

    [Fact]
    public void ADelayedTickDoesNotExtendRecovery()
    {
        var cloak = new CloakRules();
        Assert.True(cloak.Toggle(0));
        Assert.True(cloak.Toggle(1.5));
        Assert.True(cloak.Tick(6));
        Assert.False(cloak.Bursting(6));
        Assert.Equal(0, cloak.At);
        Assert.Equal(5f, cloak.Remaining(6), 5);
        Assert.False(cloak.Toggle(10.9999));
        Assert.True(cloak.Toggle(11));
    }

    [Fact]
    public void ReplacingTheRoundDiscardsTheOldTransition()
    {
        var cloak = new CloakRules();
        cloak.Toggle(5);
        cloak.Tick(7);
        cloak.Toggle(8);
        Assert.True(cloak.Tick(10));
        Assert.True(cloak.Remaining(10) > 0);
        cloak = default;
        Assert.Equal(0f, cloak.Remaining(10));
        Assert.False(cloak.Tick(10));
        Assert.True(cloak.Toggle(10));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
        Assert.Equal(10, cloak.At);
    }
}
