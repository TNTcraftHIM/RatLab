using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class CloakTests
{
    [Theory]
    [InlineData(1, .699, 1)]
    [InlineData(1, .700, 2)]
    [InlineData(2, 3600, 2)]
    [InlineData(3, 1.049, 3)]
    [InlineData(3, 1.050, 0)]
    public void TheLastPacketRemainsUsableAcrossTheTransition(int phase, double age, int expected) =>
        Assert.Equal((CloakPhase)expected, CloakRules.AtTime((CloakPhase)phase, age));

    [Fact]
    public void AZeroTimeStartIsValidAndTransitionsCannotBeRestarted()
    {
        var cloak = new CloakRules();
        Assert.True(cloak.Toggle(0));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
        Assert.False(cloak.Toggle(.35));
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(.699));
        Assert.True(cloak.Tick(.7));
        Assert.Equal(CloakPhase.Hidden, cloak.Phase);
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(86400));
        Assert.Equal(CloakPhase.Hidden, cloak.Phase);

        Assert.True(cloak.Toggle(86401));
        Assert.Equal(CloakPhase.Leaving, cloak.Phase);
        Assert.False(cloak.Toggle(86402));
        Assert.Equal(86401, cloak.At);
        Assert.False(cloak.Tick(86402.049));
        Assert.True(cloak.Tick(86402.05));
        Assert.Equal(CloakPhase.None, cloak.Phase);
        Assert.Equal(0, cloak.At);
        Assert.False(cloak.Tick(86402.05));
        Assert.True(cloak.Toggle(86402.05));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
    }

    [Fact]
    public void LateLeavingFramesReleaseRestrictionsAtTheSameTimeAsTheHost()
    {
        Assert.False(CloakRules.Active(CloakPhase.None, 0));
        Assert.True(CloakRules.Active(CloakPhase.Entering, 0));
        Assert.True(CloakRules.Active(CloakPhase.Entering, 5));
        Assert.True(CloakRules.Active(CloakPhase.Hidden, 3600));
        Assert.True(CloakRules.Active(CloakPhase.Leaving, 1.049));
        Assert.False(CloakRules.Active(CloakPhase.Leaving, CloakRules.ExitSeconds));
        Assert.False(CloakRules.Active(CloakPhase.Leaving, 1.05));
    }

    [Fact]
    public void TwoBellsFadeOutAndThreeBellsFadeBackIn()
    {
        Assert.Equal(CloakRules.Beat * 2, CloakRules.EnterSeconds, 5);
        Assert.Equal(CloakRules.Beat * 3, CloakRules.ExitSeconds, 5);
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.None, 10));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Entering, -.1));
        Assert.Equal(.5f, CloakRules.Opacity(CloakPhase.Entering, .35), 5);
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Entering, 1));
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Hidden, 600));
        Assert.Equal(0f, CloakRules.Opacity(CloakPhase.Leaving, -.1));
        Assert.Equal(1f / 3, CloakRules.Opacity(CloakPhase.Leaving, .35), 5);
        Assert.Equal(2f / 3, CloakRules.Opacity(CloakPhase.Leaving, .7), 5);
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, 1.05));
        Assert.Equal(1f, CloakRules.Opacity(CloakPhase.Leaving, 2));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    [InlineData(86400)]
    public void InputBeforeTheNextUpdateCanToggleAtEachDeadlineButNeverEarlier(double start)
    {
        var cloak = new CloakRules();
        double hidden = start + CloakRules.EnterSeconds;
        double visible = hidden + CloakRules.ExitSeconds;
        Assert.True(cloak.Toggle(start));
        Assert.False(cloak.Toggle(hidden - .0001));
        Assert.True(cloak.Toggle(hidden));
        Assert.Equal(CloakPhase.Leaving, cloak.Phase);
        Assert.False(cloak.Toggle(visible - .0001));
        Assert.True(cloak.Toggle(visible));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
        Assert.Equal(visible, cloak.At);
        Assert.False(cloak.Toggle(visible));
    }

    [Fact]
    public void ReplacingTheRoundDiscardsTheOldTransition()
    {
        var cloak = new CloakRules();
        cloak.Toggle(5);
        cloak.Tick(7);
        cloak.Toggle(8);
        cloak = default;
        Assert.False(cloak.Tick(10));
        Assert.True(cloak.Toggle(10));
        Assert.Equal(CloakPhase.Entering, cloak.Phase);
        Assert.Equal(10, cloak.At);
    }
}
