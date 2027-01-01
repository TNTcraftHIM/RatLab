using System;
using System.Runtime.CompilerServices;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private static ExileState Banishment => new()
    {
        Kind = ExileKind.Rope,
        Seed = 0xabcdef01,
        Chef = 0,
        Rat = (1ul << 48) + 33,
        Until = 130.25,
        RatX = -3.75f,
        RatY = .125f,
        RatZ = 28,
        RatYaw = -180
    };
    private static ExileReport Entered => new()
    {
        Rat = Banishment.Rat,
        Until = Banishment.Until,
        Event = ExileEvent.Entered
    };

    [Theory]
    [InlineData(false, 0ul, 0d)]
    [InlineData(false, (1ul << 48) + 17, 112.375)]
    [InlineData(true, 0ul, 0d)]
    [InlineData(true, (1ul << 48) + 17, 112.375)]
    public void ExileOutcomeIsPrivateToTheOriginalChefAndOnlyFailureIncludesTheReturnPoint(
        bool returned, ulong actor, double confirmed)
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var state = Banishment with { Chef = actor };
        var marker = new Cast
        {
            Kind = returned ? EffectKind.ExileReturned : EffectKind.ExileFailed,
            Actor = state.Chef,
            Start = confirmed,
            X = returned ? 0 : state.RatX,
            Y = returned ? 0 : state.RatY,
            Z = returned ? 0 : state.RatZ
        };
        Cast[] invalid =
        [
            marker with { Start = -.01 }, marker with { Start = double.NaN },
            marker with { Start = double.PositiveInfinity }, marker with { Start = double.NegativeInfinity },
            marker with { X = float.NaN }, marker with { Y = float.PositiveInfinity },
            marker with { Z = float.NegativeInfinity }, marker with { Yaw = 1 },
            marker with { Yaw = state.RatYaw }, marker with { Yaw = float.NaN }
        ];
        if (returned)
            invalid = [.. invalid, marker with { X = state.RatX }, marker with { Y = state.RatY }, marker with { Z = state.RatZ }];
        Session.Emit(marker);
        Session.Emit(marker, 99);
        foreach (var cast in invalid)
        {
            Session.Emit(cast, 0);
            Session.Emit(cast, 7);
        }
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(marker, 0);
        Assert.Equal(marker, Assert.Single(FieldEffects.Events));
        Assert.Empty(Bus.Sent);
        FieldEffects.Events.Clear();
        Session.Emit(marker, 7);
        Assert.Empty(FieldEffects.Events);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, packet.Id);
        Assert.Equal(TestProtocol.Channel, packet.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        byte[] wire = packet.Bytes;
        Assert.Equal(Size<Cast>(), wire.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(wire, 0));
        Assert.Equal(returned ? 22 : 20, BitConverter.ToInt32(wire, At<Cast>(nameof(Cast.Kind))));
        Assert.Equal(actor, BitConverter.ToUInt64(wire, At<Cast>(nameof(Cast.Actor))));
        Assert.Equal(confirmed, BitConverter.ToDouble(wire, At<Cast>(nameof(Cast.Start))));
        if (returned)
            Assert.Equal(new byte[16], wire[At<Cast>(nameof(Cast.X))..]);
        else
        {
            Assert.Equal(state.RatX, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.X))));
            Assert.Equal(state.RatY, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.Y))));
            Assert.Equal(state.RatZ, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.Z))));
            Assert.Equal(0f, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.Yaw))));
        }

        ReconnectAsClient();
        Bus.Inject(0, wire);
        Assert.Equal(0u, Session.Epoch);
        var chef = Match with { Actor = actor, Job = Job.Chef, Style = ChefStyle.Exile };
        Bus.Inject(0, Encode(epoch, chef));
        foreach (var cast in invalid)
            Bus.Inject(0, Encode(epoch, cast));
        Bus.Inject(9, wire);
        Bus.Inject(0, wire, PreviousChannel);
        Bus.Inject(0, Encode(epoch ^ 1, marker));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, wire);
        Assert.Equal(marker, Assert.Single(FieldEffects.Events));
        Assert.Equal(chef, Assert.Single(LocalView.Received));
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Bus.Inject(0, wire);
        Assert.Single(FieldEffects.Events);
    }

    [Fact]
    public void ReportsRequireTheLiveRoleSessionAndActualSendingConnection()
    {
        Session.RequestExile(Entered);
        Assert.Empty(Plugin.ExileRequests);
        uint epoch = StartHostRound();
        var wire = Encode(epoch, Entered);
        Bus.Inject(7, wire, PreviousChannel);
        Bus.Inject(0, wire);
        Bus.Inject(9, wire);
        Bus.Inject(7, Encode(epoch ^ 1, Entered));
        Assert.Empty(Plugin.ExileRequests);
        Session.RequestExile(Entered);
        Bus.Inject(7, wire);
        Assert.Equal(new[] { (0ul, Entered), (7ul, Entered) }, Plugin.ExileRequests);
        Assert.Empty(Bus.Sent);
        _net.Disconnect(7);
        Bus.Inject(7, wire);
        _net.ConnectedClients.Add(7, new object());
        Session.BeginMatch(true);
        Bus.Inject(7, wire);
        GameManager.instance.CurrentGameResult.Value = GameResult.Over;
        Session.RequestExile(Entered);
        Bus.Inject(7, Encode(Session.Epoch, Entered));
        Assert.Equal(2, Plugin.ExileRequests.Count);
    }

    [Fact]
    public void MalformedProgressCannotLeaveEitherEndpointOrReachTheHost()
    {
        uint epoch = StartHostRound();
        ExileReport[] invalid =
        [
            default, Entered with { Event = ExileEvent.None }, Entered with { Event = (ExileEvent)6 },
            Entered with { Until = 0 }, Entered with { Until = -1 }, Entered with { Until = double.NaN },
            Entered with { Until = double.PositiveInfinity }, Entered with { Misses = 1 },
            Entered with { Event = ExileEvent.Miss }, Entered with { Event = ExileEvent.Miss, Misses = 4 },
            Entered with { Event = ExileEvent.Won, Misses = 3 }, Entered with { Event = ExileEvent.Fell, Misses = 2 },
            Entered with { Event = ExileEvent.Fell, Misses = 4 }, Entered with { Event = ExileEvent.Cancelled, Misses = 1 }
        ];
        foreach (var report in invalid)
        {
            Session.RequestExile(report);
            Bus.Inject(7, Encode(epoch, report));
        }
        Assert.Empty(Plugin.ExileRequests);
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match with { Actor = Banishment.Rat, Exile = Banishment }));
        foreach (var report in invalid)
            Session.RequestExile(report);
        Assert.Empty(Bus.Sent);
    }

    [Fact]
    public void ClientReportsOnlyItsBodyDeadlineEventAndCumulativeMissCount()
    {
        SetClient();
        ChangeState(GameState.InGame);
        Session.RequestExile(Entered);
        Bus.Inject(0, Encode(81, Entered));
        Assert.Equal(0u, Session.Epoch);
        Assert.Empty(Bus.Sent);
        Bus.Inject(0, Encode(81, Match with { Actor = Banishment.Rat, Exile = Banishment }));
        var progress = Entered with { Event = ExileEvent.Miss, Misses = 2 };
        Session.RequestExile(progress);
        _net.Disconnect(0);
        Session.RequestExile(progress);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, packet.Id);
        Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        Assert.Equal(TestProtocol.Channel, packet.Channel);
        Assert.Equal(Size<ExileReport>(), packet.Bytes.Length);
        Assert.Equal(81u, BitConverter.ToUInt32(packet.Bytes, 0));
        Assert.Equal(Banishment.Rat, BitConverter.ToUInt64(packet.Bytes, At<ExileReport>(nameof(ExileReport.Rat))));
        Assert.Equal(Banishment.Until, BitConverter.ToDouble(packet.Bytes, At<ExileReport>(nameof(ExileReport.Until))));
        Assert.Equal((byte)ExileEvent.Miss, packet.Bytes[At<ExileReport>(nameof(ExileReport.Event))]);
        Assert.Equal(2, packet.Bytes[At<ExileReport>(nameof(ExileReport.Misses))]);
        Assert.Empty(Plugin.ExileRequests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChefRatAndBystanderReceiveTheSameChallengeAndReturnPoint(bool order)
    {
        uint epoch = StartHostRound();
        var state = order ? Banishment with { Kind = ExileKind.Order, Chef = 33, Rat = 0 } : Banishment;
        Frame[] frames =
        [
            Match with { Actor = state.Chef, Job = Job.Chef, Style = ChefStyle.Exile, Exile = state },
            Match with { Actor = state.Rat, Job = Job.None, Exile = state },
            Match with { Actor = 77, Exile = state },
            Match with { Actor = 77 }
        ];
        foreach (var frame in frames)
        {
            Session.Send(0, frame);
            Session.Send(7, frame);
        }
        Assert.Equal(frames, LocalView.Received);
        Assert.Equal(frames.Length, Bus.Sent.Count);
        var wire = Bus.Sent[0].Bytes;
        Assert.Equal(FrameBytes, wire.Length);
        Assert.Equal(new byte[Unsafe.SizeOf<DuelState>()], wire[Wire(nameof(Frame.Duel))..Wire(nameof(Frame.Exile))]);
        Assert.Equal((byte)state.Kind, wire[InExile(nameof(ExileState.Kind))]);
        Assert.Equal(state.Seed, BitConverter.ToUInt32(wire, InExile(nameof(ExileState.Seed))));
        Assert.Equal(state.Chef, BitConverter.ToUInt64(wire, InExile(nameof(ExileState.Chef))));
        Assert.Equal(state.Rat, BitConverter.ToUInt64(wire, InExile(nameof(ExileState.Rat))));
        Assert.Equal(state.Until, BitConverter.ToDouble(wire, InExile(nameof(ExileState.Until))));
        Assert.Equal(state.RatX, BitConverter.ToSingle(wire, InExile(nameof(ExileState.RatX))));
        Assert.Equal(state.RatY, BitConverter.ToSingle(wire, InExile(nameof(ExileState.RatY))));
        Assert.Equal(state.RatZ, BitConverter.ToSingle(wire, InExile(nameof(ExileState.RatZ))));
        Assert.Equal(state.RatYaw, BitConverter.ToSingle(wire, InExile(nameof(ExileState.RatYaw))));
        Assert.Equal(new byte[Unsafe.SizeOf<ExileState>()], Bus.Sent[^1].Bytes[Wire(nameof(Frame.Exile))..Wire(nameof(Frame.GunRecallUntil))]);
        Assert.All(Bus.Sent, packet => Assert.Equal(0d, BitConverter.ToDouble(packet.Bytes, Wire(nameof(Frame.GunRecallUntil)))));
        LocalView.Received.Clear();
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(frames, LocalView.Received);
    }

    [Fact]
    public void BrokenOrConflictingChallengesCannotStartReplaceOrCloseASession()
    {
        uint epoch = StartHostRound();
        ExileState[] broken =
        [
            Banishment with { Kind = ExileKind.None }, Banishment with { Kind = (ExileKind)3 },
            Banishment with { Chef = Banishment.Rat }, Banishment with { Seed = 0 }, Banishment with { Until = 0 },
            Banishment with { Until = double.NaN }, Banishment with { Until = double.PositiveInfinity },
            Banishment with { RatX = float.NaN }, Banishment with { RatY = float.NegativeInfinity },
            Banishment with { RatZ = float.PositiveInfinity }, Banishment with { RatYaw = 361 },
            Banishment with { RatYaw = -361 }, Banishment with { RatYaw = float.NaN },
            new ExileState { Seed = 1 }, new ExileState { RatYaw = 90 }
        ];
        var live = Match with { Actor = Banishment.Rat, Exile = Banishment };
        Frame[] invalid =
        [
            live with { Job = Job.Ghost }, live with { Job = Job.Mole, MoleOwnerPlusOne = 8 },
            live with { Actor = Banishment.Chef }, live with { Job = Job.Chef, Style = ChefStyle.Exile },
            live with { Actor = Banishment.Chef, Job = Job.Chef, Style = ChefStyle.Hunter },
            live with { Style = ChefStyle.Exile }, live with { Duel = Arena },
            live with { Duel = Arena with { Phase = DuelPhase.Cancelled } }, new Frame { Exile = Banishment }
        ];
        void TryInvalid(Action<Frame> send)
        {
            foreach (var state in broken)
                send(live with { Exile = state });
            foreach (var frame in invalid)
                send(frame);
        }
        TryInvalid(frame => { Session.Send(0, frame); Session.Send(7, frame); });
        Assert.Empty(Bus.Sent);
        Assert.Empty(LocalView.Received);
        ReconnectAsClient();
        TryInvalid(frame => Bus.Inject(0, Encode(epoch, frame)));
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, live));
        TryInvalid(frame => Bus.Inject(0, Encode(epoch, frame)));
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(live, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void TheExileRingReachesEveryoneButAnEmptyRingOnlyTellsTheChef()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var lit = new Cast { Kind = EffectKind.ExileRing, Actor = CareActor, Start = 36.5, X = 4, Y = .12f, Z = -9, Yaw = ExileRingSignal.Lit };
        var taken = lit with { Start = 36.2, Yaw = ExileRingSignal.Taken };
        var empty = lit with { Yaw = ExileRingSignal.Empty };
        Session.Emit(lit);
        Session.Emit(taken);
        Session.Emit(empty, 9);
        Assert.Equal(new[] { lit, taken }, FieldEffects.Events);
        var all = Bus.Sent.FindAll(packet => packet.Id == 7);
        var chef = Bus.Sent.FindAll(packet => packet.Id == 9);
        Assert.Equal(2, all.Count);
        Assert.Equal(3, chef.Count);
        Assert.Equal((int)EffectKind.ExileRing, BitConverter.ToInt32(all[0].Bytes, At<Cast>(nameof(Cast.Kind))));
        Assert.Equal(Encode(epoch, lit), all[0].Bytes);
        Assert.Equal(Encode(epoch, taken), all[1].Bytes);
        Assert.Equal(Encode(epoch, empty), chef[2].Bytes);
    }

    [Fact]
    public void AnExileFineIsAShareOfTheFullBar()
    {
        var fine = new Cast { Kind = EffectKind.ExileFine, Actor = CareActor, Start = 36.5, Yaw = 40 };
        RejectEffectsAtBothEnds(
        [
            fine with { Start = -.01 }, fine with { X = 1 }, fine with { Yaw = 0 }, fine with { Yaw = -20 },
            fine with { Yaw = 100.5f }, fine with { Yaw = float.NaN }
        ], fine);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheGambleRingBroadcastsBothTheWarningAndItsOutcome(bool taken)
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var lit = new Cast { Kind = EffectKind.GambleRing, Actor = CareActor, Start = 36.5, X = 4, Y = .12f, Z = -9, Yaw = ExileRingSignal.Lit };
        var result = taken ? lit with { X = 4.5f, Z = -8, Yaw = ExileRingSignal.Taken }
            : lit with { Start = 36.2, Yaw = ExileRingSignal.Empty };
        Session.Emit(lit);
        Session.Emit(result);
        Assert.Equal(new[] { lit, result }, FieldEffects.Events);
        Assert.Equal(4, Bus.Sent.Count);
        foreach (ulong id in new[] { 7ul, 9ul })
        {
            var packets = Bus.Sent.FindAll(packet => packet.Id == id);
            Assert.Equal(2, packets.Count);
            Assert.All(packets, packet => Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery));
            Assert.Equal(Encode(epoch, lit), packets[0].Bytes);
            Assert.Equal(Encode(epoch, result), packets[1].Bytes);
        }

        FieldEffects.Events.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        Bus.Inject(9, Encode(epoch, lit));
        Bus.Inject(0, Encode(epoch ^ 1, result));
        Assert.Empty(FieldEffects.Events);
        foreach (var packet in Bus.Sent.FindAll(packet => packet.Id == 7))
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new[] { lit, result }, FieldEffects.Events);
        Assert.Empty(GambleView.Received);
    }

    [Theory]
    [InlineData((int)EffectKind.ExileRing)]
    [InlineData((int)EffectKind.GambleRing)]
    public void AWarningRingNeedsARealSpotTimeAndOneOfTheThreeSignals(int kind)
    {
        var lit = new Cast { Kind = (EffectKind)kind, Actor = CareActor, Start = 36.5, X = 4, Y = .12f, Z = -9, Yaw = ExileRingSignal.Lit };
        RejectEffectsAtBothEnds(
        [
            lit with { Start = -.01 }, lit with { Start = double.NaN }, lit with { Start = double.PositiveInfinity },
            lit with { X = float.NaN }, lit with { Y = float.NegativeInfinity }, lit with { Z = float.PositiveInfinity },
            lit with { Yaw = -1 }, lit with { Yaw = .5f }, lit with { Yaw = 3 }, lit with { Yaw = float.NaN }
        ], lit);
    }
}
