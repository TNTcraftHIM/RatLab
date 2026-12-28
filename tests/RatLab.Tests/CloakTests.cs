using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class CloakTests
{
    [Theory]
    [InlineData(1, 1.1999, 1)]
    [InlineData(1, 1.2, 2)]
    [InlineData(1, 1.2001, 2)]
    [InlineData(2, 3600, 2)]
    [InlineData(3, 1.7999, 3)]
    [InlineData(3, 1.8, 0)]
    [InlineData(3, 1.8001, 0)]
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
        Assert.False(cloak.Tick(1.1999));
        Assert.True(cloak.Tick(1.2));
        Assert.Equal(CloakPhase.Hidden, cloak.Phase);
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(86400));
        Assert.Equal(CloakPhase.Hidden, cloak.Phase);

        Assert.True(cloak.Toggle(86401));
        Assert.Equal(CloakPhase.Leaving, cloak.Phase);
        Assert.False(cloak.Toggle(86402));
        Assert.Equal(86401, cloak.At);
        Assert.False(cloak.Tick(86402.7999));
        Assert.Equal(0f, cloak.Remaining(86402.7999));
        Assert.True(cloak.Tick(86402.8));
        Assert.Equal(CloakPhase.None, cloak.Phase);
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(86402.8));
        Assert.Equal(8f, cloak.Remaining(86402.8), 5);
        Assert.False(cloak.Toggle(86402.8));
        Assert.False(cloak.Toggle(86410.7999));
        Assert.Equal(0f, cloak.Remaining(86410.8));
        Assert.True(cloak.Toggle(86410.8));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
    }

    [Fact]
    public void LateLeavingFramesReleaseRestrictionsAtTheSameTimeAsTheHost()
    {
        Assert.False(CloakRules.Active(CloakPhase.None, 0));
        Assert.True(CloakRules.Active(CloakPhase.Entering, 0));
        Assert.True(CloakRules.Active(CloakPhase.Entering, 5));
        Assert.True(CloakRules.Active(CloakPhase.Hidden, 3600));
        Assert.True(CloakRules.Active(CloakPhase.Leaving, 1.7999));
        Assert.False(CloakRules.Active(CloakPhase.Leaving, CloakRules.ExitSeconds));
        Assert.False(CloakRules.Active(CloakPhase.Leaving, 1.8));
    }

    [Fact]
    public void TwoHeavyStepsFadeOutAndThreeFadeBackIn()
    {
        Assert.Equal(.6f, CloakRules.Beat);
        Assert.Equal(1.2f, CloakRules.EnterSeconds);
        Assert.Equal(1.8f, CloakRules.ExitSeconds);
        Assert.Equal(8, CloakRules.Cooldown);
        Assert.Equal(CloakRules.Beat * 2, CloakRules.EnterSeconds, 5);
        Assert.Equal(CloakRules.Beat * 3, CloakRules.ExitSeconds, 5);
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.None, 10));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Entering, -.1));
        Assert.Equal(.5f, CloakRules.Opacity(CloakPhase.Entering, .6), 5);
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Entering, 1.2), 5);
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Entering, CloakRules.EnterSeconds));
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Hidden, 600));
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Leaving, -.1));
        Assert.Equal(1f / 3, CloakRules.Opacity(CloakPhase.Leaving, .6), 5);
        Assert.Equal(2f / 3, CloakRules.Opacity(CloakPhase.Leaving, 1.2), 5);
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, 1.8));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, 2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    [InlineData(86400)]
    public void InputBeforeTheNextUpdateRespectsVisibilityAndRecoveryDeadlines(double start)
    {
        var cloak = new CloakRules();
        double hidden = start + 1.2;
        double visible = hidden + 1.8;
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
        Assert.True(cloak.Toggle(1.2));
        Assert.True(cloak.Tick(6));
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
