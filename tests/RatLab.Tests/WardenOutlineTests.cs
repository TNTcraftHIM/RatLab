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
    public void TheOutlineGoesWhenTheRobotLeaves()
    {
        Assert.False(HudCueRules.SeesWarden(chef: true, viewer: Warden, owner: null));
        // 编号 0 的厨师在没有机器时也不能因为默认值相等而看到轮廓。
        Assert.False(HudCueRules.SeesWarden(chef: true, viewer: 0, owner: null));
    }
}
