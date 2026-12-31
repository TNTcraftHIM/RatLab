using System;
using System.Collections.Generic;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    private const ulong CardActor = (1ul << 48) + 147;
    private const double DrawAt = 39.875;
    // 抽牌的按键只看目标和时刻，施法者由房主按发件人认。
    private static RolePress Draw(ulong target, double at) =>
        new(RoleKeys.Of(Job.Tarot), at, default, new UnityEngine.Vector3(0, 0, 1), target + 1);
    private static GambleReady Ready => new() { Turn = 0x80000031, Actor = CardActor };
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
        Turn = Ready.Turn,
        Until = 45.625,
        Actor = CardActor,
        Side = GambleSide.Chef
    };

    private static GambleNotice Preparing => Pending with
    {
        Result = GambleResult.Preparing,
        Left = (1ul << 52) + 1,
        Middle = 0,
        Right = (1ul << 52) + 3
    };

    [Fact]
    public void CardRolesTravelInTheRegularFrameButGamblerIsChefOnly()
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
        Assert.Equal(RoleKeys.Of((Job)14), BitConverter.ToUInt64(Bus.Sent[0].Bytes, RoleAt));
        Assert.Equal(RoleKeys.Of((ChefStyle)8), BitConverter.ToUInt64(Bus.Sent[1].Bytes, RoleAt));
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
    public void ClientSendsCardAimOrBowlReadinessOnlyToTheHost()
    {
        SetSightClock(40);
        StartClientRound();
        var inbox = Listen();
        Session.ReadyGamble(0, 1);
        Assert.Empty(Bus.Sent);
        Session.Wire.Press(Draw(0, DrawAt));
        Session.Wire.Press(Draw(CardActor, DrawAt));
        Session.ReadyGamble(Ready.Turn, Ready.Actor);
        Assert.Equal(3, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(NetworkDelivery.ReliableSequenced, packet.Delivery);
            Assert.Equal(81u, BitConverter.ToUInt32(packet.Bytes, 0));
        });
        Assert.Equal(Encode(81, Draw(0, DrawAt)), Bus.Sent[0].Bytes);
        Assert.Equal(Encode(81, Draw(CardActor, DrawAt)), Bus.Sent[1].Bytes);
        var ready = Bus.Sent[2].Bytes;
        Assert.Equal(Size<GambleReady>(), ready.Length);
        Assert.Equal(Ready.Turn, BitConverter.ToUInt32(ready, At<GambleReady>(nameof(GambleReady.Turn))));
        Assert.Equal(Ready.Actor, BitConverter.ToUInt64(ready, At<GambleReady>(nameof(GambleReady.Actor))));
        Assert.Empty(Plugin.GambleReadyRequests);
        Assert.Empty(inbox.Heard);
    }

    [Fact]
    public void HostReceivesOnlyFreshWellFormedRequestsWithTheRealSendingSeatAndCurrentEpoch()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        var inbox = Listen();
        byte[] aim = Encode(epoch, Draw(0, DrawAt));
        byte[] ready = Encode(epoch, Ready);
        foreach (var packet in new[] { aim, ready })
        {
            Bus.Inject(7, packet, PreviousChannel);
            Bus.Inject(0, packet);
            Bus.Inject(9, packet);
        }
        Session.ReadyGamble(0, 1);
        Bus.Inject(7, Encode(epoch, Ready with { Turn = 0 }));
        foreach (double at in new[] { 38.5, 40.2, double.NaN, double.PositiveInfinity })
            Bus.Inject(7, Encode(epoch, Draw(0, at)));
        Assert.Empty(Plugin.GambleReadyRequests);
        Assert.Empty(inbox.Heard);
        Session.Wire.Press(Draw(0, 40));
        Session.ReadyGamble(Ready.Turn, 0);
        Bus.Inject(7, aim);
        Bus.Inject(7, ready);
        _net.Disconnect(7);
        Bus.Inject(7, aim);
        Bus.Inject(7, ready);
        _net.ConnectedClients.Add(7, new object());
        Session.BeginMatch(true);
        Bus.Inject(7, aim);
        Bus.Inject(7, ready);
        Assert.Equal(new object[] { ("press", 0ul, Draw(0, 40)), ("press", 7ul, Draw(0, DrawAt)) }, inbox.Heard);
        Assert.Equal(new[] { (0ul, Ready.Turn, 0ul), (7ul, Ready.Turn, Ready.Actor) }, Plugin.GambleReadyRequests);
    }

    [Fact]
    public void EachGambleOrTarotSendReachesOnlyTheNamedSeat()
    {
        uint epoch = StartHostRound();
        SetSightClock(40);
        _net.ConnectedClients.Add(9, new object());
        _net.ConnectedClients.Add(11, new object());
        var rat = Preparing with { Side = GambleSide.Rat, Actor = 91, Bowl = 2 };
        Session.SendGamble(7, Preparing);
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
        Assert.Equal(Size<GambleNotice>(), chef.Length);
        Assert.Equal(Ready.Turn, BitConverter.ToUInt32(chef, At<GambleNotice>(nameof(GambleNotice.Turn))));
        Assert.Equal(Preparing.Until, BitConverter.ToDouble(chef, At<GambleNotice>(nameof(GambleNotice.Until))));
        Assert.Equal(CardActor, BitConverter.ToUInt64(chef, At<GambleNotice>(nameof(GambleNotice.Actor))));
        Assert.Equal(1, chef[At<GambleNotice>(nameof(GambleNotice.Side))]);
        Assert.Equal(0, chef[At<GambleNotice>(nameof(GambleNotice.Bowl))]);
        Assert.Equal(5, BitConverter.ToInt32(chef, At<GambleNotice>(nameof(GambleNotice.Result))));
        Assert.Equal(Preparing.Left, BitConverter.ToUInt64(chef, At<GambleNotice>(nameof(GambleNotice.Left))));
        Assert.Equal(0ul, BitConverter.ToUInt64(chef, At<GambleNotice>(nameof(GambleNotice.Middle))));
        Assert.Equal(Preparing.Right, BitConverter.ToUInt64(chef, At<GambleNotice>(nameof(GambleNotice.Right))));
        var secret = Bus.Sent[1].Bytes;
        Assert.Equal(Size<GambleNotice>(), secret.Length);
        Assert.Equal(91ul, BitConverter.ToUInt64(secret, At<GambleNotice>(nameof(GambleNotice.Actor))));
        Assert.Equal(2, secret[At<GambleNotice>(nameof(GambleNotice.Side))]);
        Assert.Equal(2, secret[At<GambleNotice>(nameof(GambleNotice.Bowl))]);
        Assert.Equal(chef[At<GambleNotice>(nameof(GambleNotice.Result))..], secret[At<GambleNotice>(nameof(GambleNotice.Result))..]);
        var card = Bus.Sent[2].Bytes;
        Assert.Equal(Size<TarotResult>(), card.Length);
        Assert.Equal(CardActor, BitConverter.ToUInt64(card, At<TarotResult>(nameof(TarotResult.Caster))));
        Assert.Equal(0ul, BitConverter.ToUInt64(card, At<TarotResult>(nameof(TarotResult.Target))));
        Assert.Equal(Drawn.Until, BitConverter.ToDouble(card, At<TarotResult>(nameof(TarotResult.Until))));
        Assert.Equal(7, card[At<TarotResult>(nameof(TarotResult.Card))]);
        Assert.Equal(1, card[At<TarotResult>(nameof(TarotResult.Reveal))]);
        Assert.Equal(new byte[9], card[At<TarotResult>(nameof(TarotResult.Partner))..]);
        Session.SendGamble(0, Preparing);
        Session.SendTarot(0, Drawn);
        Assert.Equal(Preparing, Assert.Single(GambleView.Received));
        Assert.Equal(Drawn, Assert.Single(Tarot.Received));
        Assert.Equal(3, Bus.Sent.Count);
    }

    [Theory]
    [InlineData(0ul, CardActor, -50)]
    [InlineData(CardActor, 0ul, 50)]
    [InlineData(0ul, 0ul, 0)]
    [InlineData(CardActor, CardActor, 0)]
    [InlineData(12ul, CardActor, 0)]
    public void LoversPreservesBodyZeroAndTheTargetsSignedDeltaForRatViewers(ulong target, ulong partner, sbyte delta)
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        _net.ConnectedClients.Add(11, new object());
        // 客机 7 是内鬼，9 是幽灵，11 是牧羊人。发牌方筛选玩家，传输层只发给指定席位。
        Session.Send(7, Match with { Actor = 0, Job = Job.Mole, MoleOwnerPlusOne = 8 });
        Session.Send(9, Match with { Job = Job.Ghost });
        Session.Send(11, Match with { Job = Job.Chef, Style = ChefStyle.Shepherd, MoleOwnerPlusOne = 8 });
        Assert.Equal(3, Bus.Sent.Count);
        var moleFrame = Bus.Sent[0].Bytes;
        Bus.Sent.Clear();
        var lovers = Drawn with
        {
            Target = target,
            Partner = partner,
            ShareDelta = delta,
            Card = TarotCard.Lovers,
            Reveal = TarotCard.Lovers
        };
        // 塔罗师、内鬼与幽灵收到同一条结果。牧羊人不会因内鬼获牌而收到副本。
        Session.SendTarot(0, lovers);
        Session.SendTarot(7, lovers);
        Session.SendTarot(9, lovers);
        Assert.Equal(lovers, Assert.Single(Tarot.Received));
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Equal(7ul, Bus.Sent[0].Id);
        Assert.Equal(9ul, Bus.Sent[1].Id);
        var wire = Bus.Sent[0].Bytes;
        Assert.Equal(wire, Bus.Sent[1].Bytes);
        Assert.Equal(Size<TarotResult>(), wire.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(wire, 0));
        Assert.Equal(CardActor, BitConverter.ToUInt64(wire, At<TarotResult>(nameof(TarotResult.Caster))));
        Assert.Equal(target, BitConverter.ToUInt64(wire, At<TarotResult>(nameof(TarotResult.Target))));
        Assert.Equal(partner, BitConverter.ToUInt64(wire, At<TarotResult>(nameof(TarotResult.Partner))));
        Assert.Equal(unchecked((byte)delta), wire[At<TarotResult>(nameof(TarotResult.ShareDelta))]);
        Tarot.Received.Clear();
        ReconnectAsClient();
        Bus.Inject(0, moleFrame);
        var accepted = Assert.Single(LocalView.Received);
        Assert.Equal(Job.Mole, accepted.Job);
        Assert.Equal(8ul, accepted.MoleOwnerPlusOne);
        Bus.Inject(0, wire);
        Assert.Equal(lovers, Assert.Single(Tarot.Received));
    }

    [Fact]
    public void EveryFaceRoundTripsAsItselfAndAsAFoolReveal()
    {
        uint epoch = StartHostRound();
        var results = new List<TarotResult>();
        foreach (var face in Enum.GetValues<TarotCard>())
        {
            if (face is TarotCard.None or TarotCard.Fool)
                continue;
            results.Add(Drawn with { Card = face, Reveal = face, Target = CardActor });
            results.Add(Drawn with { Reveal = face });
        }
        foreach (var result in results)
            Session.SendTarot(7, result);
        Assert.Equal(28, Bus.Sent.Count);
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var packet in Bus.Sent)
        {
            Assert.Equal(Size<TarotResult>(), packet.Bytes.Length);
            Bus.Inject(0, packet.Bytes);
        }
        Assert.Equal(results, Tarot.Received);
    }

    [Theory]
    [InlineData(0ul, CardActor)]
    [InlineData(CardActor, 0ul)]
    [InlineData(19ul, CardActor)]
    public void MagicianStarAndAngelPreserveTheOtherBodyWithoutAShareDelta(ulong target, ulong partner)
    {
        uint epoch = StartHostRound();
        var results = new List<TarotResult>();
        foreach (var card in new[] { TarotCard.Magician, TarotCard.Star, TarotCard.Angel })
        {
            var result = Drawn with { Card = card, Reveal = card, Target = target, Partner = partner };
            results.Add(result);
            Session.SendTarot(0, result);
            Session.SendTarot(7, result);
        }
        Assert.Equal(results, Tarot.Received);
        Tarot.Received.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var packet in Bus.Sent)
        {
            Assert.Equal(Size<TarotResult>(), packet.Bytes.Length);
            Assert.Equal(target, BitConverter.ToUInt64(packet.Bytes, At<TarotResult>(nameof(TarotResult.Target))));
            Assert.Equal(partner, BitConverter.ToUInt64(packet.Bytes, At<TarotResult>(nameof(TarotResult.Partner))));
            Assert.Equal(0, packet.Bytes[At<TarotResult>(nameof(TarotResult.ShareDelta))]);
            Bus.Inject(0, packet.Bytes);
        }
        Assert.Equal(results, Tarot.Received);
    }

    [Fact]
    public void OnlyActualPartnerCardsNameAnotherBodyAndOnlyLoversShareFullness()
    {
        uint epoch = StartHostRound();
        var lovers = Drawn with { Card = TarotCard.Lovers, Reveal = TarotCard.Lovers, Partner = CardActor };
        for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
        {
            var card = lovers with { ShareDelta = (sbyte)value };
            Assert.Equal(value is >= -50 and <= 50, card.Valid);
            Assert.Equal(value == 0, (card with { Partner = card.Target }).Valid);
        }

        void Invalid(Action<TarotResult> send)
        {
            send(lovers with { ShareDelta = -51 });
            send(lovers with { ShareDelta = 51 });
            send(lovers with { Target = CardActor, ShareDelta = 1 });
            send(lovers with { Partner = 0, ShareDelta = -1 });
            foreach (var card in Enum.GetValues<TarotCard>())
            {
                if (card is TarotCard.None or TarotCard.Fool)
                    continue;
                send(Drawn with { Reveal = card, Partner = CardActor });
                send(Drawn with { Reveal = card, ShareDelta = 1 });
                if (card == TarotCard.Lovers)
                    continue;
                var other = Drawn with { Card = card, Reveal = card };
                if (card is TarotCard.Magician or TarotCard.Star or TarotCard.Angel)
                {
                    send(other); // 目标和搭档都是编号 0。
                    send(other with { Target = CardActor, Partner = CardActor });
                    other.Partner = CardActor;
                }
                else
                    send(other with { Partner = CardActor });
                Assert.True(other.Valid);
                send(other with { ShareDelta = 1 });
                send(other with { ShareDelta = -1 });
            }
        }

        Invalid(card =>
        {
            Session.SendTarot(0, card);
            Session.SendTarot(7, card);
        });
        Assert.Empty(Tarot.Received);
        Assert.Empty(Bus.Sent);
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        Invalid(card => Bus.Inject(0, Encode(epoch, card)));
        Assert.Empty(Tarot.Received);
        var fool = Drawn with { Reveal = TarotCard.Lovers };
        Bus.Inject(0, Encode(epoch, fool));
        Assert.Equal(fool, Assert.Single(Tarot.Received));
    }

    [Fact]
    public void CardNoticesCannotOpenAViewOrCrossEpochsAndOnlyComeFromTheHost()
    {
        SetClient();
        SetSightClock(40);
        ChangeState(GameState.InGame);
        var result = Pending with { Result = GambleResult.Miss };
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
    public void GambleNoticesKeepTheHostsSeparatePreparationSelectionAndChaseDeadlines()
    {
        uint epoch = StartHostRound();
        const double start = 40.625, opened = 41, dropped = 46.75;
        var rules = new GambleRules(Ready.Turn, 2, start);
        Session.SendGamble(7, Preparing with { Until = rules.Until });
        Assert.True(rules.Ready(GambleSide.Chef, rules.Turn, opened));
        Assert.True(rules.Ready(GambleSide.Rat, rules.Turn, opened));
        Assert.True(rules.Open(opened, Tuning.Current.GambleSeconds));
        Session.SendGamble(7, Pending with { Until = rules.Until });
        Assert.True(rules.Lift(2, 46.5));
        Assert.Equal(GambleResult.Chasing, rules.FinishLift(dropped));
        Session.SendGamble(7, Pending with { Result = rules.Phase, Until = rules.Until });

        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, Match));
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Collection(GambleView.Received,
            notice => Assert.Equal(Preparing with { Until = start + 5 }, notice),
            notice => Assert.Equal(Pending with { Until = opened + 6 }, notice),
            notice => Assert.Equal(Pending with { Result = GambleResult.Chasing, Until = dropped + 2 }, notice));
    }

    [Fact]
    public void OnlyThePreparingRatReceivesAHiddenSlotAndOnlyPreparationNamesTheBowls()
    {
        foreach (var side in new[] { GambleSide.Chef, GambleSide.Rat })
        {
            foreach (var phase in Enum.GetValues<GambleResult>())
            {
                bool preparing = phase == GambleResult.Preparing;
                var notice = (preparing ? Preparing : Pending) with { Side = side, Result = phase };
                for (int slot = 0; slot <= byte.MaxValue; slot++)
                {
                    bool valid = preparing && side == GambleSide.Rat ? slot is >= 1 and <= 3 : slot == 0;
                    Assert.Equal(valid, (notice with { Bowl = (byte)slot }).Valid);
                }
                if (!preparing)
                {
                    Assert.False((notice with { Left = 1 }).Valid);
                    Assert.False((notice with { Middle = 1 }).Valid);
                    Assert.False((notice with { Right = 1 }).Valid);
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
            Pending with { Side = (GambleSide)0 }, Pending with { Side = (GambleSide)3 },
            Pending with { Turn = 0 }, Pending with { Until = 0 }, Pending with { Until = double.PositiveInfinity },
            Pending with { Until = double.NaN }, Pending with { Result = (GambleResult)(-1) },
            Pending with { Result = (GambleResult)9 }, Pending with { Result = GambleResult.Preparing },
            Preparing with { Bowl = 2 }, Preparing with { Side = GambleSide.Rat },
            Preparing with { Side = GambleSide.Rat, Bowl = 4 },
            Preparing with { Left = Preparing.Middle }, Preparing with { Left = Preparing.Right },
            Preparing with { Right = Preparing.Middle }, Preparing with { Left = Preparing.Actor },
            Preparing with { Middle = Preparing.Actor }, Preparing with { Right = Preparing.Actor },
            Pending with { Bowl = 1 }, Pending with { Result = GambleResult.Lifting, Left = 1 },
            Pending with { Result = GambleResult.Chasing, Right = 1 },
            Pending with { Result = GambleResult.Hit, Bowl = 3 }, Pending with { Result = GambleResult.Miss, Bowl = 2 },
            Pending with { Result = GambleResult.Timeout, Bowl = 1 }, Pending with { Result = GambleResult.Cancelled, Bowl = 3 },
            Pending with { Result = GambleResult.Escaped, Middle = 3 }
        ];
        TarotResult[] invalid =
        [
            Drawn with { Card = TarotCard.None }, Drawn with { Reveal = TarotCard.Fool },
            Drawn with { Card = TarotCard.Moon }, Drawn with { Reveal = (TarotCard)16 },
            Drawn with { Card = (TarotCard)16, Reveal = (TarotCard)16 },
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
        var inbox = Listen();
        Session.ReadyGamble(Ready.Turn, Ready.Actor);
        Session.Wire.Press(Draw(0, DrawAt));
        Session.SendGamble(7, Pending);
        Session.SendTarot(7, Drawn);
        Bus.Inject(7, Encode(Session.Epoch, Ready));
        Bus.Inject(7, Encode(Session.Epoch, Draw(0, DrawAt)));
        Assert.Empty(Plugin.GambleReadyRequests);
        Assert.Empty(inbox.Heard);
        ReconnectAsClient();
        Bus.Inject(0, EncodeTasks(81, Tasks));
        Bus.Inject(0, Encode(81, Pending));
        Bus.Inject(0, Encode(81, Drawn));
        Session.ReadyGamble(Ready.Turn, Ready.Actor);
        Session.Wire.Press(Draw(0, DrawAt));
        Assert.Empty(Bus.Sent);
        Assert.Empty(GambleView.Received);
        Assert.Empty(Tarot.Received);
    }
}
