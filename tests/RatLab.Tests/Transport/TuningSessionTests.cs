using System;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    // 按设置名找到它在开局数值里的那个字节，依协议独立列出两个闭区间端点。
    [Theory]
    [InlineData(nameof(Tuning.ChefCd), 5, 120)]
    [InlineData(nameof(Tuning.ChefMidCd), 5, 120)]
    [InlineData(nameof(Tuning.ChefLargeCd), 5, 120)]
    [InlineData(nameof(Tuning.BreathSeconds), 1, 15)]
    [InlineData(nameof(Tuning.BreathCd), 5, 120)]
    [InlineData(nameof(Tuning.CageCd), 5, 180)]
    public void AMatchOpensOnlyWithEverySettingInItsRange(string field, int min, int max)
    {
        byte[] With(int value)
        {
            byte[] wire = Encode(81, Tuning.Defaults);
            wire[At<Tuning>(field)] = checked((byte)value);
            return wire;
        }
        Tuning Read(int value) => MemoryMarshal.Read<Tuning>(With(value).AsSpan(Head));
        for (int raw = 0; raw <= byte.MaxValue; raw++)
        {
            bool allowed = raw >= min && raw <= max;
            Assert.Equal(allowed, SkillRanges.Valid(Read(raw)));
        }
        SetClient();
        ChangeState(GameState.InGame);
        Bus.Injecting = null;
        Bus.Inject(0, Encode(81, Match));
        Bus.Inject(0, With(min == 0 ? byte.MaxValue : min - 1));
        Bus.Inject(0, With(max + 1));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(Tuning.Defaults, Tuning.Current);
        Bus.Inject(0, With(max));
        Assert.Equal(81u, Session.Epoch);
        // 数值开局定死，局中再来一份也不换。
        Bus.Inject(0, With(min));
        Assert.Equal(Read(max), Tuning.Current);
    }

    [Theory]
    [InlineData((int)Job.Scout, 6, 1.5f, 1f, 9f)]
    [InlineData((int)Job.Scout, 0, 1.5f, 1f, 3f)]
    [InlineData((int)Job.Medium, 0, 4f, 3f, 3f)]
    [InlineData((int)Job.Medium, 60, 4f, 3f, 63f)]
    public void ReserveFramesKeepTheRefillDelaySeparateFromReadinessAndActiveTime(
        int role, byte delay, float minimum, float low, float wait)
    {
        uint epoch = StartHostRound();
        var tuning = Tuning.Defaults with { ChefCd = (byte)(30 + delay / 2) };
        Tuning.Current = tuning;
        var ready = Match with { Job = (Job)role, Energy = minimum, Cooldown = delay };
        Frame[] states =
        [
            ready,
            ready with { Cooldown = 0, BoostUntil = 125.75 },
            ready with { Energy = low, Wait = wait },
            ready with { Energy = low, Cooldown = 0, Wait = wait - delay }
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
            byte[] wire = Bus.Sent[i].Bytes;
            Assert.Equal(FrameBytes, wire.Length);
            Assert.Equal(states[i].BoostUntil, BitConverter.ToDouble(wire, At<Frame>(nameof(Frame.BoostUntil))));
            Assert.Equal(states[i].Wait, BitConverter.ToSingle(wire, At<Frame>(nameof(Frame.Wait))));
            Assert.Equal(states[i].Cooldown, BitConverter.ToSingle(wire, At<Frame>(nameof(Frame.Cooldown))));
            Assert.Equal(states[i].Energy, BitConverter.ToSingle(wire, At<Frame>(nameof(Frame.Energy))));
        }
        LocalView.Received.Clear();
        ReconnectAsClient();
        Bus.Inject(0, Encode(epoch, tuning));
        foreach (var packet in Bus.Sent)
        {
            Bus.Inject(0, packet.Bytes, PreviousChannel);
            Bus.Inject(0, packet.Bytes);
        }
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(states, LocalView.Received);
        Assert.Equal(tuning, Tuning.Current);
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Assert.Equal(Tuning.Defaults, Tuning.Current);
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(6, 1)]
    public void DuelFramesAreCheckedAgainstTheFixedLimitWhateverTheOldNumbersSay(byte previous, byte shots)
    {
        uint epoch = StartHostRound();
        var live = Match with
        {
            Actor = Arena.Chef,
            Job = Job.Chef,
            Style = ChefStyle.Gunslinger,
            Duel = Arena with { Ammo = shots }
        };
        var invalid = live with { Duel = Arena with { Ammo = DuelState.MaxShots + 1 } };
        var skills = Tuning.Defaults with { ChefCd = (byte)(30 + shots * 5) };
        Tuning.Current = skills;
        Session.Send(7, invalid);
        Session.Send(0, invalid);
        Session.Send(7, live);
        Session.Send(0, live);
        byte[] wire = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(live, Assert.Single(LocalView.Received));
        Assert.Equal(shots, wire[InDuel(nameof(DuelState.Ammo))]);

        Bus.Sent.Clear();
        LocalView.Received.Clear();
        ReconnectAsClient();
        byte prior = (byte)(30 + previous * 5);
        Tuning.Current.ChefCd = prior;
        Bus.Inject(0, Encode(epoch, skills));
        Bus.Inject(0, Encode(epoch, invalid));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(prior, Tuning.Current.ChefCd);
        Bus.Inject(0, wire);
        Bus.Inject(0, Encode(epoch, invalid));
        Assert.Equal(live, Assert.Single(LocalView.Received));
        Assert.Equal(skills.ChefCd, Tuning.Current.ChefCd);
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(Tuning.Defaults, Tuning.Current);
    }
}
