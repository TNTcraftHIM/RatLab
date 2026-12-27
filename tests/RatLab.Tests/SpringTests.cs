using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SpringTests
{
    [Fact]
    public void EachOwnerCanBorrowOnceAndDuplicatesCannotRestoreTheJump()
    {
        var first = new SpringRules();
        var second = new SpringRules();
        Assert.True(first.Begin(7, 100, 100.1));
        Assert.True(second.Begin(7, 100, 100.5));
        Assert.False(first.TryJump(7, 101, true, true));
        Assert.False(first.TryJump(8, 101, false, true));
        Assert.False(first.TryJump(8, 101, true, false));
        Assert.True(first.TryJump(8, 101, true, true));
        Assert.False(first.Begin(7, 100, 101));
        Assert.False(first.TryJump(8, 102, true, true));
        Assert.True(second.TryJump(9, 102.999, true, true));
        Assert.Equal(0, second.Left(103));
    }

    [Fact]
    public void DeadlinesAndCancellationBelongToOneCastInOneRound()
    {
        var board = new SpringRules();
        Assert.False(board.Begin(7, 10, 13));
        Assert.False(board.Begin(7, double.NaN, 20));
        Assert.True(board.Begin(7, 20, 20));
        Assert.Equal(3f, board.Left(20));
        Assert.False(board.TryJump(8, 23, true, true));
        Assert.True(board.Begin(7, 45, 45));
        Assert.False(board.End(7, 20));
        Assert.False(board.End(8, 45));
        Assert.True(board.End(7, 45));
        Assert.False(board.Begin(7, 45, 46));
        Assert.False(board.TryJump(8, 46, true, true));
        board = default;
        Assert.True(board.Begin(7, 0, 0));
        Assert.True(board.TryJump(8, 1, true, true));
    }

    [Fact]
    public void LateralReachDoesNotCrossFloorsOrFollowARunningBoard()
    {
        Assert.True(SpringRules.Near(.3f, .03f, .3f));
        Assert.False(SpringRules.Near(.4f, 0, .4f));
        Assert.False(SpringRules.Near(0, -.15f, 0));
        Assert.False(SpringRules.Near(float.NaN, 0, 0));
        Assert.True(SpringRules.Anchored(.01f));
        Assert.False(SpringRules.Anchored(.04f));
    }
}
