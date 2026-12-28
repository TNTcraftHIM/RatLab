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
            Assert.False(budget.Replace(8, 7, Spawn));
            Assert.True(budget.Begin(missing, Spawn));
            Assert.True(budget.Begin(missing, Spawn));
            Assert.Equal(missing, created);
            Assert.True(budget.Replace(8, 7, Spawn));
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

    [Fact]
    public void AllProgressAndInventoryCombinationsOnlyFillTheRemainingGap()
    {
        var supply = new PaperSupply();
        Assert.True(supply.Begin(0, _ => throw new System.InvalidOperationException()));
        for (int male = 0; male <= 4; male++)
            for (int female = 0; female <= 4; female++)
                for (int live = 0; live <= 10; live++)
                {
                    int remaining = 8 - male - female;
                    int made = 0;
                    Assert.True(supply.Replace(remaining, live, n =>
                    {
                        Assert.InRange(n, 1, 8);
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
        Assert.False(supply.Begin(9, NoSpawn));
        Assert.True(supply.Begin(0, NoSpawn));
        Assert.False(supply.Replace(-1, 0, NoSpawn));
        Assert.False(supply.Replace(9, 0, NoSpawn));
        Assert.False(supply.Replace(4, -1, NoSpawn));
    }
}
