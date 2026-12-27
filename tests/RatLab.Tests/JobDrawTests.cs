using System;
using System.Collections.Generic;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class JobDrawTests
{
    private static int Group(Job job) => job switch
    {
        Job.Fighter or Job.Trickster => 0,
        Job.Scout or Job.Glider => 1,
        Job.Medium or Job.Shaman or Job.Magician => 2,
        _ => throw new ArgumentException("Not a rat role.")
    };

    [Fact]
    public void EverySupportedTeamSizeCoversDutiesBeforeRepeatingJobs()
    {
        var random = new Random(42);
        for (int count = 0; count <= 31; count++)
        {
            var ids = Enumerable.Range(0, count).Select(i => (ulong)i * 13).ToArray();
            var original = ids.ToArray();
            for (int trial = 0; trial < 128; trial++)
            {
                var jobs = JobDraw.Rats(ids, random.Next);
                Assert.Equal(original, ids);
                Assert.Equal(original, jobs.Keys.OrderBy(id => id));
                Assert.Equal(Math.Min(count, 7), jobs.Values.Distinct().Count());
                if (count is 1 or 2)
                    Assert.Single(jobs.Values, job => Group(job) == 1);
                if (count <= 7)
                {
                    var sizes = new int[3];
                    foreach (var job in jobs.Values)
                        sizes[Group(job)]++;
                    Assert.True(sizes.Max() - sizes.Min() <= 1);
                }
                else
                {
                    foreach (var job in new[] { Job.Magician, Job.Shaman, Job.Medium })
                        Assert.Equal(1, jobs.Values.Count(j => j == job));
                    foreach (var job in new[] { Job.Scout, Job.Trickster, Job.Fighter, Job.Glider })
                        Assert.InRange(jobs.Values.Count(j => j == job), (count - 3) / 4, count / 4);
                }
            }
        }
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 20)]
    [InlineData(3, 72)]
    public void ExhaustiveSmallTeamDrawsDoNotFavorTheHost(int size, int expected)
    {
        var ids = Enumerable.Range(0, size).Select(i => (ulong)i).ToArray();
        var results = new HashSet<string>();
        var duties = new int[size, 3];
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
            var jobs = JobDraw.Rats(ids, Pick);
            results.Add(string.Join("/", ids.Select(id => jobs[id])));
            foreach (var id in ids)
                duties[id, Group(jobs[id])]++;
        }
        Assert.Equal(expected, results.Count);
        for (int i = 0; i < size; i++)
        {
            int rangerPaths = size < 3 ? paths / size : paths / 3;
            Assert.Equal(rangerPaths, duties[i, 1]);
            Assert.Equal((paths - rangerPaths) / 2, duties[i, 0]);
            Assert.Equal(duties[i, 0], duties[i, 2]);
        }
    }

    [Fact]
    public void AllChefStylesAreDrawnBeforeAnyRepeatsInEachBatch()
    {
        var random = new Random(35);
        for (int count = 0; count <= 31; count++)
        {
            var ids = Enumerable.Range(0, count).Select(i => (ulong)i).ToArray();
            var styles = JobDraw.Chefs(ids, random.Next);
            foreach (var group in ids.Chunk(3))
                Assert.Equal(group.Length, group.Select(id => styles[id]).Distinct().Count());
        }
    }

    [Fact]
    public void DrawingAgainDoesNotChangeAnExistingTeam()
    {
        var ids = new ulong[] { 9, 0, 7, 3, 29, 14, 90 };
        var first = JobDraw.Rats(ids, _ => 0);
        var before = first.ToArray();
        var second = JobDraw.Rats(ids, count => count - 1);
        Assert.Equal(before, first.ToArray());
        Assert.NotEqual(first.Values.ToArray(), second.Values.ToArray());
        Assert.Equal(7, second.Values.Distinct().Count());
    }

    [Fact]
    public void RejectsRepeatedIdsAndInvalidRandomIndices()
    {
        var ids = new ulong[] { 2, 7, 2 };
        Assert.Throws<ArgumentException>(() => JobDraw.Rats(ids, _ => 0));
        Assert.Throws<ArgumentException>(() => JobDraw.Chefs(ids, _ => 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobDraw.Rats(ids, _ => -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobDraw.Rats(ids, limit => limit));
    }
}
