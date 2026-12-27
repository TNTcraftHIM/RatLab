using System;
using Steamworks.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>只通过大厅标识相同的玩家确认进阶玩法。角色状态由房主单发。</summary>
internal static class Session
{
    internal const string Channel = "ratlab.advanced.v6";
    private static readonly int FrameBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Frame>();
    private static readonly int CastBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Cast>();
    private const byte Utility = 64;
    private static NetworkManager _network;
    private static CustomMessagingManager _messages;
    private static float _nextCheck;

    public static Roster Members { get; } = new();
    public static bool InLobby { get; private set; }
    public static Job Preference { get; private set; } = Job.Scout;
    public static ChefStyle Style { get; private set; }
    public static bool Offered => InLobby && Members.Epoch != 0;
    public static Assignment Mode => _network && _network.IsHost ? Plugin.Mode : _remoteMode;
    private static Assignment _remoteMode;

    public static void Cycle(bool chef = false)
    {
        if (!Offered || (!chef && Mode != Assignment.Choice))
            return;
        if (chef)
            Style = JobDraw.NextChef(Style);
        else
            Preference = JobDraw.Next(Preference);
        _nextCheck = 0;
        if (_network.IsHost)
            Members.Confirm(Members.Epoch, _network.LocalClientId, Preference, Style);
        else
            SendRequest(Preference);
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
            _remoteMode = Assignment.Choice;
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
            {
                Members.Reset(epoch);
                _remoteMode = Assignment.Choice;
            }
            if (versus && Offered)
                SendRequest(Preference);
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
        Members.Confirm(epoch, _network.LocalClientId, Preference, Style);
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
        _remoteMode = Assignment.Choice;
    }

    public static void RequestAction(bool utility = false)
    {
        if (!_network || InLobby || Members.Epoch == 0 || !GameManager.instance ||
            GameManager.instance.CurrentGameState.Value != GameState.InGame)
            return;
        if (_network.IsHost)
            Plugin.RequestAction(_network.LocalClientId, utility);
        else
            SendRequest(Job.None, utility);
    }

    private static void SendRequest(Job command, bool utility = false)
    {
        using var packet = new FastBufferWriter(sizeof(uint) + sizeof(byte), Allocator.Temp);
        packet.WriteValueSafe(Members.Epoch);
        packet.WriteByteSafe(utility ? Utility : command == Job.None ? (byte)0 : (byte)((int)command | ((int)Style << 4)));
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    private static void Receive(ulong sender, FastBufferReader reader)
    {
        if (!_network || !GameManager.instance || Members.Epoch == 0)
            return;
        int size = reader.Length - reader.Position;
        if (_network.IsHost ? size != sizeof(uint) + sizeof(byte) :
            sender != NetworkManager.ServerClientId || (size != FrameBytes && size != CastBytes))
            return;
        reader.ReadValueSafe(out uint epoch);
        if (epoch != Members.Epoch)
            return;

        if (_network.IsHost)
        {
            if (!Plugin.Requested || !_network.ConnectedClients.ContainsKey(sender))
                return;
            reader.ReadByteSafe(out byte choice);
            if (!InLobby)
            {
                if (choice is 0 or Utility && GameManager.instance.CurrentGameState.Value == GameState.InGame &&
                    Members.Running && Members.Choice(sender) != Job.None)
                    Plugin.RequestAction(sender, choice == Utility);
                return;
            }
            if (GameManager.instance.CurrentGameState.Value == GameState.InLobby &&
                Members.Confirm(epoch, sender, (Job)(choice & 15), (ChefStyle)(choice >> 4)))
                Send(sender, LobbyFrame(sender));
            return;
        }

        if (size == CastBytes)
        {
            if (GameManager.instance.CurrentGameState.Value == GameState.InGame)
            {
                reader.ReadValueSafe(out Cast cast);
                if (cast.Kind is >= EffectKind.Rat and <= EffectKind.NoSwap)
                    FieldEffects.Play(cast);
            }
            return;
        }
        reader.ReadValueSafe(out Frame frame);
        if (frame.Style is not (ChefStyle.Listen or ChefStyle.Scarecrow or ChefStyle.Hunt) || !Seating.Valid(frame.Layout))
            return;
        if (InLobby && GameManager.instance.CurrentGameState.Value == GameState.InLobby &&
            frame.Phase == Phase.Lobby && frame.Mode is Assignment.Choice or Assignment.Balanced)
        {
            _remoteMode = frame.Mode;
            LocalView.Receive(frame);
        }
        else if (GameManager.instance.CurrentGameState.Value == GameState.InGame &&
                 frame.Phase is Phase.Match or Phase.Off)
            LocalView.Receive(frame);
    }

    public static Frame LobbyFrame(ulong id)
    {
        var players = _network.ConnectedClientsIds;
        return new Frame
        {
            Phase = Phase.Lobby,
            Mode = Plugin.Mode,
            Job = Members.Choice(id),
            Style = Members.Chef(id),
            Confirmed = Members.Confirmed(players),
            Players = players.Count
        };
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
            if (id != _network.LocalClientId && (!recipient.HasValue || id == recipient) && Members.Choice(id) != Job.None)
                _messages.SendNamedMessage(Channel, id, packet);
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
