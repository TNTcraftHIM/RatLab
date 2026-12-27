using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SeatingTests
{
    [Fact]
    public void OnlyRemovingTheRingStationReturnsTheRingToItsOriginalBox()
    {
        int first = Seating.Draw(true, true, 0, _ => 0);
        int next = Seating.Draw(true, true, first, n => n - 1);
        int ritualOnly = Seating.Draw(false, true, next, _ => 0);

        Assert.True(Seating.ReturnRing(first, 0));
        Assert.True(Seating.ReturnRing(next, ritualOnly));
        Assert.False(Seating.ReturnRing(first, first));
        Assert.False(Seating.ReturnRing(first, next));
        Assert.False(Seating.ReturnRing(ritualOnly, 0));
        Assert.False(Seating.ReturnRing(0, next));
    }
}
