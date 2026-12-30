using System;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class SiteRangeTests
{
    // 独立按落点核对。不能把“固定酒瓶”当成“先抽全部再把酒瓶放回去”。
    private static bool Allowed(FixedSites keep, int plan)
    {
        int Site(int station) => Seating.Site(Seating.Compose(0, plan), station);
        if (keep.HasFlag(FixedSites.Walls) && (Site(5) != 17 || Site(6) != 18))
            return false;
        if (keep.HasFlag(FixedSites.Equipment) &&
            (Site(7) != 19 || Site(8) != 22 || Site(9) != 25 || Site(10) != 28 || Site(11) != 33 || Site(12) != 36))
            return false;
        return !keep.HasFlag(FixedSites.Safe) || Site(11) == 33;
    }

    [Theory]
    [InlineData(0, 384)]
    [InlineData(1, 96)]
    [InlineData(2, 32)]
    [InlineData(3, 8)]
    [InlineData(4, 128)]
    [InlineData(5, 32)]
    [InlineData(6, 32)]
    [InlineData(7, 8)]
    [InlineData(0, 256, true)]
    [InlineData(1, 64, true)]
    [InlineData(2, 32, true)]
    [InlineData(3, 8, true)]
    [InlineData(4, 96, true)]
    [InlineData(5, 24, true)]
    [InlineData(6, 32, true)]
    [InlineData(7, 8, true)]
    public void EveryPlanCanEnterEveryScopeWithoutRepeatsOrRerolls(int mask, int count, bool islandMoved = false)
    {
        var keep = (FixedSites)mask;
        var plans = Enumerable.Range(1, 384).Where(plan => Allowed(keep, plan) &&
            (!islandMoved || Seating.Site(Seating.Compose(0, plan), 12) != 37)).ToArray();
        Assert.Equal(count, plans.Length);
        if (!islandMoved)
            Assert.Equal(count, Seating.Count(keep));
        bool multipleSets = plans.Select(plan => (plan - 1) / 32).Distinct().Skip(1).Any();
        foreach (int last in Enumerable.Range(0, 385))
        {
            var remaining = plans.Where(plan => last == 0 ||
                (plan % 8 != last % 8 && (!multipleSets || (plan - 1) / 32 != (last - 1) / 32))).ToHashSet();
            int paths = remaining.Count;
            Assert.NotEmpty(remaining);
            for (int path = 0; path < paths; path++)
            {
                int cursor = path, branches = 1;
                int Pick(int choices)
                {
                    Assert.InRange(choices, 2, 12);
                    branches *= choices;
                    int index = cursor % choices;
                    cursor /= choices;
                    return index;
                }
                int previous = Seating.Compose(6, last);
                int layout = Seating.Draw(true, false, previous, Pick, keep: keep, islandMoved: islandMoved);
                Assert.Equal(paths, branches);
                Assert.Equal(0, layout & 7);
                Assert.True(Seating.Valid(layout));
                Assert.True(remaining.Remove(layout >> 3));
                if (last != 0)
                {
                    cursor = path;
                    branches = 1;
                    Assert.Equal(layout, Seating.Draw(true, false, previous | 0x1000, Pick, keep: keep, islandMoved: islandMoved));
                    Assert.Equal(paths, branches);
                }
            }
            Assert.Empty(remaining);
        }
    }

    [Fact]
    public void EachMapAcceptsOnlyBottleSitesWithTheirOriginalSurface()
    {
        for (int plan = 0; plan <= 384; plan++)
            for (int altar = 0; altar <= 6; altar++)
                foreach (bool oven in new[] { true, false })
                {
                    int layout = Seating.SetOven(Seating.Compose(altar, plan), oven);
                    if (!Seating.Valid(layout))
                        continue;
                    int bottle = Seating.Site(layout, 12);
                    Assert.True(Seating.FitsMap(layout, false, false));
                    Assert.Equal(bottle != 38, Seating.FitsMap(layout, true, false));
                    Assert.Equal(bottle != 37, Seating.FitsMap(layout, false, true));
                }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OnlyMovableEquipmentGetsAnIndependentFinalOvenDraw(bool longTableMoved)
    {
        foreach (int mask in Enumerable.Range(0, 8))
        {
            var keep = (FixedSites)mask;
            int plans = Enumerable.Range(1, 384).Count(plan => Allowed(keep, plan) &&
                (!longTableMoved || Seating.Site(Seating.Compose(0, plan), 12) != 38));
            int options = keep.HasFlag(FixedSites.Equipment) ? 1 : 2;
            for (int path = 0; path < plans; path++)
            {
                int cursor = path, branches = 1;
                int Pick(int count)
                {
                    branches *= count;
                    int choice = cursor % count;
                    cursor /= count;
                    return choice;
                }
                int original = Seating.Draw(true, false, 0, Pick, keep: keep, longTableMoved: longTableMoved);
                Assert.Equal(plans, branches);
                for (int oven = 0; oven < options; oven++)
                {
                    cursor = path + plans * oven;
                    branches = 1;
                    int layout = Seating.Draw(true, false, 0, Pick, keep: keep, longTableMoved: longTableMoved, annexOven: true);
                    Assert.Equal(plans * options, branches);
                    Assert.Equal(original | (oven << 12), layout);
                }
            }
        }
    }

    [Fact]
    public void MasterOffAndReviveCircleRemainIndependentOfEveryRange()
    {
        foreach (int mask in Enumerable.Range(0, 8))
            foreach (int previous in Enumerable.Range(0, 3080).Where(Seating.Valid))
                foreach (bool cage in new[] { true, false })
                {
                    var keep = (FixedSites)mask;
                    int Pick(int choices) => choices - 1;
                    Assert.Equal(0, Seating.Draw(false, false, previous, _ => throw new InvalidOperationException(),
                        cage, keep, annexOven: true));
                    int altar = Seating.Draw(false, true, previous, Pick, cage, keep, annexOven: true);
                    Assert.InRange(altar, 1, 6);
                    Assert.NotEqual(previous & 7, altar);
                    if (cage)
                        Assert.NotEqual(3, altar);
                    int layout = Seating.Draw(true, true, previous, Pick, cage, keep);
                    Assert.Equal(altar, layout & 7);
                    Assert.Equal(layout >> 3, Seating.Draw(true, false, previous, Pick, cage, keep) >> 3);
                }
    }
}
