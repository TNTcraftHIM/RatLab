using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class BeamRulesTests
{
    // 实测鼠的角色半径 0.10 米。冲刺 1.68 米/秒，见 docs/research/numbers.md「常用的原版量」。
    private const float Body = .1f, Sprint = 1.68f;

    [Fact]
    public void TheLaserIsThreeBodiesThick() => Assert.Equal(.3f, BeamRules.Radius(Body), 5);

    // 离中线多远按鼠身露在外面的边缘算，所以不用再让出鼠自己的半径。
    [Theory]
    [InlineData(0f, true)]
    [InlineData(.29f, true)]
    [InlineData(.31f, false)]
    public void ARatTheLaserTouchesIsTaken(float offset, bool taken) =>
        Assert.Equal(taken, BeamRules.Touches(offset, BeamRules.Radius(Body)));

    [Theory]
    [InlineData(.07f, true)]
    [InlineData(.09f, false)]
    [InlineData(.29f, false)]
    public void ADuelBulletForgivesFarLessThanTheLaser(float offset, bool hit) =>
        Assert.Equal(hit, BeamRules.Touches(offset, BeamRules.BulletRadius));

    [Fact]
    public void TheRatNearestTheCrosshairWinsThenTheNearerThenTheLowerId()
    {
        Assert.True(BeamRules.Rank(.05f, 9, 9).CompareTo(BeamRules.Rank(.2f, 2, 1)) < 0);
        Assert.True(BeamRules.Rank(.1f, 2, 9).CompareTo(BeamRules.Rank(.1f, 5, 1)) < 0);
        Assert.True(BeamRules.Rank(.1f, 2, 1).CompareTo(BeamRules.Rank(.1f, 2, 9)) < 0);
        // 左右对称的两只鼠只差浮点尾数时也算一样偏。
        Assert.True(BeamRules.Rank(.1000001f, 2, 9).CompareTo(BeamRules.Rank(.1f, 5, 1)) < 0);
    }

    // 客机选中的鼠传到房主这边已经挪开一点。0.25 秒的冲刺还认，跑出一秒的不认。
    [Theory]
    [InlineData(.25f, true)]
    [InlineData(1f, false)]
    public void TheHostStillAcceptsARatThatRanDuringTheTrip(float seconds, bool accepted) =>
        Assert.Equal(accepted, BeamRules.Touches(BeamRules.Radius(Body) + seconds * Sprint, BeamRules.HostReach(Body)));

    [Fact]
    public void AHitStaysBrightLongerThanAMissAndBothGoOutTogether()
    {
        Assert.Equal(1f, BeamRules.Glow(0, hit: true));
        Assert.Equal(1f, BeamRules.Glow(0, hit: false));
        Assert.True(BeamRules.Glow(BeamRules.Seconds / 2, hit: true) > .9f);
        Assert.True(BeamRules.Glow(BeamRules.Seconds / 2, hit: false) < .5f);
        foreach (bool hit in new[] { true, false })
        {
            Assert.Equal(0f, BeamRules.Glow(BeamRules.Seconds, hit));
            Assert.Equal(0f, BeamRules.Glow(BeamRules.Seconds + 1, hit));
        }
    }

    [Fact]
    public void WinningADuelHalvesWhatIsLeftOfTheWait()
    {
        var clock = new ChefCooldown(7);
        clock.Spend(100, ChefStyle.Gunslinger);
        Assert.True(clock.Halve(104));
        Assert.Equal((Tuning.Defaults.ChefCd - 4f) / 2, clock.Remaining(104));
        Assert.False(clock.Halve(200));
        Assert.Equal(0f, clock.Remaining(200));
    }

    [Fact]
    public void HalvingTheDuelLeavesTheRecallAlone()
    {
        var clock = new ChefCooldown(7);
        clock.Spend(100, ChefStyle.Gunslinger);
        clock.SpendGunRecall(100);
        clock.Halve(100);
        Assert.Equal(100d + Tuning.Defaults.GunRecallCd, clock.GunRecallUntil);
    }
}
