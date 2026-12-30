using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class StruggleTests
{
    [Fact]
    public void OrdinaryPressesPullEveryOtherTimeWithoutEverEarningAnEscape()
    {
        var bar = new Struggle();
        for (int press = 1; press <= 100; press++)
        {
            Assert.Equal(press % 2 == 0, bar.NeedsPull(0));
            Assert.False(bar.RecordPress(0, false));
            Assert.Equal(press % 2, bar.Count(0));
        }
    }

    [Fact]
    public void EveryFighterSettingEndsOnAFullPairAndClearsTheCompletedCount()
    {
        Assert.Equal(10, Struggle.Required);
        var previous = Tuning.Current;
        try
        {
            for (byte required = 2; required <= 30; required += 2)
            {
                Tuning.Current.FighterTugs = required;
                var bar = new Struggle();
                for (int press = 1; press <= required; press++)
                {
                    Assert.Equal(press % 2 == 0, bar.NeedsPull(8));
                    Assert.True(bar.CountsForEscape(8, true));
                    Assert.False(bar.CountsForEscape(8, false));
                    Assert.Equal(press == required, bar.WillEscape(8, true));
                    Assert.False(bar.WillEscape(8, false));
                    Assert.False(bar.WillEscape(9, true));
                    Assert.Equal(press - 1, bar.Count(8));
                    Assert.Equal(press == required, bar.RecordPress(8, true));
                    Assert.Equal(press % required, bar.Count(8));
                }
                Assert.False(bar.NeedsPull(8));
                Assert.False(bar.RecordPress(8, true));
                Assert.Equal(1, bar.Count(8));
            }
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    public void BecomingReadyMidPairStillPullsButDoesNotBankEitherPressForTheEscape(byte required)
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.FighterTugs = required;
            var bar = new Struggle();
            Assert.False(bar.RecordPress(8, false));
            Assert.True(bar.NeedsPull(8));
            Assert.False(bar.CountsForEscape(8, true));
            Assert.False(bar.WillEscape(8, true));
            Assert.False(bar.RecordPress(8, true));
            Assert.Equal(0, bar.Count(8));
            Assert.True(bar.CountsForEscape(8, true));
            for (int press = 1; press <= required; press++)
                Assert.Equal(press == required, bar.RecordPress(8, true));
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Theory]
    [InlineData(8)]
    [InlineData(9)]
    public void LosingEligibilityKeepsOnlyTheCurrentPair(int previous)
    {
        var bar = new Struggle();
        for (int i = 0; i < previous; i++)
            Assert.False(bar.RecordPress(8, true));
        Assert.False(bar.RecordPress(8, false));
        Assert.Equal((previous + 1) % 2, bar.Count(8));
        Assert.Equal(previous == 8, bar.NeedsPull(8));
    }

    [Fact]
    public void AChangedHolderCannotInheritOrRecoverThePreviousGrip()
    {
        var bar = new Struggle();
        for (int i = 0; i < 9; i++)
            Assert.False(bar.RecordPress(8, true));
        Assert.Equal(9, bar.Count(8));
        Assert.True(bar.NeedsPull(8));
        Assert.Equal(0, bar.Count(9));
        Assert.False(bar.NeedsPull(9));
        Assert.False(bar.RecordPress(9, true));
        Assert.Equal(1, bar.Count(9));
        Assert.Equal(0, bar.Count(8));
        Assert.False(bar.NeedsPull(8));
        Assert.False(bar.RecordPress(8, true));
        Assert.Equal(1, bar.Count(8));
    }
}
