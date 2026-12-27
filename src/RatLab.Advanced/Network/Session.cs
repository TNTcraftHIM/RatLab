using System;
using Steamworks.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>只通过大厅标识相同的玩家确认进阶玩法。角色状态由房主单发。</summary>
internal static class Session
{
    internal const string Channel = "ratlab.advanced.v9";
    private static readonly int FrameBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Frame>();
    private static readonly int CastBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Cast>();
    private const byte Utility = 64;
    private const int DecoyBytes = sizeof(uint) + sizeof(float);
    private static NetworkManager _network;
    private static CustomMessagingManager _messages;
    private static float _nextCheck;

    public static Roster Members { get; } = new();
    public static bool InLobby { get; private set; }
    public static bool Offered => InLobby && Members.Epoch != 0;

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
                SendRequest();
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
        Members.Confirm(epoch, _network.LocalClientId);
    }

    private static void Bind(NetworkManager net)
    {
        FieldEffects.Clear();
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

    public static void RequestAction(bool utility = false)
    {
        if (!_network || InLobby || Members.Epoch == 0 || !GameManager.instance ||
            GameManager.instance.CurrentGameState.Value != GameState.InGame)
            return;
        if (_network.IsHost)
            Plugin.RequestAction(_network.LocalClientId, utility);
        else
            SendRequest(utility);
    }

    public static void RequestDecoy(float yaw)
    {
        if (!_network || _network.IsHost || InLobby || Members.Epoch == 0 || !GameManager.instance ||
            GameManager.instance.CurrentGameState.Value != GameState.InGame || !(yaw >= 0 && yaw < 360))
            return;
        using var packet = new FastBufferWriter(DecoyBytes, Allocator.Temp);
        packet.WriteValueSafe(Members.Epoch);
        packet.WriteValueSafe(yaw);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    private static void SendRequest(bool utility = false)
    {
        int size = InLobby ? sizeof(uint) : sizeof(uint) + sizeof(byte);
        using var packet = new FastBufferWriter(size, Allocator.Temp);
        packet.WriteValueSafe(Members.Epoch);
        if (!InLobby)
            packet.WriteByteSafe(utility ? Utility : (byte)0);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    private static void Receive(ulong sender, FastBufferReader reader)
    {
        if (!_network || !GameManager.instance || Members.Epoch == 0)
            return;
        int size = reader.Length - reader.Position;
        if (_network.IsHost)
        {
            if (InLobby ? size != sizeof(uint) : size != sizeof(uint) + sizeof(byte) && size != DecoyBytes)
                return;
        }
        else if (sender != NetworkManager.ServerClientId || (size != FrameBytes && size != CastBytes))
            return;
        reader.ReadValueSafe(out uint epoch);
        if (epoch != Members.Epoch)
            return;

        if (_network.IsHost)
        {
            if ((InLobby && !Plugin.Requested) || !_network.ConnectedClients.ContainsKey(sender))
                return;
            var state = GameManager.instance.CurrentGameState.Value;
            if (InLobby)
            {
                if (state == GameState.InLobby && Members.Confirm(epoch, sender))
                    Send(sender, LobbyFrame());
                return;
            }
            if (state != GameState.InGame || !Members.Running || !Members.Contains(sender))
                return;
            if (size == DecoyBytes)
            {
                reader.ReadValueSafe(out float yaw);
                if (sender != _network.LocalClientId && yaw >= 0 && yaw < 360)
                    Plugin.RequestDecoy(sender, yaw);
                return;
            }
            reader.ReadByteSafe(out byte action);
            if (action is 0 or Utility)
                Plugin.RequestAction(sender, action == Utility);
            return;
        }

        if (size == CastBytes)
        {
            if (GameManager.instance.CurrentGameState.Value == GameState.InGame)
            {
                reader.ReadValueSafe(out Cast cast);
                if (cast.Kind is >= EffectKind.Rat and <= EffectKind.Echo)
                    FieldEffects.Play(cast);
            }
            return;
        }
        reader.ReadValueSafe(out Frame frame);
        if (frame.Style is < ChefStyle.Listen or > ChefStyle.None || !Seating.Valid(frame.Layout) ||
            frame.Ovens is < OvenProgress.Off or > OvenProgress.Done)
            return;
        if (InLobby && GameManager.instance.CurrentGameState.Value == GameState.InLobby &&
            frame.Phase == Phase.Lobby)
        {
            LocalView.Receive(frame);
        }
        else if (GameManager.instance.CurrentGameState.Value == GameState.InGame &&
                 frame.Phase is Phase.Match or Phase.Off)
            LocalView.Receive(frame);
    }

    public static Frame LobbyFrame()
    {
        var players = _network.ConnectedClientsIds;
        return new Frame { Phase = Phase.Lobby, Confirmed = Members.Confirmed(players), Players = players.Count };
    }

    public static void Emit(Cast cast, ulong? recipient = null)
    {
        if (!_network || !_network.IsHost || !Members.Running)
            return;
        if (!recipient.HasValue || recipient == _network.LocalClientId)
        {
            FieldEffects.Play(cast);
            if (recipient.HasValue)
                return;
        }
        using var packet = new FastBufferWriter(CastBytes, Allocator.Temp);
        packet.WriteValueSafe(Members.Epoch);
        packet.WriteValueSafe(in cast);
        foreach (ulong id in _network.ConnectedClientsIds)
            if (id != _network.LocalClientId && (!recipient.HasValue || id == recipient) && Members.Contains(id))
                _messages.SendNamedMessage(Channel, id, packet);
    }

    public static void Send(ulong to, Frame value)
    {
        if (!_network || !_network.IsHost || !Members.Contains(to))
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
