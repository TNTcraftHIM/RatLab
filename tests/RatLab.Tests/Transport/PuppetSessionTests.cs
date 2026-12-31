using System;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private const ulong PropActor = (1ul << 48) + 33;
    private static readonly Vector3 PuppetEye = new(-3.5f, .75f, 7.125f);
    private static readonly Vector3 PuppetAim = new(-.6f, .8f, 0f);

    // TargetPlusOne=1 表示网络编号为 0 的目标，0 表示不带目标（例如揭开伪装）。
    private static RolePress PuppetPressOf(double at = 39.875, Vector3? eye = null, Vector3? aim = null, ulong targetPlusOne = 1) =>
        new(RoleKeys.Of(Job.Puppeteer), at, eye ?? PuppetEye, aim ?? PuppetAim, targetPlusOne);

    [Fact]
    public void PuppetPressAcceptsZeroTargetIdAndEnforcesPressTimeAndAimBoundaries()
    {
        var press = new PressMessage(PuppetPressOf(at: 0));
        Assert.True(press.Valid(0));
        Assert.True(press.Valid(Math.BitDecrement(1d)));
        Assert.False(press.Valid(1d));
        Assert.True(new PressMessage(PuppetPressOf(at: .1, targetPlusOne: PropActor + 1)).Valid(0));
        Assert.True(new PressMessage(PuppetPressOf(at: .1, targetPlusOne: 0)).Valid(0));
        Assert.False(new PressMessage(PuppetPressOf(at: Math.BitIncrement(.1))).Valid(0));
        Assert.False(new PressMessage(PuppetPressOf(at: -.01)).Valid(0));
        foreach (double now in new[] { -.11, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
            Assert.False(press.Valid(now));
    }

    [Fact]
    public void RemotePuppeteerSendsTheSelectedTargetAndRayThroughTheSharedRolePress()
    {
        SetClient();
        ChangeState(GameState.InGame);
        SetSightClock(40);
        var inbox = Listen();
        var press = PuppetPressOf();
        Session.Wire.Press(press);
        Bus.Inject(0, Encode(81, Match with { Job = Job.Puppeteer, Actor = PropActor }));
        Assert.Empty(Bus.Sent);
        Session.Wire.Press(press);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, packet.Id);
        Assert.Equal(TestProtocol.Channel, packet.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        var data = packet.Bytes;
        Assert.Equal(Encode(81, press), data);
        Bus.Inject(0, data);
        Assert.Empty(inbox.Heard);
        Bus.Inject(0, Encode(81, default(Frame)));
        Session.Wire.Press(press);
        Assert.Single(Bus.Sent);
    }

    [Fact]
    public void HostOnlyForwardsCurrentPuppeteerPressesFromTheActualRemoteSeat()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        var inbox = Listen();
        var press = PuppetPressOf();
        var data = Encode(epoch, press);
        Bus.Inject(0, data);
        Bus.Inject(9, data);
        Bus.Inject(7, data, PreviousChannel);
        RolePress[] invalidPresses =
        [
            PuppetPressOf(at: -.01), PuppetPressOf(at: double.NaN), PuppetPressOf(at: double.PositiveInfinity),
            PuppetPressOf(at: 38.5), PuppetPressOf(at: 40.2), PuppetPressOf(eye: new(float.PositiveInfinity, 0, 0)),
            PuppetPressOf(aim: new(float.NaN, .8f, 0)), PuppetPressOf(aim: default(Vector3)), PuppetPressOf(aim: new(-2, .8f, 0))
        ];
        foreach (var invalid in invalidPresses)
            Bus.Inject(7, Encode(epoch, invalid));
        Assert.Empty(inbox.Heard);
        Assert.Empty(Bus.Sent);
        Session.Wire.Press(press);
        Bus.Inject(7, data);
        var other = PuppetPressOf(targetPlusOne: PropActor + 1);
        Bus.Inject(7, Encode(epoch, other));
        var uncover = PuppetPressOf(targetPlusOne: 0);
        Bus.Inject(7, Encode(epoch, uncover));
        SetSightClock(41);
        Bus.Inject(7, data);
        SetSightClock(40);
        _net.Disconnect(7);
        Bus.Inject(7, data);
        _net.ConnectedClients.Add(7, new object());
        Session.BeginMatch(true);
        Bus.Inject(7, data);
        Assert.Equal(new object[] { ("press", 0ul, press), ("press", 7ul, press), ("press", 7ul, other), ("press", 7ul, uncover) },
            inbox.Heard);
        Assert.Empty(Bus.Sent);
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Plugin.DuelRequests);
    }

    private static Cast RealBowl => new()
    {
        Kind = EffectKind.Bowl,
        Actor = (1ul << 48) + 17,
        Start = 40.125,
        X = 2.25f,
        Y = .625f,
        Z = -3.75f,
        Yaw = 359.999f
    };

    [Fact]
    public void BowlCastBroadcastsTheRealBowlIdAndTheDecoyPoseOncePerSeat()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var bowl = RealBowl;
        Session.Emit(bowl);
        Assert.Equal(bowl, Assert.Single(FieldEffects.Events));
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Contains(Bus.Sent, packet => packet.Id == 7);
        Assert.Contains(Bus.Sent, packet => packet.Id == 9);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
            var wire = packet.Bytes;
            Assert.Equal(Size<Cast>(), wire.Length);
            Assert.Equal(epoch, BitConverter.ToUInt32(wire, 0));
            Assert.Equal(23, BitConverter.ToInt32(wire, At<Cast>(nameof(Cast.Kind))));
            Assert.Equal(bowl.Actor, BitConverter.ToUInt64(wire, At<Cast>(nameof(Cast.Actor))));
            Assert.Equal(bowl.Start, BitConverter.ToDouble(wire, At<Cast>(nameof(Cast.Start))));
            Assert.Equal(bowl.X, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.X))));
            Assert.Equal(bowl.Y, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.Y))));
            Assert.Equal(bowl.Z, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.Z))));
            Assert.Equal(bowl.Yaw, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.Yaw))));
        });
        FieldEffects.Events.Clear();
        ReconnectAsClient();
        var data = Bus.Sent[0].Bytes;
        Bus.Inject(0, data);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match));
        Session.Emit(bowl);
        Bus.Inject(9, data);
        Bus.Inject(0, data, PreviousChannel);
        Bus.Inject(0, Encode(epoch ^ 1, bowl));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, data);
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Bus.Inject(0, data);
        Assert.Equal(bowl, Assert.Single(FieldEffects.Events));
    }

    [Fact]
    public void BowlPoseRejectsNonFiniteFieldsNegativeTimeAndWrappedYawAtBothEnds()
    {
        uint epoch = StartHostRound();
        var bowl = RealBowl with { Actor = 0, Start = 0, Yaw = 0 };
        Cast[] invalid =
        [
            bowl with { X = float.PositiveInfinity }, bowl with { Y = float.NaN }, bowl with { Z = float.NegativeInfinity },
            bowl with { Start = -.01 }, bowl with { Start = double.NaN }, bowl with { Start = double.PositiveInfinity },
            bowl with { Yaw = -.01f }, bowl with { Yaw = 360 }, bowl with { Yaw = float.NaN },
            bowl with { Yaw = float.PositiveInfinity }
        ];
        foreach (var pose in invalid)
            Session.Emit(pose);
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(bowl);
        Assert.Equal(bowl, Assert.Single(FieldEffects.Events));
        var data = Assert.Single(Bus.Sent).Bytes;
        FieldEffects.Events.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var pose in invalid)
            Bus.Inject(0, Encode(epoch, pose));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, data);
        Assert.Equal(bowl, Assert.Single(FieldEffects.Events));
    }

    [Fact]
    public void TasksOnlyRejectPuppeteerPressesAndBowlCasts()
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, false));
        SetSightClock(40);
        var inbox = Listen();
        var press = PuppetPressOf();
        Bus.Inject(7, Encode(Session.Epoch, press));
        Session.Emit(RealBowl);
        Assert.Empty(inbox.Heard);
        Assert.Empty(FieldEffects.Events);
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        Bus.Inject(0, EncodeTasks(81, Tasks));
        Session.Wire.Press(press);
        Bus.Inject(0, Encode(81, RealBowl));
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
    }
}
