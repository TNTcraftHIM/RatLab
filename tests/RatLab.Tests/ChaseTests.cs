using System;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class ChaseTests
{
    [Fact]
    public void RejectBadOrOverlappingSlotsAtTheNetworkBoundary()
    {
        Assert.True(Seating.Valid(0));
        Assert.False(Seating.Valid(-1));
        Assert.False(Seating.Valid(7));
        Assert.False(Seating.Valid(3 | (3 << 3)));
        Assert.False(Seating.Valid(1 << 3));
    }
    [Fact]
    public void StorageTableAndCageCanNeverShareTheSameRoute()
    {
        var random = new Random(42);
        for (int previous = 0; previous <= Seating.Sites; previous++)
            for (int trial = 0; trial < 100; trial++)
            {
                int layout = Seating.Draw(true, true, previous, random.Next, storageCage: true);
                Assert.False(Seating.Uses(layout, 3));
                Assert.NotEqual(previous, Seating.Site(layout, 0));
                Assert.Equal(5, Enumerable.Range(0, 5).Select(i => Seating.Site(layout, i)).Distinct().Count());
            }
    }

    [Fact]
    public void FourDistinctTapsInTheSameGrip()
    {
        var bar = new Struggle();
        Assert.True(bar.Press(10, 3));
        Assert.False(bar.Press(10, 3.05));
        Assert.Equal(1, bar.Count(10, 3.1));
        Assert.True(bar.Press(10, 3.2));
        Assert.True(bar.Press(10, 3.4));
        Assert.Equal(3, bar.Count(10, 3.4));
        Assert.True(bar.Press(10, 3.6));
        Assert.Equal(Struggle.Required, bar.Count(10, 3.6));
        Assert.Equal(0, bar.Count(11, 3.6));
        Assert.True(bar.Press(11, 3.7));
        Assert.Equal(1, bar.Count(11, 3.7));
        Assert.Equal(0, bar.Count(11, 5));
        Assert.True(bar.Press(11, 5));
        Assert.Equal(1, bar.Count(11, 5));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void DifferentStationsNeverShareATable(bool goals, bool ritual)
    {
        var random = new Random(72);
        int previous = 0;
        for (int i = 0; i < 1000; i++)
        {
            int layout = Seating.Draw(goals, ritual, previous, random.Next);
            Assert.True(Seating.Valid(layout));
            var places = Enumerable.Range(0, Seating.Objects).Select(j => Seating.Site(layout, j)).ToArray();
            Assert.Equal(ritual, places[0] != 0);
            if (ritual)
                Assert.NotEqual(Seating.Site(previous, 0), places[0]);
            else
                places[0] = 1;
            if (goals)
            {
                Assert.Equal(5, places.Distinct().Count());
                foreach (var site in places)
                    Assert.InRange(site, 1, 6);
            }
            else
                Assert.All(places.Skip(1), p => Assert.Equal(0, p));
            previous = layout;
        }
    }
}
