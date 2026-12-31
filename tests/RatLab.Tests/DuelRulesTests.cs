using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class DuelRulesTests
{
    private static DuelState Arena => new()
    {
        Phase = DuelPhase.Active,
        Chef = 0,
        Rat = 1,
        Gun = 2,
        Until = 100,
        Ammo = 6
    };

    [Fact]
    public void FirstFrameUsesItsOwnAmmoLimitBeforeApplyingHostSettings()
    {
        Assert.Equal(10, DuelState.Seconds);
        Assert.Equal(3, DuelState.Shots);
        Assert.Equal(1.5d, DuelState.StunSeconds);
        Assert.False(Arena.Valid);
        Assert.True(Arena.ValidFor(6));
        Assert.False((Arena with { Ammo = 2 }).ValidFor(1));
        Assert.False((Arena with { Phase = DuelPhase.Lost }).ValidFor(5));
        Assert.False((Arena with { Ammo = 0 }).ValidFor(6));
        Assert.True((Arena with { Phase = DuelPhase.Won, Ammo = 0 }).ValidFor(1));
    }

    [Theory]
    [InlineData(5, 1, 5, .5)]
    [InlineData(10, 3, 15, 1.5)]
    [InlineData(10, 3, 30, 3d)]
    [InlineData(17, 4, 17, 1.7)]
    [InlineData(30, 6, 100, 10d)]
    public void StateAndFireRequestsShareTheHostLimit(byte seconds, byte shots, byte stunTenths, double stunSeconds)
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current = previous with { DuelSeconds = seconds, DuelShots = shots, DuelStunTenths = stunTenths };
            Assert.Equal(seconds, DuelState.Seconds);
            Assert.Equal(shots, DuelState.Shots);
            Assert.Equal(stunSeconds, DuelState.StunSeconds);
            Assert.Equal(3f, DuelState.RatSpeed);
            Assert.Equal(1.25d, DuelState.ResultSeconds);

            var request = new DuelRequest { Target = Arena.Gun, Dz = 1, Until = Arena.Until };
            Assert.False(request.Valid);
            Assert.True((request with { Target = Arena.Rat, Until = 0 }).Valid);
            for (byte ammo = 1; ammo <= shots + 1; ammo++)
            {
                Assert.Equal(ammo <= shots, (Arena with { Ammo = ammo }).Valid);
                Assert.Equal(ammo <= shots, (request with { Shot = ammo }).Valid);
                Assert.False((request with { Shot = ammo, Until = 0 }).Valid);
            }
        }
        finally
        {
            Tuning.Current = previous;
        }
    }
}
