using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public sealed class WardenOutlineTests
{
    private const ulong Warden = 7, OtherChef = 8, Rat = 9;

    [Fact]
    public void OnlyTheChefWhoSentTheRobotSeesItsOutline()
    {
        Assert.True(HudCueRules.SeesWarden(chef: true, viewer: Warden, owner: Warden));
        Assert.False(HudCueRules.SeesWarden(chef: true, viewer: OtherChef, owner: Warden));
    }

    [Fact]
    public void RatsAndGhostsNeverSeeTheOutlineEvenUnderTheOwnersId()
    {
        Assert.False(HudCueRules.SeesWarden(chef: false, viewer: Rat, owner: Warden));
        // 附身或换边后本机角色不再是厨师，即使编号碰巧相同也不画。
        Assert.False(HudCueRules.SeesWarden(chef: false, viewer: Warden, owner: Warden));
    }

    [Fact]
    public void TheOutlineWaitsForTheNewStateToHoldBeforeSwitching()
    {
        float since = -1;
        // 刚被挡住：先不画，等满 0.15 秒。
        Assert.False(HudCueRules.Settle(false, true, 10f, ref since, HudCueRules.WardenOutlineHold));
        Assert.False(HudCueRules.Settle(false, true, 10.1f, ref since, HudCueRules.WardenOutlineHold));
        Assert.True(HudCueRules.Settle(false, true, 10.16f, ref since, HudCueRules.WardenOutlineHold));
        Assert.Equal(-1, since);
        // 露出来也一样，等满才撤。
        Assert.True(HudCueRules.Settle(true, false, 11f, ref since, HudCueRules.WardenOutlineHold));
        Assert.False(HudCueRules.Settle(true, false, 11.16f, ref since, HudCueRules.WardenOutlineHold));
    }

    [Fact]
    public void AFlickerBackRestartsTheWait()
    {
        float since = -1;
        Assert.False(HudCueRules.Settle(false, true, 5f, ref since, HudCueRules.WardenOutlineHold));
        // 中间露出来一帧，之前等的不算。
        Assert.False(HudCueRules.Settle(false, false, 5.1f, ref since, HudCueRules.WardenOutlineHold));
        Assert.Equal(-1, since);
        Assert.False(HudCueRules.Settle(false, true, 5.12f, ref since, HudCueRules.WardenOutlineHold));
        Assert.False(HudCueRules.Settle(false, true, 5.25f, ref since, HudCueRules.WardenOutlineHold));
        Assert.True(HudCueRules.Settle(false, true, 5.28f, ref since, HudCueRules.WardenOutlineHold));
    }

    [Fact]
    public void TheOutlineGoesWhenTheRobotLeaves()
    {
        Assert.False(HudCueRules.SeesWarden(chef: true, viewer: Warden, owner: null));
        // 编号 0 的厨师在没有机器时也不能因为默认值相等而看到轮廓。
        Assert.False(HudCueRules.SeesWarden(chef: true, viewer: 0, owner: null));
    }
}
