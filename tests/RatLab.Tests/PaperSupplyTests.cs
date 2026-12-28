using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class PaperSupplyTests
{
    [Fact]
    public void SetupOnlySpawnsTheDeficitOnceAndStartsRecoveryEvenWithFullStock()
    {
        for (int missing = 0; missing <= 8; missing++)
        {
            var budget = new PaperSupply();
            int created = 0;
            bool Spawn(int amount)
            {
                Assert.True(amount > 0);
                created += amount;
                return true;
            }
            Assert.False(budget.Replace(1, Spawn));
            Assert.True(budget.Begin(missing, Spawn));
            Assert.True(budget.Begin(missing, Spawn));
            Assert.Equal(missing, created);
            Assert.True(budget.Replace(1, Spawn));
            Assert.Equal(missing + 1, created);
        }
    }

    [Fact]
    public void AFailedBatchDoesNotConsumeRecoveryOrAllowPartialSetup()
    {
        var budget = new PaperSupply();
        Assert.False(budget.Begin(3, _ => false));
        Assert.False(budget.Started);
        Assert.True(budget.Begin(3, n => n == 3));
        Assert.False(budget.Replace(5, _ => false));
        Assert.True(budget.Replace(8, n => n == 8));
        Assert.False(budget.Replace(1, _ => throw new System.InvalidOperationException()));
    }

    [Fact]
    public void ReplacementsAreBoundedAcrossSmallBatchesAndResetForTheNextMatch()
    {
        var budget = new PaperSupply();
        int made = 0;
        bool Spawn(int n)
        {
            made += n;
            return true;
        }
        Assert.False(budget.Begin(-1, Spawn));
        Assert.False(budget.Begin(9, Spawn));
        Assert.True(budget.Begin(0, Spawn));
        Assert.False(budget.Replace(0, Spawn));
        Assert.False(budget.Replace(-1, Spawn));
        Assert.True(budget.Replace(3, Spawn));
        Assert.False(budget.Replace(6, Spawn));
        Assert.True(budget.Replace(5, Spawn));
        for (int i = 0; i < 100; i++)
            Assert.False(budget.Replace(1, Spawn));
        Assert.Equal(8, made);
        budget.Reset();
        Assert.False(budget.Started);
        Assert.False(budget.Replace(2, Spawn));
        Assert.True(budget.Begin(2, Spawn));
        Assert.True(budget.Replace(8, Spawn));
        Assert.Equal(18, made);
    }
}
