using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

[Collection("Host tuning")]
public class MirrorMotionTests
{
    [Fact]
    public void DelayedMessagesExpireAtTheOriginalDeadline()
    {
        Assert.True(MirrorMotion.Active(8, 10.999));
        Assert.False(MirrorMotion.Active(8, 11));
        Assert.False(MirrorMotion.Active(8, 11.001));
        Assert.True(MirrorMotion.Active(11, 11));
    }

    [Fact]
    public void AShorterDecoyDoesNotShortenTheBoost()
    {
        var previous = Tuning.Current;
        try
        {
            Tuning.Current.SixDecoyTenths = 17;
            Assert.True(MirrorMotion.Active(8, 9.699));
            Assert.False(MirrorMotion.Active(8, 9.7));
            Assert.Equal(3f, Balance.BoostSeconds);
        }
        finally
        {
            Tuning.Current = previous;
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void AStationaryRatAndItsDoubleStartApartOnEitherSide(int side)
    {
        var mirror = new MirrorMotion(5 + side * MirrorMotion.Spacing / 2, -3, 0);
        var initial = mirror.Reflect(5, -3, 0);
        Assert.True(side * (initial.X - 5) > 0);
        Assert.Equal(5 + side * MirrorMotion.Spacing, initial.X, 5);
        Assert.Equal(-3, initial.Z);
        Assert.Equal(initial, mirror.Reflect(5, -3, 0));
        var turn = mirror.Reflect(5, -3, 72);
        Assert.Equal(initial.X, turn.X);
        Assert.Equal(initial.Z, turn.Z);
        Assert.Equal(-72, turn.Yaw);
    }

    [Fact]
    public void TurningDoesNotRotateTheCastAxisAndLateObserversReachTheSamePose()
    {
        var mirror = new MirrorMotion(2, 4, 90);
        var start = mirror.Reflect(2, 4.16f, 90);
        var turn = mirror.Reflect(3, 4.16f, 130);
        var finish = mirror.Reflect(3, 5.16f, 180);
        Assert.Equal(1, turn.X - start.X, 5);
        Assert.Equal(start.Z, turn.Z, 5);
        Assert.Equal(50, turn.Yaw);
        Assert.Equal(turn.X, finish.X, 5);
        Assert.Equal(-1, finish.Z - turn.Z, 5);
        Assert.Equal(0, finish.Yaw);
        var late = new MirrorMotion(2, 4, 90);
        Assert.Equal(finish, late.Reflect(3, 5.16f, 180));
    }

    [Theory]
    [InlineData(31, 2, 0)]
    [InlineData(-135, -1, 3)]
    [InlineData(179, 0.01f, -0.02f)]
    public void EveryStepPreservesForwardSpeedAndReversesStrafing(float yaw, float along, float across)
    {
        var mirror = new MirrorMotion(-1, 3, yaw);
        double angle = yaw * Math.PI / 180;
        float x = (float)Math.Sin(angle);
        float z = (float)Math.Cos(angle);
        var a = mirror.Reflect(-2, 1, yaw);
        var b = mirror.Reflect(-2 + along * x + across * z, 1 + along * z - across * x, yaw + 15);
        float dx = b.X - a.X;
        float dz = b.Z - a.Z;
        Assert.Equal(along, dx * x + dz * z, 5);
        Assert.Equal(-across, dx * z - dz * x, 5);
        Assert.Equal(-15, b.Yaw - a.Yaw);
    }
}
