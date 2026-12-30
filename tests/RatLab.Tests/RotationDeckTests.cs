using System;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class RotationDeckTests
{
    private static readonly Job[] Unique =
    {
        Job.Fighter, Job.Shaman, Job.Medium, Job.Magician, Job.Puppeteer, Job.Wisp, Job.Packer, Job.Tarot
    };
    private static readonly Job[] Repeatable = { Job.Trickster, Job.Glider, Job.Scout };
    private static readonly Job[] Skills = Unique.Concat(Repeatable).ToArray();

    [Fact]
    public void EverySwitchAndFixedRoleCombinationOffersExactlyTheAllowedOpeningSkills()
    {
        for (int mask = 0; mask < 1 << Skills.Length; mask++)
        {
            var enabled = Skills.Where((skill, i) => (mask & (1 << i)) != 0).ToArray();
            for (int occupied = 0; occupied < 1 << Unique.Length; occupied++)
            {
                var taken = Unique.Where((skill, i) => (occupied & (1 << i)) != 0).ToArray();
                var roster = taken.Concat(Repeatable).Append(Job.Wildcard).ToArray();
                var expected = enabled.Except(taken).DefaultIfEmpty(Job.None).OrderBy(job => job).ToArray();
                var actual = Enumerable.Range(0, expected.Length).Select(index =>
                    new RotationDeck(roster, enabled.Contains, limit =>
                    {
                        Assert.Equal(expected.Length, limit);
                        return index;
                    }).Next());
                Assert.Equal(expected, actual.OrderBy(job => job));
            }
        }
    }

    [Theory]
    [InlineData((int)Job.Magician)]
    [InlineData((int)Job.Puppeteer)]
    [InlineData((int)Job.Packer)]
    public void TeamSkillsRequireAnotherRatAndAnOrdinaryTeammateCounts(int number)
    {
        var skill = (Job)number;
        bool Enabled(Job job) => job == skill;
        var solo = new RotationDeck(new[] { Job.Wildcard, Job.Chef, Job.Ghost }, Enabled, _ => 0);
        Assert.Equal(Job.None, solo.Next());
        var pair = new RotationDeck(new[] { Job.Wildcard, Job.None }, Enabled, _ => 0);
        Assert.Equal(skill, pair.Next());
    }

    [Theory]
    [InlineData((int)Job.Fighter)]
    [InlineData((int)Job.Trickster)]
    [InlineData((int)Job.Wisp)]
    [InlineData((int)Job.Tarot)]
    public void SoloWildcardCanRollIndependentSkillsButNotTeamSkills(int number)
    {
        var skill = (Job)number;
        var deck = new RotationDeck(new[] { Job.Wildcard },
            job => job == skill || job is Job.Puppeteer or Job.Magician or Job.Packer, limit => limit - 1);
        Assert.Equal(skill, deck.Next());
        Assert.Equal(Job.None, deck.Next());
        Assert.Equal(skill, deck.Next());
    }

    [Theory]
    [InlineData(false, 10)]
    [InlineData(true, 11)]
    public void WildcardCanBorrowPackerOnlyWhenEnabled(bool allSkills, int count)
    {
        var roster = new[] { Job.Wildcard, Job.None };
        var expected = Skills.Where(job => allSkills || job != Job.Packer).OrderBy(job => job);
        Func<Job, bool> enabled = allSkills ? Skills.Contains : null;
        var openings = Enumerable.Range(0, count).Select(index =>
            new RotationDeck(roster, enabled, limit =>
            {
                Assert.Equal(count, limit);
                return index;
            }).Next());
        Assert.Equal(expected, openings.OrderBy(job => job));
    }

    [Theory]
    [InlineData(1, (int)Job.Wisp)]
    [InlineData(2, (int)Job.Wisp)]
    [InlineData(1, (int)Job.Tarot)]
    [InlineData(2, (int)Job.Tarot)]
    public void WildcardCannotBorrowAUniqueSkillAlreadyAssignedToATeammate(int slots, int number)
    {
        var skill = (Job)number;
        bool Enabled(Job job) => job == skill || job == Job.Wildcard;
        var jobs = JobDraw.Rats(new ulong[] { 0, 1 }, _ => 0, Enabled, slots);
        Assert.Single(jobs.Values, job => job == Job.Wildcard);
        Assert.Equal(slots - 1, jobs.Values.Count(job => job == skill));
        var deck = new RotationDeck(jobs.Values, Enabled, _ => 0);
        var opening = slots == 1 ? skill : Job.None;
        Assert.Equal(opening, deck.Next());
        Assert.Equal(Job.None, deck.Next());
        Assert.Equal(opening, deck.Next());
    }

    [Fact]
    public void EverySkillCanChangeToAnyOtherSkillOrAnEmptyTurn()
    {
        var roster = new[] { Job.Wildcard, Job.None };
        for (int first = 0; first < Skills.Length; first++)
        {
            var next = new Job[Skills.Length];
            Job opening = Job.None;
            for (int second = 0; second < Skills.Length; second++)
            {
                int calls = 0;
                var deck = new RotationDeck(roster, _ => true, limit =>
                {
                    Assert.Equal(Skills.Length, limit);
                    return calls++ == 0 ? first : second;
                });
                opening = deck.Next();
                Assert.Contains(opening, Skills);
                next[second] = deck.Next();
                if (next[second] == Job.None)
                    Assert.Contains(deck.Next(), Skills);
            }
            var expected = Skills.Where(job => job != opening).Append(Job.None);
            Assert.Equal(expected.OrderBy(job => job), next.OrderBy(job => job));
        }
    }

    [Fact]
    public void OneSkillAlternatesWithEmptyTurnsAndNoSkillsStayEmptyWithoutRetries()
    {
        static int Unexpected(int _) => throw new InvalidOperationException("No random choice needed.");
        var roster = new[] { Job.Wildcard };
        var single = new RotationDeck(roster, job => job == Job.Scout, Unexpected);
        var empty = new RotationDeck(roster, job => job == Job.Wildcard, Unexpected);
        for (int i = 0; i < 32; i++)
        {
            Assert.Equal(i % 2 == 0 ? Job.Scout : Job.None, single.Next());
            Assert.Equal(Job.None, empty.Next());
        }
    }
}
