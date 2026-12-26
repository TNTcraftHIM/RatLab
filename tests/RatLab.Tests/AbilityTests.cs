using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class AbilityTests
{
    [Theory]
    [InlineData(1, 2, 1)]
    [InlineData(2, 3, 2)]
    [InlineData(31, 3, 2)]
    public void MorePlayersNeverCreateUnlimitedCharges(int cooks, int tricks, int escapes)
    {
        Assert.Equal(tricks, Budget.Tricks(cooks).Left);
        Assert.Equal(escapes, Budget.Escapes(cooks).Left);
    }

    [Fact]
    public void ARejectedActionSpendsNothing()
    {
        var budget = Budget.Escapes(1);
        Assert.False(budget.TryUse(4, 10, () => false));
        Assert.Equal(0f, budget.Wait(4, 10));
        Assert.Equal(1, budget.Left);
    }

    [Fact]
    public void TeamCooldownExpiresBeforeTheSameTricksterCanUseAgain()
    {
        var budget = Budget.Tricks(1);
        Assert.True(budget.TryUse(4, 0, () => true));
        Assert.False(budget.TryUse(8, 19.99f, () => throw new System.InvalidOperationException()));
        Assert.Equal(0f, budget.Wait(8, 20));
        Assert.Equal(25f, budget.Wait(4, 20));
        Assert.Equal(0f, budget.Wait(4, 45));
        Assert.True(budget.TryUse(8, 45, () => true));
        Assert.Equal(-1f, budget.Wait(4, 1000));
    }

    [Fact]
    public void RevivingDoesNotResetAPersonalEscape()
    {
        var budget = Budget.Escapes(2);
        Assert.True(budget.TryUse(8, 0, () => true));
        Assert.Equal(40f, budget.Wait(9, 0));
        Assert.Equal(-1f, budget.Wait(8, 90));
        Assert.True(budget.TryUse(9, 90, () => true));
        Assert.Equal(0, budget.Left);
    }

    [Fact]
    public void ScoutingRequiresTwoCaptivesAndHasItsOwnCooldown()
    {
        Assert.False(Balance.CanScan(1));
        Assert.True(Balance.CanScan(2));
        var budget = Budget.Scans();
        Assert.True(budget.TryUse(2, 0, () => true));
        Assert.Equal(35f, budget.Wait(9, 0));
        Assert.True(budget.TryUse(9, 35, () => true));
        Assert.Equal(0, budget.Left);
    }

    [Fact]
    public void CageBoundaryBelongsToTheChef()
    {
        Assert.False(Balance.CanEscape(1.8f));
        Assert.True(Balance.CanEscape(1.81f));
    }

    [Theory]
    [InlineData(0, 4, false, true, false)]
    [InlineData(4, 4, false, true, false)]
    [InlineData(3, 4, true, true, false)]
    [InlineData(3, 4, false, false, false)]
    [InlineData(3, 4, false, true, true)]
    public void RewindDoesNotTouchCompletedOrBusyPuzzles(int count, int total, bool done, bool empty, bool allowed)
    {
        Assert.Equal(allowed, Rewind.CanRewind(count, total, done, empty));
    }

    [Fact]
    public void ChangingChefOrPuzzleAndTypingAllBreakTheChannel()
    {
        var action = new Rewind();
        Assert.False(action.Tick(0, 1, 0));
        Assert.False(action.Tick(1, 1, 2));
        Assert.False(action.Tick(1, 2, 4));
        action.Interrupt();
        Assert.False(action.Tick(1, 2, 6));
        Assert.True(action.Tick(1, 2, 8.5f));
        action.Interrupt();
        Assert.False(action.Tick(1, 2, 100));
        Assert.True(action.Spent);
    }
}
