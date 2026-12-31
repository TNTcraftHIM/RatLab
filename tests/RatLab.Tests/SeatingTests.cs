using System;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SeatingTests
{
    private const int OvenBit = 0x1000;

    [Fact]
    public void LoadingRampKeepsTheRitualClearWithoutChangingOtherLayouts()
    {
        foreach (bool storageCage in new[] { false, true })
            foreach (int previous in Enumerable.Range(0, Seating.Altars + 1))
            {
                int[] allowed = Enumerable.Range(1, Seating.Altars)
                    .Where(n => n != Math.Max(1, previous) && n != 5 && n != 6 && (!storageCage || n != 3)).ToArray();
                for (int i = 0; i < allowed.Length; i++)
                {
                    int calls = 0;
                    int Pick(int count)
                    {
                        Assert.Equal(allowed.Length, count);
                        calls++;
                        return i;
                    }
                    int drawn = Seating.Draw(false, true, previous, Pick, storageCage, eastRamp: true);
                    Assert.Equal(1, calls);
                    Assert.Equal(allowed[i], Seating.Site(drawn, 0));
                    Assert.True(Seating.FitsMap(drawn, false, true, eastRamp: true));
                }
            }

        Assert.True(Seating.FitsMap(0, false, true, eastRamp: true));
        Assert.True(Seating.FitsMap(Seating.Compose(5, 0), false, true));
        Assert.False(Seating.FitsMap(Seating.Compose(5, 0), false, true, eastRamp: true));
        Assert.True(Seating.FitsMap(Seating.Compose(6, 0), false, false));
        Assert.False(Seating.FitsMap(Seating.Compose(6, 0), false, false, eastRamp: true));
        int moving = 0;
        for (int plan = 1; plan <= Seating.Plans; plan++)
        {
            int draw = Seating.Compose(2, plan);
            bool supported = Seating.Site(draw, 12) != 37;
            Assert.Equal(supported, Seating.FitsMap(draw, false, true, eastRamp: true));
            Assert.False(Seating.FitsMap(Seating.Compose(5, plan), false, true, eastRamp: true));
            Assert.False(Seating.FitsMap(Seating.Compose(6, plan), false, false, eastRamp: true));
            if (supported)
                moving++;
        }
        Assert.Equal(256, moving);
    }

    [Fact]
    public void NetworkAcceptsOnlyKnownAltarsAndWholePlans()
    {
        Assert.Equal(384, Seating.Plans);
        for (int layout = 0; layout < 2 * OvenBit; layout++)
        {
            int plan = (layout % OvenBit) / 8;
            bool allowed = layout % 8 <= 6 && plan <= 384 && (layout < OvenBit || plan > 0);
            Assert.Equal(allowed, Seating.Valid(layout));
        }
        for (int bit = 13; bit < 32; bit++)
            Assert.False(Seating.Valid((1 << bit) | OvenBit | 8));
        Assert.False(Seating.Valid(-1));
        Assert.False(Seating.Valid(int.MinValue));
        Assert.False(Seating.Valid(int.MaxValue));
    }

    [Fact]
    public void MovingTheStorageOvenKeepsEveryOriginalStationAndAltar()
    {
        for (int plan = 1; plan <= 384; plan++)
            for (int altar = 0; altar <= 6; altar++)
            {
                int original = plan * 8 + altar;
                int moved = original | OvenBit;
                Assert.Equal(plan, Seating.Plan(moved));
                Assert.Equal(moved, Seating.SetOven(original, true));
                Assert.Equal(moved, Seating.SetOven(moved, true));
                Assert.Equal(original, Seating.SetOven(moved, false));
                Assert.False(Seating.AnnexOven(original));
                Assert.True(Seating.AnnexOven(moved));
                Assert.False(Seating.RingMoved(original, moved));
                for (int i = 0; i < Seating.Objects; i++)
                    Assert.Equal(Seating.Site(original, i), Seating.Site(moved, i));
            }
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
                var extras = plan == 0 ? new int[6] : new[] { 19, 22, 25, 28, 33, 36 };
                Assert.Equal(new[] { altar, bell, phone, ring, computer, alarm, cables }.Concat(extras), sites);
                Assert.Distinct(sites.Where(site => site != 0));
                Assert.Equal(altar == 3, Seating.Uses(layout, 3));
            }
            plan += 8;
        }
    }

    [Fact]
    public void ExtendedLayoutsKeepTheReviewedTablesAndAvoidOverlappingObjects()
    {
        foreach (int layout in Enumerable.Range(0, 3080).Where(Seating.Valid))
        {
            Assert.False(Seating.Uses(layout, 11));
            Assert.False(Seating.Uses(layout, 13));
            Assert.False(Seating.Uses(layout, 27));
            if (layout >> 3 == 0)
                continue;
            int primary = Seating.Compose(layout % 8, (layout / 8 - 1) % 32 + 1);
            var row = Enumerable.Range(0, Seating.Objects).Select(i => Seating.Site(layout, i)).ToArray();
            Assert.Distinct(row);
            for (int i = 0; i <= 5; i++)
                Assert.Equal(Seating.Site(primary, i), row[i]);
            if (Seating.Site(primary, 6) == 18)
                Assert.Equal(18, row[6]);
            else
                Assert.Contains(row[6], new[] { 16, 31, 32 });
            Assert.False(row[5] == 15 && row[6] == 32);
            Assert.False(row[8] == 24 && row[10] == 29);
            Assert.False(row[7] == 20 && row[12] == 36);
            Assert.InRange(row[7], 19, 21);
            Assert.InRange(row[8], 22, 24);
            Assert.InRange(row[9], 25, 26);
            Assert.InRange(row[10], 28, 30);
            Assert.InRange(row[11], 33, 35);
            Assert.InRange(row[12], 36, 38);
        }
    }

    [Fact]
    public void PlansUseDistinctSurfacesAndSplitRingLocationsEvenly()
    {
        var layouts = Enumerable.Range(1, Seating.Plans).Select(plan => Seating.Compose(0, plan)).ToArray();
        Assert.Equal(32, Seating.MainPlans);
        Assert.Equal(384, layouts.Length);
        Assert.Distinct(layouts.Select(layout =>
            string.Join(",", Enumerable.Range(1, Seating.Objects - 1).Select(i => Seating.Site(layout, i)).OrderBy(site => site))));
        foreach (int index in new[] { 3, 7, 8, 9, 10, 11, 12 })
        {
            var groups = layouts.GroupBy(layout => Seating.Site(layout, index)).ToArray();
            Assert.Equal(index is 3 or 9 ? 2 : 3, groups.Length);
            Assert.All(groups, group => Assert.Equal(layouts.Length / groups.Length, group.Count()));
        }
        Assert.Equal(new[] { 16, 18, 31, 32 }, layouts.Select(layout => Seating.Site(layout, 6)).Distinct().OrderBy(i => i));
        Assert.Equal(12, layouts.Select(layout =>
            string.Join(",", Enumerable.Range(7, 6).Select(i => Seating.Site(layout, i)))).Distinct().Count());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void EveryAllowedDrawOccursOnceWithoutRepeatsOrStorageCageConflicts(bool goals, bool ritual)
    {
        foreach (bool storageCage in new[] { false, true })
            foreach (int previous in Enumerable.Range(0, 3080).Where(Seating.Valid))
            {
                int lastAltar = Math.Max(1, previous % 8);
                int altars = !ritual ? 1 : storageCage && lastAltar != 3 ? 4 : 5;
                int plans = !goals ? 1 : previous < 8 ? 8 * 4 * 12 : 7 * 4 * 11;
                int paths = altars * plans;
                var seen = new bool[3080];
                for (int path = 0; path < paths; path++)
                {
                    int cursor = path, branches = 1;
                    int Pick(int count)
                    {
                        if (count < 1 || count > Seating.Plans)
                            Assert.Fail($"Invalid branch count {count}");
                        branches *= count;
                        int index = cursor % count;
                        cursor /= count;
                        return index;
                    }
                    int layout = Seating.Draw(goals, ritual, previous, Pick, storageCage);
                    int altar = layout % 8;
                    int plan = layout / 8;
                    bool repeats = goals && previous >= 8 && (plan % 8 == previous / 8 % 8 ||
                        (plan - 1) / 32 == (previous / 8 - 1) / 32);
                    if (branches != paths || !Seating.Valid(layout) || seen[layout] || repeats ||
                        (plan != 0) != goals || (altar != 0) != ritual || altar == lastAltar || storageCage && altar == 3)
                        Assert.Fail($"Unexpected or repeated draw {layout} after {previous} on path {path} of {paths}");
                    seen[layout] = true;
                }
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
