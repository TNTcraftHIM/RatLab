using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class TablePairTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NeedsOneConfirmedTransitionPerTableInEitherOrder(bool smallFirst)
    {
        var first = smallFirst ? DiningTable.Small : DiningTable.Long;
        var other = smallFirst ? DiningTable.Long : DiningTable.Small;
        var pair = new TablePair();
        Assert.False(pair.MayBlow(first, revealed: false, locked: false, lit: true));
        Assert.False(pair.MayBlow(first, revealed: true, locked: true, lit: true));
        Assert.False(pair.MayBlow(first, revealed: true, locked: false, lit: false));
        Assert.False(pair.MayBlow(DiningTable.Neither, true, false, true));
        Assert.False(pair.Accept(first, false, false));
        Assert.False(pair.Accept(first, true, true));
        Assert.False(pair.Accept((DiningTable)3, true, false));
        Assert.Equal(0, pair.Mask);
        Assert.True(pair.MayBlow(first, true, false, true));
        Assert.True(pair.Accept(first, true, false));
        Assert.False(pair.Accept(first, true, false));
        Assert.False(pair.MayBlow(first, true, false, true));
        Assert.Equal((int)first, pair.Mask);
        Assert.False(pair.Done);
        Assert.True(pair.MayBlow(other, true, false, true));
        Assert.True(pair.Accept(other, true, false));
        Assert.True(pair.Done);
        Assert.Equal(3, pair.Mask);
        Assert.False(pair.Accept(first, true, false));
        Assert.False(pair.Accept(other, true, false));
        Assert.False(pair.Needs(first));
        Assert.False(pair.Needs(other));
    }
}
