using RatLab.Advanced;
using Xunit;
using Cue = RatLab.Advanced.TimingWindow.Cue;

namespace RatLab.Tests;

public class TimingWindowTests
{
    [Theory]
    [InlineData(false, 5000, 1650)]
    [InlineData(false, 3750, 1150)]
    [InlineData(true, 4000, 1250)]
    [InlineData(true, 8000, 2850)]
    public void WarningPrecedesThePromptWithoutStartingTheInputWindow(bool healing, int duration, int warning)
    {
        var check = new TimingWindow(healing);
        float seconds = duration / 1000f;
        Assert.False(check.TakeWarning((warning - 1) / 1000f, seconds));
        Assert.True(check.TakeWarning(warning / 1000f, seconds));
        Assert.False(check.TakeWarning(warning / 1000f, seconds));
        Assert.False(check.TakeWarning((warning + 1) / 1000f, seconds));
        Assert.False(check.Done);
        Assert.Equal(0, check.Elapsed);
        int start = warning + 350;
        Assert.Equal(Cue.Show, check.Step(start, duration, true, null, true, false, true, start));
        Assert.Equal(0, check.Elapsed);
        Assert.Equal(Cue.Hit, check.Step(start + (healing ? 800 : 850), duration, true, null, true, false, true));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(24)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(144)]
    public void DiscreteProgressPlaysOnceEvenIfItNeverEqualsTheThreshold(int rate)
    {
        foreach (int duration in new[] { 4, 5, 8 })
        {
            var check = new TimingWindow(duration != 5);
            int plays = 0;
            for (int frame = 0; frame < rate * duration; frame++)
            {
                float elapsed = frame / (float)rate;
                if (!check.TakeWarning(elapsed, duration))
                    continue;
                plays++;
                Assert.InRange(duration * .4f - elapsed, .35f - 1f / rate - .001f, .351f);
                Assert.False(check.TakeWarning(elapsed, duration));
            }
            Assert.Equal(1, plays);
        }
    }

    [Fact]
    public void ShortUnlocksLateFramesAndCompletedWindowsStaySilent()
    {
        foreach (float seconds in new[] { -1f, 0f, 1f, 1.917f, float.NaN, float.PositiveInfinity })
            Assert.False(new TimingWindow().TakeWarning(seconds * .4f - .3f, seconds));
        Assert.True(new TimingWindow().TakeWarning(.5f, 1.918f));
        var late = new TimingWindow();
        Assert.False(late.TakeWarning(1.64f, 5));
        Assert.False(late.TakeWarning(2, 5));
        Assert.Equal(Cue.Show, late.Step(2040, 5000, true, null, true, false, false, 2000));
        Assert.False(late.TakeWarning(1.7f, 5));
        var skipped = new TimingWindow();
        Assert.Equal(Cue.Skip, skipped.Step(2000, 5000, true, null, false, false, false, 2000));
        Assert.False(skipped.TakeWarning(1.7f, 5));
    }

    [Fact]
    public void TreatmentUsesCurrentHandsAndAnUnlockRetryHasItsOwnWarning()
    {
        var wound = new TimingWindow(healing: true);
        Assert.False(wound.TakeWarning(.34f * 8, 8));
        Assert.True(wound.TakeWarning(.34f * 4, 4));
        Assert.False(wound.TakeWarning(.37f * 8, 8));
        Assert.Equal(Cue.Show, wound.Step(120, 2400, true, null, true, true, false, 0));
        Assert.Equal(120, wound.Elapsed);
        Assert.Equal(Cue.Hit, wound.Step(800, 2400, true, null, true, false, true, 0));

        var door = new TimingWindow();
        Assert.True(door.TakeWarning(1.2f, 3.75f));
        Assert.False(door.TakeWarning(1.7f, 5));
        Assert.True(new TimingWindow().TakeWarning(1.7f, 5));
    }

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
