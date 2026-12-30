using System;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    // 含局次的偏移，依协议独立列出两个闭区间端点。
    [Theory]
    [InlineData(149, 5, 120)]
    [InlineData(150, 1, 10)]
    [InlineData(151, 5, 100)]
    [InlineData(152, 5, 100)]
    [InlineData(153, 5, 120)]
    [InlineData(154, 1, 15)]
    [InlineData(155, 2, 30)]
    [InlineData(156, 5, 100)]
    [InlineData(157, 3, 30)]
    [InlineData(158, 2, 15)]
    [InlineData(159, 0, 60)]
    [InlineData(160, 1, 20)]
    [InlineData(161, 4, 30)]
    [InlineData(162, 0, 60)]
    [InlineData(163, 1, 20)]
    [InlineData(164, 10, 180)]
    [InlineData(165, 5, 120)]
    [InlineData(166, 0, 60)]
    [InlineData(167, 5, 120)]
    [InlineData(168, 5, 120)]
    [InlineData(169, 5, 120)]
    [InlineData(170, 1, 20)]
    [InlineData(171, 3, 30)]
    [InlineData(172, 5, 100)]
    [InlineData(173, 1, 15)]
    [InlineData(174, 5, 120)]
    [InlineData(175, 5, 180)]
    [InlineData(176, 3, 30)]
    [InlineData(177, 10, 60)]
    [InlineData(178, 10, 90)]
    [InlineData(179, 0, 100)]
    [InlineData(180, 0, 100)]
    [InlineData(181, 1, 30)]
    [InlineData(182, 1, 50)]
    [InlineData(183, 5, 120)]
    [InlineData(184, 2, 20)]
    [InlineData(185, 5, 60)]
    [InlineData(186, 0, 20)]
    [InlineData(187, 0, 90)]
    [InlineData(188, 4, 40)]
    [InlineData(189, 6, 50)]
    [InlineData(190, 0, 95)]
    [InlineData(191, 0, 100)]
    [InlineData(192, 5, 30)]
    [InlineData(193, 1, 6)]
    [InlineData(194, 5, 100)]
    [InlineData(195, 25, 60)]
    [InlineData(196, 0, 33)]
    [InlineData(197, 0, 60)]
    [InlineData(198, 5, 40)]
    [InlineData(199, 10, 100)]
    [InlineData(200, 1, 50)]
    [InlineData(201, 0, 80)]
    [InlineData(202, 5, 40)]
    [InlineData(203, 1, 15)]
    [InlineData(204, 2, 20)]
    [InlineData(205, 1, 30)]
    [InlineData(206, 0, 30)]
    [InlineData(207, 10, 50)]
    [InlineData(208, 5, 30)]
    [InlineData(209, 5, 30)]
    [InlineData(210, 10, 50)]
    [InlineData(211, 30, 180)]
    [InlineData(212, 1, 15)]
    [InlineData(213, 5, 120)]
    [InlineData(214, 2, 20)]
    [InlineData(215, 1, 5)]
    [InlineData(216, 5, 120)]
    [InlineData(217, 10, 120)]
    [InlineData(218, 2, 12)]
    [InlineData(219, 2, 10)]
    [InlineData(220, 15, 120)]
    public void BothEndpointsRejectOutOfRangeSettingsBeforeAndAfterTheFirstFrame(int offset, int min, int max)
    {
        uint epoch = StartHostRound();
        byte[] wire = Encode(epoch, Match);
        Frame At(int value)
        {
            wire[offset] = checked((byte)value);
            return MemoryMarshal.Read<Frame>(wire.AsSpan(sizeof(uint)));
        }
        for (int raw = 0; raw <= byte.MaxValue; raw++)
        {
            bool allowed = raw >= min && raw <= max && (offset != 155 || raw % 2 == 0);
            Assert.Equal(allowed, SkillRanges.Valid(At(raw).Tuning));
        }
        Frame[] invalid = [At(min == 0 ? byte.MaxValue : min - 1), At(max + 1)];
        Frame[] valid = [At(min), At(max)];
        foreach (var frame in invalid)
        {
            Session.Send(0, frame);
            Session.Send(7, frame);
        }
        Assert.Empty(LocalView.Received);
        Assert.Empty(Bus.Sent);
        foreach (var frame in valid)
            Session.Send(7, frame);
        Assert.Equal(2, Bus.Sent.Count);
        ReconnectAsClient();
        foreach (var frame in invalid)
            Bus.Inject(0, Encode(epoch, frame));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(Tuning.Defaults, Tuning.Current);
        foreach (var packet in Bus.Sent)
            Bus.Inject(0, packet.Bytes);
        foreach (var frame in invalid)
            Bus.Inject(0, Encode(epoch, frame));
        Assert.Equal(valid, LocalView.Received);
        Assert.Equal(valid[1].Tuning, Tuning.Current);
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
        var tuning = role == (int)Job.Scout
            ? Tuning.Defaults with { ScoutRest = delay }
            : Tuning.Defaults with { SpiritRest = delay };
        var ready = Match with { Job = (Job)role, Tuning = tuning, Energy = minimum, Cooldown = delay };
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
            Assert.Equal(states[i].BoostUntil, BitConverter.ToDouble(wire, 12));
            Assert.Equal(states[i].Wait, BitConverter.ToSingle(wire, 32));
            Assert.Equal(states[i].Cooldown, BitConverter.ToSingle(wire, 40));
            Assert.Equal(states[i].Energy, BitConverter.ToSingle(wire, 96));
        }
        LocalView.Received.Clear();
        ReconnectAsClient();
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
    public void DuelFramesUseTheirOwnShotLimitAndRequestsUseTheAcceptedLimit(byte previous, byte shots)
    {
        uint epoch = StartHostRound();
        var live = Match with
        {
            Actor = Arena.Chef,
            Job = Job.Chef,
            Style = ChefStyle.Gunslinger,
            Tuning = Tuning.Defaults with { DuelShots = shots },
            Duel = Arena with { Ammo = shots }
        };
        byte excess = (byte)(shots + 1);
        var invalid = live with { Duel = Arena with { Ammo = excess } };
        var shot = Aim with { Target = Arena.Gun, Shot = shots, Until = Arena.Until };
        var tooMany = shot with { Shot = excess };
        Tuning.Current.DuelShots = previous;
        Session.Send(7, invalid);
        Session.Send(0, invalid);
        Session.Send(7, live);
        Session.Send(0, live);
        byte[] wire = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(live, Assert.Single(LocalView.Received));
        Assert.Equal(shots, wire[193]);
        Assert.Equal(shots, wire[333]);
        Session.RequestDuel(tooMany);
        Bus.Inject(7, Encode(epoch, tooMany));
        Session.RequestDuel(shot);
        Bus.Inject(7, Encode(epoch, shot));
        Assert.Equal(new[] { (0ul, shot), (7ul, shot) }, Plugin.DuelRequests);

        Bus.Sent.Clear();
        LocalView.Received.Clear();
        ReconnectAsClient();
        Tuning.Current.DuelShots = previous;
        Bus.Inject(0, Encode(epoch, invalid));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(previous, Tuning.Current.DuelShots);
        Bus.Inject(0, wire);
        Bus.Inject(0, Encode(epoch, invalid));
        Assert.Equal(live, Assert.Single(LocalView.Received));
        Assert.Equal(shots, Tuning.Current.DuelShots);
        Session.RequestDuel(tooMany);
        Session.RequestDuel(shot);
        Assert.Equal(Encode(epoch, shot), Assert.Single(Bus.Sent).Bytes);
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(Tuning.Defaults, Tuning.Current);
    }
}
