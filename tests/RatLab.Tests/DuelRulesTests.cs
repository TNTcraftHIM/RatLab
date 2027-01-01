using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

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
    public void TheFirstFrameIsCheckedAgainstTheMostShotsAHostCanSetNotThisRoundsNumber()
    {
        // 首份状态比本局数值先到。上限写死成滑条能调到的最大值，两端同版，谁先到都一样。
        Assert.Equal(6, DuelState.MaxShots);
        Assert.True(Arena.Valid);
        Assert.False((Arena with { Ammo = 7 }).Valid);
        Assert.False((Arena with { Phase = DuelPhase.Lost, Ammo = 7 }).Valid);
        Assert.False((Arena with { Ammo = 0 }).Valid);
        Assert.True((Arena with { Phase = DuelPhase.Won, Ammo = 0 }).Valid);
        Assert.Equal(3f, DuelState.RatSpeed);
        Assert.Equal(1.25d, DuelState.ResultSeconds);
    }

    [Fact]
    public void AHitKeepsBothPlayersInTheRoomWithTheSpentShotRemoved()
    {
        Assert.Equal(.3d, DuelState.HitSeconds);
        foreach (var phase in Enum.GetValues<DuelPhase>())
            Assert.Equal(phase is DuelPhase.Active or DuelPhase.Hit, (Arena with { Phase = phase }).InRoom);
        for (int ammo = 0; ammo <= byte.MaxValue; ammo++)
        {
            var live = Arena with { Ammo = (byte)ammo };
            Assert.Equal(ammo is >= 1 and <= DuelState.MaxShots, live.Valid);
            Assert.Equal(ammo < DuelState.MaxShots, (live with { Phase = DuelPhase.Hit }).Valid);
        }
    }

    [Fact]
    public void AShotNamesItsRoundAndDuelWhileAChallengeCarriesNeither()
    {
        var request = new DuelRequest { Target = Arena.Gun, Dz = 1, Until = Arena.Until };
        Assert.False(request.Valid);
        Assert.True((request with { Target = Arena.Rat, Until = 0 }).Valid);
        for (byte ammo = 1; ammo <= DuelState.MaxShots + 1; ammo++)
        {
            Assert.Equal(ammo <= DuelState.MaxShots, (request with { Shot = ammo }).Valid);
            Assert.False((request with { Shot = ammo, Until = 0 }).Valid);
        }
    }
}
