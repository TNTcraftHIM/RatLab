using System;
using System.Linq;
using RatLab.Advanced;
using Steamworks.Data;
using Unity.Netcode;
using UnityEngine;
using Xunit;

namespace RatLab.Tests.Transport;

public class SessionTests : IDisposable
{
    private const int PacketBytes = 180;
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
        Plugin.Mode = Assignment.Choice;
        Plugin.ActionRequests.Clear();
        Lobby.Writable = true;
        Lobby.Data = null;
        LocalView.Received.Clear();
    }

    public void Dispose()
    {
        _net.ShutdownInProgress = true;
        Session.Poll();
    }

    [Fact]
    public void TheHostOnlyAcknowledgesKnownParticipantsWithTheRightVersionAndValidJob()
    {
        Session.Poll();
        uint epoch = Session.Members.Epoch;
        Assert.NotEqual(0u, epoch);
        byte[] valid = Choice(epoch, Job.Fighter);
        Bus.Inject(7, valid[..4]);
        Bus.Inject(7, [.. valid, 0]);
        Bus.Inject(7, Choice(epoch - 1, Job.Fighter));
        Bus.Inject(7, Choice(epoch, Job.Chef));
        Bus.Inject(7, Choice(epoch, Job.None));
        Bus.Inject(7, Encode(epoch, new Frame { Phase = Phase.Match, Job = Job.Chef }));
        Bus.Inject(21, valid);
        Assert.Empty(Plugin.ActionRequests);
        Assert.Empty(Bus.Sent);
        Session.Send(7, default);
        Assert.Empty(Bus.Sent);
        Bus.Inject(7, valid);
        var response = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, response.Id);
        Assert.Equal(PacketBytes, response.Bytes.Length);
        Assert.Equal(Encode(epoch, Session.LobbyFrame(7)), response.Bytes);
        Assert.Equal(Job.Fighter, Session.Members.Choice(7));
        Assert.True(Session.Members.Start(_net.ConnectedClientsIds));
        Bus.Inject(7, Choice(epoch, Job.Scout));
        Assert.Single(Bus.Sent);
        _net.Disconnect(7);
        Assert.Equal(Job.None, Session.Members.Choice(7));
    }

    [Fact]
    public void HostAcknowledgesEachRatRoleButNeverChefOrGhost()
    {
        Session.Poll();
        uint epoch = Session.Members.Epoch;
        foreach (var job in JobDraw.Roles)
        {
            Bus.Inject(7, Choice(epoch, job));
            Assert.Equal(job, Session.Members.Choice(7));
            Assert.Equal(Encode(epoch, Session.LobbyFrame(7)), Bus.Sent.Last().Bytes);
        }
        Bus.Inject(7, Choice(epoch, Job.Chef));
        Bus.Inject(7, Choice(epoch, Job.Ghost));
        Bus.Inject(7, Choice(epoch, (Job)255));
        Assert.Equal(7, Bus.Sent.Count);
        Assert.Equal(Job.Swapper, Session.Members.Choice(7));
    }

    [Fact]
    public void ClientCyclesAllSevenRolesUntilTheHostEnablesBalancedAssignment()
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Lobby.Data = "81";
        Session.Poll();
        Job initial = Session.Preference;
        for (int i = 0; i < JobDraw.Roles.Length; i++)
        {
            Session.Cycle();
            Assert.Equal(Choice(81, Session.Preference), Bus.Sent.Last().Bytes);
        }
        Assert.Equal(initial, Session.Preference);
        Assert.Equal(new byte[] { 1, 2, 3, 6, 7, 8, 9 }, Bus.Sent.Skip(1).Select(packet => packet.Bytes[4]).OrderBy(x => x));
        Bus.Inject(0, Encode(81, new Frame { Phase = Phase.Lobby, Mode = Assignment.Balanced, Job = initial }));
        Session.Cycle();
        Assert.Equal(8, Bus.Sent.Count);
        Assert.Equal(initial, Session.Preference);

        // 均分禁用 F6，仍需按原间隔回复大厅确认。
        Time.unscaledTime++;
        Session.Poll();
        Assert.Equal(9, Bus.Sent.Count);
        Assert.Equal(Choice(81, initial), Bus.Sent.Last().Bytes);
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
    }

    [Fact]
    public void AClientSendsNothingToAnOrdinaryLobbyAndOnlyAcceptsTheServerSnapshot()
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Session.Poll();
        Assert.Empty(Bus.Sent);
        Time.unscaledTime++;
        Lobby.Data = "81";
        Session.Poll();
        var hello = Assert.Single(Bus.Sent);
        Assert.Equal(0ul, hello.Id);
        Assert.Equal(5, hello.Bytes.Length);
        Session.Cycle();
        Assert.Equal(2, Bus.Sent.Count);
        Assert.NotEqual(hello.Bytes[4], Bus.Sent[1].Bytes[4]);

        var frame = new Frame
        {
            Actor = 33,
            Phase = Phase.Match,
            Job = Job.Medium,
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
            BreathCharge = 0.75f,
            StormUntil = 44.1,
            Energy = 0.625f
        };
        byte[] valid = Encode(81, frame);
        Bus.Inject(0, valid);
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Session.Poll();
        Bus.Inject(9, valid);
        Bus.Inject(0, valid[..^1]);
        Bus.Inject(0, valid[..60]);
        Bus.Inject(0, [.. valid, 0]);
        Bus.Inject(0, Encode(82, frame));
        Bus.Inject(0, Encode(81, new Frame { Phase = Phase.Lobby }));
        Bus.Inject(0, Encode(81, new Frame { Phase = (Phase)99 }));
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, valid);
        Assert.Equal(frame, Assert.Single(LocalView.Received));
        Bus.Inject(0, Encode(81, default));
        Assert.Equal(Phase.Off, LocalView.Received.Last().Phase);
    }

    [Fact]
    public void V2PacketsCannotConfirmALobbyOrReplaceAMatchSnapshot()
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Lobby.Data = "81";
        Session.Poll();
        byte[] old = new byte[92];
        BitConverter.GetBytes(81u).CopyTo(old, 0);
        BitConverter.GetBytes((int)Phase.Lobby).CopyTo(old, 20);
        BitConverter.GetBytes((int)Assignment.Balanced).CopyTo(old, 60);
        Bus.Inject(0, old);
        Assert.Empty(LocalView.Received);
        Assert.Equal(Assignment.Choice, Session.Mode);
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Session.Poll();
        var live = new Frame { Phase = Phase.Match, Job = Job.Medium, Energy = 1.5f };
        Bus.Inject(0, Encode(81, live));
        BitConverter.GetBytes((int)Phase.Match).CopyTo(old, 20);
        Bus.Inject(0, old);
        Assert.Equal(live, Assert.Single(LocalView.Received));
    }

    [Fact]
    public void HostAdvertisesBalancedModeWithoutChangingAnyPreference()
    {
        Plugin.Mode = Assignment.Balanced;
        Session.Poll();
        uint epoch = Session.Members.Epoch;
        Job before = Session.Preference;
        Session.Cycle();
        Assert.Equal(before, Session.Preference);
        Bus.Inject(7, Choice(epoch, Job.Trickster));
        var frame = new Frame
        {
            Phase = Phase.Lobby,
            Job = Job.Trickster,
            Confirmed = 2,
            Players = 2,
            Mode = Assignment.Balanced
        };
        Assert.Equal(Encode(epoch, frame), Assert.Single(Bus.Sent).Bytes);
        Plugin.Mode = Assignment.Choice;
        frame.Mode = Assignment.Choice;
        Bus.Inject(7, Choice(epoch, Job.Trickster));
        Assert.Equal(Encode(epoch, frame), Bus.Sent.Last().Bytes);
    }

    [Fact]
    public void OnlyCurrentHostLobbyFramesControlClientSelection()
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Lobby.Data = "81";
        Session.Poll();
        var frame = new Frame { Phase = Phase.Lobby, Mode = Assignment.Balanced, Job = Session.Preference };
        Bus.Inject(9, Encode(81, frame));
        Bus.Inject(0, Encode(80, frame));
        Bus.Inject(0, Encode(81, new Frame { Phase = Phase.Lobby, Mode = (Assignment)99, Job = frame.Job }));
        Assert.Equal(Assignment.Choice, Session.Mode);
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, Encode(81, frame));
        Assert.Equal(Assignment.Balanced, Session.Mode);
        Session.Cycle();
        Assert.Single(Bus.Sent);
        Assert.Equal(frame.Job, Session.Preference);
        frame.Mode = Assignment.Choice;
        Bus.Inject(0, Encode(81, frame));
        Assert.Equal(Assignment.Choice, Session.Mode);
        Session.Cycle();
        Assert.NotEqual(frame.Job, Session.Preference);
        Assert.Equal(Choice(81, Session.Preference), Bus.Sent.Last().Bytes);
    }

    [Fact]
    public void ChangingLobbyEpochDiscardsThePreviousModeAndItsLateAcknowledgment()
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Lobby.Data = "81";
        Session.Poll();
        var old = Encode(81, new Frame { Phase = Phase.Lobby, Mode = Assignment.Balanced, Job = Session.Preference });
        Bus.Inject(0, old);
        Assert.Equal(Assignment.Balanced, Session.Mode);
        Lobby.Data = "82";
        Time.unscaledTime++;
        Session.Poll();
        Assert.Equal(Assignment.Choice, Session.Mode);
        Bus.Inject(0, old);
        Assert.Equal(Assignment.Choice, Session.Mode);
        Assert.Single(LocalView.Received);
        Assert.Equal(Choice(82, Session.Preference), Bus.Sent.Last().Bytes);
    }

    [Theory]
    [InlineData(GameState.InitializingGame)]
    [InlineData(GameState.GameEnd)]
    public void LoadingAndGameEndRefuseBothLocalAndRemoteActions(GameState state)
    {
        Session.Poll();
        uint epoch = Session.Members.Epoch;
        Bus.Inject(7, Choice(epoch, Job.Scout));
        Assert.True(Session.Members.Start(_net.ConnectedClientsIds));
        GameManager.instance.CurrentGameState.Value = state;
        Session.Poll();
        Session.RequestAction();
        Bus.Inject(7, Choice(epoch, Job.None));
        Assert.Empty(Plugin.ActionRequests);
    }

    [Fact]
    public void HostRoutesOnlyConfirmedMatchCommandsUsingTheTransportSender()
    {
        Session.Poll();
        uint epoch = Session.Members.Epoch;
        byte[] action = Choice(epoch, Job.None);
        Bus.Inject(7, action);
        Session.RequestAction();
        Assert.Empty(Plugin.ActionRequests);
        Bus.Inject(7, Choice(epoch, Job.Fighter));
        Assert.True(Session.Members.Start(_net.ConnectedClientsIds));
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Session.Poll();

        foreach (var role in JobDraw.Roles)
            Bus.Inject(7, Choice(epoch, role));
        Bus.Inject(7, Choice(epoch, Job.Chef));
        Bus.Inject(7, Choice(epoch - 1, Job.None));
        Bus.Inject(7, action[..^1]);
        Bus.Inject(7, [.. action, 0]);
        Bus.Inject(7, Encode(epoch, new Frame { Actor = 0, Job = Job.Chef, Phase = Phase.Match }));
        Bus.Inject(9, action);
        _net.ConnectedClients.Add(9, new object());
        Bus.Inject(9, action);
        Assert.Empty(Plugin.ActionRequests);
        Assert.Equal(Job.Fighter, Session.Members.Choice(7));

        Bus.Inject(7, action);
        Assert.Equal(7ul, Assert.Single(Plugin.ActionRequests));
        Session.RequestAction();
        Assert.Equal(new ulong[] { 7, 0 }, Plugin.ActionRequests);
        Assert.Single(Bus.Sent); // 只回复了最初的大厅确认。
        Session.Members.CheckMembership(_net.ConnectedClientsIds);
        Bus.Inject(7, action);
        Assert.Equal(2, Plugin.ActionRequests.Count);
    }

    [Fact]
    public void ClientActionSendsOnlyEpochAndCommandToTheServer()
    {
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Lobby.Data = "81";
        Session.Poll();
        Session.RequestAction();
        Assert.Single(Bus.Sent);
        GameManager.instance.CurrentGameState.Value = GameState.InitializingGame;
        Session.Poll();
        Session.RequestAction();
        Assert.Single(Bus.Sent);
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Session.Poll();
        Session.RequestAction();
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Equal(NetworkManager.ServerClientId, Bus.Sent[1].Id);
        Assert.Equal(Choice(81, Job.None), Bus.Sent[1].Bytes);
        GameManager.instance.CurrentGameState.Value = GameState.GameEnd;
        Session.Poll();
        Session.RequestAction();
        Assert.Equal(2, Bus.Sent.Count);
        Assert.Empty(Plugin.ActionRequests);
    }

    [Fact]
    public void RebindingUnregistersTheOldReceiverAndClearsConfirmations()
    {
        Session.Poll();
        Bus.Inject(7, Choice(Session.Members.Epoch, Job.Scout));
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
    public void ChefPreferenceIsIndependentAndLocksWithTheRoster()
    {
        Session.Poll();
        uint epoch = Session.Members.Epoch;
        Bus.Inject(7, Choice(epoch, (Job)(16 + (int)Job.Fighter)));
        Assert.Equal(ChefStyle.Scarecrow, Session.Members.Chef(7));
        Assert.Equal(Job.Fighter, Session.Members.Choice(7));
        Bus.Inject(7, Choice(epoch, (Job)49));
        Assert.Equal(Job.Fighter, Session.Members.Choice(7));
        Assert.True(Session.Members.Start(_net.ConnectedClientsIds));
        Assert.False(Session.Members.Confirm(epoch, 7, Job.Scout));
        Assert.Equal(ChefStyle.Scarecrow, Session.Members.Chef(7));
    }

    [Theory]
    [InlineData((int)EffectKind.Rat)]
    [InlineData((int)EffectKind.Scarecrow)]
    [InlineData((int)EffectKind.Swapped)]
    [InlineData((int)EffectKind.Swapping)]
    [InlineData((int)EffectKind.NoSwap)]
    public void OnlyCurrentHostCanSpawnAnEffectInGame(int kind)
    {
        FieldEffects.Events.Clear();
        _net.IsHost = false;
        _net.LocalClientId = 7;
        Lobby.Data = "81";
        Session.Poll();
        using var packet = new FastBufferWriter(40, Unity.Collections.Allocator.Temp);
        packet.WriteValueSafe(81u);
        var shot = new Cast { Kind = (EffectKind)kind, Actor = 9, X = .3f, Yaw = 25, Start = 34.1 };
        packet.WriteValueSafe(in shot);
        var data = packet.Data;
        Bus.Inject(0, data);
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Session.Poll();
        Bus.Inject(9, data);
        Bus.Inject(0, data[..^1]);
        Bus.Inject(0, new byte[40]);
        var bad = (byte[])data.Clone();
        bad[4] = 55;
        Bus.Inject(0, bad);
        Assert.Empty(FieldEffects.Events);
        Bus.Inject(0, data);
        Assert.Equal(shot, Assert.Single(FieldEffects.Events));
    }

    private static byte[] Choice(uint epoch, Job role) => BitConverter.GetBytes(epoch).Append((byte)role).ToArray();

    private static byte[] Encode(uint epoch, Frame frame)
    {
        using var packet = new FastBufferWriter(PacketBytes, Unity.Collections.Allocator.Temp);
        packet.WriteValueSafe(epoch);
        packet.WriteValueSafe(in frame);
        return packet.Data;
    }
}
