using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class StruggleTests
{
    [Fact]
    public void BothTimingBoundariesCountTowardFourTaps()
    {
        var bar = new Struggle();
        Assert.True(bar.Press(8, 44));
        Assert.False(bar.Press(8, 44.119));
        Assert.True(bar.Press(8, 44.12));
        Assert.True(bar.Press(8, 45.32));
        Assert.True(bar.Press(8, 45.44));
        Assert.Equal(Struggle.Required, bar.Count(8, 45.44));
    }

    [Fact]
    public void OnlyAPauseLongerThanTheWindowResetsProgress()
    {
        var bar = new Struggle();
        Assert.True(bar.Press(8, 44));
        Assert.Equal(1, bar.Count(8, 45.2));
        Assert.Equal(0, bar.Count(8, 45.201));
        Assert.True(bar.Press(8, 45.201));
        Assert.Equal(1, bar.Count(8, 45.201));
    }
}
