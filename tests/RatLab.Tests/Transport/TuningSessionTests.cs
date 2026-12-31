using System;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    // 按设置名找到它在开局数值里的那个字节，依协议独立列出两个闭区间端点。
    [Theory]
    [InlineData(nameof(Tuning.TricksterCd), 5, 120)]
    [InlineData(nameof(Tuning.SixDecoyBoostSeconds), 1, 10)]
    [InlineData(nameof(Tuning.Acceleration), 5, 100)]
    [InlineData(nameof(Tuning.SixDecoyTenths), 5, 100)]
    [InlineData(nameof(Tuning.FighterCd), 5, 120)]
    [InlineData(nameof(Tuning.Stamina), 1, 15)]
    [InlineData(nameof(Tuning.FighterTugs), 2, 30)]
    [InlineData(nameof(Tuning.FighterStunTenths), 5, 20)]
    [InlineData(nameof(Tuning.GlideCost), 5, 100)]
    [InlineData(nameof(Tuning.GlideDescentTenths), 3, 30)]
    [InlineData(nameof(Tuning.Scout), 2, 15)]
    [InlineData(nameof(Tuning.ScoutRest), 0, 60)]
    [InlineData(nameof(Tuning.ScoutRecharge), 1, 20)]
    [InlineData(nameof(Tuning.Spirit), 4, 30)]
    [InlineData(nameof(Tuning.SpiritRest), 0, 60)]
    [InlineData(nameof(Tuning.SpiritRecharge), 1, 20)]
    [InlineData(nameof(Tuning.ThunderCd), 10, 180)]
    [InlineData(nameof(Tuning.SwapCd), 5, 120)]
    [InlineData(nameof(Tuning.SwapCost), 0, 60)]
    [InlineData(nameof(Tuning.ChefCd), 5, 120)]
    [InlineData(nameof(Tuning.ChefMidCd), 5, 120)]
    [InlineData(nameof(Tuning.ChefLargeCd), 5, 120)]
    [InlineData(nameof(Tuning.Scarecrow), 1, 20)]
    [InlineData(nameof(Tuning.WarningTenths), 3, 30)]
    [InlineData(nameof(Tuning.EchoTenths), 5, 100)]
    [InlineData(nameof(Tuning.BreathSeconds), 1, 15)]
    [InlineData(nameof(Tuning.BreathCd), 5, 120)]
    [InlineData(nameof(Tuning.CageCd), 5, 180)]
    [InlineData(nameof(Tuning.RecallWindupTenths), 3, 30)]
    [InlineData(nameof(Tuning.WallCost), 10, 60)]
    [InlineData(nameof(Tuning.RotationSeconds), 10, 90)]
    [InlineData(nameof(Tuning.GlideSpeed), 0, 100)]
    [InlineData(nameof(Tuning.GlideSprint), 0, 100)]
    [InlineData(nameof(Tuning.PuppetCost), 1, 30)]
    [InlineData(nameof(Tuning.PuppetDrainTenths), 1, 50)]
    [InlineData(nameof(Tuning.PuppetCd), 5, 120)]
    [InlineData(nameof(Tuning.HuntSeconds), 2, 20)]
    [InlineData(nameof(Tuning.HuntSpeed), 5, 60)]
    [InlineData(nameof(Tuning.HuntPressure), 0, 20)]
    [InlineData(nameof(Tuning.CloakCd), 0, 90)]
    [InlineData(nameof(Tuning.CloakEnterTenths), 4, 40)]
    [InlineData(nameof(Tuning.CloakExitTenths), 6, 50)]
    [InlineData(nameof(Tuning.CloakSlow), 0, 95)]
    [InlineData(nameof(Tuning.CloakSpeed), 0, 100)]
    [InlineData(nameof(Tuning.DuelSeconds), 5, 30)]
    [InlineData(nameof(Tuning.DuelShots), 1, 6)]
    [InlineData(nameof(Tuning.DuelStunTenths), 5, 100)]
    [InlineData(nameof(Tuning.ExileSeconds), 25, 60)]
    [InlineData(nameof(Tuning.ExileMissCost), 0, 33)]
    [InlineData(nameof(Tuning.WispOpacity), 0, 60)]
    [InlineData(nameof(Tuning.MoleSwapTenths), 10, 100)]
    [InlineData(nameof(Tuning.MoleFood), 1, 50)]
    [InlineData(nameof(Tuning.MoleBoost), 0, 80)]
    [InlineData(nameof(Tuning.ListenScanTenths), 5, 40)]
    [InlineData(nameof(Tuning.ListenFollow), 1, 15)]
    [InlineData(nameof(Tuning.ListenCastTenths), 2, 20)]
    [InlineData(nameof(Tuning.ListenRootTenths), 1, 30)]
    [InlineData(nameof(Tuning.ListenExtraCd), 0, 30)]
    [InlineData(nameof(Tuning.HuntIntervalTenths), 10, 50)]
    [InlineData(nameof(Tuning.HuntMarkerTenths), 5, 30)]
    [InlineData(nameof(Tuning.PatrolSpeedTenths), 5, 30)]
    [InlineData(nameof(Tuning.PatrolChaseTenths), 10, 50)]
    [InlineData(nameof(Tuning.GunRecallCd), 30, 180)]
    [InlineData(nameof(Tuning.TarotCooldown), 10, 120)]
    [InlineData(nameof(Tuning.GambleRange), 2, 12)]
    [InlineData(nameof(Tuning.GambleSeconds), 2, 10)]
    [InlineData(nameof(Tuning.GambleCooldown), 15, 120)]
    [InlineData(nameof(Tuning.ExileRingTenths), 10, 40)]
    [InlineData(nameof(Tuning.ExileStayTenths), 0, 10)]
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
            bool allowed = raw >= min && raw <= max && (field != nameof(Tuning.FighterTugs) || raw % 2 == 0) &&
                (field is not (nameof(Tuning.ExileRingTenths) or nameof(Tuning.FighterStunTenths)) || raw % 5 == 0);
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
        var tuning = role == (int)Job.Scout
            ? Tuning.Defaults with { ScoutRest = delay }
            : Tuning.Defaults with { SpiritRest = delay };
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
    public void DuelFramesAndShotsUseThisMatchsOwnLimit(byte previous, byte shots)
    {
        uint epoch = StartHostRound();
        var live = Match with
        {
            Actor = Arena.Chef,
            Job = Job.Chef,
            Style = ChefStyle.Gunslinger,
            Duel = Arena with { Ammo = shots }
        };
        byte excess = (byte)(shots + 1);
        var invalid = live with { Duel = Arena with { Ammo = excess } };
        var shot = Aim with { Target = Arena.Gun, Shot = shots, Until = Arena.Until };
        var tooMany = shot with { Shot = excess };
        var skills = Tuning.Defaults with { DuelShots = shots };
        Tuning.Current = skills;
        Session.Send(7, invalid);
        Session.Send(0, invalid);
        Session.Send(7, live);
        Session.Send(0, live);
        byte[] wire = Assert.Single(Bus.Sent).Bytes;
        Assert.Equal(live, Assert.Single(LocalView.Received));
        Assert.Equal(shots, wire[InDuel(nameof(DuelState.Ammo))]);
        Session.RequestDuel(ChefStyle.Gunslinger, tooMany);
        Bus.Inject(7, Encode(epoch, tooMany));
        Session.RequestDuel(ChefStyle.Gunslinger, shot);
        Bus.Inject(7, Encode(epoch, shot));
        Assert.Equal(new[] { (0ul, shot), (7ul, shot) }, Plugin.DuelRequests);

        Bus.Sent.Clear();
        LocalView.Received.Clear();
        ReconnectAsClient();
        Tuning.Current.DuelShots = previous;
        Bus.Inject(0, Encode(epoch, skills));
        Bus.Inject(0, Encode(epoch, invalid));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(previous, Tuning.Current.DuelShots);
        Bus.Inject(0, wire);
        Bus.Inject(0, Encode(epoch, invalid));
        Assert.Equal(live, Assert.Single(LocalView.Received));
        Assert.Equal(shots, Tuning.Current.DuelShots);
        Session.RequestDuel(ChefStyle.Gunslinger, tooMany);
        Session.RequestDuel(ChefStyle.Gunslinger, shot);
        Assert.Equal(Encode(epoch, shot), Assert.Single(Bus.Sent).Bytes);
        Bus.Inject(0, Encode(epoch, default(Frame)));
        Assert.Equal(0u, Session.Epoch);
        Assert.Equal(Tuning.Defaults, Tuning.Current);
    }
}
