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
        Bus.Inject(21, valid);
        Assert.Empty(Bus.Sent);
        Session.Send(7, default);
        Assert.Empty(Bus.Sent);
        Bus.Inject(7, valid);
        var response = Assert.Single(Bus.Sent);
        Assert.Equal(7ul, response.Id);
        Assert.Equal(60, response.Bytes.Length);
        Assert.Equal(Job.Fighter, Session.Members.Choice(7));
        Assert.True(Session.Members.Start(_net.ConnectedClientsIds));
        Bus.Inject(7, Choice(epoch, Job.Scout));
        Assert.Single(Bus.Sent);
        _net.Disconnect(7);
        Assert.Equal(Job.None, Session.Members.Choice(7));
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

        var frame = new Frame { Actor = 33, Phase = Phase.Match, Job = Job.Scout, Charges = 2 };
        byte[] valid = Encode(81, frame);
        Bus.Inject(0, valid);
        GameManager.instance.CurrentGameState.Value = GameState.InGame;
        Session.Poll();
        Bus.Inject(9, valid);
        Bus.Inject(0, valid[..^1]);
        Bus.Inject(0, Encode(82, frame));
        Assert.Empty(LocalView.Received);
        Bus.Inject(0, valid);
        Assert.Equal(frame, Assert.Single(LocalView.Received));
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

    private static byte[] Choice(uint epoch, Job role) => BitConverter.GetBytes(epoch).Append((byte)role).ToArray();

    private static byte[] Encode(uint epoch, Frame frame)
    {
        using var packet = new FastBufferWriter(60, Unity.Collections.Allocator.Temp);
        packet.WriteValueSafe(epoch);
        packet.WriteValueSafe(in frame);
        return packet.Data;
    }
}
