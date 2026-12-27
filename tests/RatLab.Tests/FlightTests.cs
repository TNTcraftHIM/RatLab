using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class FlightTests
{
    [Theory]
    [InlineData(true, -.02f)]
    [InlineData(false, 0f)]
    [InlineData(false, .02f)]
    public void LandingOrInterruptedDescentDoesNotResetTheDrop(bool grounded, float vertical)
    {
        float origin = 9;
        Assert.False(Flight.RecordGlide(grounded, vertical, 4, ref origin));
        Assert.Equal(9, origin);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReleasingOrExhaustingLeavesTheLastGlideHeightForTheGame(bool exhaust)
    {
        var flight = new Flight();
        float origin = 12;
        float energy = exhaust ? .003f : .5f;
        float vertical = -.2f;
        Assert.True(flight.LimitDescent(ref vertical, .25f, .02f, .5f, energy));
        Assert.True(Flight.RecordGlide(false, vertical, 7, ref origin));
        flight.Spend(energy, energy, .02f);
        Assert.Equal(exhaust, flight.Exhausted);
        vertical = -.2f;
        bool holding = exhaust;
        if (holding && flight.LimitDescent(ref vertical, .25f, .02f, .6f, .2f))
            Flight.RecordGlide(false, vertical, 3, ref origin);
        Assert.Equal(7, origin);
        Assert.True(origin - 2 > 4);
        Assert.False(origin - 3 > 4);
    }

    [Theory]
    [InlineData(0.02f)]
    [InlineData(0.01f)]
    [InlineData(0.0333333f)]
    public void DescentLimitIncludesTheGamesNextGravityStep(float dt)
    {
        var flight = new Flight();
        float y = -0.1f;
        Assert.True(flight.LimitDescent(ref y, 0.25f, dt, 0.3f, 1f));
        Assert.True(y < 0f);
        Assert.Equal(-0.9f, (y - 0.25f * dt) / dt, 5);
    }

    [Theory]
    [InlineData(0.05f, 0.4f)]
    [InlineData(0f, 0.4f)]
    [InlineData(-0.004f, 0.4f)]
    [InlineData(-0.05f, 0.2f)]
    public void JumpAndGraceWindowRemainUntouched(float velocity, float airborne)
    {
        var flight = new Flight();
        float y = velocity;
        Assert.False(flight.LimitDescent(ref y, 0.25f, 0.02f, airborne, 1f));
        Assert.Equal(velocity, y);
    }

    [Fact]
    public void GlidingSuppressesRecoveryButDoesNotRefundSprint()
    {
        var flight = new Flight();
        Assert.Equal(0.495f, flight.Spend(0.5f, 0.504f, 0.02f), 6);
        Assert.Equal(0.491f, flight.Spend(0.5f, 0.496f, 0.02f), 6);
        float energy = 1f;
        for (int i = 0; i < 50; i++)
            energy = flight.Spend(energy, energy, 0.02f);
        Assert.Equal(0.75f, energy, 5);
    }

    [Fact]
    public void ExhaustionSurvivesRegenerationUntilLanding()
    {
        var flight = new Flight();
        float y = -0.2f;
        Assert.Equal(0f, flight.Spend(0.003f, 0.003f, 0.02f));
        Assert.False(flight.LimitDescent(ref y, 0.25f, 0.02f, 1f, 0.5f));
        flight.Land();
        Assert.True(flight.LimitDescent(ref y, 0.25f, 0.02f, 0.3f, 0.5f));
    }

    [Fact]
    public void ZeroEnergyCannotBeginAGlide()
    {
        var flight = new Flight();
        float y = -0.2f;
        Assert.False(flight.LimitDescent(ref y, 0.25f, 0.02f, 0.3f, 0f));
        Assert.False(flight.LimitDescent(ref y, 0.25f, 0.02f, 0.5f, 0.1f));
        Assert.Equal(-0.2f, y);
    }

    [Fact]
    public void BoostWindowRejectsExpiredAndImplausibleTimestamps()
    {
        Assert.True(Flight.Active(0.1, Balance.BoostSeconds));
        Assert.True(Flight.Active(4, Balance.ScanSeconds));
        Assert.False(Flight.Active(0, Balance.ScanSeconds));
        Assert.False(Flight.Active(-0.01, Balance.BoostSeconds));
        Assert.True(Flight.Active(2, Balance.BoostSeconds));
        Assert.False(Flight.Active(2.4, Balance.BoostSeconds));
        Assert.False(Flight.Active(4.4, Balance.ScanSeconds));
        Assert.False(Flight.Active(double.NaN, Balance.BoostSeconds));
    }
}
