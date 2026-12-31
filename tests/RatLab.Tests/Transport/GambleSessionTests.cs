using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    [Fact]
    public void WithTheSameThreeObjectsTheAnswerCannotChangeTheChefsPreparationPacket()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        _net.ConnectedClients.Add(11, new object());
        for (byte slot = 1; slot <= 3; slot++)
        {
            var game = new GambleRules(Preparing.Turn, slot, 40);
            var setup = Preparing with { Middle = 42, Until = game.Until };
            Session.SendGamble(7, setup with { Bowl = game.Secret(GambleSide.Chef) });
            Session.SendGamble(9, setup with { Actor = 0, Side = GambleSide.Rat, Bowl = game.Secret(GambleSide.Rat) });
            Assert.Equal(2, Bus.Sent.Count);
            Assert.Equal(7ul, Bus.Sent[0].Id);
            Assert.Equal(9ul, Bus.Sent[1].Id);
            Assert.Equal(Encode(epoch, setup), Bus.Sent[0].Bytes);
            var rat = Bus.Sent[1].Bytes;
            Assert.Equal(0ul, BitConverter.ToUInt64(rat, At<GambleNotice>(nameof(GambleNotice.Actor))));
            Assert.Equal(slot, rat[At<GambleNotice>(nameof(GambleNotice.Bowl))]);
            Assert.Equal(Bus.Sent[0].Bytes[At<GambleNotice>(nameof(GambleNotice.Result))..], rat[At<GambleNotice>(nameof(GambleNotice.Result))..]);
            Bus.Sent.Clear();
        }
        Assert.Empty(GambleView.Received);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EachBowlPhaseTravelsOnlyToItsNamedParticipant(bool rat)
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        var side = rat ? GambleSide.Rat : GambleSide.Chef;
        var prepared = Preparing with { Side = side, Bowl = rat ? (byte)3 : (byte)0 };
        var active = Pending with { Side = side };
        GambleNotice[] notices =
        [
            prepared, active, active with { Result = GambleResult.Lifting },
            active with { Result = GambleResult.Chasing }, active with { Result = GambleResult.Hit },
            active with { Result = GambleResult.Miss }, active with { Result = GambleResult.Timeout },
            active with { Result = GambleResult.Escaped }, active with { Result = GambleResult.Cancelled }
        ];
        foreach (var notice in notices)
            Session.SendGamble(7, notice);
        Assert.Empty(GambleView.Received);
        Assert.Equal(notices.Length, Bus.Sent.Count);
        for (int i = 0; i < notices.Length; i++)
        {
            var packet = Bus.Sent[i];
            Assert.Equal(7ul, packet.Id);
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
            var bytes = packet.Bytes;
            Assert.Equal(Size<GambleNotice>(), bytes.Length);
            Assert.Equal(epoch, BitConverter.ToUInt32(bytes, 0));
            Assert.Equal((byte)side, bytes[At<GambleNotice>(nameof(GambleNotice.Side))]);
            Assert.Equal(rat && i == 0 ? 3 : 0, bytes[At<GambleNotice>(nameof(GambleNotice.Bowl))]);
            Assert.Equal((int)notices[i].Result, BitConverter.ToInt32(bytes, At<GambleNotice>(nameof(GambleNotice.Result))));
            if (i != 0)
                Assert.Equal(new byte[24], bytes[At<GambleNotice>(nameof(GambleNotice.Left))..]);
        }

        ReconnectAsClient();
        var frame = rat ? Match : Match with { Job = Job.Chef, Style = ChefStyle.Gambler };
        Bus.Inject(0, Encode(epoch, frame with { Actor = CardActor }));
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(notices, GambleView.Received);
        Assert.Empty(FieldEffects.Events);
    }
}
