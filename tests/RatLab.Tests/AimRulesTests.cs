using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class AimRulesTests
{
    // 实测鼠的角色半径 0.10 米。走路 1.2、冲刺 1.68 米/秒，见 docs/research/numbers.md「常用的原版量」。
    private const float Body = .1f, Sprint = 1.68f, Step = .02f;

    [Fact]
    public void TheDefaultRingIsTwoBodiesWide()
    {
        Assert.Equal(.2f, AimRules.RingRadius(Body), 5);
        Assert.Equal(.5, AimRules.RingSeconds);
        Assert.Equal(12f, AimRules.SpotRange);
    }

    [Theory]
    [InlineData(0f, 0f, true)]
    [InlineData(.29f, 0f, true)]
    [InlineData(.31f, 0f, false)]
    [InlineData(.2f, .2f, true)]
    [InlineData(.22f, .22f, false)]
    public void ARatTouchingTheRingCounts(float dx, float dz, bool inside) =>
        Assert.Equal(inside, AimRules.Touches(dx, 0, dz, Body));

    [Theory]
    [InlineData(1.5f, true)]
    [InlineData(-1.5f, true)]
    [InlineData(1.6f, false)]
    [InlineData(-1.6f, false)]
    public void TheRingReachesTableTopsAndTheFloorBelowThem(float dy, bool inside) =>
        Assert.Equal(inside, AimRules.Touches(0, dy, 0, Body));

    [Theory]
    [InlineData(10, .1f)]
    [InlineData(40, .4f)]
    public void TheHostCanResizeTheRing(byte tenths, float radius)
    {
        var saved = Tuning.Current;
        try
        {
            Tuning.Current.ExileRingTenths = tenths;
            Assert.Equal(radius, AimRules.RingRadius(Body), 5);
            Assert.True(AimRules.Touches(radius + Body - .01f, 0, 0, Body));
            Assert.False(AimRules.Touches(radius + Body + .01f, 0, 0, Body));
        }
        finally
        {
            Tuning.Current = saved;
        }
    }

    // 房主每个物理帧判一次。圈落在冲刺方向前方 distance 米，鼠从原点出发。
    private static bool Taken(float distance, float speed)
    {
        var ring = ExileRing.Drop(distance, 0, 0, now: 100);
        for (int step = 0; ; step++)
        {
            // 落下那一刻先判一次。之后每步先看到没到点，到点的那一步不再判，和 Exile.Watch 一个顺序。
            if (step > 0 && ring.Expired(100 + step * (double)Step))
                return false;
            if (AimRules.Touches(speed * step * Step - ring.X, 0, 0, Body))
                return true;
        }
    }

    [Fact]
    public void ARingDroppedJustAheadCatchesASprintingRat() => Assert.True(Taken(.8f, Sprint));

    [Fact]
    public void ARingDroppedFarAheadIsEmpty() => Assert.False(Taken(1.5f, Sprint));

    [Fact]
    public void AStillRatJustOutsideIsNotTaken() => Assert.False(Taken(.35f, 0));

    // 停留只按房主时钟算，和一秒判多少次、画面多少帧无关。
    [Theory]
    [InlineData(.49, false)]
    [InlineData(.5, true)]
    public void TheRingStaysForTheWholeLingerOnTheHostClock(double after, bool expired) =>
        Assert.Equal(expired, ExileRing.Drop(0, 0, 0, now: 100).Expired(100 + after));

    // 停留调成 0 秒，或客机收到时已经到点，圈都不该亮：不出感叹号，也不响警示音。
    [Fact]
    public void ARingWithNoLingerLeftIsNotAnnounced()
    {
        var ring = ExileRing.Drop(0, 0, 0, now: 100);
        Assert.True(AimRules.RingLit(ring.Until, 100));
        Assert.True(AimRules.RingLit(ring.Until, 100.49));
        Assert.False(AimRules.RingLit(ring.Until, 100.5));
        var saved = Tuning.Current;
        try
        {
            Tuning.Current.ExileStayTenths = 0;
            Assert.False(AimRules.RingLit(ExileRing.Drop(0, 0, 0, now: 100).Until, 100));
        }
        finally
        {
            Tuning.Current = saved;
        }
    }

    [Fact]
    public void ZeroLingerJudgesOnlyTheMomentItLands()
    {
        var saved = Tuning.Current;
        try
        {
            Tuning.Current.ExileStayTenths = 0;
            Assert.False(Taken(.35f, Sprint));
            Assert.False(Taken(.31f, Sprint));
            Assert.True(Taken(.29f, 0));
        }
        finally
        {
            Tuning.Current = saved;
        }
    }

    [Fact]
    public void TheRatNearestTheCentreIsTaken()
    {
        var near = AimRules.RingRank(.05f, 0, 9);
        var far = AimRules.RingRank(.2f, .1f, 3);
        Assert.True(near.CompareTo(far) < 0);
        Assert.True(AimRules.RingRank(.1f, 0, 3).CompareTo(AimRules.RingRank(0, .1f, 9)) < 0);
    }

    [Theory]
    [InlineData(null, 0ul, true, true)]
    [InlineData(5ul, 4ul, true, true)]
    [InlineData(5ul, 5ul, true, false)]
    [InlineData(0ul, 0ul, true, false)]
    [InlineData(5ul, 5ul, false, true)]
    public void TheSameSeatIsNotBanishedTwiceInARowWhileAnotherRatIsFree(ulong? last, ulong seat, bool others, bool allowed) =>
        Assert.Equal(allowed, AimRules.MayBanish(last, seat, others));

    [Fact]
    public void AMissedRingHalvesTheWaitFromThatMoment()
    {
        var clock = new ChefCooldown(7);
        clock.Spend(100, ChefStyle.Exile);
        double end = 100 + AimRules.RingSeconds;
        Assert.True(clock.Reduce(end, clock.Remaining(end) * .5f));
        Assert.Equal((Tuning.Defaults.ChefCd - .5f) / 2, clock.Remaining(end));
    }
}
