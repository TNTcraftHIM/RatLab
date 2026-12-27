using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class ChaseTests
{
    [Fact]
    public void TenDistinctTapsInTheSameGrip()
    {
        var bar = new Struggle();
        Assert.True(bar.Press(10, 3));
        Assert.False(bar.Press(10, 3.05));
        Assert.Equal(1, bar.Count(10, 3.1));
        Assert.True(bar.Press(10, 3.2));
        Assert.True(bar.Press(10, 3.4));
        Assert.Equal(3, bar.Count(10, 3.4));
        for (int tap = 4; tap <= 10; tap++)
            Assert.True(bar.Press(10, 3 + (tap - 1) * .2));
        Assert.Equal(10, Struggle.Required);
        Assert.Equal(Struggle.Required, bar.Count(10, 4.8));
        Assert.Equal(0, bar.Count(11, 4.8));
        Assert.True(bar.Press(11, 4.9));
        Assert.Equal(1, bar.Count(11, 4.9));
        Assert.Equal(0, bar.Count(11, 6.2));
        Assert.True(bar.Press(11, 6.2));
        Assert.Equal(1, bar.Count(11, 6.2));
    }
}
