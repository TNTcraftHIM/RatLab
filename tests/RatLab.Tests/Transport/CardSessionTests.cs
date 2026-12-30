using System;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private const ulong CardActor = (1ul << 48) + 147;
    private static TarotRequest DrawRequest => new() { Caster = CardActor, Target = 0, At = 39.875 };
    private static GambleChoice Pick => new() { Turn = 0x80000031, Bowl = 2 };
    private static TarotResult Drawn => new()
    {
        Caster = CardActor,
        Target = 0,
        Until = 44.375,
        Card = TarotCard.Fool,
        Reveal = TarotCard.Sun
    };

    private static GambleNotice Pending => new()
    {
        Turn = Pick.Turn,
        Until = 45.625,
        Actor = CardActor,
        Side = GambleSide.Chef
    };

    [Fact]
    public void V45RolesTravelInTheRegularFrameButGamblerIsChefOnly()
    {
        uint epoch = StartHostRound();
        var wrong = Match with { Style = ChefStyle.Gambler };
        Frame[] roles =
        [
            Match with { Job = Job.Tarot },
            Match with { Job = Job.Chef, Style = ChefStyle.Gambler }
        ];
        Session.Send(0, wrong);
        Session.Send(7, wrong);
        Assert.Empty(LocalView.Received);
        Assert.Empty(Bus.Sent);
        foreach (var frame in roles)
            Session.Send(7, frame);
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Equal(15, BitConverter.ToInt32(Bus.Sent[0].Bytes, 24));
        Assert.Equal(9, BitConverter.ToInt32(Bus.Sent[1].Bytes, 100));
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, wrong));
        Assert.Equal(0u, Session.Epoch);
        foreach (var packet in Bus.Sent)
        {
            Assert.Equal(FrameBytes, packet.Bytes.Length);
            Bus.Inject(0, packet.Bytes);
        }
        Bus.Inject(0, Encode(epoch, wrong));
        Assert.Equal(roles, LocalView.Received);
    }

    [Fact]
    public void ADrawMayTargetTheCasterOrBodyZeroButMustBeFresh()
    {
        var self = new TarotRequest { Caster = 0, Target = 0, At = 0 };
        Assert.True(self.Valid(0));
        Assert.True(self.Valid(Math.BitDecrement(.35)));
        Assert.False(self.Valid(.35));
        Assert.True((self with { At = .1 }).Valid(0));
        Assert.False((self with { At = Math.BitIncrement(.1) }).Valid(0));
        foreach (double time in new[] { -.01, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
        {
            Assert.False(self.Valid(time));
            Assert.False((self with { At = time }).Valid(0));
        }
    }

    [Fact]
    public void ClientSendsTheRayTargetAndSampleTimeOrThePrivateBowlChoiceOnlyToTheHost()
    {
        SetSightClock(40);
        StartClientRound();
        Session.RequestTarot(CardActor, 0, 39.5);
        Session.RequestTarot(CardActor, 0, 40.2);
        Session.RequestGamble(0, 1);
        Session.RequestGamble(1, 4);
        Assert.Empty(Bus.Sent);
        Session.RequestTarot(CardActor, 0, DrawRequest.At);
        Session.RequestTarot(CardActor, CardActor, DrawRequest.At);
        Session.RequestGamble(Pick.Turn, Pick.Bowl);
        Assert.Equal(3, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
            Assert.Equal(81u, BitConverter.ToUInt32(packet.Bytes, 0));
        });
        var aim = Bus.Sent[0].Bytes;
        Assert.Equal(28, aim.Length);
        Assert.Equal(CardActor, BitConverter.ToUInt64(aim, 4));
        Assert.Equal(0ul, BitConverter.ToUInt64(aim, 12));
        Assert.Equal(DrawRequest.At, BitConverter.ToDouble(aim, 20));
        Assert.Equal(Encode(81, DrawRequest with { Target = CardActor }), Bus.Sent[1].Bytes);
        var choice = Bus.Sent[2].Bytes;
        Assert.Equal(9, choice.Length);
        Assert.Equal(Pick.Turn, BitConverter.ToUInt32(choice, 4));
        Assert.Equal(Pick.Bowl, choice[8]);
        Assert.Empty(Plugin.GambleRequests);
        Assert.Empty(Plugin.TarotRequests);
    }

    [Fact]
    public void HostReceivesOnlyFreshWellFormedRequestsWithTheRealSendingSeatAndCurrentEpoch()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        byte[] aim = Encode(epoch, DrawRequest);
        byte[] choice = Encode(epoch, Pick);
        foreach (var packet in new[] { aim, choice })
        {
            Bus.Inject(7, packet, PreviousChannel);
            Bus.Inject(0, packet);
            Bus.Inject(9, packet);
            Bus.Inject(7, packet[..^1]);
            Bus.Inject(7, [.. packet, 0]);
        }
        Session.RequestGamble(0, 1);
        Session.RequestTarot(CardActor, 0, 39.5);
        Bus.Inject(7, Encode(epoch, Pick with { Turn = 0 }));
        Bus.Inject(7, Encode(epoch, Pick with { Bowl = 0 }));
        Bus.Inject(7, Encode(epoch, Pick with { Bowl = 4 }));
        foreach (double at in new[] { 39.5, 40.2, double.NaN, double.PositiveInfinity })
            Bus.Inject(7, Encode(epoch, DrawRequest with { At = at }));
        Assert.Empty(Plugin.GambleRequests);
        Assert.Empty(Plugin.TarotRequests);
        Session.RequestTarot(0, 0, 40);
        Session.RequestGamble(Pick.Turn, 1);
        Bus.Inject(7, aim);
        Bus.Inject(7, choice);
        _net.Disconnect(7);
        Bus.Inject(7, aim);
        Bus.Inject(7, choice);
        _net.ConnectedClients.Add(7, new object());
        Session.BeginMatch(true);
        Bus.Inject(7, aim);
        Bus.Inject(7, choice);
        Assert.Equal(new[] { (0ul, 0ul, 0ul, 40d), (7ul, CardActor, 0ul, DrawRequest.At) }, Plugin.TarotRequests);
        Assert.Equal(new[] { (0ul, Pick.Turn, (byte)1), (7ul, Pick.Turn, Pick.Bowl) }, Plugin.GambleRequests);
    }

    [Fact]
    public void PendingAnswerAndTarotAreUnicastWithoutTheThirdSeat()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        _net.ConnectedClients.Add(9, new object());
        _net.ConnectedClients.Add(11, new object());
        var rat = Pending with { Side = GambleSide.Rat, Actor = 0, Bowl = 3 };
        Session.SendGamble(7, Pending);
        Session.SendGamble(9, rat);
        Session.SendTarot(9, Drawn);
        Session.SendGamble(99, rat);
        Session.SendTarot(99, Drawn);
        Assert.Empty(GambleView.Received);
        Assert.Empty(Tarot.Received);
        Assert.Equal(3, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(epoch, BitConverter.ToUInt32(packet.Bytes, 0));
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
        });
        Assert.Equal(7ul, Bus.Sent[0].Id);
        Assert.Equal(9ul, Bus.Sent[1].Id);
        Assert.Equal(9ul, Bus.Sent[2].Id);
        var chef = Bus.Sent[0].Bytes;
        Assert.Equal(31, chef.Length);
        Assert.Equal(Pick.Turn, BitConverter.ToUInt32(chef, 4));
        Assert.Equal(Pending.Until, BitConverter.ToDouble(chef, 8));
        Assert.Equal(CardActor, BitConverter.ToUInt64(chef, 16));
        Assert.Equal(new byte[] { 1, 0, 0, 0, 0, 0, 0 }, chef[24..]);
        var secret = Bus.Sent[1].Bytes;
        Assert.Equal(0ul, BitConverter.ToUInt64(secret, 16));
        Assert.Equal(new byte[] { 2, 3, 0, 0, 0, 0, 0 }, secret[24..]);
        var card = Bus.Sent[2].Bytes;
        Assert.Equal(30, card.Length);
        Assert.Equal(CardActor, BitConverter.ToUInt64(card, 4));
        Assert.Equal(0ul, BitConverter.ToUInt64(card, 12));
        Assert.Equal(Drawn.Until, BitConverter.ToDouble(card, 20));
        Assert.Equal(7, card[28]);
        Assert.Equal(1, card[29]);
        Session.SendGamble(0, Pending);
        Session.SendTarot(0, Drawn);
        Assert.Equal(Pending, Assert.Single(GambleView.Received));
        Assert.Equal(Drawn, Assert.Single(Tarot.Received));
        Assert.Equal(3, Bus.Sent.Count);
    }

    [Fact]
    public void PrivateNoticesCannotOpenAViewOrCrossEpochsAndOnlyComeFromTheHost()
    {
        SetClient();
        SetSightClock(40);
        ChangeState(GameState.InGame);
        var result = Pending with { Result = GambleResult.Miss, Choice = 2, Bowl = 3 };
        var notice = Encode(81, result);
        var draw = Encode(81, Drawn);
        Bus.Inject(0, notice);
        Bus.Inject(0, draw);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(81, Match));
        foreach (var wire in new[] { notice, draw })
        {
            Bus.Inject(0, wire, PreviousChannel);
            Bus.Inject(9, wire);
            Bus.Inject(0, wire[..^1]);
            Bus.Inject(0, [.. wire, 0]);
        }
        Assert.Empty(GambleView.Received);
        Assert.Empty(Tarot.Received);
        Bus.Inject(0, notice);
        Bus.Inject(0, draw);
        Bus.Inject(0, Encode(81, default(Frame)));
        Bus.Inject(0, Encode(82, Match));
        Assert.Equal(82u, Session.Epoch);
        Bus.Inject(0, notice);
        Bus.Inject(0, draw);
        Assert.Equal(result, Assert.Single(GambleView.Received));
        Assert.Equal(Drawn, Assert.Single(Tarot.Received));
    }

    [Fact]
    public void TheRevealedAnswerMustMatchTheChoiceAndTheReportedOutcome()
    {
        foreach (var side in new[] { GambleSide.Chef, GambleSide.Rat })
        {
            var notice = Pending with { Side = side };
            Assert.True((notice with { Result = GambleResult.Cancelled }).Valid);
            for (int value = 0; value <= byte.MaxValue; value++)
            {
                byte bowl = (byte)value;
                bool playable = bowl is >= 1 and <= 3;
                Assert.Equal(playable, (Pick with { Bowl = bowl }).Valid);
                Assert.Equal(playable, (notice with { Bowl = bowl, Result = GambleResult.Timeout }).Valid);
                for (byte other = 1; other <= 3; other++)
                {
                    var outcome = bowl == other ? GambleResult.Hit : GambleResult.Miss;
                    Assert.Equal(playable, (notice with { Bowl = bowl, Choice = other, Result = outcome }).Valid);
                    Assert.Equal(playable, (notice with { Bowl = other, Choice = bowl, Result = outcome }).Valid);
                }
            }
        }
    }

    [Fact]
    public void NeitherEndpointAcceptsLeakedAnswersImpossibleCardsOrMalformedNotices()
    {
        uint epoch = StartHostRound();
        GambleNotice[] bad =
        [
            Pending with { Bowl = 1 }, Pending with { Side = GambleSide.Rat }, Pending with { Choice = 2 },
            Pending with { Side = (GambleSide)0 }, Pending with { Side = (GambleSide)3 },
            Pending with { Turn = 0 }, Pending with { Until = 0 }, Pending with { Until = double.PositiveInfinity },
            Pending with { Result = GambleResult.Hit, Bowl = 3, Choice = 2 },
            Pending with { Result = GambleResult.Miss, Bowl = 2, Choice = 2 },
            Pending with { Result = GambleResult.Timeout, Bowl = 1, Choice = 1 },
            Pending with { Result = GambleResult.Cancelled, Bowl = 1 },
            Pending with { Result = (GambleResult)5 }
        ];
        TarotResult[] invalid =
        [
            Drawn with { Card = TarotCard.None }, Drawn with { Reveal = TarotCard.Fool },
            Drawn with { Card = TarotCard.Moon }, Drawn with { Reveal = (TarotCard)9 },
            Drawn with { Until = 0 }, Drawn with { Until = double.NaN }, Drawn with { Until = double.PositiveInfinity }
        ];
        foreach (var notice in bad)
        {
            Session.SendGamble(0, notice);
            Session.SendGamble(7, notice);
        }
        foreach (var draw in invalid)
        {
            Session.SendTarot(0, draw);
            Session.SendTarot(7, draw);
        }
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var notice in bad)
            Bus.Inject(0, Encode(epoch, notice));
        foreach (var draw in invalid)
            Bus.Inject(0, Encode(epoch, draw));
        Assert.Empty(GambleView.Received);
        Assert.Empty(Tarot.Received);
        Assert.Equal(Match, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void ATaskOnlyRoundHasNeitherRequestsNorPrivateCards()
    {
        ChangeState(GameState.InGame);
        Assert.True(Session.BeginMatch(true, false));
        SetSightClock(40);
        Session.RequestGamble(Pick.Turn, Pick.Bowl);
        Session.RequestTarot(CardActor, 0, DrawRequest.At);
        Session.SendGamble(7, Pending);
        Session.SendTarot(7, Drawn);
        Bus.Inject(7, Encode(Session.Epoch, Pick));
        Bus.Inject(7, Encode(Session.Epoch, DrawRequest));
        Assert.Empty(Plugin.GambleRequests);
        Assert.Empty(Plugin.TarotRequests);
        ReconnectAsClient();
        Bus.Inject(0, EncodeTasks(81, Tasks));
        Bus.Inject(0, Encode(81, Pending));
        Bus.Inject(0, Encode(81, Drawn));
        Session.RequestGamble(Pick.Turn, Pick.Bowl);
        Session.RequestTarot(CardActor, 0, DrawRequest.At);
        Assert.Empty(Bus.Sent);
        Assert.Empty(GambleView.Received);
        Assert.Empty(Tarot.Received);
    }
}
