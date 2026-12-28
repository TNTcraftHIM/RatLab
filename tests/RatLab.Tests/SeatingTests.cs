using System;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SeatingTests
{
    [Fact]
    public void NetworkAcceptsOnlyKnownAltarsAndWholePlans()
    {
        for (int layout = 0; layout < 512; layout++)
            Assert.Equal(layout % 8 <= 6 && layout / 8 <= 32, Seating.Valid(layout));
        Assert.False(Seating.Valid(-1));
        Assert.False(Seating.Valid(int.MinValue));
        Assert.False(Seating.Valid(int.MaxValue));
    }

    [Theory]
    [InlineData(0, 0, 0, 0, 0)]
    [InlineData(1, 7, 8, 9, 14)]
    [InlineData(2, 8, 10, 12, 14)]
    [InlineData(3, 10, 7, 9, 14)]
    [InlineData(4, 7, 9, 12, 14)]
    [InlineData(5, 9, 8, 12, 14)]
    [InlineData(6, 12, 10, 9, 14)]
    [InlineData(7, 8, 7, 12, 14)]
    [InlineData(8, 10, 8, 9, 14)]
    public void PlanNumberSelectsOnlyItsReviewedStations(int plan, int bell, int phone, int ring, int computer)
    {
        var walls = plan == 0 ? new[] { (0, 0) } : new[] { (17, 18), (15, 18), (17, 16), (15, 16) };
        foreach (var (alarm, cables) in walls)
        {
            for (int altar = 0; altar <= Seating.Altars; altar++)
            {
                int layout = Seating.Compose(altar, plan);
                Assert.Equal(plan * 8 + altar, layout);
                var sites = Enumerable.Range(0, Seating.Objects).Select(i => Seating.Site(layout, i)).ToArray();
                Assert.Equal(new[] { altar, bell, phone, ring, computer, alarm, cables }, sites);
                Assert.Distinct(sites.Where(site => site != 0));
                Assert.Equal(altar == 3, Seating.Uses(layout, 3));
            }
            plan += 8;
        }
    }

    [Fact]
    public void EveryValidLayoutAvoidsTheTwoEnclosedShelves()
    {
        foreach (int layout in Enumerable.Range(0, 264).Where(Seating.Valid))
        {
            Assert.False(Seating.Uses(layout, 11));
            Assert.False(Seating.Uses(layout, 13));
            if (layout >> 3 == 0)
                continue;
            Assert.Contains(Seating.Site(layout, 1), new[] { 7, 8, 9, 10, 12 });
            Assert.Contains(Seating.Site(layout, 2), new[] { 7, 8, 9, 10 });
            Assert.Contains(Seating.Site(layout, 3), new[] { 9, 12 });
            Assert.Equal(14, Seating.Site(layout, 4));
        }
    }

    [Fact]
    public void PlansUseDistinctSurfacesAndSplitRingLocationsEvenly()
    {
        var layouts = Enumerable.Range(1, Seating.Plans).Select(plan => Seating.Compose(0, plan)).ToArray();
        Assert.Equal(32, layouts.Length);
        Assert.Distinct(layouts.Select(layout =>
            string.Join(",", Enumerable.Range(1, 6).Select(i => Seating.Site(layout, i)).OrderBy(site => site))));
        foreach (int site in new[] { 9, 12 })
            Assert.Equal(16, layouts.Count(layout => Seating.Site(layout, 3) == site));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void EveryAllowedDrawOccursOnceWithoutRepeatsOrStorageCageConflicts(bool goals, bool ritual)
    {
        foreach (bool storageCage in new[] { false, true })
            foreach (int previous in Enumerable.Range(0, 264).Where(Seating.Valid))
            {
                int lastAltar = Math.Max(1, previous % 8);
                var expected = (from altar in Enumerable.Range(0, Seating.Altars + 1)
                                from plan in Enumerable.Range(0, Seating.Plans + 1)
                                where (altar != 0) == ritual && altar != lastAltar
                                where !storageCage || altar != 3
                                where (plan != 0) == goals
                                where !goals || previous < 8 || plan % 8 != previous / 8 % 8
                                select Seating.Compose(altar, plan)).ToHashSet();

                int paths = expected.Count;
                for (int path = 0; path < paths; path++)
                {
                    int cursor = path, branches = 1;
                    int Pick(int count)
                    {
                        Assert.InRange(count, 1, Seating.Plans);
                        branches *= count;
                        int index = cursor % count;
                        cursor /= count;
                        return index;
                    }
                    int layout = Seating.Draw(goals, ritual, previous, Pick, storageCage);
                    Assert.Equal(paths, branches);
                    Assert.True(expected.Remove(layout), $"Unexpected or repeated draw {layout} after {previous}");
                }
                Assert.Empty(expected);
            }
    }

    [Fact]
    public void MovingTheRingDependsOnlyOnItsStation()
    {
        for (int a = 0; a <= Seating.Plans; a++)
            for (int b = 0; b <= Seating.Plans; b++)
            {
                int first = Seating.Compose(2, a), next = Seating.Compose(4, b);
                Assert.Equal(Seating.Site(first, 3) != Seating.Site(next, 3), Seating.RingMoved(first, next));
            }
        Assert.True(Seating.RingMoved(Seating.Compose(1, 3), 0));
        Assert.True(Seating.RingMoved(Seating.Compose(1, 3), Seating.Compose(6, 7)));
        Assert.False(Seating.RingMoved(Seating.Compose(1, 3), Seating.Compose(6, 8)));
    }
}
