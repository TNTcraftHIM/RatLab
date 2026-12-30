using System;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    [Fact]
    public void PackAndCurtainDeadlinesRoundTripIndependentlyForEveryViewer()
    {
        uint epoch = StartHostRound();
        var active = Match with { Job = Job.Packer, PackUntil = 110.25, CurtainUntil = 113.75, CurtainDoor = 1 };
        Frame[] states =
        [
            active,
            active with { Job = Job.None, CurtainDoor = 2 },
            active with { Job = Job.Ghost, CurtainDoor = 3 },
            active with { Job = Job.Chef, Style = ChefStyle.Doorman, CurtainDoor = 4 },
            active with { PackUntil = 0 },
            active with { CurtainUntil = 0, CurtainDoor = 0 },
            Match with { Job = Job.Chef, Style = ChefStyle.Doorman }
        ];
        foreach (var state in states)
        {
            Session.Send(0, state);
            Session.Send(7, state);
        }
        Assert.Equal(states, LocalView.Received);
        Assert.Equal(states.Length, Bus.Sent.Count);
        for (int i = 0; i < states.Length; i++)
        {
            var packet = Bus.Sent[i];
            Assert.Equal(TestProtocol.Channel, packet.Channel);
            Assert.Equal(FrameBytes, packet.Bytes.Length);
            Assert.Equal(epoch, BitConverter.ToUInt32(packet.Bytes, 0));
            Assert.Equal((int)states[i].Job, BitConverter.ToInt32(packet.Bytes, 24));
            Assert.Equal((int)states[i].Style, BitConverter.ToInt32(packet.Bytes, 100));
            Assert.Equal(states[i].PackUntil, BitConverter.ToDouble(packet.Bytes, 384));
            Assert.Equal(states[i].CurtainUntil, BitConverter.ToDouble(packet.Bytes, 392));
            Assert.Equal(states[i].CurtainDoor, packet.Bytes[400]);
        }

        LocalView.Received.Clear();
        ReconnectAsClient();
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(states, LocalView.Received);
    }

    [Fact]
    public void InvalidPackAndCurtainDataCannotStartReplaceOrEndAMatch()
    {
        uint epoch = StartHostRound();
        var curtain = Match with { CurtainUntil = 120.5, CurtainDoor = 1 };
        void TryInvalid(Action<Frame> send)
        {
            foreach (double time in new[] { -0.125, double.NaN, double.NegativeInfinity, double.PositiveInfinity })
            {
                send(Match with { PackUntil = time });
                send(curtain with { CurtainUntil = time });
            }
            for (int door = 0; door <= byte.MaxValue; door++)
            {
                if (door != 0)
                    send(Match with { CurtainDoor = (byte)door });
                if (door is 0 or > 4)
                    send(curtain with { CurtainDoor = (byte)door });
            }
            send(Match with { Style = ChefStyle.Doorman });
            send(curtain with { Job = Job.Chef, Style = ChefStyle.Listen });
            send(curtain with { Duel = Arena });
            send(curtain with { Duel = Arena with { Phase = DuelPhase.Cancelled } });
            send(curtain with { Exile = Banishment });
            send(new Frame { PackUntil = 110 });
            send(new Frame { CurtainUntil = 110 });
            send(new Frame { CurtainDoor = 1 });
            send(new Frame { CurtainUntil = 110, CurtainDoor = 1 });
        }

        TryInvalid(frame =>
        {
            Session.Send(0, frame);
            Session.Send(7, frame);
        });
        Assert.Empty(LocalView.Received);
        Assert.Empty(Bus.Sent);
        Session.Send(7, default(Frame));
        var off = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(FrameBytes, off.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(off, 0));
        Assert.Equal(new byte[FrameBytes - sizeof(uint)], off[sizeof(uint)..]);
        ReconnectAsClient();
        TryInvalid(frame => Bus.Inject(0, Encode(epoch, frame)));
        Assert.Equal(0u, Session.Epoch);
        var live = curtain with { Job = Job.Packer, PackUntil = 119, Tuning = Tuning.Defaults with { PackSeconds = 15 } };
        Bus.Inject(0, Encode(epoch, live));
        TryInvalid(frame => Bus.Inject(0, Encode(epoch, frame)));
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(live, Assert.Single(LocalView.Received));
        Assert.Equal(live.Tuning, Tuning.Current);
        Bus.Inject(0, off);
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(default(Frame), LocalView.Received[^1]);
        Assert.Equal(Tuning.Defaults, Tuning.Current);
    }
}
