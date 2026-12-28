using System;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests;

public class MoleViewTests
{
    private static MoleView Lens => new() { Actor = 0, Yaw = 30, Pitch = -15, Fov = 90, Aspect = 2 };

    [Fact]
    public void ReportCarriesOneBodyAndFiveCameraMeasurements()
    {
        Assert.Equal(28, Marshal.SizeOf<MoleView>());
        Assert.Equal(0, Marshal.OffsetOf<MoleView>(nameof(MoleView.Actor)).ToInt32());
        string[] fields = { "Yaw", "Pitch", "Distance", "Fov", "Aspect" };
        for (int i = 0; i < fields.Length; i++)
            Assert.Equal(8 + 4 * i, Marshal.OffsetOf<MoleView>(fields[i]).ToInt32());
        Assert.False(default(MoleView).Valid);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(float.PositiveInfinity)]
    public void NonFiniteCameraMeasurementsAreNeverAccepted(float value)
    {
        Assert.False((Lens with { Yaw = value }).Valid);
        Assert.False((Lens with { Pitch = value }).Valid);
        Assert.False((Lens with { Distance = value }).Valid);
        Assert.False((Lens with { Fov = value }).Valid);
        Assert.False((Lens with { Aspect = value }).Valid);
    }

    [Fact]
    public void TransportRangesIncludeOnlyRealCameraAnglesAndBoundedViews()
    {
        var lower = Lens with { Yaw = 0, Pitch = -90, Distance = 0f, Fov = .1f, Aspect = .2f };
        var upper = Lens with { Yaw = 359.99f, Pitch = 90, Distance = 64f, Fov = 120f, Aspect = 5f };
        Assert.True(lower.Valid && upper.Valid);
        Assert.False((lower with { Yaw = -.01f }).Valid);
        Assert.False((upper with { Yaw = 360 }).Valid);
        Assert.False((lower with { Pitch = -90.1f }).Valid);
        Assert.False((upper with { Pitch = 90.1f }).Valid);
        Assert.False((lower with { Distance = -.1f }).Valid);
        Assert.False((upper with { Distance = 64.1f }).Valid);
        Assert.False((lower with { Fov = 0 }).Valid);
        Assert.False((upper with { Fov = 120.1f }).Valid);
        Assert.False((lower with { Aspect = .19f }).Valid);
        Assert.False((upper with { Aspect = 5.1f }).Valid);
    }

    [Fact]
    public void HostRejectsTheOldBodyAndChecksTheActiveCameraMode()
    {
        Assert.True(Lens.Matches(0, true, 10f, 90f));
        Assert.False(Lens.Matches(1, true, 10f, 90f));
        Assert.False(Lens.Matches(0, false, 10f, 90f));
        Assert.False(Lens.Matches(0, true, 10f, 89.99f));
        var orbit = Lens with { Actor = 7, Distance = 10.5f, Fov = 43f };
        Assert.True(orbit.Matches(7, false, 10.5f, 43f));
        Assert.False(orbit.Matches(7, false, 10.4f, 43f));
        Assert.False(orbit.Matches(7, true, 10.5f, 90f));
        Assert.False((orbit with { Aspect = float.NaN }).Matches(7, false, 10.5f, 43f));
    }

    [Fact]
    public void ScreenEdgesScaleWithDepthAndAspectAndRespectBothClipPlanes()
    {
        var view = Lens;
        Assert.Equal(1f, view.HalfHeight, 5);
        bool Shows(float x, float y, float z) => MoleView.OnScreen(x, y, z, .1f, 100f, view.HalfHeight, view.Aspect);
        Assert.True(Shows(2, 1, 1) && Shows(-4, -2, 2));
        Assert.True(Shows(0, 0, .1f) && Shows(0, 0, 100f));
        Assert.False(Shows(2.01f, 0, 1) || Shows(-2.01f, 0, 1));
        Assert.False(Shows(0, 1.01f, 1) || Shows(0, -1.01f, 1));
        Assert.False(Shows(0, 0, -.2f) || Shows(0, 0, .099f) || Shows(0, 0, 100.1f));
        Assert.False(Shows(float.NaN, 0, 1) || Shows(0, 0, float.PositiveInfinity));
        var narrow = Lens with { Fov = 60f };
        Assert.Equal(Math.Sqrt(1d / 3d), narrow.HalfHeight, 5);
    }
}
