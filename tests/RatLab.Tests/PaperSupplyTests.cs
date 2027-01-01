using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class PaperSupplyTests
{
    [Fact]
    public void DispenserStopsAtFourLiveBallsWithoutLimitingTaskRecovery()
    {
        Assert.False(PaperSupply.CanDispense(-1));
        for (int live = 0; live < 4; live++)
            Assert.True(PaperSupply.CanDispense(live));
        Assert.False(PaperSupply.CanDispense(4));
        Assert.False(PaperSupply.CanDispense(5));
        Assert.False(PaperSupply.CanDispense(int.MaxValue));

        var supply = new PaperSupply();
        Assert.True(supply.Begin(0, _ => throw new System.InvalidOperationException()));
        // Four extra balls are already out. A hard toilet and six napkins still need six more.
        Assert.True(supply.Replace(10, 4, amount => amount == 6));
    }

    [Fact]
    public void SetupOnlySpawnsTheDeficitOnceAndStartsRecoveryEvenWithFullStock()
    {
        for (int missing = 0; missing <= 10; missing++)
        {
            var budget = new PaperSupply();
            int created = 0;
            bool Spawn(int amount)
            {
                Assert.True(amount > 0);
                created += amount;
                return true;
            }
            Assert.False(budget.Replace(10, 9, Spawn));
            Assert.True(budget.Begin(missing, Spawn));
            Assert.True(budget.Begin(missing, Spawn));
            Assert.Equal(missing, created);
            Assert.True(budget.Replace(10, 9, Spawn));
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
        Assert.False(budget.Replace(8, 3, _ => false));
        Assert.True(budget.Replace(8, 3, n => n == 5));
        Assert.True(budget.Replace(8, 8, _ => throw new System.InvalidOperationException()));
    }

    [Fact]
    public void TheNinthLossCanBeReplacedButRepeatedChecksCannotGrowStock()
    {
        var supply = new PaperSupply();
        int live = 8, made = 0;
        bool Spawn(int n)
        {
            Assert.Equal(1, n);
            made += n;
            live += n;
            return true;
        }
        Assert.True(supply.Begin(0, Spawn));
        for (int lost = 1; lost <= 32; lost++)
        {
            live--;
            for (int i = 0; i < 100; i++)
                Assert.True(supply.Replace(8, live, Spawn));
            Assert.Equal(8, live);
            Assert.Equal(lost, made);
        }
        supply.Reset();
        Assert.False(supply.Started);
        Assert.False(supply.Replace(8, 7, Spawn));
        Assert.True(supply.Begin(0, Spawn));
        Assert.Equal(32, made);
    }

    [Theory]
    [InlineData(4, 4)] // The double-toilet task always needs four per side.
    [InlineData(2, 4)] // Stock toilet and napkins, from easy to hard.
    [InlineData(3, 5)]
    [InlineData(4, 6)]
    public void AllProgressAndInventoryCombinationsOnlyFillTheRemainingGap(int first, int second)
    {
        var supply = new PaperSupply();
        Assert.True(supply.Begin(0, _ => throw new System.InvalidOperationException()));
        for (int firstDone = 0; firstDone <= first; firstDone++)
            for (int secondDone = 0; secondDone <= second; secondDone++)
                for (int live = 0; live <= 12; live++)
                {
                    int remaining = (first - firstDone) + (second - secondDone);
                    int made = 0;
                    Assert.True(supply.Replace(remaining, live, n =>
                    {
                        Assert.InRange(n, 1, first + second);
                        made += n;
                        return true;
                    }));
                    Assert.Equal(System.Math.Max(0, remaining - live), made);
                }
    }

    [Fact]
    public void InvalidCountsNeverRequestMaterial()
    {
        var supply = new PaperSupply();
        static bool NoSpawn(int n) => throw new System.InvalidOperationException();
        Assert.False(supply.Begin(-1, NoSpawn));
        Assert.False(supply.Begin(11, NoSpawn));
        Assert.True(supply.Begin(0, NoSpawn));
        Assert.False(supply.Replace(-1, 0, NoSpawn));
        Assert.False(supply.Replace(11, 0, NoSpawn));
        Assert.False(supply.Replace(4, -1, NoSpawn));
    }
}
