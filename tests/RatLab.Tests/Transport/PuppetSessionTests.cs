using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private static PuppetRequest PropAim => new()
    {
        Actor = (1ul << 48) + 33,
        Target = 0,
        At = 39.875,
        X = -3.5f,
        Y = .75f,
        Z = 7.125f,
        Dx = -2,
        Dy = 1.5f,
        Dz = .25f
    };

    private static PuppetRequest[] InvalidPropAims(PuppetRequest aim) =>
    [
        aim with { Actor = aim.Target }, aim with { Target = aim.Actor },
        aim with { At = -.01 }, aim with { At = double.NaN }, aim with { At = double.PositiveInfinity },
        aim with { At = 39.5 }, aim with { At = 40.2 },
        aim with { X = float.PositiveInfinity }, aim with { Y = float.NaN }, aim with { Z = float.NegativeInfinity },
        aim with { Dx = float.NaN }, aim with { Dy = float.NegativeInfinity }, aim with { Dz = float.PositiveInfinity },
        aim with { Dx = 0, Dy = 0, Dz = 0 }
    ];

    [Fact]
    public void PuppetRayAcceptsEitherZeroIdAndTheSameTimeBoundariesAsCardAim()
    {
        var aim = PropAim with { At = 0 };
        Assert.True(aim.Valid(0));
        Assert.True(aim.Valid(Math.BitDecrement(.35)));
        Assert.False(aim.Valid(.35));
        Assert.True((aim with { Actor = 0, Target = aim.Actor, At = .1 }).Valid(0));
        Assert.False((aim with { At = Math.BitIncrement(.1) }).Valid(0));
        Assert.False((aim with { Actor = 0 }).Valid(0));
        foreach (double now in new[] { -.01, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
            Assert.False(aim.Valid(now));
    }

    [Fact]
    public void RemotePuppeteerSendsOnlyTheSelectedObjectAndOriginalRayToTheServer()
    {
        SetClient();
        ChangeState(GameState.InGame);
        SetSightClock(40);
        Session.RequestPuppet(PropAim);
        Bus.Inject(0, Encode(81, Match with { Job = Job.Puppeteer, Actor = PropAim.Actor }));
        foreach (var invalid in InvalidPropAims(PropAim))
            Session.RequestPuppet(invalid);
        Assert.Empty(Bus.Sent);
        Session.RequestPuppet(PropAim);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, packet.Id);
        Assert.Equal(TestProtocol.Channel, packet.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        var data = packet.Bytes;
        Assert.Equal(52, data.Length);
        Assert.Equal(81u, BitConverter.ToUInt32(data, 0));
        Assert.Equal(PropAim.Actor, BitConverter.ToUInt64(data, 4));
        Assert.Equal(0ul, BitConverter.ToUInt64(data, 12));
        Assert.Equal(PropAim.At, BitConverter.ToDouble(data, 20));
        Assert.Equal(PropAim.X, BitConverter.ToSingle(data, 28));
        Assert.Equal(PropAim.Y, BitConverter.ToSingle(data, 32));
        Assert.Equal(PropAim.Z, BitConverter.ToSingle(data, 36));
        Assert.Equal(PropAim.Dx, BitConverter.ToSingle(data, 40));
        Assert.Equal(PropAim.Dy, BitConverter.ToSingle(data, 44));
        Assert.Equal(PropAim.Dz, BitConverter.ToSingle(data, 48));
        Bus.Inject(0, data);
        Assert.Empty(Plugin.PuppetRequests);
        Bus.Inject(0, Encode(81, default(Frame)));
        Session.RequestPuppet(PropAim);
        Assert.Single(Bus.Sent);
    }

    [Fact]
    public void HostOnlyForwardsCurrentPropRequestsFromTheActualRemoteSeat()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        var data = Encode(epoch, PropAim);
        Session.RequestPuppet(PropAim);
        Bus.Inject(0, data);
        Bus.Inject(9, data);
        Bus.Inject(7, data, PreviousChannel);
        Bus.Inject(7, data[..^1]);
        Bus.Inject(7, [.. data, 0]);
        foreach (var invalid in InvalidPropAims(PropAim))
            Bus.Inject(7, Encode(epoch, invalid));
        Assert.Empty(Plugin.PuppetRequests);
        Assert.Empty(Bus.Sent);
        Bus.Inject(7, data);
        var other = PropAim with { Actor = 0, Target = PropAim.Actor };
        Bus.Inject(7, Encode(epoch, other));
        SetSightClock(41);
        Bus.Inject(7, data);
        SetSightClock(40);
        _net.Disconnect(7);
        Bus.Inject(7, data);
        _net.ConnectedClients.Add(7, new object());
        Session.BeginMatch(true);
        Bus.Inject(7, data);
        Assert.Equal(new[] { (7ul, PropAim), (7ul, other) }, Plugin.PuppetRequests);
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
            Assert.Equal(40, wire.Length);
            Assert.Equal(epoch, BitConverter.ToUInt32(wire, 0));
            Assert.Equal(23, BitConverter.ToInt32(wire, 4));
            Assert.Equal(bowl.Actor, BitConverter.ToUInt64(wire, 8));
            Assert.Equal(bowl.Start, BitConverter.ToDouble(wire, 16));
            Assert.Equal(bowl.X, BitConverter.ToSingle(wire, 24));
            Assert.Equal(bowl.Y, BitConverter.ToSingle(wire, 28));
            Assert.Equal(bowl.Z, BitConverter.ToSingle(wire, 32));
            Assert.Equal(bowl.Yaw, BitConverter.ToSingle(wire, 36));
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
    public void TasksOnlyRejectPropRequestsAndBowlCasts()
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, false));
        SetSightClock(40);
        Bus.Inject(7, Encode(Session.Epoch, PropAim));
        Session.Emit(RealBowl);
        Assert.Empty(Plugin.PuppetRequests);
        Assert.Empty(FieldEffects.Events);
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        Bus.Inject(0, EncodeTasks(81, Tasks));
        Session.RequestPuppet(PropAim);
        Bus.Inject(0, Encode(81, RealBowl));
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
    }
}
