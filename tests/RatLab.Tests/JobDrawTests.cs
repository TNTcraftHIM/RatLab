using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class JobDrawTests
{
    private static readonly Job[] Roles =
    {
        Job.Scout, Job.Trickster, Job.Fighter, Job.Glider, Job.Shaman, Job.Medium, Job.Swapper
    };

    [Fact]
    public void CycleVisitsAllSevenRatRolesAndSkipsChefAndGhost()
    {
        Job previous = Job.None;
        foreach (var expected in Roles)
        {
            previous = JobDraw.Next(previous);
            Assert.Equal(expected, previous);
        }
        Assert.Equal(Job.Scout, JobDraw.Next(previous));
        Assert.Equal(Job.Scout, JobDraw.Next(Job.Chef));
        Assert.Equal(Job.Scout, JobDraw.Next(Job.Ghost));
    }

    [Fact]
    public void EveryRatRoleCanBeChosenDirectly()
    {
        var ids = Enumerable.Range(0, Roles.Length).Select(i => (ulong)i).ToArray();
        var result = JobDraw.Distribute(ids, Assignment.Choice, id => Roles[id], _ => throw new InvalidOperationException());
        Assert.Equal(Roles, ids.Select(id => result[id]));
    }

    [Fact]
    public void ChoiceIsTheDefaultAndKeepsRepeatedPreferences()
    {
        var ids = new ulong[] { 0, 17, 200 };
        var result = JobDraw.Distribute(ids, default, id => id == 17 ? Job.Scout : Job.Fighter,
            _ => throw new InvalidOperationException());

        Assert.Equal(Assignment.Choice, default(Assignment));
        Assert.Equal(new[] { Job.Fighter, Job.Scout, Job.Fighter }, ids.Select(id => result[id]));
    }

    [Fact]
    public void BalancedCoversEveryRoomSizeWithoutChangingPlayerOrder()
    {
        var random = new Random(42);
        for (int count = 0; count <= 31; count++)
        {
            var ids = Enumerable.Range(0, count).Select(i => (ulong)i * 13).ToArray();
            var before = ids.ToArray();
            var result = JobDraw.Distribute(ids, Assignment.Balanced, _ => throw new InvalidOperationException(), random.Next);

            Assert.Equal(before, ids);
            Assert.Equal(before, result.Keys.OrderBy(id => id));
            Assert.All(result.Values, job => Assert.Contains(job, Roles));
            foreach (var job in Roles)
                Assert.InRange(result.Values.Count(value => value == job), count / Roles.Length, (count + Roles.Length - 1) / Roles.Length);
        }
        Assert.Equal(Roles, JobDraw.Roles);
    }

    [Theory]
    [InlineData(1, 7)]
    [InlineData(2, 42)]
    [InlineData(3, 210)]
    public void EveryBalancedLineupIsEquallyLikelyIncludingTheFirstPlayer(int count, int expectedLineups)
    {
        // 把每次抽签的上限当作一位的进制，遍历小局全部随机路径，避免抽样误差。
        var ids = Enumerable.Range(0, count).Select(i => (ulong)i).ToArray();
        var lineups = new Dictionary<string, int>();
        int paths = 1;
        for (int path = 0; path < paths; path++)
        {
            int cursor = path;
            paths = 1;
            int Pick(int limit)
            {
                paths = checked(paths * limit);
                int index = cursor % limit;
                cursor /= limit;
                return index;
            }

            var result = JobDraw.Distribute(ids, Assignment.Balanced, _ => Job.None, Pick);
            string lineup = string.Join("/", ids.Select(id => result[id]));
            lineups[lineup] = lineups.GetValueOrDefault(lineup) + 1;
        }
        Assert.Equal(expectedLineups, lineups.Count);
        Assert.Single(lineups.Values.Distinct());
    }

    [Fact]
    public void EveryRoleCanReceiveTheExtraSeatInALargerRoom()
    {
        var ids = Enumerable.Range(0, Roles.Length + 1).Select(i => (ulong)i).ToArray();
        var repeated = new HashSet<Job>();
        for (int i = 0; i < Roles.Length; i++)
        {
            int next = i;
            var result = JobDraw.Distribute(ids, Assignment.Balanced, _ => Job.None, limit => next++ % limit);
            repeated.Add(result.Values.GroupBy(job => job).Single(group => group.Count() == 2).Key);
        }
        Assert.Equal(Roles.Length, repeated.Count);
    }

    [Fact]
    public void DuplicateIdsCannotReceiveMultipleSlots()
    {
        var ids = new ulong[] { 2, 7, 2 };
        foreach (var mode in new[] { Assignment.Choice, Assignment.Balanced })
            Assert.Throws<ArgumentException>(() => JobDraw.Distribute(ids, mode, _ => Job.Scout, _ => 0));
    }

    [Fact]
    public void ChoiceRejectsUnknownAndNonRatJobs()
    {
        foreach (var job in new[] { Job.None, Job.Chef, Job.Ghost, (Job)255 })
            Assert.Throws<ArgumentException>(() => JobDraw.Distribute(new ulong[] { 5 }, Assignment.Choice, _ => job, _ => 0));
    }

    [Fact]
    public void NewRoundDoesNotMutateThePreviousLineup()
    {
        var ids = new ulong[] { 0, 17, 93 };
        var first = JobDraw.Distribute(ids, Assignment.Choice, _ => Job.Scout, _ => 0);
        var second = JobDraw.Distribute(ids, Assignment.Balanced, _ => Job.Scout, _ => 0);
        Assert.All(first.Values, job => Assert.Equal(Job.Scout, job));
        Assert.Equal(3, second.Values.Distinct().Count());
    }

    [Fact]
    public void UnknownModeAndOutOfRangeRandomIndicesAreRejected()
    {
        var ids = new ulong[] { 0, 17 };
        Assert.Throws<ArgumentOutOfRangeException>(() => JobDraw.Distribute(ids, (Assignment)99, _ => Job.Scout, _ => 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobDraw.Distribute(ids, Assignment.Balanced, _ => Job.Scout, _ => -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobDraw.Distribute(ids, Assignment.Balanced, _ => Job.Scout, limit => limit));
    }
}
