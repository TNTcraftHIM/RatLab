using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SwapTests
{
    [Fact]
    public void SoleCandidateCanRepeat() =>
        Assert.Equal(0, SwapRules.Draw(1, 0, _ => throw new System.InvalidOperationException()));

    [Fact]
    public void EveryEligibleTargetExceptTheLastIsDrawnOnce()
    {
        for (int count = 2; count <= 30; count++)
            for (int last = -1; last < count; last++)
            {
                int available = last < 0 ? count : count - 1;
                var draws = new int[count];
                for (int i = 0; i < available; i++)
                    draws[SwapRules.Draw(count, last, size =>
                    {
                        Assert.Equal(available, size);
                        return i;
                    })]++;
                for (int i = 0; i < count; i++)
                    Assert.Equal(i == last ? 0 : 1, draws[i]);
            }
    }

    [Theory]
    [InlineData("  ", null)]
    [InlineData(" 小鼠\n二号  ", "小鼠 二号")]
    [InlineData("1234567890🐭123", "1234567890🐭123")]
    [InlineData("ShadowCheeseHunter_2026_PLUS_XYZ", "ShadowCheeseHunter_2026_PLUS_XYZ")]
    [InlineData("ShadowCheeseHunter_2026_PLUS_XYZ1", "ShadowCheeseHunter_2026_PLUS_XY…")]
    public void ASteamNameOfUpToThirtyTwoCharactersStaysWhole(string user, string label) =>
        Assert.Equal(label, SwapRules.DisplayName(user));

    [Fact]
    public void AFullMeterPaysOnlyFifteenPointsAndTheBoundaryIsInclusive()
    {
        float cost = Tuning.Defaults.SwapCost / 100f;
        Assert.False(SwapRules.CanPay(.149f, cost));
        Assert.True(SwapRules.CanPay(.15f, cost));
        Assert.Equal(.85f, 1f - cost);
    }

    [Theory]
    [InlineData(false, false, true)]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public void ATradeCanCrossTheCageInEitherDirection(bool casterInside, bool targetInside, bool expected)
    {
        Assert.Equal(expected, SwapRules.CanTrade(casterInside, targetInside, 4f));
        Assert.False(SwapRules.CanTrade(casterInside, targetInside, 0f));
    }
}
