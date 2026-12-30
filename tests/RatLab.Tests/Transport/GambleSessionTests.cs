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
            Assert.Equal(0ul, BitConverter.ToUInt64(rat, 16));
            Assert.Equal(slot, rat[25]);
            Assert.Equal(Bus.Sent[0].Bytes[26..], rat[26..]);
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
            Assert.Equal(54, bytes.Length);
            Assert.Equal(epoch, BitConverter.ToUInt32(bytes, 0));
            Assert.Equal((byte)side, bytes[24]);
            Assert.Equal(rat && i == 0 ? 3 : 0, bytes[25]);
            Assert.Equal((int)notices[i].Result, BitConverter.ToInt32(bytes, 26));
            if (i != 0)
                Assert.Equal(new byte[24], bytes[30..]);
        }

        ReconnectAsClient();
        var frame = rat ? Match : Match with { Job = Job.Chef, Style = ChefStyle.Gambler };
        Bus.Inject(0, Encode(epoch, frame with { Actor = CardActor }));
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(notices, GambleView.Received);
        Assert.Empty(FieldEffects.Events);
    }

    [Fact]
    public void RetiredNumericChoicesAndRevealsRemainInvalidOnTheCurrentChannel()
    {
        uint epoch = StartHostRound();
        // v47 选中第 2 个号码，随后收到猜中第 2 个的结算通知。
        byte[] choice = [.. BitConverter.GetBytes(epoch), .. BitConverter.GetBytes(Ready.Turn), 2];
        byte[] reveal =
        [
            .. BitConverter.GetBytes(epoch), .. BitConverter.GetBytes(Ready.Turn),
            .. BitConverter.GetBytes(Pending.Until), .. BitConverter.GetBytes(CardActor),
            1, 2, 2, .. BitConverter.GetBytes(1)
        ];
        Assert.Equal(9, choice.Length);
        Assert.Equal(31, reveal.Length);
        Bus.Inject(7, choice, PreviousChannel);
        Bus.Inject(7, choice);
        Assert.Empty(Plugin.GambleReadyRequests);
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Plugin.ChoiceRequests);
        Bus.Inject(7, Encode(epoch, Ready with { Actor = 0 }));
        Assert.Equal((7ul, Ready.Turn, 0ul), Assert.Single(Plugin.GambleReadyRequests));

        ReconnectAsClient();
        Bus.Inject(0, reveal);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match with { Job = Job.Chef, Style = ChefStyle.Gambler, Actor = CardActor }));
        Bus.Inject(0, reveal, PreviousChannel);
        Bus.Inject(0, reveal);
        Assert.Empty(GambleView.Received);
        Bus.Inject(0, Encode(epoch, Preparing));
        Assert.Equal(Preparing, Assert.Single(GambleView.Received));
    }
}
