using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SwapTests
{
    [Fact]
    public void SoleCandidateCanRepeat() =>
        Assert.Equal(0, SwapRules.Draw(1, 0, _ => throw new System.InvalidOperationException()));

    [Fact]
    public void EveryEligibleTargetExceptTheLastHasOneTicket()
    {
        for (int count = 2; count <= 30; count++)
            for (int last = -1; last < count; last++)
            {
                int available = last < 0 ? count : count - 1;
                var tickets = new int[count];
                for (int i = 0; i < available; i++)
                    tickets[SwapRules.Draw(count, last, size =>
                    {
                        Assert.Equal(available, size);
                        return i;
                    })]++;
                for (int i = 0; i < count; i++)
                    Assert.Equal(i == last ? 0 : 1, tickets[i]);
            }
    }

    [Theory]
    [InlineData("  ", "队友")]
    [InlineData(" 小鼠\n二号  ", "小鼠 二号")]
    [InlineData("1234567890🐭123", "1234567890🐭…")]
    public void SwapAnnouncementsFitOneLine(string user, string label) =>
        Assert.Equal(label, SwapRules.DisplayName(user));

    [Fact]
    public void AFullMeterPaysOnlyFifteenPointsAndTheBoundaryIsInclusive()
    {
        Assert.False(SwapRules.CanPay(.149f));
        Assert.True(SwapRules.CanPay(.15f));
        Assert.Equal(.85f, 1f - SwapRules.Cost);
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
