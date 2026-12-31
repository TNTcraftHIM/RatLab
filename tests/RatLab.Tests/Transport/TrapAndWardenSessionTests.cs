using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private void RejectEffectsAtBothEnds(Cast[] invalid, Cast valid)
    {
        uint epoch = StartHostRound();
        foreach (var cast in invalid)
        {
            Session.Emit(cast, 0);
            Session.Emit(cast, 7);
        }
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var cast in invalid)
            Bus.Inject(0, Encode(epoch, cast));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, Encode(epoch, valid));
        Assert.Equal(valid, Assert.Single(FieldEffects.Events));
    }

    [Fact]
    public void OnlyTheTrappedSeatReceivesThePromptAndItsClear()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var prompt = new Cast { Kind = EffectKind.SnarePrompt, Actor = CareActor, Start = 123.25, X = MaxPrompt, Y = 4, Z = 3 };
        var clear = prompt with { X = 0, Y = 0, Z = 0 };
        Session.Emit(prompt);
        Session.Emit(clear);
        Session.Emit(prompt, 11);
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(prompt, 0);
        Assert.Equal(prompt, Assert.Single(FieldEffects.Events));
        FieldEffects.Events.Clear();
        Session.Emit(prompt, 7);
        Session.Emit(clear, 7);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(7ul, packet.Id);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
            Assert.Equal(Size<Cast>(), packet.Bytes.Length);
            Assert.Equal(epoch, BitConverter.ToUInt32(packet.Bytes, 0));
            Assert.Equal(24, BitConverter.ToInt32(packet.Bytes, At<Cast>(nameof(Cast.Kind))));
            Assert.Equal(CareActor, BitConverter.ToUInt64(packet.Bytes, At<Cast>(nameof(Cast.Actor))));
            Assert.Equal(123.25, BitConverter.ToDouble(packet.Bytes, At<Cast>(nameof(Cast.Start))));
        });
        var wire = Bus.Sent[0].Bytes;
        Assert.Equal(16_777_215f, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.X))));
        Assert.Equal(4f, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.Y))));
        Assert.Equal(3f, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.Z))));
        Assert.Equal(0f, BitConverter.ToSingle(wire, At<Cast>(nameof(Cast.Yaw))));
        Assert.Equal(new byte[16], Bus.Sent[1].Bytes[At<Cast>(nameof(Cast.X))..]);
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match with { Actor = CareActor }));
        Bus.Inject(0, wire, PreviousChannel);
        Bus.Inject(9, wire);
        Bus.Inject(0, Encode(epoch ^ 1, prompt));
        Assert.Empty(FieldEffects.Events);
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new[] { prompt, clear }, FieldEffects.Events);
    }

    [Fact]
    public void PartialClearsAndNonIntegralPromptNumbersNeverReachThePlayer()
    {
        var p = new Cast { Kind = EffectKind.SnarePrompt, Actor = 0, Start = 2, X = 1, Y = 1, Z = 0 };
        RejectEffectsAtBothEnds(
        [
            p with { Start = 0 }, p with { Start = double.NaN }, p with { Start = double.PositiveInfinity },
            p with { X = 0 }, p with { X = 0, Y = 0, Z = 1 }, p with { X = 1.5f }, p with { X = 16_777_216 },
            p with { X = float.NaN }, p with { Y = 0 }, p with { Y = 5 }, p with { Y = 2.5f },
            p with { Z = -1 }, p with { Z = 4 }, p with { Z = .25f }, p with { Yaw = 1 }
        ], p);
    }

    [Fact]
    public void CareProgressAndTheOriginalInjuryTimeSurvivePauseAndResume()
    {
        uint epoch = StartHostRound();
        var progress = new Cast { Kind = EffectKind.Trap, Actor = CareActor, Start = 86.625, X = .375f, Y = 1, Z = 30, Yaw = 12 };
        Cast[] states =
        [
            progress, progress with { Y = 5, Z = 11 }, progress with { Y = 2, Z = 10 },
            progress with { Y = 6, Z = 0 }, progress with { X = .75f, Y = 0, Z = 8 },
            progress with { X = 1, Y = 4, Z = 0 },
            progress with { Yaw = -2, X = 0, Y = 0, Z = 0 },
            progress with { Yaw = 0, X = 0, Y = 0, Z = 0 }
        ];
        foreach (var state in states)
            Session.Emit(state);
        Assert.Equal(states, FieldEffects.Events);
        Assert.Equal(states.Length, Bus.Sent.Count);
        FieldEffects.Events.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match with { Actor = CareActor, TrapMeters = 12 }));
        foreach (var packet in Bus.Sent)
        {
            Assert.Equal(86.625, BitConverter.ToDouble(packet.Bytes, At<Cast>(nameof(Cast.Start))));
            Bus.Inject(0, packet.Bytes);
        }
        Assert.Equal(states, FieldEffects.Events);
    }

    [Fact]
    public void TrapProgressRejectsUnknownModesAndDataInTheWrongSlot()
    {
        var p = new Cast { Kind = EffectKind.Trap, Start = 0, Yaw = 12, X = .5f, Z = 8 };
        RejectEffectsAtBothEnds(
        [
            p with { Start = -1 }, p with { Start = double.NaN }, p with { Yaw = 1 },
            p with { Yaw = -2 }, p with { Yaw = 0 }, p with { Yaw = -1, X = float.NaN },
            p with { X = -.01f }, p with { X = 1.01f }, p with { X = float.NaN },
            p with { Y = 3 }, p with { Y = 7 }, p with { Y = 1.5f }, p with { Z = -.01f },
            p with { Z = 8.01f }, p with { Y = 4, Z = 8.01f },
            p with { Y = 1, Z = 30.01f }, p with { Y = 6, Z = float.PositiveInfinity }
        ], p);
    }

    [Fact]
    public void WardenHoldAndEndKeepTheSameDeploymentTimeAndDifferentActors()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var hold = new Cast { Kind = EffectKind.WardenHold, Actor = CareActor, Start = 30.625 };
        var end = hold with { Kind = EffectKind.WardenEnd, Actor = 0 };
        Session.Emit(hold);
        Session.Emit(end);
        Assert.Equal(new[] { hold, end }, FieldEffects.Events);
        Assert.Equal(4, Bus.Sent.Count);
        foreach (ulong id in new[] { 7ul, 9ul })
        {
            var packets = Bus.Sent.FindAll(packet => packet.Id == id);
            Assert.Equal(2, packets.Count);
            Assert.Equal(26, BitConverter.ToInt32(packets[0].Bytes, At<Cast>(nameof(Cast.Kind))));
            Assert.Equal(25, BitConverter.ToInt32(packets[1].Bytes, At<Cast>(nameof(Cast.Kind))));
            Assert.Equal(Encode(epoch, hold), packets[0].Bytes);
            Assert.Equal(Encode(epoch, end), packets[1].Bytes);
        }
        FieldEffects.Events.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var packet in Bus.Sent.FindAll(packet => packet.Id == 7))
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new[] { hold, end }, FieldEffects.Events);
    }

    [Fact]
    public void AnAwaySignReachesEveryoneWithItsSpotAndLatestReturn()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var left = new Cast { Kind = EffectKind.Away, Actor = CareActor, Start = 36.5, X = 4, Y = .12f, Z = -9, Yaw = 270 };
        var back = left with { Start = 0 };
        Session.Emit(left);
        Session.Emit(back);
        Assert.Equal(new[] { left, back }, FieldEffects.Events);
        foreach (ulong id in new[] { 7ul, 9ul })
        {
            var packets = Bus.Sent.FindAll(packet => packet.Id == id);
            Assert.Equal(2, packets.Count);
            Assert.Equal(27, BitConverter.ToInt32(packets[0].Bytes, At<Cast>(nameof(Cast.Kind))));
            Assert.Equal(Encode(epoch, left), packets[0].Bytes);
            Assert.Equal(Encode(epoch, back), packets[1].Bytes);
        }
    }

    [Fact]
    public void AnAwaySignNeedsAnActualSpotAndFacing()
    {
        var left = new Cast { Kind = EffectKind.Away, Actor = CareActor, Start = 36.5, X = 4, Y = .12f, Z = -9, Yaw = 270 };
        RejectEffectsAtBothEnds(
        [
            left with { Start = -.01 }, left with { Start = double.NaN }, left with { X = float.NaN },
            left with { Z = float.PositiveInfinity }, left with { Yaw = -1 }, left with { Yaw = 360 }
        ], left);
    }

    [Theory]
    [InlineData((int)EffectKind.WardenEnd)]
    [InlineData((int)EffectKind.WardenHold)]
    public void WardenTransitionsCannotCarryCoordinatesOrAnInvalidDeploymentTime(int kind)
    {
        var transition = new Cast { Kind = (EffectKind)kind };
        var alert = transition with { Kind = EffectKind.Alert };
        RejectEffectsAtBothEnds(
        [
            transition with { Start = -.01 }, transition with { Start = double.PositiveInfinity },
            transition with { X = 1 }, transition with { Y = -1 }, transition with { Z = float.NaN },
            transition with { Yaw = 1 }, alert with { X = float.NaN }, alert with { Start = -.01 },
            alert with { Yaw = 361 }, alert with { Yaw = -361 }, alert with { Yaw = float.NegativeInfinity }
        ], transition);
    }
}
