using RatLab.QoL;
using Xunit;

namespace RatLab.Tests;

public class TeamTests
{
    [Fact]
    public void TheHostCanSetTwoToThirtyTwoSeatsWithSixteenByDefault()
    {
        Assert.Equal(2, Teams.MinSeats);
        Assert.Equal(16, Teams.DefaultSeats);
        Assert.Equal(32, Teams.MaxSeats);
    }

    [Theory]
    [InlineData(8, 7, 8)]
    [InlineData(4, 9, 9)]
    [InlineData(0, 0, 2)]
    [InlineData(1, 1, 2)]
    [InlineData(32, 30, 32)]
    [InlineData(23, 33, 33)]
    public void ShrinkingRespectsBothCounts(int direct, int lobby, int expected)
    {
        Assert.Equal(expected, Teams.MinimumSeats(direct, lobby));
    }
}
