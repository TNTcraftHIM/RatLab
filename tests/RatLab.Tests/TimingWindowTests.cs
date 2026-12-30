using RatLab.Advanced;
using Xunit;
using Cue = RatLab.Advanced.TimingWindow.Cue;

namespace RatLab.Tests;

public class TimingWindowTests
{
    [Theory]
    [InlineData(false, 850, 1150)]
    [InlineData(true, 800, 1200)]
    public void PaintedWindowMatchesBothEdgesAndOnlyOnePressCounts(bool healing, int open, int close)
    {
        foreach (int ms in new[] { open - 1, open, close - 1, close })
        {
            var check = new TimingWindow(healing);
            // 第一帧沿用已按下的键只会显示提示。真正的输入可以在下一帧提交。
            Assert.Equal(Cue.Show, check.Step(4000, 10000, true, null, true, false, true));
            var answer = check.Step(4000 + ms, 10000, true, null, true, false, true);
            bool inside = ms >= open && ms < close;
            Assert.Equal(inside ? Cue.Hit : Cue.Miss, answer);
            Assert.Equal(inside, check.Progress >= check.GreenStart && check.Progress < check.GreenEnd);
            Assert.True(check.Done);
            Assert.Equal(Cue.Skip, check.Step(5000, 10000, true, null, true, false, true));
        }
    }

    [Fact]
    public void CageCheckUsesTheFortyPercentMarkEvenWhenTheFirstPaintIsLate()
    {
        var next = new TimingWindow();
        Assert.Equal(Cue.Show, next.Step(4850, 10000, true, null, true, true, true, start: 4000));
        Assert.Equal(850, next.Elapsed);
        Assert.Equal(Cue.Show, next.Step(4850, 10000, true, null, true, false, false));
        Assert.Equal(Cue.Miss, next.Step(5150, 10000, true, null, true, false, false));

        var late = new TimingWindow();
        Assert.Equal(Cue.Skip, late.Step(4851, 10000, true, null, true, true, true, start: 4000));
        Assert.True(late.Done);
    }

    [Theory]
    [InlineData(1000, false)]
    [InlineData(1917, false)]
    [InlineData(1918, true)]
    [InlineData(3750, true)]
    [InlineData(5000, true)]
    public void CageCheckNeedsTheEntireWindowBeforeTheDoorOpens(int total, bool expected)
    {
        Assert.Equal(.4f, TimingWindow.Trigger);
        Assert.Equal(expected, TimingWindow.CageFits(total / 1000f));
        int trigger = (int)System.Math.Round(total * .4);
        var window = new TimingWindow();
        var shown = window.Step(trigger, total, true, null, true, false, false, start: trigger);
        Assert.Equal(expected ? Cue.Show : Cue.Skip, shown);
        Assert.Equal(!expected, window.Done);
    }

    [Fact]
    public void EachNewUnlockAttemptGetsItsOwnCheckAndInvalidDurationsSkipIt()
    {
        foreach (float time in new[] { -1f, 0f, float.NaN, float.PositiveInfinity })
            Assert.False(TimingWindow.CageFits(time));
        var first = new TimingWindow();
        Assert.Equal(Cue.Show, first.Step(2000, 5000, true, null, true, false, true));
        Assert.Equal(Cue.Miss, first.Step(2020, 5000, true, null, true, false, true));
        var retry = new TimingWindow();
        Assert.Equal(Cue.Show, retry.Step(2000, 5000, true, null, true, false, true));
        Assert.Equal(Cue.Hit, retry.Step(2850, 5000, true, null, true, false, true));
    }
}
