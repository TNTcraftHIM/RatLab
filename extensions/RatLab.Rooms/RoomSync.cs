using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>一次原版开局的一次提议。只有房主自带图的提议在六字节消息后附布局内容。</summary>
internal sealed class RoomSync : IDisposable
{
    private const string Channel = RoomsPlugin.Id + ".7." + RoomsPlugin.Version;
    private const byte Offer = 1, Ready = 2, Start = 3, Built = 4;
    private const float BuildTimeout = 15f;
    private const int Size = 2 * sizeof(byte) + sizeof(int);
    private static byte _lastReorder;
    private readonly GameManager _game;
    private readonly NetworkManager _net;
    private readonly CustomMessagingManager _messages;
    private readonly WaitingForClientsToShowLoadingScreenEvent _load;
    private readonly bool _host;
    private readonly Dictionary<ulong, object> _players;
    private readonly HashSet<ulong> _ready;
    private int? _seed;
    private RoomPlan _plan;
    private byte[] _drawing;
    private byte _shortcut;
    private HashSet<ulong> _built;
    private float _deadline;
    private bool _deferred;
    private bool _opened, _disposed, _retried;
    internal bool InvalidHostMap { get; private set; }
    internal int OfferBytes { get; private set; }
    internal bool Released { get; private set; }
    // 旧开局的延迟回执、轮询和放行回调都不能作用于新连接。
    internal bool Building => _built != null && !Released && Current(GameManager.instance);
    internal int BuiltCount => _built?.Count ?? 0;
    internal int Seed => _seed.Value;
    internal bool Offered => _seed.HasValue;
    internal bool AwaitingRestaurant => !_host && Offered && !BranchRound.Enabled && ShortcutRoute.Restaurant(_shortcut);

    internal RoomSync(GameManager game)
    {
        _game = game;
        _net = game.NetworkManager;
        _messages = _net.CustomMessagingManager;
        _host = _net.IsHost;
        if (_host)
        {
            _load = game.WaitingForClientsEvent;
            _players = new Dictionary<ulong, object>();
            foreach (var peer in _net.ConnectedClients)
                _players.Add(peer.Key, peer.Value);
            _ready = new HashSet<ulong>();
            Remember(_net.LocalClientId);
        }
    }

    private bool Attached(GameManager game) =>
        !_disposed && game && ReferenceEquals(game, _game) && game.IsSpawned && ReferenceEquals(game.NetworkManager, _net) &&
        _net && ReferenceEquals(_net, NetworkManager.Singleton) && !_net.ShutdownInProgress &&
        _net.IsHost == _host && _messages != null && ReferenceEquals(_net.CustomMessagingManager, _messages);

    internal bool Current(GameManager game) => Attached(game) && _net.IsConnectedClient;

    // 初次同步可能先回放过场 RPC，随后才标记连入。只保留这次登记机会，不提前收包。
    internal bool AwaitingConnection(GameManager game) => !_host && !_opened && Attached(game) &&
        _net.IsClient && _net.IsListening && game.CurrentGameState.Value is GameState.InLobby or GameState.InitializingGame;

    internal bool SameLoad(GameManager game) => Current(game) && ReferenceEquals(game.WaitingForClientsEvent, _load);

    internal bool AllLoaded(List<ulong> completed) => _host && completed != null &&
        new HashSet<ulong>(completed).SetEquals(_players.Keys);

    internal bool CancelLoad(bool ownsMask)
    {
        // 房主读图失败不会发送提议。此时客机只能撤销本次原生过场实际打开的遮罩。
        // 断线后消息管理器可能已释放。若已换连接或等待名单，不能动新房的过场。
        if (_disposed || (!Offered && !(_host ? InvalidHostMap : ownsMask)) ||
            !_game || !ReferenceEquals(_game, GameManager.instance) ||
            !_net || !ReferenceEquals(_net, NetworkManager.Singleton) ||
            (_net.CustomMessagingManager != null && !ReferenceEquals(_messages, _net.CustomMessagingManager)) ||
            (_net.IsConnectedClient && !_net.ShutdownInProgress && !Current(_game)) ||
            (_host && _game.WaitingForClientsEvent != null && !ReferenceEquals(_game.WaitingForClientsEvent, _load)))
            return false;
        if (_host)
            _game.WaitingForClientsEvent = null;
        return true;
    }

    internal void Open()
    {
        if (_opened || !Current(GameManager.instance))
            return;
        _opened = true;
        _messages.RegisterNamedMessageHandler(Channel, Receive);
        if (_host)
        {
            int candidate = (Guid.NewGuid().GetHashCode() & int.MaxValue) % RoomPlan.CandidateLimit;
            _shortcut = RoomsPlugin.NextRoom(_lastReorder);
            if (!ShortcutRoute.Supports(_shortcut, _players.Count))
                return;
            if (_shortcut == 0)
            {
                if (RoomsPlugin.DrawingChoice == RoomCatalog.HostDrawing)
                {
                    if (!RoomTemplates.TryHostMap(RoomCatalog.NextHostCode(), BepInEx.Paths.ConfigPath, out _plan, out _drawing, out var error))
                    {
                        if (error != null)
                        {
                            string at = error.Line > 0
                                ? (string.IsNullOrEmpty(error.Field) ? $"line {error.Line}" : $"line {error.Line}, {error.Field}")
                                : error.Field;
                            string details = string.IsNullOrEmpty(at) ? $"{error.Code}" : $"{error.Code}, {at}";
                            Debug.LogWarning($"[RatLab.Rooms] Host map Layouts/Practice.room rejected ({details}): {error.Message}");
                        }
                        InvalidHostMap = true;
                        return;
                    }
                }
                else if (!RoomCatalog.TryChoose(RoomsPlugin.DrawingChoice, candidate, out _plan))
                    return;
                _seed = _plan.Seed;
            }
            else if (_game.LevelThemeVar.Value is not (LevelTheme.Regular or LevelTheme.Holidays))
                return;
            else if (ShortcutRoute.Restaurant(_shortcut))
                _seed = ShortcutRoute.Seed(candidate, _game.LevelThemeVar.Value == LevelTheme.Holidays, RoomsPlugin.ScreenChoice);
            else
                _seed = RemixPlan.Select(candidate, _game.LevelThemeVar.Value, RoomsPlugin.LayoutChoice);
            OfferBytes = Size + (_drawing?.Length ?? 0);
            Broadcast(Offer, _drawing);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_opened)
            _messages?.UnregisterNamedMessageHandler(Channel);
    }

    private bool SamePlayers()
    {
        if (_players.Count != _ready.Count || _net.ConnectedClients.Count != _players.Count)
            return false;
        // 回执属于具体连接。重连后即使复用了同一个编号，也不能沿用之前的确认。
        foreach (var peer in _players)
            if (!_net.ConnectedClients.TryGetValue(peer.Key, out var client) || !ReferenceEquals(peer.Value, client))
                return false;
        return true;
    }

    internal bool Commit()
    {
        // 进入场景前原版已清空 WaitingForClientsEvent。仍有等待对象时必须是本次开局。
        if (!_host || !_seed.HasValue || Building || Released || BranchRound.Enabled ||
            !Current(GameManager.instance) || _load == null ||
            (_game.WaitingForClientsEvent != null && !ReferenceEquals(_game.WaitingForClientsEvent, _load)) ||
            _load.LoadingClients.Count != 0 || !RoomsPlugin.StillSelected(_shortcut, Seed) ||
            !SamePlayers() || (_shortcut == RemixPlan.Mode && RoomsPlugin.LayoutChoice != 0 &&
                RoomsPlugin.LayoutChoice != new RemixPlan(Seed).Layout + 1))
            return false;
        try
        {
            BeginBuild();
            BranchRound.Begin(Seed, _shortcut, _plan);
        }
        catch (Exception error)
        {
            Debug.LogWarning("[RatLab.Rooms] " + error);
            return false;
        }
        if (!BranchRound.Enabled)
            return false;
        Broadcast(Start);
        if (!Building)
            _ready.Clear();
        return true;
    }

    // 指定拼房、原房重组和原餐厅地形变更都等到 InitLevel 完成才发 Built。
    private void BeginBuild()
    {
        if (!ShortcutRoute.Restaurant(_shortcut) && _shortcut != RemixPlan.Mode && !(_shortcut == 0 && RoomCatalog.Choice(Seed) > 0))
            return;
        _built = new HashSet<ulong>();
        _deadline = Time.unscaledTime + BuildTimeout;
    }

    internal void LocalBuilt()
    {
        if (Building && _built.Add(_net.LocalClientId) && !_host)
            Send(Built, NetworkManager.ServerClientId);
    }

    internal bool AllowRelease()
    {
        if (!Building)
            return false;
        if (Time.unscaledTime >= _deadline || (_host && !SamePlayers()))
        {
            RoomsPlugin.Abort("Map load timed out or a player changed.");
            return false;
        }
        if (_host && _built.Count != _players.Count)
        {
            _deferred = true;
            return false;
        }
        if (!_built.Contains(_net.LocalClientId))
        {
            RoomsPlugin.Abort("Map release arrived before local placement.");
            return false;
        }
        Released = true;
        // 建图成功后才记实际房型。随机大改避开上张图，手选「每晚都不一样」只避开上次的摆法。
        if (_host && ShortcutRoute.ReorderLayout(_shortcut) != 0)
            _lastReorder = _shortcut;
        _ready?.Clear();
        return true;
    }

    internal void PollBuild()
    {
        // 只在原生等待名单清空后补一轮。仍由地图 Ready 确认身份和种子，复用原图纸字节。
        if (_host && !_retried && Offered && _built == null && !BranchRound.Enabled &&
            _load != null && _load.LoadingClients.Count == 0 && SameLoad(GameManager.instance) &&
            _game.CurrentGameState.Value == GameState.InitializingGame)
        {
            _retried = true;
            foreach (ulong id in _players.Keys)
                if (id != _net.LocalClientId && !_ready.Contains(id) && CurrentPlayer(id))
                    Send(Offer, id, _drawing);
        }
        if (!Building)
            return;
        if (Time.unscaledTime >= _deadline || (_host && !SamePlayers()))
            RoomsPlugin.Abort("Map load timed out or a player changed.");
        else if (_host && _deferred && _built.Count == _players.Count)
            _game.FinishLoadLevelClientRpc();
    }

    private bool CurrentPlayer(ulong sender) => _players.TryGetValue(sender, out var original) &&
        _net.ConnectedClients.TryGetValue(sender, out var current) && ReferenceEquals(original, current);

    private void Remember(ulong sender)
    {
        if (CurrentPlayer(sender))
            _ready.Add(sender);
    }

    private void Receive(ulong sender, FastBufferReader reader)
    {
        int size = reader.Length - reader.Position;
        if (!Current(GameManager.instance) || size < Size || size > Size + RoomTemplates.MaxBytes ||
            (!_host && sender != NetworkManager.ServerClientId))
            return;
        reader.ReadByteSafe(out byte kind);
        reader.ReadByteSafe(out byte shortcut);
        reader.ReadValueSafe(out int seed);
        bool customOffer = kind == Offer && shortcut == 0 && RoomCatalog.IsHostCode(seed);
        if (!ShortcutRoute.Known(shortcut) || (_seed.HasValue && (_shortcut != shortcut || _seed != seed)) ||
            (customOffer ? _host || _seed.HasValue || size == Size : size != Size))
            return;
        if (BranchRound.Enabled || Building)
        {
            if (Building && _host && kind == Built && seed == _seed && sender != _net.LocalClientId &&
                _ready.Contains(sender) && CurrentPlayer(sender))
                _built.Add(sender);
            return;
        }
        if (_host)
        {
            if (kind == Ready && _seed == seed && sender != _net.LocalClientId)
                Remember(sender);
            return;
        }
        // 原版 GameState 的同步可能晚于过场 RPC。不要求客机已经离开大厅才回执。
        if (kind == Offer && !_seed.HasValue)
        {
            // 参与者只核对版本、消息来源和已同步的主题。客机本地房规仅在自己开房时生效。
            if (customOffer)
            {
                var bytes = new byte[size - Size];
                reader.ReadBytesSafe(ref bytes, bytes.Length);
                if (!RoomTemplates.TryHostBytes(seed, bytes, out _plan))
                    return;
            }
            else if (shortcut == 0 ? !RoomCatalog.TryResolve(seed, out _plan) : seed is < 0 or >= RoomPlan.CandidateLimit)
                return;
            if (shortcut == RemixPlan.Mode && new RemixPlan(seed).Theme != _game.LevelThemeVar.Value)
                return;
            // 进阶职业和任务的安装检查在房主端完成。原餐厅地形只依赖双方的地图版本及主题。
            if (ShortcutRoute.Restaurant(shortcut) && !ShortcutRoute.Fits(seed,
                    _game.LevelThemeVar.Value == LevelTheme.Regular, _game.LevelThemeVar.Value == LevelTheme.Holidays))
                return;
            _shortcut = shortcut;
            _seed = seed;
            OfferBytes = size;
            Send(Ready, sender);
        }
        else if (kind == Start && _seed == seed)
        {
            try
            {
                BeginBuild();
                BranchRound.Begin(seed, _shortcut, _plan);
            }
            catch (Exception error)
            {
                RoomsPlugin.Abort(error.ToString());
            }
        }
    }

    private void Broadcast(byte kind, byte[] drawing = null)
    {
        foreach (ulong id in _players.Keys)
            if (id != _net.LocalClientId)
                Send(kind, id, drawing);
    }

    private void Send(byte kind, ulong recipient, byte[] drawing = null)
    {
        using var writer = new FastBufferWriter(Size + (drawing?.Length ?? 0), Allocator.Temp);
        writer.WriteByteSafe(kind);
        writer.WriteByteSafe(_shortcut);
        writer.WriteValueSafe(_seed.Value);
        if (drawing != null)
            writer.WriteBytesSafe(drawing, drawing.Length);
        // 与 StartLoadLevel、SyncPlayerGoals、LevelStart 的可靠 RPC 使用同一有序通道。
        _messages.SendNamedMessage(Channel, recipient, writer, NetworkDelivery.ReliableFragmentedSequenced);
    }
}
