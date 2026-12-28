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
    public void PracticeSummaryKeepsItsOriginalStateCodes()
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
    [InlineData(true, 8, true, false)]
    [InlineData(true, 9, false, false)]
    [InlineData(false, 0, false, false)]
    [InlineData(false, 1, true, false)]
    [InlineData(false, 2, false, false)]
    [InlineData(false, 7, true, false)]
    [InlineData(false, 8, false, true)]
    [InlineData(false, 9, false, true)]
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
        Assert.Equal(toilets, ToiletGoal.Draw(false, 8, true, count =>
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
    public void EachSideNeedsFourDistinctPapersAndOnlyCommittedDropsCount(bool firstMale)
    {
        var goal = new ToiletGoal();
        int consumed = 0;
        bool Consume() => ++consumed > 0;

        Assert.Equal(OvenProgress.Toilets, goal.State);
        Assert.Equal(8, goal.Remaining);
        Assert.Equal(1, goal.Status);
        Assert.False(goal.TryDrop(firstMale, 0, () => false));
        Assert.Equal(1, goal.Status);
        Assert.False(goal.Delivered(0));
        for (int count = 1; count <= 4; count++)
        {
            ulong paper = (ulong)(count - 1);
            Assert.True(goal.TryDrop(firstMale, paper, Consume));
            Assert.True(goal.Delivered(paper));
            Assert.False(goal.TryDrop(firstMale, paper, Consume));
            Assert.False(goal.TryDrop(!firstMale, paper, Consume));
            Assert.Equal(count, consumed);
            Assert.Equal(8 - count, goal.Remaining);
            Assert.Equal(firstMale ? count : 0, goal.MaleCount);
            Assert.Equal(firstMale ? 0 : count, goal.FemaleCount);
            Assert.Equal(1 + count * (firstMale ? 1 : 5), goal.Status);
            Assert.Equal(count < 4, goal.Needs(firstMale));
            if (count < 4)
                Assert.Equal(OvenProgress.Toilets, goal.State);
        }
        Assert.Equal(firstMale ? OvenProgress.Male : OvenProgress.Female, goal.State);
        Assert.False(goal.Needs(firstMale));
        Assert.True(goal.Needs(!firstMale));
        Assert.False(goal.TryDrop(firstMale, 4, Consume));
        Assert.False(goal.Delivered(4));
        Assert.Equal(4, consumed);
        for (ulong paper = 4; paper < 7; paper++)
            Assert.True(goal.TryDrop(!firstMale, paper, Consume));
        Assert.False(goal.TryDrop(!firstMale, 0, Consume));
        Assert.False(goal.TryDrop(!firstMale, 7, () => false));
        Assert.False(goal.Delivered(7));
        Assert.Equal(1, goal.Remaining);
        Assert.Equal(7, consumed);
        Assert.Equal(firstMale ? 20 : 24, goal.Status);

        Assert.True(goal.TryDrop(!firstMale, 7, Consume));
        Assert.Equal(OvenProgress.ToiletsDone, goal.State);
        Assert.Equal(25, goal.Status);
        Assert.Equal(4, goal.MaleCount);
        Assert.Equal(4, goal.FemaleCount);
        Assert.Equal(0, goal.Remaining);
        Assert.False(goal.TryDrop(true, 8, Consume));
        Assert.False(goal.TryDrop(false, 9, Consume));
        Assert.Equal(8, consumed);
    }

    [Fact]
    public void DespawnCallbacksCannotReenterAndAnExceptionLeavesThePaperRetryable()
    {
        var goal = new ToiletGoal();
        bool Unexpected() => throw new System.InvalidOperationException("nested consumption");
        Assert.True(goal.TryDrop(true, 0, () =>
        {
            Assert.False(goal.TryDrop(true, 0, Unexpected));
            Assert.False(goal.TryDrop(false, 1, Unexpected));
            Assert.Equal(1, goal.Status);
            return true;
        }));
        Assert.Equal(2, goal.Status);
        Assert.Throws<System.InvalidOperationException>(() => goal.TryDrop(false, 1, Unexpected));
        Assert.False(goal.Delivered(1));
        Assert.Equal(7, goal.Remaining);
        Assert.True(goal.TryDrop(false, 1, () => true));
        Assert.Equal(7, goal.Status);
    }

    [Fact]
    public void AllSeventyInterleavingsFinishOnTheEighthDistinctPaper()
    {
        int orders = 0;
        for (int bits = 0; bits < 256; bits++)
        {
            if (System.Numerics.BitOperations.PopCount((uint)bits) != 4)
                continue;
            var goal = new ToiletGoal();
            int male = 0;
            for (int i = 0; i < 8; ++i)
            {
                bool side = (bits & (1 << i)) != 0;
                if (side)
                    male++;
                Assert.True(goal.TryDrop(side, (ulong)i, () => true));
                Assert.Equal(1 + male + 5 * (i + 1 - male), goal.Status);
                Assert.Equal(7 - i, goal.Remaining);
                Assert.Equal(i == 7, goal.State == OvenProgress.ToiletsDone);
            }
            orders++;
        }
        Assert.Equal(70, orders);
    }
}
