using RatLab.Advanced;
using Xunit;
using static RatLab.Advanced.RushRules;

namespace RatLab.Tests;

public sealed class ChefStunTests
{
    [Fact]
    public void EscapingOnlyStunsWithoutAnyDisplacement()
    {
        Assert.Equal(6f, EscapeStun);
        Assert.Equal(1f, Lifetime(EscapeStun));
        Assert.True(Valid(EscapeStun, 0, 0, 0));
        Assert.False(Valid(EscapeStun, 1, 0, 0));
        Assert.False(Valid(EscapeStun, 0, 3.5f, 0));
        Assert.False(Valid(EscapeStun, 0, 0, -1));
        Assert.False(Valid(EscapeStun, float.NaN, 0, 0));
        Assert.Equal((0f, 0f, true), Step(EscapeStun, 0, .02f));
    }

    [Theory]
    [InlineData(.5f, .02f)]
    [InlineData(3.5f, 1f / 60)]
    [InlineData(5f, 1f / 25)]
    public void EmpoweredHitOnlyChangesTheStunWindow(float distance, float dt)
    {
        Assert.Equal(5f, StunPush);
        Assert.Equal(1f, StunSeconds);
        Assert.True(Valid(StunPush, .6f, distance, -.8f));
        Assert.False(Valid(StunPush, 0, distance, 0));
        Assert.False(Valid(StunPush, 1, 0, 0));
        Assert.False(Valid(StunPush, 1, float.NaN, 0));
        Assert.Equal(Lifetime(Push, distance), Lifetime(StunPush, distance));
        for (float age = 0; age < StunSeconds; age += dt)
            Assert.Equal(Step(Push, age, dt, distance), Step(StunPush, age, dt, distance));
        // 迟到的包可能仍有眩晕时间，但不能因此把整段击退再播放一次。
        Assert.False(BowlingRules.Newer(10, 9, 10.875, Lifetime(StunPush, distance)));
        Assert.True(BowlingRules.Newer(10, 9, 10.875, StunSeconds));
        Assert.False(BowlingRules.Newer(10, 10, 10.875, StunSeconds));
        Assert.False(BowlingRules.Newer(10, 9, 11, StunSeconds));
    }
}
