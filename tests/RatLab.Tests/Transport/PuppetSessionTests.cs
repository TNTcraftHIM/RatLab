using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private const ulong PropActor = (1ul << 48) + 33;
    private static PuppetRequest PropAim => new()
    {
        Actor = PropActor,
        Target = 0,
        At = 39.875,
        X = -3.5f,
        Y = .75f,
        Z = 7.125f,
        Dx = -.6f,
        Dy = .8f
    };

    // 线上只有一次按键：目标、时刻和准星。操偶的身体由房主按发件人认，本人不用报。
    private static byte[] Encode(uint epoch, PuppetRequest aim) => Encode(epoch, new RolePress(RoleKeys.Of(Job.Puppeteer),
        aim.At, new(aim.X, aim.Y, aim.Z), new(aim.Dx, aim.Dy, aim.Dz), aim.Target + 1));

    [Fact]
    public void PuppetRayAcceptsEitherZeroIdAndTheSameTimeBoundariesAsCardAim()
    {
        var aim = PropAim with { At = 0 };
        Assert.True(aim.Valid(0));
        Assert.True(aim.Valid(Math.BitDecrement(1d)));
        Assert.False(aim.Valid(1d));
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
        Assert.Empty(Bus.Sent);
        Session.RequestPuppet(PropAim);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, packet.Id);
        Assert.Equal(TestProtocol.Channel, packet.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        var data = packet.Bytes;
        Assert.Equal(Encode(81, PropAim), data);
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
        PuppetRequest[] invalidAims =
        [
            PropAim with { At = -.01 }, PropAim with { At = double.NaN }, PropAim with { At = double.PositiveInfinity },
            PropAim with { At = 38.5 }, PropAim with { At = 40.2 }, PropAim with { X = float.PositiveInfinity },
            PropAim with { Dx = float.NaN }, PropAim with { Dx = 0, Dy = 0 }, PropAim with { Dx = -2 }
        ];
        foreach (var invalid in invalidAims)
            Bus.Inject(7, Encode(epoch, invalid));
        Assert.Empty(Plugin.PuppetRequests);
        Assert.Empty(Bus.Sent);
        Bus.Inject(7, data);
        var other = PropAim with { Target = PropActor };
        Bus.Inject(7, Encode(epoch, other));
        SetSightClock(41);
        Bus.Inject(7, data);
        SetSightClock(40);
        _net.Disconnect(7);
        Bus.Inject(7, data);
        _net.ConnectedClients.Add(7, new object());
        Session.BeginMatch(true);
        Bus.Inject(7, data);
        Assert.Equal(new[] { (7ul, PropAim with { Actor = 0 }), (7ul, other with { Actor = 0 }) }, Plugin.PuppetRequests);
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
