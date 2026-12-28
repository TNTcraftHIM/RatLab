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

    [Fact]
    public void BonusStatesKeepAllFiveOvenValuesAndAppendFourToiletValues()
    {
        Assert.Equal(new[]
        {
            OvenProgress.Off, OvenProgress.Idle, OvenProgress.Kitchen, OvenProgress.Storage,
            OvenProgress.Done, OvenProgress.Toilets, OvenProgress.Male, OvenProgress.Female, OvenProgress.ToiletsDone
        }, System.Enum.GetValues<OvenProgress>());
        Assert.Equal(typeof(int), System.Enum.GetUnderlyingType(typeof(OvenProgress)));
        Assert.Equal(8, (int)OvenProgress.ToiletsDone);
    }

    [Theory]
    [InlineData(true, 6, true, false)]
    [InlineData(true, 6, false, false)]
    [InlineData(false, 0, false, false)]
    [InlineData(false, 1, true, false)]
    [InlineData(false, 2, false, true)]
    public void AConflictOrInsufficientSupplySkipsTheDraw(bool conflict, int nearby, bool ovens, bool expected)
    {
        Assert.Equal(expected, ToiletGoal.Draw(conflict, nearby, ovens, _ => throw new System.InvalidOperationException()));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void BothPlayableGoalsShareOneDraw(int choice, bool toilets)
    {
        int calls = 0;
        Assert.Equal(toilets, ToiletGoal.Draw(false, 2, true, count =>
        {
            calls++;
            Assert.Equal(2, count);
            return choice;
        }));
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachSideConsumesOneDistinctPaperInEitherOrder(bool firstMale)
    {
        var goal = new ToiletGoal();
        int consumed = 0;
        bool Consume() => ++consumed > 0;

        Assert.Equal(OvenProgress.Toilets, goal.State);
        Assert.Equal(2, goal.Remaining);
        Assert.False(goal.TryDrop(firstMale, 0, () => false));
        Assert.Equal(OvenProgress.Toilets, goal.State);
        Assert.True(goal.TryDrop(firstMale, 0, Consume));
        Assert.Equal(firstMale ? OvenProgress.Male : OvenProgress.Female, goal.State);
        Assert.False(goal.Needs(firstMale));
        Assert.True(goal.Needs(!firstMale));
        Assert.False(goal.TryDrop(firstMale, 1, Consume));
        Assert.False(goal.TryDrop(!firstMale, 0, Consume));
        Assert.Equal(1, goal.Remaining);
        Assert.Equal(1, consumed);

        Assert.True(goal.TryDrop(!firstMale, 1, Consume));
        Assert.Equal(OvenProgress.ToiletsDone, goal.State);
        Assert.Equal(0, goal.Remaining);
        Assert.False(goal.TryDrop(true, 2, Consume));
        Assert.False(goal.TryDrop(false, 3, Consume));
        Assert.Equal(2, consumed);
    }
}
