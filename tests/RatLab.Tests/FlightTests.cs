using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class FlightTests
{
    // 飞鼠登记的默认值，和 docs/design.md 的可调数值表一致。
    private const float KickCost = .25f, Cost = .18f, Descent = .6f;

    // 平时跑动的镜头略微朝下，对应平飞。
    private const float LevelView = -15f, Gravity = 15f, Cruise = 4.25f;

    // 沿 z 轴直飞。每一步都核对势能加动能没有凭空变多。
    private static (float Distance, float Height, float Peak, float Forward, float Vertical, float Speed, float Pace) Fly(
        float forward, float vertical, float seconds, Func<float, (float Look, float Back)> control,
        int hz = 60, float descent = Descent, float efficiency = Cruise - 3f, float floor = float.MinValue)
    {
        var wing = new GliderAero();
        float dt = 1f / hz, x = 0, y = vertical, z = forward, distance = 0, height = 0, peak = 0;
        for (int i = 0; i < seconds * hz && height > floor; i++)
        {
            var (look, back) = control(i * dt);
            float before = (x * x + y * y + z * z) / 2;
            wing.Step(ref x, ref y, ref z, 0, 1, look, back, descent, efficiency, Gravity * dt, dt);
            Assert.True((x * x + y * y + z * z) / 2 + Gravity * y * dt <= before);
            distance += z * dt;
            height += y * dt;
            peak = Math.Max(peak, height);
        }
        return (distance, height, peak, z, y, MathF.Sqrt(x * x + y * y + z * z), wing.Pace);
    }

    // 三条滑杆的两端都要算数。2.38 是默认冲刺，4.2 是两条推力都拉满再冲刺。
    [Theory]
    [InlineData(.6f, 1.25f)]
    [InlineData(.6f, 2.38f)]
    [InlineData(.3f, 1f)]
    [InlineData(3f, 1f)]
    [InlineData(3f, 4.2f)]
    public void LevelFlightSettlesAtCruiseSpeedAndTheChosenDescent(float descent, float efficiency)
    {
        var flight = Fly(1.6f, 0, 10, _ => (LevelView, 0), descent: descent, efficiency: efficiency);
        Assert.Equal(3f + efficiency, flight.Forward, .02f);
        Assert.Equal(-descent, flight.Vertical, .02f);
        Assert.Equal(1f, flight.Pace, .01f);
    }

    [Fact]
    public void LookingDownTradesHeightForSpeedWithinHalfASecond()
    {
        // 定稿试算 6.01 米/秒。
        var dive = Fly(Cruise, -Descent, .5f, _ => (-45, 0));
        Assert.InRange(dive.Speed, 5.8f, 6.3f);
        Assert.True(Fly(Cruise, -Descent, .5f, _ => (-60, 0)).Speed > dive.Speed);
        Assert.True(Fly(Cruise, -Descent, .5f, _ => (-30, 0)).Speed < dive.Speed);
    }

    [Fact]
    public void EverySliderStillCountsInADive()
    {
        static (float Forward, float Vertical) Dive(float descent, float efficiency)
        {
            var flight =
                Fly(Cruise, -.6f, 1.5f, _ => (-45, 0), descent: descent, efficiency: efficiency);
            return (flight.Forward, flight.Vertical);
        }
        var normal = Dive(.6f, 1.25f);
        Assert.True(Dive(.6f, 1.75f).Forward > normal.Forward + .2f);
        Assert.True(Dive(1.5f, 1.25f).Vertical < normal.Vertical - .2f);
    }

    [Theory]
    [InlineData(LevelView, 1f)]
    [InlineData(-60f, 1f)]
    [InlineData(30f, 0f)]
    public void HoldingThePullClimbsOnceThenFloatsDown(float look, float back)
    {
        // 定稿试算升 0.35 米，稳定后每秒下沉 0.73 米。下降滑杆调到最慢时，后拉也跟着慢，但不比平飞慢。
        var climb = Fly(Cruise, -Descent, 1, _ => (look, back));
        Assert.InRange(climb.Peak, .3f, .4f);
        Assert.True(climb.Height < 0);
        foreach (float descent in new[] { .3f, .6f, 3f })
        {
            var held = Fly(Cruise, -Descent, 8, _ => (look, back), descent: descent);
            Assert.InRange(held.Vertical, -.8f, -Math.Min(descent, .6f));
            Assert.True(held.Forward > 0);
        }
    }

    [Fact]
    public void NoCameraAngleHangsInTheAir()
    {
        // 房规下沉每秒 0.6 米。微微抬头可以飘久一点，但每秒至少掉 0.35 米。
        for (int look = -25; look <= 30; look += 5)
            Assert.InRange(Fly(Cruise, -Descent, 12, _ => (look, 0)).Vertical, -3f, -.35f);
    }

    [Fact]
    public void DivingFirstBuysAHigherClimb()
    {
        float Climb(float dive)
        {
            var bottom = Fly(Cruise, -Descent, dive, _ => (-60, 0));
            return Fly(bottom.Forward, bottom.Vertical, 1.5f, _ => (30, 0)).Peak;
        }
        Assert.True(Climb(.6f) > Climb(0) + .1f);
    }

    [Fact]
    public void ATableJumpWithALevelViewCrossesTheRoom()
    {
        // 1.1 米桌面，起跳水平 1.6 米/秒。定稿试算 5.96 米。
        Assert.InRange(Fly(1.6f, 0, 5, _ => (LevelView, 0), floor: -1.1f).Distance, 5.5f, 6.5f);
    }

    [Fact]
    public void TickRateBarelyChangesTheFlight()
    {
        static float[] Results(int hz)
        {
            var dive = Fly(Cruise, -Descent, .5f, _ => (-45, 0), hz);
            // 从 2.2 米架子低头 45 度，再抬头 20 度飞到地面。
            var swoop = Fly(1.6f, 0, 10, t => (t < .45f ? -45 : 20, 0), hz, floor: -2.2f);
            return new[]
            {
                dive.Speed, dive.Height, swoop.Distance, Fly(Cruise, -Descent, 1, _ => (30, 0), hz).Peak,
                Fly(1.6f, 0, 5, _ => (LevelView, 0), hz, floor: -1.1f).Distance,
                Fly(Cruise, -Descent, 6, _ => (30, 0), hz).Vertical
            };
        }
        float[] slow = Results(30), usual = Results(60), fast = Results(100);
        for (int i = 0; i < usual.Length; i++)
        {
            Assert.InRange(slow[i] / usual[i], .95f, 1.05f);
            Assert.InRange(fast[i] / usual[i], .95f, 1.05f);
            Assert.InRange(slow[i] / fast[i], .95f, 1.05f);
        }
    }

    [Theory]
    [InlineData(4.25f)]
    [InlineData(8f)]
    public void TurnsAreSymmetricCostSpeedAndStayWithinTheSideLimit(float forward)
    {
        (float X, float Y, float Z, float Bank) Turn(float side)
        {
            var wing = new GliderAero();
            float x = 0, y = -.6f, z = forward;
            const float dt = 1f / 60;
            for (int i = 0; i < 15; i++)
            {
                float previousX = x, previousZ = z, before = (x * x + y * y + z * z) / 2;
                wing.Step(ref x, ref y, ref z, side, 0, LevelView, 0, Descent, Cruise - 3f, Gravity * dt, dt);
                Assert.True((x * x + y * y + z * z) / 2 + Gravity * y * dt <= before);
                float turned = MathF.Atan2(previousZ * x - previousX * z, previousX * x + previousZ * z);
                Assert.InRange(side * turned / dt * MathF.Sqrt(previousX * previousX + previousZ * previousZ), 0, 2.21f * Gravity);
                Assert.True(side * wing.Bank > 0);
            }
            return (x, y, z, wing.Bank);
        }
        var (left, right) = (Turn(-1), Turn(1));
        Assert.Equal(-left.X, right.X, 4);
        Assert.Equal(left.Y, right.Y, 4);
        Assert.Equal(left.Z, right.Z, 4);
        Assert.Equal(-left.Bank, right.Bank, 3);
        // 多拉出来的侧向升力要花速度。
        float straight = Fly(forward, -.6f, .25f, _ => (LevelView, 0)).Speed;
        Assert.True(MathF.Sqrt(right.X * right.X + right.Y * right.Y + right.Z * right.Z) < straight - .1f);
    }

    [Fact]
    public void AStoppedGliderCannotHangInTheAir()
    {
        Assert.InRange(Fly(0, 0, 1, _ => (30, 1)).Height, -1f, -.5f);
        var wing = new GliderAero();
        float x = 0, y = 0, z = 0;
        wing.Step(ref x, ref y, ref z, 1, 0, 30, 1, Descent, Cruise - 3f, .25f, 1f / 60);
        Assert.True(x > 0 && y < 0 && Math.Abs(z) < .001f);
    }

    [Fact]
    public void TheSteepestDiveNeverFlipsBackward()
    {
        foreach (int hz in new[] { 30, 60, 100 })
            for (float speed = .1f; speed < 2f; speed += .1f)
                Assert.True(Fly(speed * .2f, -speed, 1, _ => (-89, 0), hz, descent: 3f, efficiency: 1f).Distance > 0);
    }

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
    public void TheWingWaitsForGroundGraceAndLocksOnExhaustion()
    {
        var flight = new Flight();
        Assert.False(flight.CanOpen(.20f, 1f));
        Assert.True(flight.CanOpen(.21f, 1f));
        Assert.False(flight.CanOpen(.50f, 0));
        Assert.False(flight.CanOpen(.55f, 1));
        flight.Land();
        Assert.True(flight.CanOpen(.21f, 1));
    }

    [Fact]
    public void ClimbUsesSprintRateOnceAndCannotRecoverWhileClinging()
    {
        var flight = new Flight();
        Assert.True(flight.CanClimb(1));
        Assert.True(flight.CanKick(true, 0f, 1, KickCost, climbing: true));
        Assert.False(flight.CanKick(false, 0f, 1, KickCost, climbing: true));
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
        Assert.Equal(ready, flight.CanKick(pressed, airborne, energy, KickCost));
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
            Assert.True(flight.CanKick(true, .5f, 1, KickCost));
            flight.PushOff(1, 2, -.6f, -.8f);
            flight.ObservePosition(1, 2);
            Assert.False(flight.CanKick(true, .5f, 1, KickCost));
            flight.ObservePosition(1.08f, 1.94f); // 沿墙移动
            Assert.False(flight.CanKick(true, .5f, 1, KickCost));
            flight.ObservePosition(.94f, 1.92f);
            Assert.False(flight.CanKick(false, .5f, 1, KickCost));
        }
        flight.PushOff(1, 2, 0, 1);
        flight.Land();
        Assert.True(flight.CanKick(true, .5f, 1, KickCost));
    }

    [Fact]
    public void AWallJumpCostsOnceAndLeavesOrdinarySprintAndGlideCostsIntact()
    {
        var flight = new Flight();
        Assert.Equal(.25f, flight.SpendKick(.5f, .504f, KickCost), 6);
        Assert.Equal(.246f, flight.SpendKick(.5f, .496f, KickCost), 6);
        Assert.True(flight.CanOpen(.5f, .25f));
        Assert.Equal(.2464f, flight.Spend(.25f, .26f, .02f, Cost), 6);
        Assert.Equal(0, flight.SpendKick(.25f, .254f, KickCost));
        Assert.True(flight.Exhausted);
        Assert.False(flight.CanKick(true, 2, .5f, KickCost));
        Assert.False(flight.CanOpen(2, .5f));
        flight.Land();
        Assert.True(flight.CanKick(true, .4f, .5f, KickCost));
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
        const float vertical = -.2f;
        Assert.True(flight.CanOpen(.5f, energy));
        Assert.True(Flight.RecordGlide(false, vertical, 7, ref origin));
        flight.Spend(energy, energy, .02f, Cost);
        Assert.Equal(exhaust, flight.Exhausted);
        bool holding = exhaust;
        if (holding && flight.CanOpen(.6f, .2f))
            Flight.RecordGlide(false, vertical, 3, ref origin);
        Assert.Equal(7, origin);
        // 老鼠预制体的阈值为 2，脚本默认值为 4。两种情况下都由原版按最后的滑翔高度结算。
        float safeFloor = 7f - fallDamageHeight;
        Assert.True(origin - (safeFloor - .01f) > fallDamageHeight);
        Assert.False(origin - safeFloor > fallDamageHeight);
    }

    [Fact]
    public void GlidingSuppressesRecoveryButDoesNotRefundSprint()
    {
        var flight = new Flight();
        Assert.Equal(0.4964f, flight.Spend(0.5f, 0.504f, 0.02f, Cost), 6);
        Assert.Equal(0.4924f, flight.Spend(0.5f, 0.496f, 0.02f, Cost), 6);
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
                energy = flight.Spend(energy, energy, 1f / ticksPerSecond, Cost);
            Assert.Equal(1f - second * .18f, energy, 4);
            Assert.False(flight.Exhausted);
        }
        energy = flight.Spend(energy, energy, .55f, Cost);
        Assert.Equal(.001f, energy, 4);
        Assert.False(flight.Exhausted);
        Assert.Equal(0f, flight.Spend(energy, energy, .01f, Cost));
        Assert.True(flight.Exhausted);
    }

    [Fact]
    public void ExhaustionSurvivesRegenerationUntilLanding()
    {
        var flight = new Flight();
        Assert.Equal(0f, flight.Spend(0.003f, 0.003f, 0.02f, Cost));
        Assert.False(flight.CanOpen(1f, 0.5f));
        flight.Land();
        Assert.True(flight.CanOpen(0.3f, 0.5f));
    }

    [Fact]
    public void BoostWindowRejectsExpiredAndImplausibleTimestamps()
    {
        Assert.True(Flight.Active(0.1, 3));
        Assert.True(Flight.Active(4, 4));
        Assert.False(Flight.Active(0, 4));
        Assert.False(Flight.Active(-0.01, 3));
        Assert.True(Flight.Active(3, 3));
        Assert.True(Flight.Active(3.3, 3));
        Assert.False(Flight.Active(3.301, 3));
        Assert.False(Flight.Active(4.4, 4));
        Assert.False(Flight.Active(double.NaN, 3));
    }
}
