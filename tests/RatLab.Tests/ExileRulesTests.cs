using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class ExileRulesTests
{
    private static ExileState Rope => new() { Kind = ExileKind.Rope, Seed = 19, Chef = 55, Rat = 0, Until = 130 };
    private static ExileState Order => Rope with { Kind = ExileKind.Order, Seed = 20 };
    private static ExileReport Report(ExileEvent action, byte misses = 0) => new()
    {
        Rat = Rope.Rat,
        Until = Rope.Until,
        Event = action,
        Misses = misses
    };

    [Theory]
    [InlineData(7, 6.25, 11.875f)]
    [InlineData(8, 6.25, 11.375f)]
    [InlineData(10, 6.25, 9.875f)]
    [InlineData(12, 6.25, 8.375f)]
    [InlineData(13, 6.25, 7.875f)]
    [InlineData(7, 25, 2.5f)]
    [InlineData(7, 30, 0f)]
    [InlineData(8, 29, 0f)]
    [InlineData(12, 23, 0f)]
    [InlineData(12, 30, 0f)]
    public void HalvingTheExileWaitPreservesFractionsAndLeavesTheNextCastAtFullCost(
        int rats, double elapsed, float remaining)
    {
        const double start = 86400.125;
        var clock = new ChefCooldown(rats);
        clock.Spend(start, ChefStyle.Exile);
        double now = start + elapsed;
        Assert.Equal(remaining > 0, clock.Reduce(now, clock.Remaining(now) * .5f));
        Assert.Equal(remaining, clock.Remaining(now));
        if (remaining > 0)
            Assert.False(clock.Ready(now + remaining - .001, true));
        Assert.True(clock.Ready(now + remaining, true));
        clock.Spend(now + remaining, ChefStyle.Exile);
        Assert.Equal(clock.Duration, clock.Remaining(now + remaining));
    }

    [Fact]
    public void OnlyAnEntryWithinThisThirtySecondWindowCanStartProgress()
    {
        Assert.Equal(30, ExileState.Seconds);
        var entry = Report(ExileEvent.Entered);
        var fractional = entry with { Until = 47.7 };
        Assert.True(fractional.Matches(Rope with { Until = 47.7 }, false, 0, 17.7));
        foreach (var challenge in new[] { Rope, Order })
        {
            Assert.False(entry.Matches(challenge, false, 0, 99.999));
            Assert.True(entry.Matches(challenge, false, 0, 100));
            Assert.False(entry.Matches(challenge, true, 0, 100));
            Assert.True(entry.Matches(challenge, false, 0, 129.999));
            Assert.False(entry.Matches(challenge, false, 0, 130));
            Assert.False(entry.Matches(challenge, false, 0, double.NaN));
            Assert.False(entry.Matches(challenge with { Rat = 1 }, false, 0, 111));
            Assert.False(entry.Matches(challenge with { Until = 131 }, false, 0, 111));
            Assert.False(entry.Matches(default, false, 0, 111));
            Assert.False(Report(ExileEvent.Won).Matches(challenge, false, 0, 129));
            Assert.True(Report(ExileEvent.Cancelled).Matches(challenge, false, 0, 100));
            Assert.True(Report(ExileEvent.Cancelled).Matches(challenge, true, 0, 111));
        }
    }

    [Theory]
    [InlineData(25)]
    [InlineData(60)]
    public void HostDeadlineDeterminesEntryAndEarliestValidProgress(byte seconds)
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.ExileSeconds = seconds;
            double start = Rope.Until - seconds;
            var entry = Report(ExileEvent.Entered);
            var follow = Order with { Seed = 19 };
            foreach (var challenge in new[] { Rope, Order, follow })
            {
                Assert.False(entry.Matches(challenge, false, 0, start - .001));
                Assert.True(entry.Matches(challenge, false, 0, start));
                Assert.True(entry.Matches(challenge, false, 0, Rope.Until - .001));
                Assert.False(entry.Matches(challenge, false, 0, Rope.Until));
            }
            var miss = Report(ExileEvent.Miss, 1);
            Assert.False(miss.Matches(follow, true, 0, start));
            Assert.True(miss.Matches(follow, true, 0, start + .02));
            var won = Report(ExileEvent.Won);
            Assert.False(won.Matches(Order, true, 0, start + 6.349));
            Assert.True(won.Matches(Order, true, 0, start + 6.35));
            Assert.False(won.Matches(Rope, true, 0, start + 20.999));
            Assert.True(won.Matches(Rope, true, 0, start + 21));
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Theory]
    [InlineData(0, 0f, 0f)]
    [InlineData(17, .17f, .51f)]
    [InlineData(33, .33f, .99f)]
    public void HostCostChangesTheChargeWithoutChangingTheThreeMissLimit(byte percent, float each, float total)
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.ExileMissCost = percent;
            Assert.Equal(each, Rope.Cost(1, true));
            Assert.Equal(total, Rope.Cost(3, false), 5);
            foreach (var challenge in new[] { Order, Order with { Seed = 19 } })
            {
                Assert.Equal(each, challenge.Cost(0, true));
                Assert.Equal(each, challenge.Cost(1, false));
                Assert.Equal(total, challenge.Cost(2, true), 5);
                Assert.Equal(total, challenge.Cost(3, true), 5);
                Assert.True(Report(ExileEvent.Fell, 3).Matches(challenge, true, 2, 110));
                Assert.False(Report(ExileEvent.Miss, 3).Matches(challenge, true, 2, 110));
            }
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Fact]
    public void RopeMissesAccumulateOnceAndAThirdHitCostsSixtyPercent()
    {
        Assert.Equal(3, RopeRound.Limit);
        Assert.Equal(0f, Rope.Cost(0, true));
        for (byte n = 1; n <= 3; n++)
        {
            var miss = Report(ExileEvent.Miss, n);
            double earliest = 100 + 2 * n;
            Assert.False(miss.Matches(Rope, false, 0, earliest));
            Assert.False(miss.Matches(Rope, true, 0, earliest - .001));
            Assert.True(miss.Matches(Rope, true, (byte)(n - 1), earliest));
            Assert.False(miss.Matches(Rope, true, n, earliest));
            Assert.False(miss.Matches(Rope, true, 3, 123));
            Assert.Equal(n * .20f, Rope.Cost(n, false));
            Assert.Equal(n * .20f, Rope.Cost(n, true));
        }
        var fell = Report(ExileEvent.Fell, 3);
        Assert.False(fell.Matches(Rope, true, 2, 105.999));
        Assert.True(fell.Matches(Rope, true, 2, 106));
        Assert.True(fell.Matches(Rope, true, 3, 106.6));
        Assert.False(fell.Matches(Order, true, 0, 125));
        Assert.Equal(.6f, Rope.Cost(3, false));
    }

    [Fact]
    public void AWinHasToFitTheCourseAndCannotUndoEarlierHits()
    {
        var won = Report(ExileEvent.Won);
        Assert.False(won.Matches(Rope, true, 0, 120.999));
        Assert.True(won.Matches(Rope, true, 0, 121));
        Assert.False(won.Matches(Rope, true, 1, 121));
        Assert.True(Report(ExileEvent.Won, 2).Matches(Rope, true, 2, 125));
        Assert.False(Report(ExileEvent.Won, 3).Matches(Rope, true, 3, 125));
        Assert.False(won.Matches(Order, true, 0, 106.349));
        Assert.True(won.Matches(Order, true, 0, 106.35));
        Assert.False(Report(ExileEvent.Won, 1).Matches(Order, true, 0, 125));
        Assert.False(won.Matches(Order, true, 0, 130));
    }

    [Fact]
    public void MemoryRequiresEachMissInOrderAndTheThirdOneImmediatelyEndsTheRun()
    {
        Assert.Equal(3, OrdersRound.Limit);
        for (byte misses = 1; misses <= 3; misses++)
        {
            byte previous = (byte)(misses - 1);
            var report = Report(misses == 3 ? ExileEvent.Fell : ExileEvent.Miss, misses);
            double earliest = misses switch { 1 => 102, 2 => 104.8, _ => 107.6 };
            Assert.False(report.Matches(Order, false, previous, earliest));
            Assert.False(report.Matches(Order, true, previous, earliest - .001));
            Assert.True(report.Matches(Order, true, previous, earliest));
            Assert.False(report.Matches(Order, true, misses, 120));
            if (misses > 1)
                Assert.False(report.Matches(Order, true, 0, 120));
        }
        Assert.False(Report(ExileEvent.Miss, 3).Matches(Order, true, 2, 125));
        Assert.Equal(.60f, Order.Cost(3, false));
        Assert.Equal(.60f, Order.Cost(3, true));
    }

    [Theory]
    [InlineData(0, 6.35, 0f, .20f)]
    [InlineData(1, 9.15, .20f, .40f)]
    [InlineData(2, 11.95, .40f, .60f)]
    public void MemoryChargesRecordedMistakesAndOneMoreOnTimeout(byte errors, double minimum, float normal, float expired)
    {
        var won = Report(ExileEvent.Won, errors);
        Assert.False(won.Matches(Order, true, errors, 100 + minimum - .001));
        Assert.True(won.Matches(Order, true, errors, 100 + minimum));
        Assert.False(won.Matches(Order, true, (byte)(errors + 1), 125));
        Assert.Equal(normal, Order.Cost(errors, false));
        Assert.Equal(expired, Order.Cost(errors, true));
    }

    [Fact]
    public void EvenDirectionSeedsUseMemoryAndOddSeedsUseTheFasterFollowClock()
    {
        var follow = Order with { Seed = 19 };
        Assert.True(Order.Memory);
        Assert.False(follow.Memory);
        Assert.False((Rope with { Seed = 20 }).Memory);
        for (byte n = 1; n <= 3; n++)
        {
            byte previous = (byte)(n - 1);
            var (early, ready) = n switch
            {
                1 => (100d, 100.02),
                2 => (100.949, 100.95),
                _ => (101.899, 101.9)
            };
            var hit = Report(n == 3 ? ExileEvent.Fell : ExileEvent.Miss, n);
            var won = Report(ExileEvent.Won, previous);
            foreach (var report in new[] { hit, won })
            {
                Assert.False(report.Matches(follow, true, previous, early));
                Assert.True(report.Matches(follow, true, previous, ready));
                Assert.False(report.Matches(Order, true, previous, ready));
            }
        }
    }

    [Fact]
    public void GapChecksBothEdgesOnceAndLetsTheWholeBodyThroughTheCenter()
    {
        var clean = new RopeRound(19, gap: true);
        var low = new RopeRound(19, gap: true);
        var high = new RopeRound(19, gap: true);
        for (int step = 0; step < 1500 && !clean.Won; step++)
        {
            float middle = (clean.Top + clean.Ceiling) * .5f;
            clean.Tick(.02f, middle - .1f, middle + .1f);
            low.Tick(.02f, low.Top - .01f, low.Top + .19f);
            high.Tick(.02f, high.Ceiling - .19f, high.Ceiling + .01f);
        }
        Assert.True(clean.Won);
        Assert.Equal(15, clean.Resolved);
        Assert.Equal(0, clean.Misses);
        Assert.True(low.Fell && high.Fell);
        Assert.Equal(3, low.Resolved);
        Assert.Equal(3, high.Resolved);
    }

    [Fact]
    public void FastRopeRunsFifteenCrossingsWithinTheDeadlineOrStopsAtThreeHits()
    {
        foreach (int seed in new[] { 1, 19, 91, int.MaxValue - 1 })
        {
            var clean = new RopeRound(seed);
            var blocked = new RopeRound(seed);
            Assert.Equal(RopePace.Fast, clean.Pace);
            for (int step = 0; step < 1500 && !clean.Won; step++)
            {
                // Above the low ropes, below the overhead ropes. The other capsule always intersects.
                float feet = clean.Top > 1.16f ? 0 : 1.16f;
                clean.Tick(.02f, feet, feet + .21f);
                blocked.Tick(.02f, 0, 1.5f);
                if (!blocked.Fell)
                    Assert.Equal(blocked.Misses, blocked.Resolved);
            }
            Assert.True(clean.Won);
            Assert.Equal(15, clean.Resolved);
            Assert.Equal(0, clean.Misses);
            Assert.True(blocked.Fell);
            Assert.False(blocked.Won);
            Assert.Equal(3, blocked.Resolved);
            Assert.Equal(3, blocked.Misses);
        }
    }

    [Fact]
    public void MemoryNeedsThreeGroupsAndReleasedTapsAndRetriesTheSameGroupAfterAMistake()
    {
        var orders = new OrdersRound(true, 19, 0);
        var first = (int[])orders.Sequence.Clone();
        orders.Tick(0, -1, false);
        orders.Tick(2, first[0], true);
        orders.Tick(2.3f, first[0], true);
        Assert.Equal(0, orders.Index);
        orders.Tick(2.4f, -1, false);
        orders.Tick(2.6f, (first[0] + 1) % 4, true);
        Assert.True(orders.Retrying);
        Assert.Equal(1, orders.Errors);
        orders.Tick(orders.Deadline, -1, false);
        Assert.Equal(first, orders.Sequence);
        float now = 0;
        foreach (int count in new[] { 3, 5, 7 })
        {
            Assert.True(orders.Showing);
            Assert.Equal(count, orders.Count);
            Assert.Equal(0, orders.Index);
            now = orders.Deadline;
            orders.Tick(now, -1, false);
            foreach (int key in orders.Sequence)
            {
                orders.Tick(now += .15f, key, true);
                orders.Tick(now += .05f, -1, false);
            }
        }
        Assert.True(orders.Won);
        Assert.Equal(3, orders.Group);
        Assert.Equal(1, orders.Errors);
        Assert.InRange(now, 10f, 30f);
        Assert.True(Report(ExileEvent.Won, 1).Matches(Order, true, 1, 100 + now));
        orders.Timeout();
        Assert.True(orders.Won);
        Assert.False(orders.TimedOut);
        Assert.Equal(1, orders.Errors);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachReleasedTapCountsEvenWhenTheNextAnswerIsFastAndWrong(bool memory)
    {
        var orders = new OrdersRound(memory, 19, 0);
        float start = memory ? orders.Deadline : 0f;
        orders.Tick(start, -1, false);
        orders.Tick(start + .02f, orders.Sequence[0], true);
        orders.Tick(start + .04f, -1, false);
        orders.Tick(start + .06f, orders.Sequence[1], true);
        Assert.Equal(2, orders.Index);
        orders.Tick(start + .08f, -1, false);
        orders.Tick(start + .10f, (orders.Sequence[2] + 1) % 4, true);
        Assert.True(orders.Retrying);
        Assert.Equal(1, orders.Errors);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ThreeMistakesStopBothMemoryAndManualFollowMode(bool memory)
    {
        var orders = new OrdersRound(memory, 19, 0);
        float now = 0;
        orders.Tick(now, -1, false);
        for (int error = 1; error <= 3; error++)
        {
            if (orders.Showing)
                orders.Tick(now = orders.Deadline, -1, false);
            if (!memory && error == 2)
            {
                orders.Tick(now = orders.Deadline, -1, false);
                Assert.True(orders.Late);
            }
            else
                orders.Tick(now += .25f, (orders.Sequence[orders.Index] + 1) % 4, true);
            Assert.Equal(error, orders.Errors);
            Assert.Equal(error == 3, orders.Failed);
            if (!orders.Failed)
                orders.Tick(now = orders.Deadline, -1, false);
        }
        for (int step = 0; step < 20; step++)
        {
            orders.Tick(now += .2f, -1, false);
            orders.Tick(now += .2f, orders.Sequence[0], true);
        }
        Assert.True(orders.Failed);
        Assert.False(orders.Won);
        orders.Timeout();
        Assert.Equal(3, orders.Errors);
        Assert.Equal(0, orders.Index);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ManualTimeoutAddsOneMistakeWithoutAllowingAnyLateInput(bool memory)
    {
        var orders = new OrdersRound(memory, 19, 0);
        orders.Tick(0, -1, false);
        if (memory)
            orders.Tick(2, -1, false);
        orders.Tick(memory ? 2.3f : .3f, (orders.Sequence[0] + 1) % 4, true);
        Assert.Equal(1, orders.Errors);
        orders.Timeout();
        orders.Timeout();
        orders.Tick(30.1f, -1, false);
        orders.Tick(30.4f, orders.Sequence[0], true);
        Assert.True(orders.TimedOut);
        Assert.True(orders.Ended);
        Assert.False(orders.Retrying);
        Assert.Equal(2, orders.Errors);
        Assert.Equal(0, orders.Index);
    }
}
