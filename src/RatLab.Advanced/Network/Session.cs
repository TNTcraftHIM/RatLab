using System;
using Steamworks.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>只通过大厅标识相同的玩家确认进阶玩法。角色状态由房主单发。</summary>
internal static class Session
{
    internal const string Channel = "ratlab.advanced.v1";
    private static readonly int FrameBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Frame>();
    private static NetworkManager _network;
    private static CustomMessagingManager _messages;
    private static float _nextCheck;

    public static Roster Members { get; } = new();
    public static bool InLobby { get; private set; }
    public static Job Preference { get; private set; } = Job.Scout;
    public static bool Offered => InLobby && Members.Epoch != 0;

    public static void Cycle()
    {
        if (!Offered)
            return;
        Preference = Preference == Job.Fighter ? Job.Scout : Preference + 1;
        _nextCheck = 0;
        if (_network.IsHost)
            Members.Confirm(Members.Epoch, _network.LocalClientId, Preference);
        else
            SendChoice();
    }

    public static void Poll()
    {
        var net = NetworkManager.Singleton;
        var current = net && net.IsConnectedClient && !net.ShutdownInProgress ? net.CustomMessagingManager : null;
        if (_messages != current)
            Bind(current == null ? null : net);

        var game = GameManager.instance;
        bool entering = !InLobby;
        InLobby = _messages != null && game && game.CurrentGameState.Value == GameState.InLobby;
        if (!InLobby)
            return;

        var lobby = SteamNetworkManager.instance?.CurrentLobby;
        if (entering || !lobby.HasValue)
        {
            Members.Reset(0);
            _nextCheck = 0;
        }
        if (!lobby.HasValue)
            return;

        bool versus = game.GameModeVar.Value == GameMode.Versus && !game.InTestModeVar.Value;
        if (net.IsHost)
            Advertise(lobby.Value, Plugin.Requested && versus);
        else if (Time.unscaledTime >= _nextCheck)
        {
            _nextCheck = Time.unscaledTime + 1f;
            uint.TryParse(lobby.Value.GetData(Channel), out uint epoch);
            if (Members.Epoch != epoch)
                Members.Reset(epoch);
            if (versus && Offered)
                SendChoice();
        }
    }

    private static void Advertise(Lobby lobby, bool requested)
    {
        if (!requested && Offered)
        {
            lobby.DeleteData(Channel);
            Members.Reset(0);
            _nextCheck = 0;
        }
        if (!requested || Offered || Time.unscaledTime < _nextCheck)
            return;

        _nextCheck = Time.unscaledTime + 1f;
        uint epoch = unchecked((uint)Guid.NewGuid().GetHashCode()) | 1u;
        if (!lobby.SetData(Channel, epoch.ToString()))
            return;
        Members.Reset(epoch);
        Members.Confirm(epoch, _network.LocalClientId, Preference);
    }

    private static void Bind(NetworkManager net)
    {
        _messages?.UnregisterNamedMessageHandler(Channel);
        if (_network)
            _network.OnClientDisconnectCallback -= Members.Forget;
        _network = net;
        _messages = net?.CustomMessagingManager;
        _messages?.RegisterNamedMessageHandler(Channel, Receive);
        if (_network)
            _network.OnClientDisconnectCallback += Members.Forget;
        Members.Reset(0);
        InLobby = false;
    }

    private static void SendChoice()
    {
        using var packet = new FastBufferWriter(sizeof(uint) + sizeof(byte), Allocator.Temp);
        packet.WriteValueSafe(Members.Epoch);
        packet.WriteByteSafe((byte)Preference);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    private static void Receive(ulong sender, FastBufferReader reader)
    {
        if (!_network || !GameManager.instance || Members.Epoch == 0)
            return;
        int expected = _network.IsHost ? sizeof(uint) + sizeof(byte) : FrameBytes;
        if (reader.Length - reader.Position != expected)
            return;
        reader.ReadValueSafe(out uint epoch);
        if (epoch != Members.Epoch)
            return;

        if (_network.IsHost)
        {
            if (!InLobby || !Plugin.Requested || !_network.ConnectedClients.ContainsKey(sender))
                return;
            reader.ReadByteSafe(out byte choice);
            if (Members.Confirm(epoch, sender, (Job)choice))
                Send(sender, LobbyFrame(sender));
            return;
        }

        if (sender != NetworkManager.ServerClientId)
            return;
        reader.ReadValueSafe(out Frame frame);
        if ((InLobby && frame.Phase == Phase.Lobby) ||
            (GameManager.instance.CurrentGameState.Value == GameState.InGame && frame.Phase != Phase.Lobby))
            LocalView.Receive(frame);
    }

    public static Frame LobbyFrame(ulong id)
    {
        var players = _network.ConnectedClientsIds;
        return new Frame
        {
            Phase = Phase.Lobby,
            Job = Members.Choice(id),
            Confirmed = Members.Confirmed(players),
            Players = players.Count
        };
    }

    public static void Send(ulong to, Frame value)
    {
        if (!_network || !_network.IsHost || Members.Choice(to) == Job.None)
            return;
        if (to == _network.LocalClientId)
        {
            LocalView.Receive(value);
            return;
        }
        using var packet = new FastBufferWriter(FrameBytes, Allocator.Temp);
        packet.WriteValueSafe(Members.Epoch);
        packet.WriteValueSafe(in value);
        _messages.SendNamedMessage(Channel, to, packet);
    }
}
