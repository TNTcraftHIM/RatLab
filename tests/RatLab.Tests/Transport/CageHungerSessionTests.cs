using System;
using System.Linq;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdinaryRatsAndMolesAcceptTheSameFourCageMultipliersAtEitherEndpoint(bool mole)
    {
        uint epoch = StartHostRound();
        var rat = Match with
        {
            Actor = 0,
            Job = mole ? Job.Mole : Job.None,
            Style = ChefStyle.None,
            MoleOwnerPlusOne = mole ? 8ul : 0ul
        };
        Frame Local(Frame state) => mole ? state with { MoleOwnerPlusOne = 1 } : state;
        Frame[] valid = [rat, rat with { CageMultiplier = 2 }, rat with { CageMultiplier = 4 }, rat with { CageMultiplier = 6 }];
        for (int value = 0; value <= byte.MaxValue; value++)
        {
            var state = rat with { CageMultiplier = (byte)value };
            Session.Send(0, Local(state));
            Session.Send(7, state);
        }
        Assert.Equal(valid.Select(Local), LocalView.Received);
        Assert.Equal(valid.Length, Bus.Sent.Count);
        for (int i = 0; i < valid.Length; i++)
        {
            byte[] packet = Bus.Sent[i].Bytes;
            Assert.Equal(FrameBytes, packet.Length);
            Assert.Equal(Bus.Sent[0].Bytes[..Wire(nameof(Frame.CageMultiplier))], packet[..Wire(nameof(Frame.CageMultiplier))]);
            Assert.Equal(valid[i].CageMultiplier, packet[Wire(nameof(Frame.CageMultiplier))]);
        }

        LocalView.Received.Clear();
        ReconnectAsClient();
        void InjectInvalid()
        {
            var packet = (byte[])Bus.Sent[0].Bytes.Clone();
            for (int value = 1; value <= byte.MaxValue; value++)
            {
                if (value is 2 or 4 or 6)
                    continue;
                packet[Wire(nameof(Frame.CageMultiplier))] = (byte)value;
                Bus.Inject(0, packet);
            }
        }
        InjectInvalid();
        Assert.Equal(0u, Session.Epoch);
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        InjectInvalid();
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(valid, LocalView.Received);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(6)]
    public void TheMultiplierStillRequiresALivingRatAndTheCorrectMoleSeat(byte factor)
    {
        uint epoch = StartHostRound();
        var chef = Match with { Job = Job.Chef, Style = ChefStyle.Hunter };
        var ghost = Match with { Job = Job.Ghost };
        var mole = Match with { Job = Job.Mole, MoleOwnerPlusOne = 8 };
        Frame[] invalid =
        [
            chef with { CageMultiplier = factor }, ghost with { CageMultiplier = factor },
            ghost with { CageMultiplier = factor, BoostUntil = 92, Energy = 8 },
            mole with { MoleOwnerPlusOne = 0, CageMultiplier = factor },
            mole with { MoleOwnerPlusOne = 10, CageMultiplier = factor },
            new Frame { CageMultiplier = factor }
        ];
        foreach (var frame in invalid)
        {
            Session.Send(7, frame);
            Session.Send(0, frame);
        }
        Assert.Empty(Bus.Sent);
        Assert.Empty(LocalView.Received);
        ReconnectAsClient();
        foreach (var frame in invalid)
            Bus.Inject(0, Encode(epoch, frame));
        Assert.Equal(0u, Session.Epoch);
        Frame[] valid = [chef, ghost, mole with { CageMultiplier = factor }, mole, ghost];
        foreach (var state in valid)
            Bus.Inject(0, Encode(epoch, state));
        foreach (var frame in invalid)
            Bus.Inject(0, Encode(epoch, frame));
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(valid, LocalView.Received);
    }

    [Fact]
    public void LivingRolesAndTheProjectingMediumKeepTheirOwnValueUntilReleaseOrRoundEnd()
    {
        uint epoch = StartHostRound();
        var medium = Match with { Job = Job.Medium, Actor = 101, CageMultiplier = 4 };
        // 主动离体时仍传本体的倍率。可借尸的首死幽灵保留身份，普通幽灵用 Job.Ghost。
        var spirit = medium with { Actor = 102, BoostUntil = 116, Energy = 16 };
        var released = medium with { CageMultiplier = 0 };
        var switched = released with { Actor = 103 };
        var afterlife = released with { Actor = 104 };
        var revived = released with { Actor = 105 };
        var ghost = Match with { Actor = 106, Job = Job.Ghost };
        // 重放房主判定的两种后续送笼。换身继续升档，复活则重新从第一档开始。
        Frame[] changes =
        [
            medium, spirit, medium, released, switched, switched with { CageMultiplier = 6 },
            afterlife, revived, revived with { CageMultiplier = 2 }, ghost
        ];
        var states = JobDraw.Roles.Where(job => job != Job.Wildcard)
            .Select(job => Match with { Job = job, CageMultiplier = 2 })
            .Concat(changes).ToArray();
        foreach (var state in states)
            Session.Send(7, state);
        Assert.Equal(states.Length, Bus.Sent.Count);
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(states, LocalView.Received);
        var previous = Bus.Sent[^2].Bytes;
        Assert.Equal(2, previous[Wire(nameof(Frame.CageMultiplier))]);
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(default(Frame), LocalView.Received[^1]);
        Bus.Inject(0, previous);
        Assert.Equal(0u, Session.Epoch);
        uint next = epoch == 1 ? 2u : 1u;
        Bus.Inject(0, Encode(next, released));
        Bus.Inject(0, previous);
        Assert.Equal(next, Session.Epoch);
        Assert.Equal(released, LocalView.Received[^1]);
    }
}
