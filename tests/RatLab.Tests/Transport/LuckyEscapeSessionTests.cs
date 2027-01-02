using System;
using System.Linq;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    [Theory]
    [InlineData(0ul, 0ul, 0d)]
    [InlineData(9ul, (1ul << 48) + 33, 86400.125)]
    public void LuckyEscapeOnlyGoesToTheFreedRatAndLuckySlipToEachRatAndGhost(ulong chef, ulong body, double time)
    {
        uint epoch = StartHostRound();
        const ulong rat = 7, ghost = 11;
        ulong teammate = chef == 0 ? 9ul : 0ul;
        _net.ConnectedClients.Add(9, new object());
        _net.ConnectedClients.Add(ghost, new object());
        var escape = new Cast { Kind = EffectKind.LuckyEscape, Actor = body, Start = time };
        var slip = escape with { Kind = EffectKind.LuckySlip, Start = time + 2.5 };

        Session.Emit(escape);
        Session.Emit(slip);
        Session.Emit(escape, 99);
        Session.Emit(slip, 99);
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);

        // 发起方挑选席位，传输层只给点名的人发送。房主轮流当厨师和另一只鼠。
        Session.Emit(escape, rat);
        Assert.Equal(rat, Assert.Single(Bus.Sent).Id);
        Assert.Empty(FieldEffects.Events);
        foreach (ulong id in new[] { rat, teammate, ghost })
            Session.Emit(slip, id);
        Assert.DoesNotContain(Bus.Sent, packet => packet.Id == chef);
        Assert.Equal(chef == 0 ? 4 : 3, Bus.Sent.Count);
        if (chef == 0)
        {
            Assert.Empty(FieldEffects.Events);
            Assert.Equal(Encode(epoch, slip), Assert.Single(Bus.Sent, packet => packet.Id == teammate).Bytes);
        }
        else
            Assert.Equal(slip, Assert.Single(FieldEffects.Events));
        Assert.Equal(Encode(epoch, slip), Assert.Single(Bus.Sent, packet => packet.Id == ghost).Bytes);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
            Assert.Equal(Size<Cast>(), packet.Bytes.Length);
            Assert.Equal(body, BitConverter.ToUInt64(packet.Bytes, At<Cast>(nameof(Cast.Actor))));
            Assert.Equal(new byte[16], packet.Bytes[At<Cast>(nameof(Cast.X))..]);
        });

        var packets = Bus.Sent.Where(packet => packet.Id == rat).ToArray();
        Assert.Equal(2, packets.Length);
        Assert.Equal(Encode(epoch, escape), packets[0].Bytes);
        Assert.Equal(Encode(epoch, slip), packets[1].Bytes);
        Assert.Equal(33, BitConverter.ToInt32(packets[0].Bytes, At<Cast>(nameof(Cast.Kind))));
        Assert.Equal(34, BitConverter.ToInt32(packets[1].Bytes, At<Cast>(nameof(Cast.Kind))));
        Assert.Equal(escape.Start, BitConverter.ToDouble(packets[0].Bytes, At<Cast>(nameof(Cast.Start))));
        Assert.Equal(slip.Start, BitConverter.ToDouble(packets[1].Bytes, At<Cast>(nameof(Cast.Start))));

        FieldEffects.Events.Clear();
        ReconnectAsClient();
        foreach (var packet in packets)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match with { Job = Job.None, Actor = body }));
        foreach (var packet in packets)
        {
            Bus.Inject(9, packet.Bytes);
            Bus.Inject(0, packet.Bytes, PreviousChannel);
        }
        Assert.Empty(FieldEffects.Events);
        foreach (var packet in packets)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(new[] { escape, slip }, FieldEffects.Events);

        FieldEffects.Events.Clear();
        ChangeState(GameState.InLobby);
        ChangeState(GameState.InGame);
        Bus.Inject(0, Encode(epoch + 1, Match with { Job = Job.None, Actor = body }));
        Assert.Equal(epoch + 1, Session.Epoch);
        foreach (var packet in packets)
            Bus.Inject(0, packet.Bytes);
        Assert.Empty(FieldEffects.Events);
    }

    [Theory]
    [InlineData((int)EffectKind.LuckyEscape)]
    [InlineData((int)EffectKind.LuckySlip)]
    public void LuckyNoticesRequireAFiniteSuccessTimeAndNoPositionOrHeading(int code)
    {
        var notice = new Cast { Kind = (EffectKind)code, Actor = 0, Start = 0 };
        RejectEffectsAtBothEnds(
        [
            notice with { Start = -.01 }, notice with { Start = double.NaN },
            notice with { Start = double.NegativeInfinity }, notice with { Start = double.PositiveInfinity },
            notice with { X = 1 }, notice with { Y = -.5f }, notice with { Z = .25f }, notice with { Yaw = 1 },
            notice with { X = float.NaN }, notice with { Y = float.PositiveInfinity },
            notice with { Z = float.NegativeInfinity }, notice with { Yaw = float.NaN }
        ], notice);
    }
}
