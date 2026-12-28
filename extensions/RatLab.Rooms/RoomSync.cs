using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>一次原版开局的一次提议。版本在频道名中，载荷恒为操作、房型与实际种子。</summary>
internal sealed class RoomSync : IDisposable
{
    // 旧版值班室缺少电脑和录像机碰撞。即便插件版本相同，两种几何也不能共同开局。
    private const string Channel = RoomsPlugin.Id + ".3." + RoomsPlugin.Version;
    private const byte Offer = 1, Ready = 2, Start = 3;
    private const int Size = 2 * sizeof(byte) + sizeof(int);
    private readonly GameManager _game;
    private readonly NetworkManager _net;
    private readonly CustomMessagingManager _messages;
    private readonly WaitingForClientsToShowLoadingScreenEvent _load;
    private readonly bool _host;
    private readonly HashSet<ulong> _players;
    private readonly Dictionary<ulong, object> _ready;
    private int? _seed;
    private byte _shortcut;
    internal int Seed => _seed.Value;
    internal bool Offered => _seed.HasValue;

    internal RoomSync(GameManager game)
    {
        _game = game;
        _net = game.NetworkManager;
        _messages = _net.CustomMessagingManager;
        _host = _net.IsHost;
        if (_host)
        {
            _load = game.WaitingForClientsEvent;
            _players = new HashSet<ulong>(_net.ConnectedClientsIds);
            _ready = new Dictionary<ulong, object>();
            Remember(_net.LocalClientId);
        }
    }

    internal bool Current(GameManager game) =>
        game && ReferenceEquals(game, _game) && game.IsSpawned && ReferenceEquals(game.NetworkManager, _net) &&
        _net && ReferenceEquals(_net, NetworkManager.Singleton) && _net.IsConnectedClient && !_net.ShutdownInProgress &&
        _net.IsHost == _host && _messages != null && ReferenceEquals(_net.CustomMessagingManager, _messages);

    internal bool SameLoad(GameManager game) => Current(game) && ReferenceEquals(game.WaitingForClientsEvent, _load);

    internal bool AllLoaded(List<ulong> completed) => _host && completed != null && _players.SetEquals(completed);

    internal void CancelLoad()
    {
        // 断开连接后 GameManager 仍会复用。只清理本次开局的等待名单，不能清下一间房的。
        if (_host && _game && _load != null && ReferenceEquals(_game.WaitingForClientsEvent, _load))
            _game.WaitingForClientsEvent = null;
    }

    internal void Open()
    {
        if (!Current(GameManager.instance))
            return;
        _messages.RegisterNamedMessageHandler(Channel, Receive);
        if (_host)
        {
            // 离线路线图允许 0～999999，留出生成器最多顺延的 15 个编号。
            int candidate = (Guid.NewGuid().GetHashCode() & int.MaxValue) % 999_985;
            _shortcut = RoomsPlugin.NextRoom();
            _seed = _shortcut == 0 ? RoomPlan.Generate(candidate).Seed : candidate;
            Broadcast(Offer);
        }
    }

    public void Dispose() => _messages?.UnregisterNamedMessageHandler(Channel);

    internal bool Commit()
    {
        if (!_host || !_seed.HasValue || _load.LoadingClients.Count != 0 || !RoomsPlugin.StillSelected(_shortcut) ||
            !_players.SetEquals(_net.ConnectedClientsIds) || _players.Count != _ready.Count)
            return false;
        // 回执属于具体连接。重连后即使复用了同一个编号，也不能沿用之前的确认。
        foreach (var peer in _ready)
            if (!_net.ConnectedClients.TryGetValue(peer.Key, out var client) || !ReferenceEquals(peer.Value, client))
                return false;
        try
        {
            BranchRound.Begin(_seed.Value, _shortcut);
        }
        catch (Exception error)
        {
            Debug.LogWarning("[RatLab.Rooms] " + error);
            return false;
        }
        if (!BranchRound.Enabled)
            return false;
        Broadcast(Start);
        _ready.Clear();
        return true;
    }

    private void Remember(ulong sender)
    {
        if (_players.Contains(sender) && _net.ConnectedClients.TryGetValue(sender, out var client))
            _ready[sender] = client;
    }

    private void Receive(ulong sender, FastBufferReader reader)
    {
        if (!Current(GameManager.instance) || BranchRound.Enabled || reader.Length - reader.Position != Size)
            return;
        reader.ReadByteSafe(out byte kind);
        reader.ReadByteSafe(out byte shortcut);
        reader.ReadValueSafe(out int seed);
        if (shortcut > 2 || (_seed.HasValue && _shortcut != shortcut))
            return;
        if (_host)
        {
            if (kind == Ready && _seed == seed && sender != _net.LocalClientId)
                Remember(sender);
            return;
        }
        if (sender != NetworkManager.ServerClientId)
            return;
        // 原版 GameState 的同步可能晚于过场 RPC。不要求客机已经离开大厅才回执。
        if (kind == Offer && !_seed.HasValue && seed is >= 0 and <= 999999 &&
            (shortcut != 0 || RoomPlan.TrySeed(seed, out _, out _)))
        {
            _shortcut = shortcut;
            _seed = seed;
            Send(Ready, sender);
        }
        else if (kind == Start && _seed == seed)
        {
            try
            {
                BranchRound.Begin(seed, _shortcut);
            }
            catch (Exception error)
            {
                RoomsPlugin.Abort(error.ToString());
            }
        }
    }

    private void Broadcast(byte kind)
    {
        foreach (ulong id in _players)
            if (id != _net.LocalClientId)
                Send(kind, id);
    }

    private void Send(byte kind, ulong recipient)
    {
        using var writer = new FastBufferWriter(Size, Allocator.Temp);
        writer.WriteByteSafe(kind);
        writer.WriteByteSafe(_shortcut);
        writer.WriteValueSafe(_seed.Value);
        // 与 StartLoadLevel、SyncPlayerGoals、LevelStart 的可靠 RPC 使用同一有序通道。
        _messages.SendNamedMessage(Channel, recipient, writer, NetworkDelivery.ReliableFragmentedSequenced);
    }
}
