using System;
using System.Linq;
using System.Text.Json;
using RatLab.Advanced;
using RatLab.QoL;
using Xunit;

namespace RatLab.Tests;

// 只验规则上界。分配、储备恢复和额外消耗的组合不等于真人胜率。
public class PartyBudgetTests
{
    private static ulong[] Seats(int rats) => Enumerable.Range(0, rats).Select(id => (ulong)id).ToArray();

    [Fact]
    public void TheMediumBudgetDoesNotCreditRevivalAfterDeathAsAnActiveCast()
    {
        using var stream = typeof(PartyBudgetTests).Assembly.GetManifestResourceStream("abilities.json");
        using var guide = JsonDocument.Parse(stream);
        var medium = guide.RootElement.EnumerateArray().Single(role => role.GetProperty("id").GetString() == "medium");
        var move = Assert.Single(medium.GetProperty("moves").EnumerateArray());
        Assert.Equal("medium.project", move.GetProperty("id").GetString());
        Assert.Contains("死后还魂不计入这次发动", move.GetProperty("reason").GetString());

        var cases = move.GetProperty("cases").EnumerateArray().ToArray();
        var borrowed = Assert.Single(cases, branch => branch.GetProperty("results").EnumerateArray()
            .Any(result => result.GetString() == "inhabit"));
        Assert.Equal("离体后永久借尸", borrowed.GetProperty("name").GetString());
        var expired = Assert.Single(cases, branch => branch.GetProperty("name").GetString().StartsWith("超时"));
        Assert.True(expired.GetProperty("used").GetBoolean());
        Assert.Equal(new[] { "home", "pose", "remote" },
            expired.GetProperty("results").EnumerateArray().Select(result => result.GetString()).Order().ToArray());
    }

    [Fact]
    public void OnlyTheManualGrabEarnsCatchCreditForTheGambler()
    {
        using var stream = typeof(PartyBudgetTests).Assembly.GetManifestResourceStream("abilities.json");
        using var guide = JsonDocument.Parse(stream);
        var move = guide.RootElement.EnumerateArray().SelectMany(r => r.GetProperty("moves").EnumerateArray())
            .Single(m => m.GetProperty("id").GetString() == "gambler.guess");
        var groups = move.GetProperty("groups");
        Assert.Equal("grab_rat", Assert.Single(groups.GetProperty("catch").EnumerateArray()).GetString());
        Assert.Equal("commit_guess", Assert.Single(groups.GetProperty("risk").EnumerateArray()).GetString());
        var cases = move.GetProperty("cases").EnumerateArray().ToArray();
        Assert.All(cases, branch => Assert.All(branch.GetProperty("results").EnumerateArray(),
            result => Assert.True(result.GetString() is "drop" or "catch")));
        var escaped = Assert.Single(cases, branch => branch.GetProperty("name").GetString().Contains("逃脱"));
        Assert.True(escaped.GetProperty("used").GetBoolean());
        Assert.Empty(escaped.GetProperty("results").EnumerateArray());
    }

    [Fact]
    public void BowlAndPropVariantsReuseTheOriginalActionAndEffects()
    {
        using var stream = typeof(PartyBudgetTests).Assembly.GetManifestResourceStream("abilities.json");
        using var guide = JsonDocument.Parse(stream);

        JsonElement OnlyMove(Job job, string expected)
        {
            Assert.Single(JobDraw.Roles, role => role == job);
            var role = guide.RootElement.EnumerateArray().Single(row =>
                row.GetProperty("id").GetString() == job.ToString().ToLowerInvariant());
            var move = Assert.Single(role.GetProperty("moves").EnumerateArray());
            Assert.Equal(expected, move.GetProperty("id").GetString());
            return move;
        }

        static void Shared(JsonElement move, string effect, string original, string variant)
        {
            var ops = move.GetProperty("groups").GetProperty(effect).EnumerateArray().Select(op => op.GetString());
            Assert.Contains(original, ops);
            Assert.Contains(variant, ops);
            Assert.All(move.GetProperty("cases").EnumerateArray(), branch =>
                Assert.InRange(branch.GetProperty("results").EnumerateArray().Count(r => r.GetString() == effect), 0, 1));
        }

        var decoy = OnlyMove(Job.Trickster, "trickster.decoy");
        Shared(decoy, "decoy", "spawn_double", "copy_bowl");
        var mask = OnlyMove(Job.Puppeteer, "puppeteer.mask");
        Shared(mask, "pose", "wear_shell", "wear_prop");
        Shared(mask, "shield", "catch_corpse", "transfer_prop");
        Shared(mask, "push", "escape_boost", "lift_bowl");
    }

    [Fact]
    public void TheGuideDoesNotAddCaptureCreditForTheRobotOrChargeTheSameInjuryTwice()
    {
        using var stream = typeof(PartyBudgetTests).Assembly.GetManifestResourceStream("abilities.json");
        using var guide = JsonDocument.Parse(stream);
        var moves = guide.RootElement.EnumerateArray().SelectMany(r => r.GetProperty("moves").EnumerateArray())
            .ToDictionary(m => m.GetProperty("id").GetString());
        var warden = moves["scarecrow.double"];
        var trigger = warden.GetProperty("trigger").GetString();
        Assert.Contains("伸手够得着才抓住", trigger);
        Assert.Contains("抓住鼠才报警", trigger);
        Assert.Contains("按交互键接手", trigger);
        Assert.All(warden.GetProperty("cases").EnumerateArray(), branch =>
            Assert.All(branch.GetProperty("results").EnumerateArray(), result =>
                Assert.Contains(result.GetString(), new[] { "decoy", "alarm", "return" })));

        var trap = moves["trap.set"];
        var cue = trap.GetProperty("atoms").EnumerateArray()
            .Single(atom => atom.GetProperty("op").GetString() == "play_cry").GetProperty("effect").GetString();
        Assert.Contains("拆夹和治疗分别在 40% 判定一次", cue);
        Assert.Contains("走路不能治伤", trap.GetProperty("counter").GetString());
        Assert.Contains($"增加 {HuntRules.InjuryPressure}%", trap.GetProperty("counter").GetString());
        Assert.All(trap.GetProperty("cases").EnumerateArray(), branch =>
            Assert.InRange(branch.GetProperty("results").EnumerateArray().Count(r => r.GetString() == "cry"), 0, 1));
    }

    [Theory]
    [InlineData(11, 1, 1, 1)]
    [InlineData(14, 2, 2, 2)]
    [InlineData(31, 7, 8, 8)]
    public void DefaultPoolDealsEightUniqueJobsAndRotatesThreeOthers(int rats, int first, int second, int third)
    {
        var roles = JobDraw.Rats(Seats(rats), new Random(42).Next, fill: true).Values;
        Assert.DoesNotContain(Job.None, roles);
        foreach (var job in new[] { Job.Fighter, Job.Puppeteer, Job.Wildcard, Job.Wisp,
                                   Job.Medium, Job.Shaman, Job.Magician, Job.Tarot })
            Assert.Single(roles, role => role == job);

        var counts = new[] { Job.Trickster, Job.Glider, Job.Scout }
            .Select(job => roles.Count(role => role == job)).Order().ToArray();
        Assert.Equal(new[] { first, second, third }, counts);
    }

    [Theory]
    [InlineData(false, false, 25)]
    [InlineData(true, false, 24)]
    [InlineData(false, true, 24)]
    [InlineData(true, true, 23)]
    public void AllRolesCanStillLeaveTheWildcardWithoutASkill(bool wisp, bool tarot, int extraSeats)
    {
        bool Unique(Job job) => !JobDraw.CanRepeat(job) && (wisp || job != Job.Wisp) && (tarot || job != Job.Tarot);
        var random = new Random(42);
        var assignments = JobDraw.Rats(Seats(31), random.Next, Unique, fill: true);
        Assert.Equal(extraSeats, assignments.Values.Count(job => job == Job.None));
        var deck = new RotationDeck(assignments.Values, Unique, random.Next);
        Assert.Equal(Job.None, deck.Next());
        var scoutsOnly = JobDraw.Rats(Seats(31), random.Next, job => Unique(job) || job == Job.Scout, fill: true);
        Assert.Equal(extraSeats, scoutsOnly.Values.Count(job => job == Job.Scout));
    }
}
