using System;
using System.Runtime.CompilerServices;
using RatLab.Advanced;
using Unity.Netcode;
using Xunit;

namespace RatLab.Tests.Transport;

public partial class SessionTests
{
    [Theory]
    [InlineData(0, 1)]  // 枪手最后一发命中。
    [InlineData(33, 6)] // 鼠看到第一发命中，枪里仍有五发。
    [InlineData(77, 3)] // 餐厅里的旁观者也收到两人仍在场的状态。
    public void HitSnapshotsKeepThePairAndReturnDeadlineUntilTheWin(ulong actor, byte rounds)
    {
        uint epoch = StartHostRound();
        var viewer = actor == Arena.Chef
            ? Match with { Actor = actor, Job = Job.Chef, Style = ChefStyle.Gunslinger }
            : Match with { Actor = actor };
        // 到点前 0.05 秒打中，留场截止时间应能越过原来的判负时刻。
        var active = Arena with { Ammo = rounds };
        double hitAt = active.Until - .05;
        var hit = active with { Phase = DuelPhase.Hit, Ammo = (byte)(rounds - 1), Until = hitAt + DuelState.HitSeconds };
        var won = hit with { Phase = DuelPhase.Won, Until = hit.Until + DuelState.ResultSeconds };
        Frame[] frames = [viewer with { Duel = active }, viewer with { Duel = hit }, viewer with { Duel = won }, viewer];
        foreach (var frame in frames)
        {
            Session.Send(0, frame);
            Session.Send(7, frame);
        }
        Assert.Equal(frames, LocalView.Received);
        Assert.Equal(frames.Length, Bus.Sent.Count);
        Assert.Equal(66, Unsafe.SizeOf<DuelState>());
        byte[] wire = Bus.Sent[1].Bytes;
        Assert.Equal(FrameBytes, wire.Length);
        Assert.Equal(5, wire[InDuel(nameof(DuelState.Phase))]);
        Assert.Equal(rounds - 1, wire[InDuel(nameof(DuelState.Ammo))]);
        Assert.Equal(hitAt + .3, BitConverter.ToDouble(wire, InDuel(nameof(DuelState.Until))));
        Assert.Equal(hit.Until + 1.25, BitConverter.ToDouble(Bus.Sent[2].Bytes, InDuel(nameof(DuelState.Until))));
        LocalView.Received.Clear();
        ReconnectAsClient();
        foreach (var sent in Bus.Sent)
            Bus.Inject(0, sent.Bytes);
        Assert.Equal(epoch, Session.Epoch);
        Assert.Equal(frames, LocalView.Received);
        Assert.Empty(FieldEffects.Events);
    }

    [Fact]
    public void TheLaserWarningOnlyReachesTheSelectedRecipientWithoutSendingALocation()
    {
        uint epoch = StartHostRound();
        _net.ConnectedClients.Add(9, new object());
        double now = _net.ServerTime.Time;
        var warning = new Cast { Kind = EffectKind.DuelWarning, Actor = DoorActor, Start = now + BeamRules.Seconds };
        Cast[] invalid =
        [
            warning with { Start = 0 }, warning with { Start = -1 }, warning with { Start = double.NaN },
            warning with { Start = double.PositiveInfinity }, warning with { X = 1 }, warning with { Y = -.1f },
            warning with { Z = float.NaN }, warning with { Yaw = 1 }
        ];
        Session.Emit(warning);
        Session.Emit(warning, 99);
        Bus.Inject(7, Encode(epoch, warning));
        foreach (var cast in invalid)
        {
            Session.Emit(cast, 0);
            Session.Emit(cast, 7);
        }
        Assert.Empty(Bus.Sent);
        Assert.Empty(FieldEffects.Events);

        // 本机目标不绕网络，身体编号 0 也有效。
        var local = warning with { Actor = 0 };
        Session.Emit(local, NetworkManager.ServerClientId);
        Assert.Equal(local, Assert.Single(FieldEffects.Events));
        Assert.Empty(Bus.Sent);
        FieldEffects.Events.Clear();
        Session.Emit(warning, 7);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, sent.Id);
        Assert.Equal(TestProtocol.Channel, sent.Channel);
        Assert.Equal(NetworkDelivery.ReliableSequenced, sent.Delivery);
        byte[] expected =
        [
            .. BitConverter.GetBytes(epoch), 4, .. BitConverter.GetBytes(31), .. BitConverter.GetBytes(DoorActor),
            .. BitConverter.GetBytes(now + .25), .. new byte[16]
        ];
        Assert.Equal(41, sent.Bytes.Length);
        Assert.Equal(expected, sent.Bytes);
        Assert.Empty(FieldEffects.Events);
        ReconnectAsClient();
        Bus.Sent.Clear();
        Bus.Inject(0, sent.Bytes);
        Assert.Equal(0u, Session.Epoch);
        Bus.Inject(0, Encode(epoch, Match with { Actor = DoorActor }));
        Session.Emit(warning, 9);
        Bus.Inject(9, sent.Bytes);
        Bus.Inject(0, sent.Bytes, PreviousChannel);
        Bus.Inject(0, Encode(epoch ^ 1, warning));
        foreach (var cast in invalid)
            Bus.Inject(0, Encode(epoch, cast));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, sent.Bytes);
        ChangeState(GameState.GameEnd);
        Bus.Inject(0, sent.Bytes);
        Assert.Equal(warning, Assert.Single(FieldEffects.Events));
        Assert.Empty(Bus.Sent);
    }
}
