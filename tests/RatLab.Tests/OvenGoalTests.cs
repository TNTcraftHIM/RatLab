using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class OvenGoalTests
{
    [Fact]
    public void OpeningADoorStopsCountingEvenBeforeTheTimerTurnsOff()
    {
        Assert.True(OvenGoal.Running(isOn: true, doorOpen: false));
        Assert.False(OvenGoal.Running(isOn: true, doorOpen: true));
        Assert.False(OvenGoal.Running(isOn: false, doorOpen: false));
        Assert.False(OvenGoal.Running(isOn: false, doorOpen: true));
    }

    [Fact]
    public void SeparateRunsDoNotAddUpAndOnlyChangesNeedBroadcasting()
    {
        var goal = new OvenGoal();
        Assert.Equal(OvenProgress.Off, goal.State);
        Assert.True(goal.Tick(true, false, false));
        Assert.Equal(OvenProgress.Idle, goal.State);
        Assert.False(goal.Tick(true, false, false));
        Assert.True(goal.Tick(true, true, false));
        Assert.Equal(OvenProgress.Kitchen, goal.State);
        Assert.True(goal.Tick(true, false, true));
        Assert.Equal(OvenProgress.Storage, goal.State);
        Assert.False(goal.Tick(true, false, true));
        Assert.True(goal.Tick(true, false, false));
        Assert.Equal(OvenProgress.Idle, goal.State);
    }

    [Fact]
    public void HiddenGoalIgnoresBothTimersAndResumesFromLiveState()
    {
        var goal = new OvenGoal();
        Assert.False(goal.Tick(false, true, true));
        Assert.True(goal.Tick(true, true, false));
        Assert.True(goal.Tick(false, true, true));
        Assert.Equal(OvenProgress.Off, goal.State);
        Assert.False(goal.Tick(false, false, false));
        Assert.True(goal.Tick(true, false, true));
        Assert.Equal(OvenProgress.Storage, goal.State);
    }

    [Fact]
    public void CompletionSurvivesStoppingAndTogglingUntilTheNextRound()
    {
        var goal = new OvenGoal();
        Assert.True(goal.Tick(true, true, true));
        Assert.Equal(OvenProgress.Done, goal.State);
        Assert.False(goal.Tick(true, false, false));
        Assert.True(goal.Tick(false, false, false));
        Assert.Equal(OvenProgress.Off, goal.State);
        Assert.True(goal.Tick(true, false, false));
        Assert.Equal(OvenProgress.Done, goal.State);
        Assert.False(goal.Tick(true, true, true));

        goal.Reset();
        Assert.Equal(OvenProgress.Off, goal.State);
        Assert.True(goal.Tick(true, false, false));
        Assert.Equal(OvenProgress.Idle, goal.State);
    }
}
