using System;
using RatLab.Advanced;
using Steamworks.Data;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport;

public class SessionTests : IDisposable
{
    private readonly NetworkManager _net = new() { IsHost = true };
    private CustomMessagingManager Bus => _net.CustomMessagingManager;

    public SessionTests()
    {
        Time.unscaledTime = 0;
        GameManager.instance = new GameManager();
        SteamNetworkManager.instance = new SteamNetworkManager { CurrentLobby = new Lobby() };
        NetworkManager.Singleton = _net;
        _net.ConnectedClients.Add(0, new object());
        _net.ConnectedClients.Add(7, new object());
        Plugin.Requested = true;
        Plugin.ActionRequests.Clear();
        Plugin.DecoyRequests.Clear();
        Lobby.Writable = true;
        Lobby.Data = null;
        LocalView.Received.Clear();
        FieldEffects.Events.Clear();
    }

    public void Dispose()
    {
        _net.ShutdownInProgress = true;
        Session.Poll();
    }

    [Fact]
    public void HostOnlyAcceptsTheCurrentEpochAloneFromAConnectedPlayer()
    {
        Session.Poll();
        uint epoch = Session.Members.Epoch;
        Assert.NotEqual(0u, epoch);
        Assert.Equal(epoch.ToString(), Lobby.Data);
        Assert.True(Session.Members.Contains(0));
        byte[] hello = BitConverter.GetBytes(epoch);
        Bus.Inject(7, hello[..^1]);
        Bus.Inject(7, BitConverter.GetBytes(epoch - 1));
        Bus.Inject(7, Encode(epoch, new Frame { Phase = Phase.Match, Job = Job.Chef }));
        Bus.Inject(21, hello);
        // 大厅拒收带任意操作码或旧版职业、流派编码的五字节包。
        for (int code = 0; code <= byte.MaxValue; code++)
            Bus.Inject(7, Command(epoch, (byte)code));
        Session.RequestAction();
        Session.Send(7, default);
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Bus.Sent);
        Assert.False(Session.Members.Contains(7));
        Assert.False(Session.Members.Contains(21));

        Bus.Inject(7, hello);
        var response = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, response.Id);
        Assert.Equal(181, response.Bytes.Length);
        var expected = new Frame { Phase = Phase.Lobby, Confirmed = 2, Players = 2 };
        Assert.Equal(Encode(epoch, expected), response.Bytes);
        Assert.True(Session.Members.Start(_net.ConnectedClientsIds));
        Bus.Inject(7, hello);
        Assert.Single(Bus.Sent);
        _net.Disconnect(7);
        Assert.False(Session.Members.Contains(7));
    }

    [Fact]
    public void RepeatedConfirmationsRefreshCountsWithoutAssigningJobs()
    {
        _net.ConnectedClients.Add(9, new object());
        Session.Poll();
        uint epoch = Session.Members.Epoch;
        byte[] hello = BitConverter.GetBytes(epoch);
        Bus.Inject(7, hello);
        var expected = new Frame { Phase = Phase.Lobby, Confirmed = 2, Players = 3 };
        Assert.Equal(Encode(epoch, expected), Assert.Single(Bus.Sent).Bytes);
        Bus.Inject(9, hello);
        Bus.Inject(7, hello);
        expected.Confirmed = 3;
        Assert.Equal(3, Bus.Sent.Count);
        Assert.Equal(7ul, Bus.Sent[2].Id);
        Assert.Equal(Encode(epoch, expected), Bus.Sent[2].Bytes);
        _net.Disconnect(9);
        Assert.Equal(new Frame { Phase = Phase.Lobby, Confirmed = 2, Players = 2 }, Session.LobbyFrame());
    }

    [Fact]
    public void TheHostDoesNotAdvertiseOutsideOptedInVersus()
    {
        Plugin.Requested = false;
        Session.Poll();
        Assert.False(Session.Offered);
        Plugin.Requested = true;
        GameManager.instance.GameModeVar.Value = GameMode.Coop;
        Session.Poll();
        Assert.False(Session.Offered);
        GameManager.instance.GameModeVar.Value = GameMode.Versus;
        Lobby.Writable = false;
        Session.Poll();
        Assert.False(Session.Offered);
        Lobby.Writable = true;
        Time.unscaledTime++;
        Session.Poll();
        Assert.True(Session.Offered);
        GameManager.instance.InTestModeVar.Value = true;
        Session.Poll();
        Assert.Null(Lobby.Data);
        Assert.False(Session.Offered);
        Assert.False(Session.Members.Contains(0));
    }

    [Fact]
    public void ClientConfirmsOnlyAdvertisedVersusLobbiesOncePerSecond()
    {
        JoinLobby(null);
        Assert.Empty(Bus.Sent);
        Lobby.Data = "81";
        GameManager.instance.GameModeVar.Value = GameMode.Coop;
        Time.unscaledTime++;
        Session.Poll();
        GameManager.instance.GameModeVar.Value = GameMode.Versus;
        GameManager.instance.InTestModeVar.Value = true;
        Time.unscaledTime++;
        Session.Poll();
        Assert.Empty(Bus.Sent);

        GameManager.instance.InTestModeVar.Value = false;
        Time.unscaledTime++;
        Session.Poll();
        Time.unscaledTime = 3.99f;
        Session.Poll();
        Assert.Single(Bus.Sent);
        Time.unscaledTime = 4f;
        Session.Poll();
        Assert.Equal(2, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet =>
        {
            Assert.Equal(NetworkManager.ServerClientId, packet.Id);
            Assert.Equal(BitConverter.GetBytes(81u), packet.Bytes);
        });
    }

    [Fact]
    public void OnlyTheCurrentHostCanUpdateLobbyCountsAfterAnEpochChange()
    {
        JoinLobby();
        var frame = new Frame { Phase = Phase.Lobby, Confirmed = 2, Players = 3 };
        byte[] old = Encode(81, frame);
        Bus.Inject(9, old);
        Bus.Inject(0, Encode(80, frame));
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, old);
        Assert.Equal(frame, Assert.Single(LocalView.Received));

        Lobby.Data = "82";
        Time.unscaledTime++;
        Session.Poll();
        Assert.Equal(BitConverter.GetBytes(82u), Bus.Sent[^1].Bytes);
        Bus.Inject(0, old);
        Assert.Single(LocalView.Received);
        frame.Confirmed++;
        Bus.Inject(0, Encode(82, frame));
        Assert.Equal(frame, LocalView.Received[^1]);
    }

    [Fact]
    public void ClientAcceptsOnlyValidServerSnapshotsDuringTheMatch()
    {
        JoinLobby();
        var frame = new Frame
        {
            Actor = 33,
            Phase = Phase.Match,
            Job = Job.Magician,
            EscapeLock = 2.5f,
            Cooldown = 35f,
            Cue = Cue.Detected,
            Sequence = 2,
            X = -4.5f,
            Y = .2f,
            Z = 6f,
            CueUntil = 41.25,
            HiddenActor = 63,
            HiddenUntil = 43.75,
            BreathWait = 12.5f,
            BreathCharge = .75f,
            Energy = .625f,
            MoveWait = 7.5f,
            Ovens = OvenProgress.Storage,
            Tuning = Tuning.Defaults
        };
        byte[] valid = Encode(81, frame);
        Bus.Inject(0, valid);
        ChangeState(GameState.InGame);
        Bus.Inject(9, valid);
        Bus.Inject(0, valid[..^1]);
        Bus.Inject(0, valid[..60]);
        Bus.Inject(0, [.. valid, 0]);
        Bus.Inject(0, Encode(82, frame));
        Bus.Inject(0, Encode(81, frame with { Phase = Phase.Lobby }));
        Bus.Inject(0, Encode(81, frame with { Phase = (Phase)99 }));
        Bus.Inject(0, Encode(81, frame with { Style = (ChefStyle)99 }));
        Bus.Inject(0, Encode(81, frame with { Layout = 7 }));
        Bus.Inject(0, Encode(81, frame with { Ovens = (OvenProgress)(-1) }));
        Bus.Inject(0, Encode(81, frame with { Ovens = (OvenProgress)5 }));
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, valid);
        Assert.Equal(frame, Assert.Single(LocalView.Received));
        Bus.Inject(0, Encode(81, default(Frame)));
        Assert.Equal(Phase.Off, LocalView.Received[^1].Phase);
    }

    [Fact]
    public void ConfirmedMemberReceivesTheHostsCustomMatchSettings()
    {
        uint epoch = StartHostRound(GameState.InGame);
        Bus.Sent.Clear();
        var tuning = Tuning.Defaults with
        {
            TricksterCd = 35,
            FighterCd = 50,
            EscapePresses = 8,
            GlideDescentTenths = 12,
            Scout = 5,
            SpiritRecharge = 6,
            SwapCost = 20,
            ChefCd = 35,
            EchoTenths = 30,
            CageCd = 75
        };
        var frame = new Frame { Phase = Phase.Match, Job = Job.Fighter, Actor = 107, Tuning = tuning };
        Session.Send(0, frame with { Actor = 100, Job = Job.Chef });
        Assert.Equal(tuning, Assert.Single(LocalView.Received).Tuning);
        LocalView.Received.Clear();
        Session.Send(9, frame);
        Session.Send(7, frame);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, sent.Id);
        Assert.Equal(181, sent.Bytes.Length);
        Assert.Equal(epoch, BitConverter.ToUInt32(sent.Bytes));
        Assert.Equal(tuning.TricksterCd, sent.Bytes[152]);
        Assert.Equal(tuning.CageCd, sent.Bytes[^1]);

        // 切到新接收端，直接重放房主实际发出的包，避免测试自己编码掩盖发送错误。
        _net.ShutdownInProgress = true;
        Session.Poll();
        _net.ShutdownInProgress = false;
        GameManager.instance.CurrentGameState.Value = GameState.InLobby;
        JoinLobby(epoch.ToString());
        ChangeState(GameState.InGame);
        Bus.Inject(NetworkManager.ServerClientId, sent.Bytes);
        var received = Assert.Single(LocalView.Received);
        Assert.NotEqual(Tuning.Defaults, received.Tuning);
        Assert.Equal(frame, received);
    }

    [Theory]
    [InlineData(92)]
    [InlineData(152)]
    [InlineData(172)]
    [InlineData(176)]
    [InlineData(180)]
    [InlineData(184)]
    public void OldFrameLengthsCannotConfirmALobbyOrReplaceAMatchSnapshot(int length)
    {
        JoinLobby();
        var old = new byte[length];
        BitConverter.GetBytes(81u).CopyTo(old, 0);
        BitConverter.GetBytes((int)Phase.Lobby).CopyTo(old, 20);
        Bus.Inject(0, old);
        Assert.Empty(LocalView.Received);
        ChangeState(GameState.InGame);
        var live = new Frame { Phase = Phase.Match, Job = Job.Medium, Energy = 1.5f, Tuning = Tuning.Defaults };
        Bus.Inject(0, Encode(81, live));
        BitConverter.GetBytes((int)Phase.Match).CopyTo(old, 20);
        Bus.Inject(0, old);
        Assert.Equal(live, Assert.Single(LocalView.Received));
    }

    [Theory]
    [InlineData(GameState.InitializingGame)]
    [InlineData(GameState.GameEnd)]
    public void LoadingAndGameEndRefuseBothLocalAndRemoteActions(GameState state)
    {
        uint epoch = StartHostRound(state);
        Session.RequestAction();
        Session.RequestAction(true);
        Bus.Inject(7, Command(epoch, 0));
        Bus.Inject(7, Command(epoch, 64));
        Assert.Empty(Plugin.ActionRequests);
    }

    [Fact]
    public void HostRoutesOnlyConfirmedMatchCommandsUsingTheTransportSender()
    {
        uint epoch = StartHostRound(GameState.InGame);
        byte[] action = Command(epoch, 0);
        for (int code = 0; code <= byte.MaxValue; code++)
            if (code is not (0 or 64))
                Bus.Inject(7, Command(epoch, (byte)code));
        Bus.Inject(7, Command(epoch - 1, 0));
        Bus.Inject(7, action[..^1]);
        Bus.Inject(7, [.. action, 0]);
        Bus.Inject(7, Encode(epoch, new Frame { Actor = 0, Job = Job.Chef, Phase = Phase.Match }));
        Bus.Inject(9, action);
        Assert.Empty(Plugin.ActionRequests);

        Bus.Inject(7, action);
        Bus.Inject(7, Command(epoch, 64));
        Session.RequestAction();
        Session.RequestAction(true);
        Assert.Equal(new[] { (7ul, false), (7ul, true), (0ul, false), (0ul, true) }, Plugin.ActionRequests);
        Assert.Single(Bus.Sent);

        _net.ConnectedClients.Add(9, new object());
        Bus.Inject(9, BitConverter.GetBytes(epoch));
        Bus.Inject(9, action);
        Assert.False(Session.Members.Contains(9));
        Session.Members.CheckMembership(_net.ConnectedClientsIds);
        Assert.False(Session.Members.Running);
        Bus.Inject(7, action);
        Assert.Equal(4, Plugin.ActionRequests.Count);
    }

    [Fact]
    public void DecoyRequestCarriesOnlyTheCurrentEpochAndCameraYaw()
    {
        JoinLobby();
        Bus.Sent.Clear();
        Session.RequestDecoy(80);
        ChangeState(GameState.InGame);
        Session.RequestDecoy(float.NaN);
        Session.RequestDecoy(-1);
        Session.RequestDecoy(360);
        Session.RequestDecoy(270.125f);
        ChangeState(GameState.GameEnd);
        Session.RequestDecoy(0);
        var sent = Assert.Single(Bus.Sent);
        Assert.Equal(NetworkManager.ServerClientId, sent.Id);
        Assert.Equal(Direction(81, 270.125f), sent.Bytes);
    }

    [Fact]
    public void HostRoutesOnlyValidCameraYawFromTheConfirmedRemoteSender()
    {
        Session.Poll();
        Bus.Inject(7, Direction(Session.Members.Epoch, 90));
        Assert.False(Session.Members.Contains(7));
        uint epoch = StartHostRound(GameState.InGame);
        var valid = Direction(epoch, 359.99f);
        Bus.Inject(0, valid);
        Bus.Inject(9, valid);
        Bus.Inject(7, valid[..^1]);
        Bus.Inject(7, [.. valid, 0]);
        Bus.Inject(7, Direction(epoch - 1, 0));
        foreach (float yaw in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity, -0.01f, 360f })
            Bus.Inject(7, Direction(epoch, yaw));
        Assert.Empty(Plugin.DecoyRequests);
        Bus.Inject(7, Direction(epoch, 0));
        Bus.Inject(7, valid);
        ChangeState(GameState.GameEnd);
        Bus.Inject(7, valid);
        ChangeState(GameState.InGame);
        _net.Disconnect(7);
        Bus.Inject(7, valid);
        Assert.Equal(new[] { (7ul, 0f), (7ul, 359.99f) }, Plugin.DecoyRequests);
        Assert.Empty(Plugin.ActionRequests);
    }

    private static byte[] Direction(uint epoch, float yaw) => [.. BitConverter.GetBytes(epoch), .. BitConverter.GetBytes(yaw)];

    [Fact]
    public void ClientActionsSendOnlyEpochAndCommandToTheServerDuringPlay()
    {
        JoinLobby();
        Session.RequestAction();
        Assert.Single(Bus.Sent);
        ChangeState(GameState.InitializingGame);
        Session.RequestAction();
        Assert.Single(Bus.Sent);
        ChangeState(GameState.InGame);
        Session.RequestAction();
        Session.RequestAction(true);
        ChangeState(GameState.GameEnd);
        Session.RequestAction();
        Assert.Equal(3, Bus.Sent.Count);
        Assert.All(Bus.Sent, packet => Assert.Equal(NetworkManager.ServerClientId, packet.Id));
        Assert.Equal(BitConverter.GetBytes(81u), Bus.Sent[0].Bytes);
        Assert.Equal(Command(81, 0), Bus.Sent[1].Bytes);
        Assert.Equal(Command(81, 64), Bus.Sent[2].Bytes);
        Assert.Empty(Plugin.ActionRequests);
    }

    [Fact]
    public void RebindingUnregistersTheOldReceiverAndClearsConfirmations()
    {
        Session.Poll();
        Bus.Inject(7, BitConverter.GetBytes(Session.Members.Epoch));
        Assert.True(Session.Members.Ready(_net.ConnectedClientsIds));
        var original = Bus;
        _net.ShutdownInProgress = true;
        Session.Poll();
        Assert.Null(original.Handler);
        Assert.Equal(0u, Session.Members.Epoch);
        _net.ShutdownInProgress = false;
        Session.Poll();
        Assert.NotNull(Bus.Handler);
        Assert.False(Session.Members.Ready(_net.ConnectedClientsIds));
    }

    [Fact]
    public void HostSendsPrivateEffectsOnlyToTheConfirmedRecipient()
    {
        uint epoch = StartHostRound(GameState.InGame);
        Bus.Sent.Clear();
        var shot = new Cast { Kind = EffectKind.Swapped, Actor = 9 };
        Session.Emit(shot, 7);
        var packet = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, packet.Id);
        Assert.Equal(Encode(epoch, shot), packet.Bytes);
        Assert.Empty(FieldEffects.Events);
        Session.Emit(shot, 0);
        Assert.Equal(shot, Assert.Single(FieldEffects.Events));
        _net.ConnectedClients.Add(9, new object());
        Session.Emit(shot, 9);
        Assert.Single(Bus.Sent);
    }

    [Theory]
    [InlineData((int)EffectKind.Rat)]
    [InlineData((int)EffectKind.Scarecrow)]
    [InlineData((int)EffectKind.Swapped)]
    [InlineData((int)EffectKind.Swapping)]
    [InlineData((int)EffectKind.NoSwap)]
    [InlineData((int)EffectKind.ThunderDrop)]
    [InlineData((int)EffectKind.Breath)]
    [InlineData((int)EffectKind.Echo)]
    public void OnlyCurrentHostCanSpawnAnEffectInGame(int kind)
    {
        JoinLobby();
        var shot = new Cast { Kind = (EffectKind)kind, Actor = 9, X = .3f, Yaw = 25, Start = 34.1 };
        byte[] data = Encode(81, shot);
        Assert.Equal(40, data.Length);
        Bus.Inject(0, data);
        ChangeState(GameState.InGame);
        Bus.Inject(9, data);
        Bus.Inject(0, data[..^1]);
        Bus.Inject(0, Encode(80, shot));
        Bus.Inject(0, Encode(81, shot with { Kind = 0 }));
        Bus.Inject(0, Encode(81, shot with { Kind = (EffectKind)9 }));
        Bus.Inject(0, Encode(81, shot with { Kind = (EffectKind)55 }));
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, data);
        Assert.Equal(shot, Assert.Single(FieldEffects.Events));
    }

    private void JoinLobby(string epoch = "81")
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Lobby.Data = epoch;
        Session.Poll();
    }

    private uint StartHostRound(GameState state)
    {
        Session.Poll();
        uint epoch = Session.Members.Epoch;
        Bus.Inject(7, BitConverter.GetBytes(epoch));
        Assert.True(Session.Members.Start(_net.ConnectedClientsIds));
        ChangeState(state);
        return epoch;
    }

    private static void ChangeState(GameState state)
    {
        GameManager.instance.CurrentGameState.Value = state;
        Session.Poll();
    }

    private static byte[] Command(uint epoch, byte command) => [.. BitConverter.GetBytes(epoch), command];

    private static byte[] Encode<T>(uint epoch, T value) where T : unmanaged, INetworkSerializeByMemcpy
    {
        using var packet = new FastBufferWriter(sizeof(uint) + FastBufferWriter.GetWriteSize<T>(), Unity.Collections.Allocator.Temp);
        packet.WriteValueSafe(epoch);
        packet.WriteValueSafe(in value);
        return packet.Data;
    }
}
