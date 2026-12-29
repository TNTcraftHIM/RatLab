using System;
using System.Globalization;
using System.IO;
using System.Linq;
using RatLab.Advanced;
using RatLab.QoL;
using Xunit;

namespace RatLab.Tests;

// 只验规则上界。分配、储备恢复和额外消耗的组合不等于真人胜率。
public class PartyBudgetTests
{
    private static ulong[] Seats(int rats) => Enumerable.Range(0, rats).Select(id => (ulong)id).ToArray();

    [Fact]
    public void EachRoomExampleFollowsTheRealDrawAndTheCurrentDefaults()
    {
        var source = typeof(PartyBudgetTests).Assembly.GetManifestResourceStream("party-v25.csv");
        Assert.NotNull(source);
        using var reader = new StreamReader(source);
        Assert.NotNull(reader.ReadLine());
        var defaults = Tuning.Defaults;
        var random = new Random(2323);
        for (int total = 18; total <= Teams.MaxSeats; total++)
        {
            var row = reader.ReadLine();
            Assert.NotNull(row);
            var cells = row.Split(',').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            int rats = total - 1;
            var seats = Seats(rats);
            int repeats = rats - JobDraw.Roles.Count(j => !JobDraw.CanRepeat(j));
            int types = JobDraw.Roles.Count(JobDraw.CanRepeat);
            int first = repeats / types, last = (repeats + types - 1) / types;
            double coverage = 100d * last * defaults.Scout;
            int period = defaults.Scout + defaults.ScoutRest + defaults.Scout * defaults.ScoutRecharge;
            int threshold = Enumerable.Range(1, rats).First(i => Rescue.Duration(4f, rats, i) < 4f);
            double extra = defaults.HuntSeconds * HuntRules.Pressure(HuntRules.MaxTier) / 100d;
            Assert.Equal(new double[]
            {
                total, rats, rats - 3, Math.Round(300d / rats, 1), Math.Round(600d / rats, 1), repeats,
                first, last, Math.Round(coverage / period, 1), Math.Round(coverage / (period - defaults.ScoutRest + 8), 1),
                threshold, HuntRules.MaxTier, extra, Math.Round(extra * (rats - HuntRules.MaxTier) / 120d, 3)
            }, cells);
            for (int draw = 0; draw < 256; draw++)
            {
                var all = JobDraw.Rats(seats, random.Next, fill: true).Values;
                Assert.Equal(repeats, all.Count(JobDraw.CanRepeat));
                foreach (var job in JobDraw.Roles)
                {
                    int count = all.Count(j => j == job);
                    if (JobDraw.CanRepeat(job))
                        Assert.InRange(count, first, last);
                    else
                        Assert.Equal(1, count);
                }
                foreach (int limit in new[] { 3, 6 })
                {
                    var roles = JobDraw.Rats(seats, random.Next, slots: limit).Values;
                    var groups = roles.Where(j => j != Job.None).GroupBy(JobDraw.Duty).ToArray();
                    Assert.Equal(3, groups.Length);
                    Assert.All(groups, group => Assert.Equal(limit / 3, group.Count()));
                }
            }
        }
        Assert.Null(reader.ReadLine());
    }

    [Fact]
    public void AllRolesCanStillLeaveTheWildcardWithoutASkill()
    {
        var random = new Random(42);
        var assignments = JobDraw.Rats(Seats(31), random.Next, job => !JobDraw.CanRepeat(job), fill: true);
        Assert.Equal(25, assignments.Values.Count(job => job == Job.None));
        var deck = new RotationDeck(assignments.Values, job => !JobDraw.CanRepeat(job), random.Next);
        Assert.Equal(Job.None, deck.Next());
        var scoutsOnly = JobDraw.Rats(Seats(31), random.Next, job => !JobDraw.CanRepeat(job) || job == Job.Scout, fill: true);
        Assert.Equal(25, scoutsOnly.Values.Count(job => job == Job.Scout));
    }
}
