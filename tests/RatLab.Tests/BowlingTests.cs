using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public sealed class BowlingTests
{
    [Fact]
    public void NativeStunUsesTheHostsTenthsWithoutRoundingToWholeSeconds()
    {
        Assert.Equal(3.5f, BowlingRules.StunSeconds(BowlingRules.DefaultStunTenths));
        Assert.Equal(2f, BowlingRules.StunSeconds(20));
        Assert.Equal(3.6f, BowlingRules.StunSeconds(36));
    }

    [Theory]
    [InlineData(25)]
    [InlineData(50)]
    [InlineData(60)]
    [InlineData(120)]
    public void ParabolaReachesAimPointRegardlessOfPhysicsFrequency(int hz)
    {
        const float dx = 4f, dy = -.9f, gravity = -9.81f;
        float time = BowlingRules.TravelTime(MathF.Sqrt(dx * dx + dy * dy));
        float vx = dx / time, vy = dy / time - .5f * gravity * time;
        Assert.InRange(time, .4f, .55f);
        float x = 0, y = 0;
        for (float t = 0, dt; t < time; t += dt)
        {
            dt = Math.Min(time - t, 1f / hz);
            x += vx * dt;
            y += (vy + gravity * BowlingRules.Midpoint(t, dt)) * dt;
        }
        Assert.Equal(dx, x, 4);
        Assert.Equal(dy, y, 4);
    }

    [Fact]
    public void ShortThrowsCannotDivideByZeroOrFlyInstantly()
    {
        Assert.InRange(BowlingRules.TravelTime(0), .10f, .20f);
        Assert.InRange(BowlingRules.TravelTime(BowlingRules.Range), .5f, BowlingRules.Flight);
    }

    [Fact]
    public void SweepFindsTheFirstBodyEdgeEvenWhenTheFrameEndsPastBothRats()
    {
        float near = BowlingRules.Contact(.34f, .34f * .34f, .12f, .9f, float.PositiveInfinity);
        float far = BowlingRules.Contact(.50f, .50f * .50f, .12f, .9f, float.PositiveInfinity);
        Assert.Equal(.22f, near, 4);
        Assert.Equal(.38f, far, 4);
        Assert.True(near < far);
        // 先擦过较近的鼠心，但先碰到后来那只鼠的身体。
        float graze = BowlingRules.Contact(.45f, .45f * .45f + .119f * .119f, .12f, .9f, float.PositiveInfinity);
        Assert.True(far < graze);
    }

    [Theory]
    [InlineData(.12f)]
    [InlineData(.25f)]
    public void AWallBeforeOrExactlyAtTheFirstContactWins(float wall) =>
        Assert.Equal(float.PositiveInfinity, BowlingRules.Contact(.5f, .25f, .25f, 1f, wall));

    [Fact]
    public void OverlappingBodyIsAContactButRatsBehindOrBeyondTheSweepAreNot()
    {
        Assert.Equal(0f, BowlingRules.Contact(-.02f, .0004f, .15f, .25f, 1f));
        Assert.Equal(float.PositiveInfinity, BowlingRules.Contact(-.4f, .16f, .15f, .25f, 1f));
        Assert.Equal(float.PositiveInfinity, BowlingRules.Contact(.6f, .36f, .15f, .25f, 1f));
        Assert.Equal(float.PositiveInfinity, BowlingRules.Contact(.2f, .25f, .15f, .25f, 1f));
    }

    [Fact]
    public void ScaledBodiesAndBottlesUseTheSameWorldUnitsForContactAndSplash()
    {
        float bottle = BowlingRules.BottleRadius(.059269f, .237076f, -2f, .5f);
        Assert.Equal(.059269f, bottle, 6);
        Assert.Equal(.059269f, BowlingRules.BottleRadius(.118538f, .118538f, 1f, 1f), 6);
        Assert.Equal(.179269f, BowlingRules.ContactRadius(bottle, .10f, item: true), 6);
        Assert.Equal(.30f, BowlingRules.ContactRadius(.10f, .10f, item: false), 4);
        Assert.Equal(.35f, BowlingRules.ContactRadius(.10f, .15f, item: false), 4);
        Assert.Equal(.40f, BowlingRules.Splash, 4);
    }

    [Fact]
    public void GunsAndFoodUseShortBodyContactsWithoutBottleSplash()
    {
        float gun = BowlingRules.ItemRadius(.46f, .034f, .18f);
        Assert.Equal(.034f, gun);
        Assert.Equal(.154f, BowlingRules.ContactRadius(gun, .10f, item: true), 5);
        Assert.Equal(.025f, BowlingRules.ItemRadius(.023f, .017f, .06f));
        Assert.Equal(.12f, BowlingRules.ItemRadius(.16f, .14f, .19f));
        Assert.False(BowlingRules.CanSplash(false, 1f));
    }

    [Fact]
    public void SplashRequiresABottleAndAnUpwardSurfaceAboveTheOriginalThreshold()
    {
        Assert.True(BowlingRules.CanSplash(true, 1f));
        Assert.True(BowlingRules.CanSplash(true, .6501f));
        Assert.False(BowlingRules.CanSplash(true, .65f));
        Assert.False(BowlingRules.CanSplash(true, 0f));
        Assert.False(BowlingRules.CanSplash(true, -1f));
        Assert.False(BowlingRules.CanSplash(false, 1f));
    }

    [Fact]
    public void BottleNeedsMoreAccurateAimThanABodyBeforeItHitsTheFloor()
    {
        const float along = .5f, offset = .20f;
        float squared = along * along + offset * offset;
        float body = BowlingRules.Contact(along, squared, .15f + BowlingRules.RatMargin, 1, 1);
        float bottle = BowlingRules.Contact(along, squared, .15f + BowlingRules.BottleMargin, 1, 1);
        Assert.True(body < along);
        Assert.Equal(float.PositiveInfinity, bottle);
        Assert.True(BowlingRules.Splash > offset);
    }

    [Fact]
    public void LateEffectsAndRepeatedLaunchMessagesDoNotRestartFlight()
    {
        float lifetime = BowlingRules.Flight;
        Assert.True(BowlingRules.Newer(0, -1, 0, lifetime));
        Assert.True(BowlingRules.Newer(0, -1, lifetime - .01f, lifetime));
        Assert.False(BowlingRules.Newer(1, 1, 1.4, lifetime));
        Assert.False(BowlingRules.Newer(1, 2, 1.4, lifetime));
        Assert.False(BowlingRules.Newer(1, 0, 1d + lifetime, lifetime));
        Assert.False(BowlingRules.Newer(10, 1, 1, lifetime));
        Assert.False(BowlingRules.Newer(double.NaN, 1, 1, lifetime));
    }

    [Fact]
    public void TeleportAndExpiredFlightCannotStrikeRatsAlongTheDiscontinuity()
    {
        Assert.True(BowlingRules.OnArc(.35f, 3f, .07f));
        Assert.False(BowlingRules.OnArc(.35f, 3f, .55f));
        Assert.False(BowlingRules.OnArc(.35f, 30f, .01f));
        Assert.False(BowlingRules.OnArc(BowlingRules.Flight + .01f, 3f, .01f));
        Assert.False(BowlingRules.OnArc(.35f, float.NaN, .01f));
    }
}
