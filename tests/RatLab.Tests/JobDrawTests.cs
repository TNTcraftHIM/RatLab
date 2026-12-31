using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class JobDrawTests
{
    private static readonly Job[] Roles =
    {
        Job.Scout, Job.Trickster, Job.Fighter, Job.Glider, Job.Shaman, Job.Medium,
        Job.Magician, Job.Puppeteer, Job.Wildcard, Job.Wisp, Job.Tarot
    };
    private static readonly Job[] Repeatable = { Job.Trickster, Job.Glider, Job.Scout };
    private static readonly ChefStyle[] OriginalStyles =
    {
        ChefStyle.Listen, ChefStyle.Scarecrow, ChefStyle.Cloak, ChefStyle.Shepherd, ChefStyle.Hunter
    };
    private static readonly ChefStyle[] Styles = OriginalStyles.Append(ChefStyle.Gunslinger).Append(ChefStyle.Exile)
        .Append(ChefStyle.Gambler).ToArray();

    private static bool CanPlaySolo(Job job) => job is not (Job.Magician or Job.Puppeteer);

    private static int Group(Job job) => job switch
    {
        Job.Fighter or Job.Trickster or Job.Puppeteer => 0,
        Job.Scout or Job.Glider or Job.Wildcard or Job.Wisp => 1,
        Job.Medium or Job.Shaman or Job.Magician or Job.Tarot => 2,
        _ => throw new ArgumentException("Not a rat role.")
    };

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(12)]
    public void EveryRatSelectionCoversAvailableDutiesWithinItsSlotLimit(int slots)
    {
        var random = new Random(72);
        for (int mask = 0; mask < 1 << Roles.Length; mask++)
        {
            var enabled = Roles.Where((job, i) => (mask & (1 << i)) != 0).ToArray();
            for (int count = 0; count <= 31; count++)
            {
                var ids = Enumerable.Range(0, count).Select(i => (ulong)i * 17).ToArray();
                var jobs = JobDraw.Rats(ids, random.Next, enabled.Contains, slots);
                Assert.Equal(ids, jobs.Keys.OrderBy(id => id));
                var available = enabled.Where(job => count > 1 || CanPlaySolo(job)).ToArray();
                var drawn = jobs.Values.Where(job => job != Job.None).ToArray();
                int expected = Math.Min(Math.Min(count, slots), available.Length);
                Assert.Empty(drawn.Except(available));
                Assert.Equal(expected, drawn.Length);
                Assert.Equal(expected, drawn.Distinct().Count());
                Assert.Equal(count - expected, jobs.Values.Count(job => job == Job.None));
                if ((expected == 2 || count == 1 && expected == 1) && available.Any(job => Group(job) == 1))
                    Assert.Contains(drawn, job => Group(job) == 1);

                // 只有抽完全部职业的组才允许比其他组少两人以上。
                var groups = Enumerable.Range(0, 3).Select(i => drawn.Count(job => Group(job) == i)).ToArray();
                for (int i = 0; i < groups.Length; i++)
                {
                    int capacity = available.Count(job => Group(job) == i);
                    Assert.InRange(groups[i], Math.Min(capacity, groups.Max() - 1), capacity);
                }
            }
        }
    }

    [Fact]
    public void FillIgnoresSlotsAndRepeatsOnlyEligibleJobsAfterCoveringEveryRole()
    {
        for (int mask = 0; mask < 1 << Roles.Length; mask++)
        {
            var enabled = Roles.Where((job, i) => (mask & (1 << i)) != 0).ToArray();
            var repeatable = enabled.Intersect(Repeatable).ToArray();
            for (int count = 0; count <= 31; count++)
            {
                int seed = mask * 32 + count;
                var ids = Enumerable.Range(0, count).Select(i => (ulong)i * 17).ToArray();
                var jobs = JobDraw.Rats(ids, new Random(seed).Next, enabled.Contains, slots: 0, fill: true);
                Assert.Equal(ids, jobs.Keys.OrderBy(id => id));
                var available = enabled.Where(job => count > 1 || CanPlaySolo(job)).ToArray();
                if (count < available.Length)
                {
                    Assert.Empty(jobs.Values.Except(available));
                    Assert.Equal(count, jobs.Values.Distinct().Count());
                }
                else if (count == available.Length || repeatable.Length == 0)
                    Assert.Equal(JobDraw.Rats(ids, new Random(seed).Next, enabled.Contains, Roles.Length), jobs);
                else
                {
                    Assert.Empty(jobs.Values.Except(available));
                    Assert.Empty(available.Except(jobs.Values));
                    foreach (var role in available.Except(repeatable))
                        Assert.Single(jobs.Values, job => job == role);
                    var totals = repeatable.Select(role => jobs.Values.Count(job => job == role)).ToArray();
                    Assert.InRange(totals.Max() - totals.Min(), 0, 1);
                }
                for (int slots = 1; slots <= Roles.Length; slots++)
                    Assert.Equal(jobs, JobDraw.Rats(ids, new Random(seed).Next, enabled.Contains, slots, fill: true));
            }
        }
    }

    [Fact]
    public void FillAllowsEverySelfSufficientSoloRoleAndEveryPairIncludingSameDuty()
    {
        for (int mask = 0; mask < 1 << Roles.Length; mask++)
        {
            var enabled = Roles.Where((job, i) => (mask & (1 << i)) != 0).ToArray();
            var solo = EveryDraw(pick => JobDraw.Rats(new ulong[] { 0 }, pick, enabled.Contains, fill: true)[0]).ToArray();
            var eligible = enabled.Where(CanPlaySolo).DefaultIfEmpty(Job.None).ToArray();
            Assert.Empty(solo.Except(eligible));
            foreach (var role in eligible)
                Assert.Equal(solo.Length, eligible.Length * solo.Count(job => job == role));

            if (enabled.Length <= 2)
                continue;
            var ids = new ulong[] { 0, 42 };
            var pairs = EveryDraw(pick => JobDraw.Rats(ids, pick, enabled.Contains, fill: true)).ToArray();
            foreach (var first in enabled)
                foreach (var second in enabled.Where(job => job != first))
                    Assert.Equal(pairs.Length, enabled.Length * (enabled.Length - 1) *
                        pairs.Count(pair => pair[0] == first && pair[42] == second));
        }
    }

    [Fact]
    public void AnExtraSeatGivesEachRepeatableJobAndPlayerEqualOdds()
    {
        var ids = new ulong[] { 0, 25, 4, 92 };
        var draws = EveryDraw(pick => JobDraw.Rats(ids, pick, Repeatable.Contains, fill: true)).ToArray();
        foreach (var role in Repeatable)
        {
            int doubled = draws.Count(draw => draw.Values.Count(job => job == role) == 2);
            Assert.Equal(draws.Length, doubled * Repeatable.Length);
            foreach (ulong id in ids)
                Assert.Equal(draws.Length, draws.Count(draw => draw[id] == role) * Repeatable.Length);
        }
    }

    [Fact]
    public void TheGuideAndDefaultDrawIncludeAllEightChefStyles()
    {
        using var stream = typeof(JobDrawTests).Assembly.GetManifestResourceStream("abilities.json");
        using var guide = JsonDocument.Parse(stream);
        var listed = guide.RootElement.EnumerateArray().Where(role => role.GetProperty("kind").GetString() == "style")
            .Select(role => role.GetProperty("id").GetString()).OrderBy(id => id);
        Assert.Equal(Styles.Select(style => style.ToString().ToLowerInvariant()).OrderBy(id => id), listed);
        Assert.Equal(Styles, JobDraw.Styles);
        Assert.Equal(Styles, JobDraw.Styles.Where(JobDraw.EnabledByDefault));
        var chef = new ulong[] { 0 };
        Assert.Equal(Styles.Where(style => style != ChefStyle.Shepherd), EveryDraw(pick => JobDraw.Chefs(chef, 2, pick)[0]));
        Assert.Equal(Styles, EveryDraw(pick => JobDraw.Chefs(chef, 3, pick)[0]));
        Assert.Equal(Styles, EveryDraw(pick => JobDraw.Chefs(chef, 3, pick, Styles.Contains)[0]));
    }

    [Theory]
    [InlineData((int)ChefStyle.Gunslinger)]
    [InlineData((int)ChefStyle.Exile)]
    [InlineData((int)ChefStyle.Gambler)]
    public void OneEnabledStyleAgainstOneRatNeedsNoExtraChoice(int code)
    {
        static int Unexpected(int _) => throw new InvalidOperationException();
        bool OnlySelected(ChefStyle style) => style == (ChefStyle)code;
        var first = JobDraw.Chefs(new ulong[] { 7 }, 1, Unexpected, OnlySelected)[7];
        Assert.Equal((ChefStyle)code, first);
        Assert.Equal(0, ChefOffer.Draw(first, 1, Unexpected, OnlySelected).Count);
        Assert.Equal(0, ChefOffer.Draw(first, 1, Unexpected, OriginalStyles.Contains).Count);
        Assert.Equal(3, ChefOffer.Draw(first, 1, _ => 0).Count);
        Assert.Equal(3, ChefOffer.Draw(first, 1, _ => 0, Styles.Contains).Count);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(15, true)]
    public void OnlyShepherdNeedsThreeOpeningRatsEvenWhenAllAreOrdinary(int count, bool eligible)
    {
        static int Unexpected(int _) => throw new InvalidOperationException();
        static bool OnlyShepherd(ChefStyle style) => style == ChefStyle.Shepherd;
        var ids = Enumerable.Range(1, count).Select(i => (ulong)i).ToArray();
        var rats = JobDraw.Rats(ids, Unexpected, slots: 0);
        var first = JobDraw.Chefs(new ulong[] { 0 }, rats.Count, Unexpected, OnlyShepherd)[0];
        Assert.Equal(eligible ? ChefStyle.Shepherd : ChefStyle.None, first);
        Assert.Equal(0, ChefOffer.Draw(first, rats.Count, Unexpected, OnlyShepherd).Count);
    }

    [Theory]
    [InlineData(3, 5, 60)]
    [InlineData(2, 5, 24)]
    [InlineData(1, 5, 24)]
    [InlineData(3, 6, 120)]
    [InlineData(2, 6, 60)]
    [InlineData(1, 6, 60)]
    [InlineData(3, 7, 210)]
    [InlineData(2, 7, 120)]
    [InlineData(1, 7, 120)]
    [InlineData(3, 8, 336)]
    [InlineData(2, 8, 210)]
    [InlineData(1, 8, 210)]
    public void ChefDrawAndDecodingPreserveEveryOrderedTriple(int rats, int styleCount, int expected)
    {
        var chef = new ulong[] { 7 };
        var pool = Styles.Take(styleCount).ToArray();
        Func<ChefStyle, bool> enabled = styleCount == Styles.Length ? null : pool.Contains;
        var triples = EveryDraw(pick =>
        {
            var first = JobDraw.Chefs(chef, rats, pick, enabled)[7];
            var offer = ChefOffer.Draw(first, rats, pick, enabled);
            var packet = new Cast
            {
                Kind = EffectKind.ChefChoice,
                X = (int)offer.At(1),
                Y = (int)offer.At(2),
                Z = (int)offer.At(3)
            };
            var received = ChefOffer.Read(packet, first);
            Assert.Equal(3, received.Count);
            Assert.Equal(first, received.At(1));
            Assert.Equal(offer.At(2), received.At(2));
            Assert.Equal(offer.At(3), received.At(3));
            return (received.At(1), received.At(2), received.At(3));
        }).ToArray();
        var eligible = pool.Where(style => rats >= 3 || style != ChefStyle.Shepherd).ToArray();
        var all = from a in eligible
                  from b in eligible
                  from c in eligible
                  where a != b && b != c && a != c
                  select (a, b, c);
        Assert.Equal(expected, triples.Length);
        Assert.Distinct(triples);
        Assert.Empty(all.Except(triples));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ChefOffersKeepTheOriginalDrawAndSampleDistinctEligibleAlternativesFairly(int rats)
    {
        var chef = new ulong[] { 7 };
        for (int mask = 0; mask < 1 << Styles.Length; mask++)
        {
            var enabled = Styles.Where((_, i) => (mask & (1 << i)) != 0).ToArray();
            var eligible = enabled.Where(style => rats >= 3 || style != ChefStyle.Shepherd).ToArray();
            var firsts = EveryDraw(pick => JobDraw.Chefs(chef, rats, pick, enabled.Contains)[7]).ToArray();
            Assert.Equal(eligible.DefaultIfEmpty(ChefStyle.None), firsts);
            foreach (var first in firsts)
            {
                var offers = EveryDraw(pick => ChefOffer.Draw(first, rats, pick, enabled.Contains)).ToArray();
                int count = eligible.Length < 2 ? 0 : Math.Min(3, eligible.Length);
                foreach (var offer in offers)
                {
                    Assert.Equal(count, offer.Count);
                    Assert.Equal(ChefStyle.None, offer.At(0));
                    Assert.Equal(ChefStyle.None, offer.At((byte)(count + 1)));
                    Assert.Equal(ChefStyle.None, offer.At(byte.MaxValue));
                    if (count == 0)
                        continue;
                    Assert.Equal(first, offer.At(1));
                    var slots = Enumerable.Range(1, count).Select(i => offer.At((byte)i)).ToArray();
                    Assert.Empty(slots.Except(eligible));
                    Assert.Equal(count, slots.Distinct().Count());
                }
                // 固定原抽签后，每种有序备选组合都能出现，且随机路径数相同。
                var pairs = offers.GroupBy(offer => (offer.At(2), offer.At(3))).ToArray();
                int alternatives = eligible.Length - 1;
                Assert.Equal(count < 3 ? 1 : alternatives * (alternatives - 1), pairs.Length);
                Assert.All(pairs, pair => Assert.Equal(offers.Length, pair.Count() * pairs.Length));
            }
        }
    }

    [Fact]
    public void AnUnassignedChefCannotReceiveAnOfferEvenWithAllStylesEnabled()
    {
        var offer = ChefOffer.Draw(ChefStyle.None, 4, _ => throw new InvalidOperationException(), Styles.Contains);
        Assert.Equal(0, offer.Count);
        Assert.Equal(ChefStyle.None, offer.At(1));
        Assert.Equal(0, ChefOffer.Draw(ChefStyle.Shepherd, 1, _ => throw new InvalidOperationException()).Count);
        Assert.Equal(0, ChefOffer.Draw(ChefStyle.Shepherd, 2, _ => throw new InvalidOperationException()).Count);
        Assert.Equal(0, ChefOffer.Draw(ChefStyle.Hunter, 2, _ => throw new InvalidOperationException(),
            style => style != ChefStyle.Hunter).Count);
    }

    [Fact]
    public void ChefOfferDecodingChecksTheActiveStyleAndEverySlotBeforeShowingAnything()
    {
        var packet = new Cast
        {
            Kind = EffectKind.ChefChoice,
            Actor = 39,
            Start = 10,
            X = (int)ChefStyle.Cloak,
            Y = (int)ChefStyle.Listen,
            Z = (int)ChefStyle.Hunter
        };
        var three = ChefOffer.Read(packet, ChefStyle.Cloak);
        Assert.Equal(3, three.Count);
        Assert.Equal(ChefStyle.Cloak, three.At(1));
        Assert.Equal(ChefStyle.Listen, three.At(2));
        Assert.Equal(ChefStyle.Hunter, three.At(3));
        var two = ChefOffer.Read(packet with { Y = (int)ChefStyle.Gunslinger, Z = (int)ChefStyle.None }, ChefStyle.Cloak);
        Assert.Equal(2, two.Count);
        Assert.Equal(ChefStyle.Gunslinger, two.At(2));
        Assert.Equal(ChefStyle.None, two.At(3));
        Assert.Equal(0, ChefOffer.Read(packet, ChefStyle.Listen).Count);
        Assert.Equal(0, ChefOffer.Read(packet with { X = (int)ChefStyle.None }, ChefStyle.None).Count);
        foreach (var invalid in new[]
        {
            packet with { Kind = EffectKind.Alert }, packet with { Yaw = 1 }, packet with { Yaw = float.NaN },
            packet with { Y = packet.X }, packet with { Z = packet.X }, packet with { Z = packet.Y },
            packet with { Y = (int)ChefStyle.None }
        })
            Assert.Equal(0, ChefOffer.Read(invalid, ChefStyle.Cloak).Count);
        foreach (float bad in new[] { -1f, .5f, 9f, 10f, float.NaN, float.NegativeInfinity, float.PositiveInfinity })
        {
            Assert.Equal(0, ChefOffer.Read(packet with { X = bad }, ChefStyle.Cloak).Count);
            Assert.Equal(0, ChefOffer.Read(packet with { Y = bad }, ChefStyle.Cloak).Count);
            Assert.Equal(0, ChefOffer.Read(packet with { Z = bad }, ChefStyle.Cloak).Count);
        }
        Assert.Equal(3, ChefOffer.Read(packet with { X = 8 }, ChefStyle.Gambler).Count);
        Assert.Equal(0, ChefOffer.Read(packet with { X = 9 }, (ChefStyle)9).Count);
        Assert.Equal(0, ChefOffer.Read(packet with { X = 10 }, (ChefStyle)10).Count);
    }

    [Fact]
    public void EveryChefSelectionDealsEachEnabledStyleAtMostOnce()
    {
        var random = new Random(36);
        for (int mask = 0; mask < 1 << Styles.Length; mask++)
        {
            var enabled = Styles.Where((style, i) => (mask & (1 << i)) != 0).ToArray();
            for (int count = 0; count <= 31; count++)
            {
                var ids = Enumerable.Range(0, count).Select(i => (ulong)i * 13).ToArray();
                var jobs = JobDraw.Chefs(ids, 3, random.Next, enabled.Contains);
                Assert.Equal(ids, jobs.Keys.OrderBy(id => id));
                var drawn = jobs.Values.Where(style => style != ChefStyle.None).ToArray();
                Assert.Empty(drawn.Except(enabled));
                Assert.Equal(Math.Min(count, enabled.Length), drawn.Length);
                Assert.Equal(drawn.Length, drawn.Distinct().Count());
            }
        }
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(2, 1)]
    [InlineData(3, 1)]
    [InlineData(4, 2)]
    [InlineData(5, 2)]
    [InlineData(6, 2)]
    [InlineData(7, 3)]
    [InlineData(8, 3)]
    [InlineData(9, 4)]
    [InlineData(10, 4)]
    [InlineData(11, 4)]
    [InlineData(12, 5)]
    [InlineData(13, 5)]
    [InlineData(14, 6)]
    [InlineData(15, 6)]
    [InlineData(31, 12)]
    public void AutoSlotsFollowsFortyPercentWithAtLeastOneSkilledRat(int rats, int expected) =>
        Assert.Equal(expected, JobDraw.AutoSlots(rats));

    [Fact]
    public void DefaultAutoSlotsScaleWithRatCountAndCoverDutiesWithoutReorderingPlayers()
    {
        var random = new Random(42);
        for (int count = 0; count <= 31; count++)
        {
            var ids = Enumerable.Range(0, count).Select(i => (ulong)i * 13).ToArray();
            var original = ids.ToArray();
            int expected = Math.Min(JobDraw.AutoSlots(count), Roles.Length);
            for (int trial = 0; trial < 128; trial++)
            {
                var jobs = JobDraw.Rats(ids, random.Next);
                Assert.Equal(original, ids);
                Assert.Equal(original, jobs.Keys.OrderBy(id => id));
                var duties = jobs.Values.Where(job => job != Job.None).Select(Group).ToArray();
                Assert.Equal(expected, duties.Length);
                if (expected == 2 || (count == 1 && expected == 1))
                    Assert.Contains(1, duties);
                if (expected >= 3)
                    Assert.Equal(3, duties.Distinct().Count());
            }
            var filled = JobDraw.Rats(ids, random.Next, fill: true);
            Assert.Equal(count, filled.Values.Count(job => job != Job.None));
        }
    }

    private static IEnumerable<T> EveryDraw<T>(Func<Func<int, int>, T> draw)
    {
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
            yield return draw(Pick);
        }
    }

    [Theory]
    [InlineData(1, 3, 4, 11)]
    [InlineData(2, 3, 56, 11)]
    [InlineData(3, 3, 288, 11)]
    [InlineData(4, 2, 336, 11)]
    [InlineData(4, 3, 1152, 11)]
    [InlineData(1, 3, 4, 10)]
    [InlineData(2, 3, 48, 10)]
    [InlineData(3, 3, 216, 10)]
    [InlineData(4, 2, 288, 10)]
    [InlineData(4, 3, 864, 10)]
    [InlineData(1, 3, 3, 9)]
    [InlineData(2, 3, 36, 9)]
    [InlineData(3, 3, 162, 9)]
    [InlineData(4, 2, 216, 9)]
    [InlineData(4, 3, 648, 9)]
    [InlineData(1, 3, 1, 4)]
    [InlineData(2, 3, 6, 4)]
    [InlineData(3, 3, 12, 4)]
    [InlineData(4, 2, 36, 4)]
    [InlineData(4, 3, 48, 4)]
    public void ExhaustiveSmallTeamDrawsDoNotFavorTheHost(int size, int slots, int expected, int poolSize)
    {
        static bool Partial(Job job) => job is Job.Scout or Job.Fighter or Job.Medium or Job.Magician;
        Func<Job, bool> enabled = poolSize switch
        {
            4 => Partial,
            9 => job => job is not (Job.Wisp or Job.Tarot),
            10 => job => job != Job.Tarot,
            11 => null,
            _ => throw new ArgumentOutOfRangeException(nameof(poolSize))
        };
        var ids = Enumerable.Range(0, size).Select(i => (ulong)i).ToArray();
        var results = new HashSet<string>();
        var duties = new int[size, 3];
        int paths = 0;
        foreach (var jobs in EveryDraw(pick => JobDraw.Rats(ids, pick, enabled, slots)))
        {
            paths++;
            results.Add(string.Join("/", ids.Select(id => jobs[id])));
            foreach (var id in ids)
                if (jobs[id] != Job.None)
                    duties[id, Group(jobs[id])]++;
        }
        Assert.Equal(expected, results.Count);
        for (int i = 0; i < size; i++)
        {
            Assert.Equal(paths / size, duties[i, 1]);
            Assert.Equal((Math.Min(size, slots) - 1) * paths / (2 * size), duties[i, 0]);
            Assert.Equal(duties[i, 0], duties[i, 2]);
        }
    }

    [Fact]
    public void WildcardIsASingleRangerAndCanBeDisabled()
    {
        Assert.Equal(12, (int)Job.Wildcard);
        Assert.Equal("duty.ranger", JobDraw.Duty(Job.Wildcard));
        var ids = Enumerable.Range(0, 31).Select(i => (ulong)i).ToArray();
        var full = JobDraw.Rats(ids, _ => 0, Roles.Contains, fill: true);
        Assert.Single(full.Values, job => job == Job.Wildcard);
        Assert.DoesNotContain(Job.Mole, full.Values);
        var classic = JobDraw.Rats(ids, _ => 0, job => job != Job.Wildcard, fill: true);
        Assert.DoesNotContain(Job.Wildcard, classic.Values);
        Assert.Equal(Roles.Length - 1, classic.Values.Distinct().Count());
    }

    [Fact]
    public void GuideAndElevenSlotsCoverAllRolesAndLeaveExtraRatsOrdinary()
    {
        using var stream = typeof(JobDrawTests).Assembly.GetManifestResourceStream("abilities.json");
        using var guide = JsonDocument.Parse(stream);
        var listed = guide.RootElement.EnumerateArray().Where(role => role.GetProperty("kind").GetString() == "rat")
            .Select(role => role.GetProperty("id").GetString()).OrderBy(id => id);
        Assert.Equal(Roles.Select(role => role.ToString().ToLowerInvariant()).OrderBy(id => id), listed);
        Assert.Equal(Roles.OrderBy(job => job), JobDraw.Roles.OrderBy(job => job));
        Assert.Equal("duty.vanguard", JobDraw.Duty(Job.Puppeteer));
        Assert.Equal("duty.ranger", JobDraw.Duty(Job.Wisp));
        Assert.Equal("duty.support", JobDraw.Duty(Job.Tarot));
        Assert.Equal(3, Roles.Count(job => JobDraw.Duty(job) == "duty.vanguard"));
        Assert.Equal(4, Roles.Count(job => JobDraw.Duty(job) == "duty.ranger"));
        Assert.Equal(4, Roles.Count(job => JobDraw.Duty(job) == "duty.support"));
        var ids = Enumerable.Range(0, 12).Select(i => (ulong)i).ToArray();
        var jobs = JobDraw.Rats(ids, _ => 0, _ => true, slots: 11);
        Assert.Equal(Roles.OrderBy(job => job), jobs.Values.Where(job => job != Job.None).OrderBy(job => job));
        Assert.Single(jobs.Values, job => job == Job.None);
    }

    [Fact]
    public void NineSlotsStillCoverThreeOfEachDutyWhenWispIsEnabled()
    {
        var ids = Enumerable.Range(0, 12).Select(i => (ulong)i).ToArray();
        var jobs = JobDraw.Rats(ids, count => count - 1, _ => true, slots: 9);
        Assert.Single(jobs.Values, job => job == Job.Wisp);
        Assert.Equal(3, jobs.Values.Count(job => job == Job.None));
        var duties = jobs.Values.Where(job => job != Job.None).GroupBy(JobDraw.Duty).ToArray();
        Assert.Equal(3, duties.Length);
        Assert.All(duties, group => Assert.Equal(3, group.Count()));
    }

    [Fact]
    public void SoloTarotIsAvailableWhenRangersAreOffAndFillCanDrawEitherRole()
    {
        var solo = new ulong[] { 7 };
        static bool Both(Job job) => job is Job.Scout or Job.Tarot;
        Assert.Equal(new[] { Job.Scout }, EveryDraw(pick => JobDraw.Rats(solo, pick, Both)[7]));
        Assert.Equal(Job.Tarot, JobDraw.Rats(solo, _ => 0, job => job == Job.Tarot)[7]);
        var all = EveryDraw(pick => JobDraw.Rats(solo, pick, Both, fill: true)[7]);
        Assert.Equal(new[] { Job.Scout, Job.Tarot }, all.OrderBy(job => job));
    }

    [Fact]
    public void FighterAndHunterWorkWithOneRatAndFighterCannotRepeat()
    {
        var single = new ulong[] { 7 };
        static bool OnlyFighter(Job job) => job == Job.Fighter;
        Assert.Equal(Job.Fighter, JobDraw.Rats(single, _ => 0, OnlyFighter)[7]);
        Assert.Equal(ChefStyle.Hunter, JobDraw.Chefs(single, 1, _ => 0, style => style == ChefStyle.Hunter)[7]);
        var full = JobDraw.Rats(new ulong[] { 0, 1, 2 }, _ => 0, OnlyFighter, fill: true);
        Assert.Single(full.Values, job => job == Job.Fighter);
        Assert.Equal(2, full.Values.Count(job => job == Job.None));
    }

    [Fact]
    public void OneSlotWithTeammatesGivesEveryEnabledRoleAndSeatEqualOdds()
    {
        var ids = new ulong[] { 0, 25, 4, 92 };
        for (int mask = 1; mask < 1 << Roles.Length; mask++)
        {
            var enabled = Roles.Where((job, i) => (mask & (1 << i)) != 0).ToArray();
            var draws = EveryDraw(pick => JobDraw.Rats(ids, pick, enabled.Contains, 1)).ToArray();
            foreach (ulong id in ids)
                foreach (var role in enabled)
                    Assert.Equal(draws.Length, ids.Length * enabled.Length * draws.Count(draw => draw[id] == role));
        }
    }

    [Fact]
    public void OneEnabledRatJobIsEquallyLikelyInEverySeat()
    {
        var ids = new ulong[] { 0, 25, 4, 92 };
        foreach (var role in Roles)
        {
            var winners = EveryDraw(pick => JobDraw.Rats(ids, pick, job => job == role))
                .Select(draw => Assert.Single(draw, pair => pair.Value == role).Key).ToArray();
            foreach (ulong id in ids)
                Assert.Equal(winners.Length / ids.Length, winners.Count(winner => winner == id));
        }
        Assert.Equal("duty.rat", JobDraw.Duty(Job.None));
    }

    [Fact]
    public void EveryChefSeatHasEqualOddsWithAndWithoutOrdinaryChefs()
    {
        var roster = new ulong[] { 0, 25, 4, 92, 13 };
        for (int mask = 0; mask < 1 << Styles.Length; mask++)
        {
            var enabled = Styles.Where((style, i) => (mask & (1 << i)) != 0).ToArray();
            for (int count = 1; count <= roster.Length; count++)
            {
                var ids = roster.Take(count).ToArray();
                var draws = EveryDraw(pick => JobDraw.Chefs(ids, 3, pick, enabled.Contains)).ToArray();
                foreach (ulong id in ids)
                {
                    int ordinary = Math.Max(0, count - enabled.Length);
                    Assert.Equal(draws.Length * ordinary, count * draws.Count(draw => draw[id] == ChefStyle.None));
                    foreach (var style in enabled)
                        Assert.Equal(draws.Length, Math.Max(count, enabled.Length) * draws.Count(draw => draw[id] == style));
                }
            }
        }
    }

    [Fact]
    public void EmptyPoolsAndZeroSlotsNeedNoRandomDraw()
    {
        static int Unexpected(int limit) => throw new InvalidOperationException($"Unexpected draw from {limit} choices.");
        var ids = new ulong[] { 0, 25, 4, 92 };
        Assert.All(JobDraw.Rats(ids, Unexpected, slots: 0).Values, job => Assert.Equal(Job.None, job));
        Assert.All(JobDraw.Rats(ids, Unexpected, _ => false).Values, job => Assert.Equal(Job.None, job));
        Assert.All(JobDraw.Chefs(ids, 3, Unexpected, _ => false).Values, style => Assert.Equal(ChefStyle.None, style));
        var solo = JobDraw.Rats(new ulong[] { 25 }, Unexpected, job => job is Job.Magician or Job.Puppeteer);
        Assert.Equal(Job.None, solo[25]);
    }

    [Fact]
    public void DefaultsEnableElevenRolesAndEightStyles()
    {
        Assert.Equal(Roles.OrderBy(job => job), JobDraw.Roles.Where(JobDraw.EnabledByDefault).OrderBy(job => job));
        Assert.Equal(14, (int)Job.Tarot);
        Assert.Equal(8, (int)ChefStyle.Gambler);
        Assert.False(JobDraw.EnabledByDefault((Job)15));
        Assert.False(JobDraw.EnabledByDefault((ChefStyle)9));
        var defaults = new Random(118);
        var original = new Random(118);
        for (int count = 0; count <= 31; count++)
        {
            var ids = Enumerable.Range(0, count).Select(i => (ulong)i * 31).ToArray();
            for (int slots = 0; slots <= Roles.Length; slots++)
                Assert.Equal(JobDraw.Rats(ids, defaults.Next, slots: slots),
                    JobDraw.Rats(ids, original.Next, Roles.Contains, slots));
            Assert.Equal(JobDraw.Rats(ids, defaults.Next, fill: true),
                JobDraw.Rats(ids, original.Next, Roles.Contains, fill: true));
            Assert.Equal(JobDraw.Chefs(ids, 3, defaults.Next), JobDraw.Chefs(ids, 3, original.Next, Styles.Contains));
        }
    }

    [Fact]
    public void DrawingAgainDoesNotChangeAnExistingTeam()
    {
        var ids = new ulong[] { 9, 0, 7, 3, 29, 14, 90 };
        var first = JobDraw.Rats(ids, _ => 0);
        var before = first.ToArray();
        var second = JobDraw.Rats(ids, count => count - 1, slots: 7);
        Assert.Equal(before, first.ToArray());
        Assert.NotEqual(first.Values.ToArray(), second.Values.ToArray());
        Assert.Equal(7, second.Values.Distinct().Count());
    }

    [Fact]
    public void RejectsRepeatedIdsAndInvalidRandomIndices()
    {
        var ids = new ulong[] { 2, 7, 2 };
        Assert.Throws<ArgumentException>(() => JobDraw.Rats(ids, _ => 0));
        Assert.Throws<ArgumentException>(() => JobDraw.Chefs(ids, 3, _ => 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobDraw.Rats(ids, _ => -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => JobDraw.Rats(ids, limit => limit));
    }
}
