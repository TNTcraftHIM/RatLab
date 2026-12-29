using System;
using System.Linq;
using System.Text.Json;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class CooldownsTests
{
    private static float WaitAfterDepletion(Reservoir meter)
    {
        float end = meter.Left(0);
        Assert.True(meter.Begin(0));
        Assert.True(meter.End(end));
        Assert.Equal(0f, meter.Left(end));
        return meter.Wait(end);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(11)]
    [InlineData(12)]
    public void GuideFrequencyMatchesDefaultRecoveryInEachRoomSize(int rats)
    {
        using var stream = typeof(CooldownsTests).Assembly.GetManifestResourceStream("abilities.json");
        using var guide = JsonDocument.Parse(stream);
        foreach (var role in guide.RootElement.EnumerateArray())
        {
            string id = role.GetProperty("id").GetString();
            foreach (var move in role.GetProperty("moves").EnumerateArray())
            {
                if (id == "wildcard")
                {
                    Assert.True(move.GetProperty("delegates").GetBoolean());
                    Assert.False(move.TryGetProperty("budget", out _));
                    continue;
                }

                double wait = id switch
                {
                    "glider" or "wisp" or "cloak" or "trap" or "poison" => 0, // 受体力、形态或现场道具限制，没有固定冷却。
                    "scout" => WaitAfterDepletion(Reservoir.Scout()),
                    "medium" => WaitAfterDepletion(Reservoir.Spirit()),
                    "mole" => new ChefCooldown(rats).Duration,
                    "shepherd" => double.PositiveInfinity, // 换人取决于内鬼状态，不能靠等待重复使用。
                    "breath" => Breath.Cooldown,
                    "cage" => Tuning.Current.CageCd,
                    _ when role.GetProperty("kind").GetString() == "style" => new ChefCooldown(rats).Duration,
                    _ => Cooldowns.Duration(Enum.Parse<Job>(id, ignoreCase: true))
                };
                int expected = wait <= 15 ? 2 : wait <= 45 ? 1 : 0;
                int actual = move.GetProperty("budget").GetProperty("F").GetInt32();
                Assert.True(actual == expected, $"{move.GetProperty("id")}: {wait}s requires F={expected}, got {actual}");
            }
        }
    }

    [Fact]
    public void GunslingerGuideSeparatesDuelTimeFromThePersonalCooldown()
    {
        using var stream = typeof(CooldownsTests).Assembly.GetManifestResourceStream("abilities.json");
        using var guide = JsonDocument.Parse(stream);
        var role = guide.RootElement.EnumerateArray().Single(r => r.GetProperty("id").GetString() == "gunslinger");
        var duel = Assert.Single(role.GetProperty("moves").EnumerateArray());
        Assert.Equal("gunslinger.duel", duel.GetProperty("id").GetString());
        Assert.Contains($"{DuelState.Seconds} 秒内最多 {DuelState.Shots} 发", duel.GetProperty("trigger").GetString());
        string cost = duel.GetProperty("cost").GetString();
        Assert.Contains(FormattableString.Invariant($"晕 {DuelState.ResultSeconds} 秒"), cost);
        var waits = new[] { 7, 8, 12 }.Select(rats => new ChefCooldown(rats).Duration);
        Assert.Contains(string.Join("、", waits) + " 秒", cost);
    }

    [Theory]
    [InlineData((int)Job.Trickster, 30)]
    [InlineData((int)Job.Magician, 20)]
    [InlineData((int)Job.Puppeteer, 20)]
    [InlineData((int)Job.Fighter, 45)]
    public void OnlySuccessfulUsesStartAPersonalCooldownThatSurvivesRevival(int number, int seconds)
    {
        var job = (Job)number;
        var timers = new Cooldowns();
        int activations = 0;
        bool Activate() => ++activations > 0;
        Assert.False(timers.TryUse(job, 1, 10, 5, () => false));
        Assert.Equal(0f, timers.Wait(job, 1, 5));
        Assert.True(timers.TryUse(job, 1, 10, 5, Activate));
        Assert.Equal((float)seconds, timers.Wait(job, 1, 5));
        Assert.False(timers.TryUse(job, 1, 11, 5 + seconds - .01, Activate));
        Assert.Equal(1, activations);
        Assert.Equal(0f, timers.Wait(job, 2, 5));
        Assert.Equal(0f, new Cooldowns().Wait(job, 1, 5));
        Assert.True(timers.TryUse(job, 1, 11, 5 + seconds, Activate));
        Assert.Equal(2, activations);
    }

    [Fact]
    public void WildcardKeepsHostCooldownsSeparateAndOnlyTheFighterKeepsItsOwnBurst()
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.PuppetCd = 37;
            var timers = new Cooldowns();
            Assert.True(timers.TryUse(Job.Fighter, 7, 17, 1, () => true));
            Assert.True(timers.TryUse(Job.Puppeteer, 7, 17, 2, () => true));
            Assert.True(timers.TryUse(Job.Magician, 7, 17, 3, () => true));
            Assert.Equal(5d, timers.BoostUntil(Job.Fighter, 7, 17));
            Assert.Equal(0d, timers.BoostUntil(Job.Puppeteer, 7, 17));
            Assert.Equal(0d, timers.BoostUntil(Job.Magician, 7, 17));
            Assert.Equal(42f, timers.Wait(Job.Fighter, 7, 4));
            Assert.Equal(35f, timers.Wait(Job.Puppeteer, 7, 4));
            Assert.Equal(19f, timers.Wait(Job.Magician, 7, 4));
        }
        finally
        {
            Tuning.Current = previous;
        }
    }
}
