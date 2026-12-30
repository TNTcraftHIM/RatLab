using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class FlightTests
{
    [Theory]
    [InlineData(0f, 1f, 0f)]
    [InlineData(-.259f, 0f, 0f)]
    [InlineData(.087f, -.05f, 0f)]
    [InlineData(-.8f, 1f, -1f)]
    [InlineData(.6f, 0f, 1f)]
    [InlineData(-.8f, -.75f, .75f)]
    public void LevelViewKeepsNormalGlideAndPullBackOverridesADive(float lookY, float moveY, float pitch) =>
        Assert.Equal(pitch, GliderAero.Pitch(lookY, moveY));

    [Fact]
    public void OnlyAnActualAirborneRiseUpdatesTheFallOrigin()
    {
        float origin = 2;
        Assert.True(Flight.RecordGlide(false, .03f, 3, ref origin, rose: true));
        Assert.False(Flight.RecordGlide(false, 0f, 4, ref origin));
        Assert.False(Flight.RecordGlide(true, .03f, 5, ref origin, rose: true));
        Assert.Equal(3f, origin);
    }

    [Fact]
    public void DiveKeepsItsMomentumBeforeTheWingWinsBackPartOfTheHeight()
    {
        const float dt = .0167f;
        var wing = new GliderAero();
        float x = 1.12f, y = -3f, z = 0, height = 6.2f, low = 6.2f;
        float Head() => height + (x * x + y * y + z * z) * dt / .5f;
        void Step(float pitch)
        {
            float before = Head();
            wing.Step(ref x, ref y, ref z, 1, 0, pitch, false, .25f, dt);
            height += y * dt;
            Assert.True(Head() < before);
            low = System.Math.Min(low, height);
        }
        for (int i = 0; i < 36; i++)
            Step(-1);
        Assert.True(x > 4f && y < -6f && height < 3f);
        Step(1);
        Assert.True(y < -3f);
        for (int i = 1; i < 25; i++)
            Step(1);
        Assert.InRange(height, low + .75f, 4f);
        Assert.True(y > 1f);
        for (int i = 0; i < 65; i++)
            Step(1);
        Assert.True(wing.Stalled && y < -1f);
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(1f)]
    public void SteeringBanksBeforeChangingCourseAndCannotCreateSpeedAtRest(float turn)
    {
        var wing = new GliderAero();
        float x = 0, y = 0, z = 0;
        wing.Step(ref x, ref y, ref z, turn, 0, 1, false, .25f, .0167f);
        Assert.Equal((0f, -.25f, 0f), (x, y, z));
        z = 4f;
        wing.Step(ref x, ref y, ref z, turn, 0, 0, false, .25f, .0167f);
        Assert.InRange(turn * wing.Bank, 4f, 6f);
        Assert.True(z > 3.8f && x * turn > 0);
        for (int i = 0; i < 17; i++)
            wing.Step(ref x, ref y, ref z, turn, 0, 0, false, .25f, .0167f);
        Assert.True(x * turn > 1f && wing.Bank * turn > 20f);
    }

    [Theory]
    [InlineData(30, 1f)]
    [InlineData(60, 1f)]
    [InlineData(60, .25f)]
    [InlineData(100, 1f)]
    public void PracticePullAtLowSpeedClimbsOnceThenGlidesEvenWithRepeatedInput(int hz, float pull)
    {
        const float start = 7.2f;
        var wing = new GliderAero();
        float dt = 1f / hz;
        float x = .1f, y = -.6f, z = 0, height = start, origin = start;
        void Fly(float pitch, int steps)
        {
            for (int i = 0; i < steps; i++)
            {
                wing.StepWingsuit(ref x, ref y, ref z, 1, 0, pitch, 0, dt, .6f, 1.25f);
                height += y * dt;
                // 轻拉最后一步的残余升高可能被世界坐标舍入，不能因此误判收翼。
                Assert.True(Flight.RecordGlide(false, y * dt, height, ref origin, height > origin));
                Assert.False(wing.Stalled);
                Assert.True(y >= -.65f && height <= start + 1.05f);
            }
        }
        Fly(pull, hz / 5);
        Assert.True(height > start + .4f * pull);
        Fly(pull, 2 * hz);
        Assert.True(x > 2f && y < 0);
        for (int i = 0; i < 8; i++)
        {
            Fly(0, hz / 10);
            Fly(1, hz / 5);
        }
    }

    [Theory]
    [InlineData(5f, -.61f, -.55f)]
    [InlineData(10f, .2f, 1f)]
    public void PracticeLookingSlightlyUpEasesTheDescentBeforeClimbing(float degrees, float low, float high)
    {
        var wing = new GliderAero();
        float x = 4.25f, y = -.6f, z = 0;
        float lookY = System.MathF.Sin(degrees * System.MathF.PI / 180);
        wing.StepWingsuit(ref x, ref y, ref z, 1, 0, GliderAero.Pitch(lookY, 1), lookY, 1f / 60, .6f, 1.25f);
        Assert.InRange(y, low, high);
    }

    [Fact]
    public void PracticeLookingAtTheLandingSpotBuildsSpeedWithoutDivingIntoTheFloor()
    {
        var wing = new GliderAero();
        const float dt = 1f / 60, lookY = -.7071068f;
        float x = 1.5f, y = -.6f, z = 0, drop = 0;
        for (int step = 0; step < 21; step++)
        {
            wing.StepWingsuit(ref x, ref y, ref z, 1, 0, GliderAero.Pitch(lookY, 1), lookY, dt, .6f, 1.25f);
            drop -= y * dt;
        }
        Assert.InRange(drop, .35f, .40f);
        Assert.True(x > 5f);
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(1f)]
    public void PracticePullAndCountersteeringChangeTheFlightPathImmediately(float turn)
    {
        var wing = new GliderAero();
        float x = 0, y = -2.8f, z = 5.6f;
        wing.StepWingsuit(ref x, ref y, ref z, turn, 1, GliderAero.Pitch(-.866f, -1), -.866f, 1f / 60, .6f, 1.25f);
        Assert.True(y > 0 && x * turn > 0 && z > 0);
        float heading = x / z;
        wing.StepWingsuit(ref x, ref y, ref z, -turn, 1, 0, 0, 1f / 60, .6f, 1.25f);
        Assert.True(z > 0 && (x / z - heading) * turn < 0);
        Assert.InRange(y, -.65f, -.55f);
    }

    [Fact]
    public void WingUsesTheSameGraceAndExhaustionAsOrdinaryGliding()
    {
        var flight = new Flight();
        Assert.False(flight.CanOpen(.20f, 1f));
        Assert.True(flight.CanOpen(.21f, 1f));
        Assert.False(flight.CanOpen(.50f, 0));
        Assert.False(flight.CanOpen(.55f, 1));
        flight.Land();
        Assert.True(flight.CanOpen(.21f, 1));
    }

    [Theory]
    [InlineData(.01f)]
    [InlineData(.0167f)]
    [InlineData(.02f)]
    [InlineData(.0333333f)]
    public void GlideAddsThrustBeforeAirDragWithoutCompoundingSpeed(float dt)
    {
        // 原版先按输入加速，再对每步水平位移限幅、乘以 AirDrag。
        float step = 0;
        void Fly(float direction, bool sprint)
        {
            float acceleration = sprint ? .42f : .30f;
            float extra = Flight.GlideStep(acceleration, sprint, dt, Tuning.Defaults);
            step = System.Math.Clamp(step + direction * (acceleration * dt + extra), -1f, 1f) * .8f;
        }
        for (int i = 0; i < 100; i++)
            Fly(1, false);
        Assert.Equal(1.5f, step / dt, 5);
        for (int i = 0; i < 100; i++)
            Fly(1, true);
        Assert.Equal(2.856f, step / dt, 5);
        Fly(0, true);
        Assert.Equal(2.856f * .8f, step / dt, 5);
        Fly(-1, false);
        Assert.Equal((2.856f * .8f - .375f) * .8f, step / dt, 5);
        for (int i = 0; i < 100; i++)
            Fly(-1, false);
        Assert.Equal(-1.5f, step / dt, 5);
    }

    [Fact]
    public void GlideBonusesCanBeDisabledIndependentlyAndOnlyAffectTheCurrentStep()
    {
        var tuning = Tuning.Defaults;
        tuning.GlideSpeed = 0;
        Assert.Equal(0f, Flight.GlideStep(.3f, false, .02f, tuning));
        Assert.Equal(.42f * .45f * .02f, Flight.GlideStep(.42f, true, .02f, tuning), 6);
        tuning.GlideSprint = 0;
        Assert.Equal(0f, Flight.GlideStep(.42f, true, .02f, tuning));
        tuning.GlideSpeed = 50;
        Assert.Equal(.003f, Flight.GlideStep(.3f, false, .02f, tuning), 6);
        Assert.Equal(.0042f, Flight.GlideStep(.42f, true, .02f, tuning), 6);
    }

    [Fact]
    public void ClimbUsesSprintRateOnceAndCannotRecoverWhileClinging()
    {
        var flight = new Flight();
        Assert.True(flight.CanClimb(1));
        Assert.True(flight.CanKick(true, 0f, 1, climbing: true));
        Assert.False(flight.CanKick(false, 0f, 1, climbing: true));
        Assert.True(flight.CanClimb(.02f));
        Assert.False(flight.CanClimb(0));
        Assert.Equal(.496f, flight.SpendClimb(.5f, .502f, .02f, 5f), 6);
        Assert.Equal(.496f, flight.SpendClimb(.5f, .496f, .02f, 5f), 6);
        Assert.Equal(0, flight.SpendClimb(.002f, .005f, .02f, 5f));
        Assert.False(flight.CanClimb(.03f));
        flight.Land();
        Assert.True(flight.CanClimb(.12f));
    }

    [Theory]
    [InlineData(.01f)]
    [InlineData(.016666667f)]
    [InlineData(.02f)]
    public void ClimbRateAccountsForTheFollowingGravityStep(float dt)
    {
        const float gravity = .25f;
        Assert.Equal(1.2f, (Flight.ClimbStep(gravity, dt) - gravity * dt) / dt, 5);
    }

    [Theory]
    [InlineData(false, .4f, 1f, false)]
    [InlineData(true, .2f, 1f, false)]
    [InlineData(true, .4f, .249f, false)]
    [InlineData(true, .4f, .25f, true)]
    public void WallJumpRequiresANewPressAfterGroundGraceAndEnoughStamina(
        bool pressed, float airborne, float energy, bool ready)
    {
        var flight = new Flight();
        Assert.Equal(ready, flight.CanKick(pressed, airborne, energy));
        Assert.False(flight.Exhausted);
    }

    [Theory]
    [InlineData(0f, true)]
    [InlineData(-.15f, true)]
    [InlineData(.7f, false)]
    [InlineData(1f, false)]
    [InlineData(-1f, false)]
    public void FloorsSlopesAndCeilingsAreNotWalls(float normalY, bool wall) =>
        Assert.Equal(wall, Flight.IsWall(normalY));

    [Fact]
    public void AnotherKickRequiresLeavingTheWallOrLanding()
    {
        var flight = new Flight();
        for (int i = 0; i < 8; i++)
        {
            Assert.True(flight.CanKick(true, .5f, 1));
            flight.PushOff(1, 2, -.6f, -.8f);
            flight.ObservePosition(1, 2);
            Assert.False(flight.CanKick(true, .5f, 1));
            flight.ObservePosition(1.08f, 1.94f); // 沿墙移动
            Assert.False(flight.CanKick(true, .5f, 1));
            flight.ObservePosition(.94f, 1.92f);
            Assert.False(flight.CanKick(false, .5f, 1));
        }
        flight.PushOff(1, 2, 0, 1);
        flight.Land();
        Assert.True(flight.CanKick(true, .5f, 1));
    }

    [Fact]
    public void AWallJumpCostsOnceAndLeavesOrdinarySprintAndGlideCostsIntact()
    {
        var flight = new Flight();
        Assert.Equal(.25f, flight.SpendKick(.5f, .504f), 6);
        Assert.Equal(.246f, flight.SpendKick(.5f, .496f), 6);
        float y = -.1f;
        Assert.True(flight.LimitDescent(ref y, .25f, .02f, .5f, .25f));
        Assert.Equal(.2464f, flight.Spend(.25f, .26f, .02f), 6);
        Assert.Equal(0, flight.SpendKick(.25f, .254f));
        Assert.True(flight.Exhausted);
        Assert.False(flight.CanKick(true, 2, .5f));
        Assert.False(flight.LimitDescent(ref y, .25f, .02f, 2, .5f));
        flight.Land();
        Assert.True(flight.CanKick(true, .4f, .5f));
    }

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
    [InlineData(true, 2f)]
    [InlineData(false, 2f)]
    [InlineData(true, 4f)]
    [InlineData(false, 4f)]
    public void ReleasingOrExhaustingLeavesTheLastGlideHeightForTheGame(bool exhaust, float fallDamageHeight)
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
        // 老鼠预制体的阈值为 2，脚本默认值为 4。两种情况下都由原版按最后的滑翔高度结算。
        float safeFloor = 7f - fallDamageHeight;
        Assert.True(origin - (safeFloor - .01f) > fallDamageHeight);
        Assert.False(origin - safeFloor > fallDamageHeight);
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
        Assert.Equal(-0.6f, (y - 0.25f * dt) / dt, 5);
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
        Assert.Equal(0.4964f, flight.Spend(0.5f, 0.504f, 0.02f), 6);
        Assert.Equal(0.4924f, flight.Spend(0.5f, 0.496f, 0.02f), 6);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(50)]
    [InlineData(100)]
    public void GlidingSpendsEighteenPercentPerSecondAtAnyTickRate(int ticksPerSecond)
    {
        var flight = new Flight();
        float energy = 1f;
        for (int second = 1; second <= 5; second++)
        {
            for (int i = 0; i < ticksPerSecond; i++)
                energy = flight.Spend(energy, energy, 1f / ticksPerSecond);
            Assert.Equal(1f - second * .18f, energy, 4);
            Assert.False(flight.Exhausted);
        }
        energy = flight.Spend(energy, energy, .55f);
        Assert.Equal(.001f, energy, 4);
        Assert.False(flight.Exhausted);
        Assert.Equal(0f, flight.Spend(energy, energy, .01f));
        Assert.True(flight.Exhausted);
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
        Assert.True(Flight.Active(3, Balance.BoostSeconds));
        Assert.True(Flight.Active(3.3, Balance.BoostSeconds));
        Assert.False(Flight.Active(3.301, Balance.BoostSeconds));
        Assert.False(Flight.Active(4.4, Balance.ScanSeconds));
        Assert.False(Flight.Active(double.NaN, Balance.BoostSeconds));
    }
}
