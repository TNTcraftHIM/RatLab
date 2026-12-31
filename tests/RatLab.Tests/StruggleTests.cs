using RatLab.Advanced;
using RatLab.API;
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
            Assert.False(bar.WillEscape(0, false, 0));
            Assert.False(bar.RecordPress(0, false, 0));
            Assert.Equal(press % 2, bar.Count(0));
        }
    }

    [Fact]
    public void EveryFighterSettingEndsOnAFullPullAndClearsTheCompletedCount()
    {
        for (int required = 2; required <= 30; required += 2)
        {
            var bar = new Struggle();
            for (int press = 1; press <= required; press++)
            {
                Assert.Equal(press % 2 == 0, bar.NeedsPull(8));
                Assert.Equal(press == required, bar.WillEscape(8, true, required));
                Assert.False(bar.WillEscape(8, false, required));
                Assert.False(bar.WillEscape(9, true, required));
                Assert.Equal(press - 1, bar.Count(8));
                Assert.Equal(press == required, bar.RecordPress(8, true, required));
                Assert.Equal(press % required, bar.Count(8));
            }
            Assert.False(bar.NeedsPull(8));
            Assert.False(bar.RecordPress(8, true, required));
            Assert.Equal(1, bar.Count(8));
        }
    }

    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    [InlineData(10)]
    [InlineData(12)]
    public void BecomingReadyMidPairStillPullsButDoesNotBankEitherPressForTheEscape(int required)
    {
        var bar = new Struggle();
        Assert.False(bar.RecordPress(8, false, required));
        Assert.True(bar.NeedsPull(8));
        Assert.False(bar.WillEscape(8, true, required));
        Assert.False(bar.RecordPress(8, true, required));
        Assert.Equal(0, bar.Count(8));
        for (int press = 1; press <= required; press++)
            Assert.Equal(press == required, bar.RecordPress(8, true, required));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    public void LosingEligibilityKeepsOnlyTheCurrentPair(int previous)
    {
        var bar = new Struggle();
        for (int i = 0; i < previous; i++)
            Assert.False(bar.RecordPress(8, true, 8));
        Assert.False(bar.RecordPress(8, false, 8));
        Assert.Equal((previous + 1) % 2, bar.Count(8));
        Assert.Equal(previous % 2 == 0, bar.NeedsPull(8));
    }

    [Fact]
    public void AChangedHolderCannotInheritOrRecoverThePreviousGrip()
    {
        var bar = new Struggle();
        for (int i = 0; i < 7; i++)
            Assert.False(bar.RecordPress(8, true, 8));
        Assert.Equal(7, bar.Count(8));
        Assert.True(bar.NeedsPull(8));
        Assert.Equal(0, bar.Count(9));
        Assert.False(bar.NeedsPull(9));
        Assert.False(bar.RecordPress(9, true, 8));
        Assert.Equal(1, bar.Count(9));
        Assert.Equal(0, bar.Count(8));
        Assert.False(bar.NeedsPull(8));
        Assert.False(bar.RecordPress(8, true, 8));
        Assert.Equal(1, bar.Count(8));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 2)]
    [InlineData(3, 2)]
    [InlineData(9, 8)]
    [InlineData(30, 30)]
    [InlineData(31, 30)]
    public void HandEditedEscapeThresholdRoundsDownToAnEvenPairWithinRange(int raw, int expected)
    {
        var escape = new RoleNumber("escape", initial: 8, min: 2, max: 30, step: 2);
        Assert.Equal(expected, RoleSheet.Normalize(escape, raw));
    }
}
