using System;
using System.Collections.Generic;
using System.Text;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>房主直接开局。客机从服务器的首份有效职业或任务帧取得本局编号。</summary>
internal static partial class Session
{
    // 旧房主可能先发角色帧，客机不能只依靠房主的版本核对。
    internal const string Channel = "ratlab.advanced." + RatLab.API.Panel.Version;
    private const TaskFeatures RoleOnly = TaskFeatures.CageCheck | TaskFeatures.FastPoison | TaskFeatures.PoisonTraps;
    private const int HeadBytes = sizeof(uint) + sizeof(byte);
    private static NetworkManager _network;
    private static CustomMessagingManager _messages;
    private static GameManager _game;
    private static bool _host;
    private static uint _epoch, _previous;
    private static Phase _phase;
    private static TaskFeatures _features;
    private static readonly Dictionary<ulong, double> LastSight = new();
    // 房主一进局就发，可能比原版的进局状态先到。客机先收着，加载完再按原来的顺序处理。
    private static readonly List<byte[]> Early = new();
    // 客机凑齐同一局的首份状态和开局数值才进局，哪样先到都行。
    private static uint _arriving;
    private static Frame? _firstState;
    private static (Tuning Skills, List<RoleValues> Roles)? _firstNumbers;

    // 本地物理步可能早于 Poll。连接、世界或主客身份变化后，旧帧立即失效。
    internal static uint Epoch => _epoch != 0 && Playing ? _epoch : 0;
    internal static bool Roles => _phase == Phase.Match && Epoch != 0;
    internal static TaskFeatures Features => Epoch == 0 ? TaskFeatures.None : _features;

    private static bool SameGame(GameManager game) => ReferenceEquals(_game, game) && _host == _network.IsHost;

    private static bool Playing
    {
        get
        {
            var game = GameManager.instance;
            return _network && ReferenceEquals(_network, NetworkManager.Singleton) && _network.IsConnectedClient &&
                !_network.ShutdownInProgress && _messages == _network.CustomMessagingManager &&
                game && game.IsSpawned && ReferenceEquals(game.NetworkManager, _network) &&
                (_game is null || SameGame(game)) &&
                game.CurrentGameState.Value == GameState.InGame && game.GameModeVar.Value == GameMode.Versus &&
                !game.InTestModeVar.Value && game.CurrentGameResult.Value == GameResult.None;
        }
    }

    public static void Poll()
    {
        var net = NetworkManager.Singleton;
        var current = net && net.IsConnectedClient && !net.ShutdownInProgress ? net.CustomMessagingManager : null;
        if (_messages != current || (current != null && !ReferenceEquals(_network, net)))
        {
            Close();
            if (current == null)
                return;
            _network = net;
            _messages = current;
            _network.OnClientDisconnectCallback += Disconnected;
            _messages.RegisterNamedMessageHandler(Channel, Receive);
        }
        if (_epoch != 0 && !Playing)
            EndMatch();
        HandleEarly();
    }

    private static void Disconnected(ulong id)
    {
        if (id == _network.LocalClientId || id == NetworkManager.ServerClientId)
            Close();
        else if (_host && _epoch != 0)
        {
            LastSight.Remove(id);
            Jobs.EndStruggle(id);
        }
    }

    public static void Close()
    {
        if (_network is null)
            return;
        _network.OnClientDisconnectCallback -= Disconnected;
        _messages.UnregisterNamedMessageHandler(Channel);
        _network = null;
        _messages = null;
        EndMatch();
        _previous = 0;
    }

    public static bool BeginMatch(bool enabled, bool roles = true, TaskFeatures features = TaskFeatures.None)
    {
        Poll();
        if (!Playing || !_network.IsHost)
            return false;
        // 即便两局之间没有轮询到大厅，关闭进阶也必须结束上一局。
        EndMatch();
        if (!enabled || (features & ~TaskFeatures.All) != 0 || (!roles && (features & RoleOnly) != 0))
            return false;
        uint epoch;
        do
        {
            epoch = unchecked((uint)Guid.NewGuid().GetHashCode());
        }
        while (epoch == 0 || epoch == _previous);
        Open(epoch, roles ? Phase.Match : Phase.Tasks, features);
#if RATLAB_TRIALS
        // 判题用房主的线色。首帧发出前只尝试一次，不能在已经咬线后换色。
        if ((features & TaskFeatures.Cables) != 0 && !LocalView.ApplyWires())
            _features &= ~TaskFeatures.Cables;
#endif
        // 号码和便签都就绪后才向客机启用，失败时整局沿用原版号码。
        if ((features & TaskFeatures.Phone) != 0 && !LocalView.ApplyPhone())
            _features &= ~TaskFeatures.Phone;
        return true;
    }

    private static void Open(uint epoch, Phase phase, TaskFeatures features)
    {
        WatchGame();
        Await(0);
        _epoch = epoch;
        _phase = phase;
        _features = features;
    }

    // 慢客机还没凑齐首帧就可能返厅重开。从第一份暂存消息起跟踪本局，进局后沿用同一份订阅。
    private static void WatchGame()
    {
        if (_game is not null)
            return;
        _host = _network.IsHost;
        _game = GameManager.instance;
        _game.CurrentGameState.OnValueChanged += StateChanged;
    }

    // 同一连接可能在两次 Update 之间离开并重新进入 InGame。
    private static void StateChanged(GameState previous, GameState current)
    {
        if (current != GameState.InGame)
            EndMatch();
    }

    public static void EndHostMatch()
    {
        if (_host)
            EndMatch();
    }

    private static void EndMatch()
    {
        if (_game is null)
            return;
        _game.CurrentGameState.OnValueChanged -= StateChanged;
        _game = null;
        if (_epoch == 0)
        {
            Early.Clear();
            if (_arriving != 0)
            {
                _previous = _arriving;
                Await(0);
            }
            return;
        }
        // 同一连接重开时，上一局的迟到状态不能抢先成为新局首帧。
        _previous = _epoch;
        _epoch = 0;
        _phase = Phase.Off;
        _features = TaskFeatures.None;
        LastSight.Clear();
        TaskKick.Reset();
        // 视图复位可能同步开新局。只在仍未开局时回收旧房主状态，保留两步的异常。
        bool wasHost = _host;
        _host = false;
        var cleanup = new Cleanup();
        cleanup.Run(() => LocalView.Receive(default));
        if (wasHost && _epoch == 0)
            cleanup.Run(Plugin.Exit);
        cleanup.Finish();
    }

    // 开局三选一：1～3 选流派，4 请求候选。
    public static void RequestChoice(byte action)
    {
        if (!Roles || action is 0 or > 4)
            return;
        if (_host)
        {
            Plugin.RequestChoice(_network.LocalClientId, action);
            return;
        }
        using var packet = Packet(Message.Choice, sizeof(byte));
        packet.WriteByteSafe(action);
        Post(NetworkManager.ServerClientId, packet);
    }

    public static void RequestReport(MoleView view)
    {
        if (!Roles || !view.Valid)
            return;
        if (_host)
            Plugin.RequestReport(_network.LocalClientId, view);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Report, in view);
    }

    public static void ReportSight(ulong chefActor, ulong ratActor, double sampledAt, bool seen)
    {
        if (!Roles)
            return;
        var signal = new ScoutSignal { Chef = chefActor, Rat = ratActor, SampledAt = sampledAt, Seen = seen ? (byte)1 : (byte)0 };
        if (!signal.Valid(_network.ServerTime.Time))
            return;
        if (_host)
            RelaySight(_network.LocalClientId, signal);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Sight, in signal);
    }

    // 同一视野内可有多只侦察鼠。每个收件人分别去重，熄灭后仍记住时间以拒绝迟到的亮起。
    private static void RelaySight(ulong sender, in ScoutSignal signal)
    {
        if (Jobs.ScoutRecipient(sender, signal.Chef, signal.Rat) is not ulong to ||
            to == sender || !_network.ConnectedClients.ContainsKey(to) ||
            (LastSight.TryGetValue(to, out double last) && signal.SampledAt <= last))
            return;
        LastSight[to] = signal.SampledAt;
        if (to == _network.LocalClientId)
            ScoutAlert.Receive(signal.Chef, signal.Rat, signal.SampledAt, signal.Seen != 0);
        else
            SendPacket(to, Message.Sight, in signal);
    }

    public static void RequestExile(ExileReport report)
    {
        if (!Roles || !report.Valid)
            return;
        if (_host)
            Plugin.RequestExile(_network.LocalClientId, report);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Exile, in report);
    }

    public static void ReadyGamble(uint turn, ulong actor)
    {
        var ready = new GambleReady { Turn = turn, Actor = actor };
        if (!Roles || !ready.Valid)
            return;
        if (_host)
            Plugin.ReadyGamble(_network.LocalClientId, turn, actor);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Ready, in ready);
    }

    // 房主只给当事人单发本轮阶段。真碗的物权与占用仍由原版同步。
    public static void SendGamble(ulong to, GambleNotice notice)
    {
        if (!CanSend(to) || _phase != Phase.Match || !notice.Valid)
            return;
        if (to == _network.LocalClientId)
            GambleView.Receive(notice);
        else
            SendPacket(to, Message.Gamble, in notice);
    }

    // Tarot.Draw 在房主侧选出鼠方收件人。个人牌面按事件交付，不随周期帧重发。
    public static void SendTarot(ulong to, TarotResult result)
    {
        if (!CanSend(to) || _phase != Phase.Match || !result.Valid)
            return;
        if (to == _network.LocalClientId)
            Tarot.Receive(result);
        else
            SendPacket(to, Message.Card, in result);
    }

    public static void RequestCare(ulong actor, ulong target, double start, byte action, byte detail)
    {
        var care = new CareRequest { Actor = actor, Target = target, Start = start, Action = action, Detail = detail };
        if (!Roles || !care.Valid)
            return;
        if (_host)
            TrapSnare.Receive(_network.LocalClientId, care);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Care, in care);
    }

    public static void RequestSnare(ulong actor, uint turn, byte direction)
    {
        var answer = new SnareRequest { Actor = actor, Turn = turn, Direction = direction };
        if (!Roles || !answer.Valid)
            return;
        if (_host)
            CaughtTrap.Answer(_network.LocalClientId, actor, turn, direction);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Snare, in answer);
    }

    public static void RequestCage(ulong actor, ulong door, byte result)
    {
        var report = new CageReport { Actor = actor, Door = door, Result = result };
        if (!Roles || (_features & TaskFeatures.CageCheck) == 0 || !report.Valid)
            return;
        if (_host)
            CageCheck.Report(_network.LocalClientId, actor, door, result);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Cage, in report);
    }

    private const int SlipBytes = sizeof(ulong) + sizeof(byte);

    internal static void RequestSlip(ulong actor, SlipAction action)
    {
        if (!Roles)
            return;
        if (_host)
        {
            CageSlip.Receive(_network.LocalClientId, actor, action);
            return;
        }
        using var packet = Packet(Message.Slip, SlipBytes);
        packet.WriteValueSafe(actor);
        packet.WriteByteSafe((byte)action);
        Post(NetworkManager.ServerClientId, packet);
    }

    public static void RequestKitchen(byte action, ulong actor, ulong target, ulong held)
    {
        var request = new KitchenRequest { Action = action, Actor = actor, Target = target, Held = held };
        if (Epoch == 0 || !request.Valid)
            return;
        if (_host)
            ReceiveKitchen(_network.LocalClientId, request);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Kitchen, in request);
    }

    private static void ReceiveKitchen(ulong sender, in KitchenRequest request)
    {
        if (request.Action == 1)
            FlourTask.Receive(sender, request.Actor, (int)request.Target, request.Held);
        else
            NapkinTask.Receive(sender, request.Actor, request.Target, request.Held);
    }

    internal static bool PaperEnabled => (Features & TaskFeatures.Paper) != 0;

    public static void RequestPaper(ulong actor)
    {
        if (!PaperEnabled)
            return;
        if (_host)
            PaperTask.Receive(_network.LocalClientId, actor);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Paper, new PaperRequest { Actor = actor });
    }

    // 只有一个纸架。房主已经在本机播过，客机不需要鼠身或坐标。
    internal static void PaperPulled()
    {
        if (!_host || !PaperEnabled)
            return;
        using var packet = Packet(Message.Paper, 0);
        PostAll(packet);
    }

    public static void RequestKick(byte previous, ulong target, Vector3 direction)
    {
        var request = new KickRequest { Previous = previous, Target = target, X = direction.x, Y = direction.y, Z = direction.z };
        if ((Features & TaskFeatures.TaskKick) == 0 || !request.Valid)
            return;
        if (_host)
            KickAction.Receive(_network.LocalClientId, previous, target, direction);
        else
            SendPacket(NetworkManager.ServerClientId, Message.Kick, in request);
    }

    // 房主直接读本局次数。只有实际退回了进度才给客机厨师单发。
    public static void SendKickCounts(ulong to, byte bell, byte computer, byte paper)
    {
        if (CanSend(to) && (_features & TaskFeatures.TaskKick) != 0 && to != _network.LocalClientId)
            SendPacket(to, Message.KickCounts, new KickCounts { Bell = bell, Computer = computer, Paper = paper });
    }

    // 沿用踹机请求的目标编号。房主本机直接播放，广播只送给客机。
    public static void SabotageSound(ulong target)
    {
        if (!_host || (Features & TaskFeatures.TaskKick) == 0)
            return;
        using var packet = Packet(Message.SabotageSound, sizeof(ulong));
        packet.WriteValueSafe(target);
        PostAll(packet);
        KickSound.Play(target);
    }

    private static bool Loading => _network && !_network.IsHost && GameManager.instance &&
        GameManager.instance.CurrentGameState.Value == GameState.InitializingGame;

    private static void Receive(ulong sender, FastBufferReader reader)
    {
        HandleEarly();
        if (Loading)
        {
            if (sender == NetworkManager.ServerClientId)
            {
                WatchGame();
                Early.Add(Rest(reader));
            }
            return;
        }
        Handle(sender, reader);
    }

    private static void HandleEarly()
    {
        // 换场景后新包可能比首次 Update 先到。旧场景的整份队列和半份开局都要丢弃。
        if (_game is not null && !SameGame(GameManager.instance) && (_epoch == 0 || Loading))
            EndMatch();
        if (Early.Count == 0 || Loading)
            return;
        var packets = Early.ToArray();
        Early.Clear();
        foreach (byte[] packet in packets)
        {
            using var reader = new FastBufferReader(packet, Allocator.Temp);
            Handle(NetworkManager.ServerClientId, reader);
        }
    }

    private static void Handle(ulong sender, FastBufferReader reader)
    {
        if (!Playing)
            return;
        if (_network.IsHost)
        {
            if (_phase == Phase.Off || sender == _network.LocalClientId || !_network.ConnectedClients.ContainsKey(sender))
                return;
        }
        else if (sender != NetworkManager.ServerClientId)
            return;

        reader.ReadValueSafe(out uint epoch);
        if (epoch == 0 || (_epoch != 0 ? epoch != _epoch : epoch == _previous))
            return;
        reader.ReadByteSafe(out byte kind);
        if (_network.IsHost)
        {
            // 没开职业时仍接收任务操作。
            if (_phase == Phase.Match || (Message)kind is Message.Paper or Message.Kick or Message.Kitchen)
                FromPlayer(sender, (Message)kind, reader);
        }
        else if (_epoch == 0 || (Message)kind is Message.State or Message.Tasks)
            FromHost(epoch, (Message)kind, reader);
        else if (_phase == Phase.Match || (Message)kind is Message.Paper or Message.KickCounts or Message.SabotageSound)
            FromHost((Message)kind, reader);
    }

    // 房主收到的请求。身体、职业和冷却由各自的规则核对，这里只看数值是否成立。
    private static void FromPlayer(ulong sender, Message kind, FastBufferReader reader)
    {
        double now = _network.ServerTime.Time;
        switch (kind)
        {
            case Message.Press:
                reader.ReadValueSafe(out PressMessage press);
                if (press.Valid(now))
                    OnPress(sender, press.Read());
                break;
            case Message.Send:
                reader.ReadValueSafe(out ulong role);
                reader.ReadByteSafe(out byte code);
                Inbox?.OnSend(sender, role, code, Rest(reader));
                break;
            case Message.Sight:
                reader.ReadValueSafe(out ScoutSignal signal);
                if (signal.Valid(now))
                    RelaySight(sender, signal);
                break;
            case Message.Care:
                reader.ReadValueSafe(out CareRequest care);
                if (care.Valid)
                    TrapSnare.Receive(sender, care);
                break;
            case Message.Snare:
                reader.ReadValueSafe(out SnareRequest answer);
                if (answer.Valid)
                    CaughtTrap.Answer(sender, answer.Actor, answer.Turn, answer.Direction);
                break;
            case Message.Cage:
                reader.ReadValueSafe(out CageReport cage);
                if ((_features & TaskFeatures.CageCheck) != 0 && cage.Valid)
                    CageCheck.Report(sender, cage.Actor, cage.Door, cage.Result);
                break;
            case Message.Slip:
                if (reader.Length - reader.Position != SlipBytes)
                    return;
                reader.ReadValueSafe(out ulong bodyId);
                reader.ReadByteSafe(out byte slip);
                if (slip is >= (byte)SlipAction.Start and <= (byte)SlipAction.Stop)
                    CageSlip.Receive(sender, bodyId, (SlipAction)slip);
                break;
            case Message.Kitchen:
                if (reader.Length - reader.Position != FastBufferWriter.GetWriteSize<KitchenRequest>())
                    return;
                reader.ReadValueSafe(out KitchenRequest kitchen);
                if (kitchen.Valid)
                    ReceiveKitchen(sender, kitchen);
                break;
            case Message.Paper:
                if (!PaperEnabled || reader.Length - reader.Position != FastBufferWriter.GetWriteSize<PaperRequest>())
                    return;
                reader.ReadValueSafe(out PaperRequest paper);
                PaperTask.Receive(sender, paper.Actor);
                break;
            case Message.Kick:
                if ((_features & TaskFeatures.TaskKick) == 0 || reader.Length - reader.Position != FastBufferWriter.GetWriteSize<KickRequest>())
                    return;
                reader.ReadValueSafe(out KickRequest kick);
                if (kick.Valid)
                    KickAction.Receive(sender, kick.Previous, kick.Target, new Vector3(kick.X, kick.Y, kick.Z));
                break;
            case Message.Ready:
                reader.ReadValueSafe(out GambleReady ready);
                if (ready.Valid)
                    Plugin.ReadyGamble(sender, ready.Turn, ready.Actor);
                break;
            case Message.Exile:
                reader.ReadValueSafe(out ExileReport exile);
                if (exile.Valid)
                    Plugin.RequestExile(sender, exile);
                break;
            case Message.Report:
                reader.ReadValueSafe(out MoleView view);
                if (view.Valid)
                    Plugin.RequestReport(sender, view);
                break;
            case Message.Choice:
                reader.ReadByteSafe(out byte action);
                if (action is > 0 and <= 4)
                    Plugin.RequestChoice(sender, action);
                break;
        }
    }

    // 状态随时会来，数值只在进局前收一次。
    private static void FromHost(uint epoch, Message kind, FastBufferReader reader)
    {
        switch (kind)
        {
            case Message.Tasks:
                reader.ReadValueSafe(out TaskFrame tasks);
                if (ValidTasks(tasks) && AcceptFrame(epoch, tasks.Phase, tasks.Features))
                    LocalView.Receive(tasks.Expand());
                break;
            case Message.State:
                reader.ReadValueSafe(out StateMessage state);
                var frame = state.Read();
                if (frame.Phase == Phase.Off)
                {
                    if (_epoch != 0 && ValidOff(frame))
                        EndMatch();
                }
                else if (_epoch == 0 && frame.Phase == Phase.Match)
                {
                    Await(epoch);
                    _firstState = frame;
                    Arrive();
                }
                else if (ValidRoles(frame, _network.LocalClientId) && AcceptFrame(epoch, frame.Phase, frame.Features))
                    LocalView.Receive(frame);
                break;
            case Message.Numbers:
                if (reader.Length - reader.Position < FastBufferWriter.GetWriteSize<Tuning>())
                    break;
                reader.ReadValueSafe(out Tuning skills);
                if (!SkillRanges.Valid(skills) || ReadNumbers(reader) is not { } roles)
                    break;
                Await(epoch);
                _firstNumbers = (skills, roles);
                Arrive();
                break;
        }
    }

    private static void FromHost(Message kind, FastBufferReader reader)
    {
        ulong role;
        switch (kind)
        {
            case Message.Paper:
                if (PaperEnabled && reader.Position == reader.Length)
                    PaperTask.PullEffect();
                break;
            case Message.SabotageSound:
                if ((_features & TaskFeatures.TaskKick) == 0 || reader.Length - reader.Position != sizeof(ulong))
                    return;
                reader.ReadValueSafe(out ulong target);
                KickSound.Play(target);
                break;
            case Message.KickCounts:
                if ((_features & TaskFeatures.TaskKick) == 0 || reader.Length - reader.Position != FastBufferWriter.GetWriteSize<KickCounts>())
                    return;
                reader.ReadValueSafe(out KickCounts kicks);
                TaskKick.Receive(kicks.Bell, kicks.Computer, kicks.Paper);
                break;
            case Message.Signal:
                reader.ReadValueSafe(out role);
                reader.ReadValueSafe(out ulong owner);
                reader.ReadByteSafe(out byte code);
                Inbox?.OnSignal(role, owner, code, Rest(reader));
                break;
            case Message.Say:
                reader.ReadValueSafe(out role);
                Inbox?.OnSay(role, Encoding.UTF8.GetString(Rest(reader)));
                break;
            case Message.Refuse:
                reader.ReadValueSafe(out role);
                Inbox?.OnRefuse(role, Encoding.UTF8.GetString(Rest(reader)));
                break;
            case Message.Away:
                reader.ReadValueSafe(out ulong body);
                reader.ReadByteSafe(out byte away);
                Inbox?.OnAway(body, away != 0);
                break;
            case Message.Sight:
                reader.ReadValueSafe(out ScoutSignal signal);
                if (signal.Valid(_network.ServerTime.Time))
                    ScoutAlert.Receive(signal.Chef, signal.Rat, signal.SampledAt, signal.Seen != 0);
                break;
            case Message.Gamble:
                reader.ReadValueSafe(out GambleNotice notice);
                if (notice.Valid)
                    GambleView.Receive(notice);
                break;
            case Message.Card:
                reader.ReadValueSafe(out TarotResult result);
                if (result.Valid)
                    Tarot.Receive(result);
                break;
            case Message.Effect:
                reader.ReadValueSafe(out Cast cast);
                if (ValidCast(cast))
                    FieldEffects.Play(cast);
                break;
        }
    }

    private static void Await(uint epoch)
    {
        if (_arriving == epoch)
            return;
        if (epoch != 0)
            WatchGame();
        _arriving = epoch;
        _firstState = null;
        _firstNumbers = null;
    }

    private static void Arrive()
    {
        if (_firstState is not Frame frame || _firstNumbers is not var (skills, roles) ||
            !ValidRoles(frame, _network.LocalClientId, roles))
            return;
        Open(_arriving, Phase.Match, frame.Features);
        Tuning.Current = skills;
        LocalView.Receive(frame);
        Inbox?.OnNumbers(roles);
    }

    // 首份有效帧锁定本局模式和同步开关。
    private static bool AcceptFrame(uint epoch, Phase phase, TaskFeatures features)
    {
        if (_epoch != 0)
            return phase == _phase && features == _features;
        Open(epoch, phase, features);
        return true;
    }

    private static bool ValidOff(in Frame frame) => frame.Features == TaskFeatures.None &&
        frame.WispActorPlusOne == 0 && frame.Duel.Empty && frame.Exile.Empty && frame.GunRecallUntil == 0 &&
        frame.CageMultiplier == 0;

    private static bool ValidMatch(int layout, int progress, double until, TaskFeatures features)
    {
        if ((features & ~TaskFeatures.All) != 0 || !Seating.Valid(layout) || !ValidTime(until))
            return false;
#if RATLAB_TRIALS
        if (ServiceTask.Experimental)
            return TaskProgress.Valid(progress);
#endif
        return TaskProgress.ValidMatch(progress);
    }

    private static bool ValidTasks(in TaskFrame frame) => frame.Phase == Phase.Tasks &&
        (frame.Features & RoleOnly) == 0 &&
        ValidMatch(frame.Layout, frame.TaskProgress, frame.GoalLockUntil, frame.Features);

    // Wildcard 只参与房主抽签，客机收到当前技能或 None。剩余时间可以是无穷大，表示一直生效到自己收招。
    private static bool ValidRoles(in Frame frame, ulong recipient, IReadOnlyList<RoleValues> roles = null) =>
        frame.Phase == Phase.Match && ValidMatch(frame.Layout, frame.TaskProgress, frame.GoalLockUntil, frame.Features) &&
        (frame.Job is Job.None or Job.Chef or Job.Ghost || RoleKeys.Of(frame.Job) != 0) &&
        (frame.CageMultiplier == 0 || (frame.CageMultiplier is 2 or 4 or 6 &&
            frame.Job is not (Job.Chef or Job.Ghost))) &&
        // 全员看到同一只幽影。有目标时，仅本人帧会指向自己的身体。
        (frame.WispActorPlusOne == 0 || (frame.WispActorPlusOne - 1 == frame.Actor) == (frame.Job == Job.Wisp)) &&
        (frame.Job != Job.Mole || (frame.MoleOwnerPlusOne != 0 && frame.MoleOwnerPlusOne - 1 == recipient)) &&
        frame.Energy is >= 0 and < float.PositiveInfinity &&
        frame.Wait >= 0 && ValidTime(frame.Cooldown) && ValidTime(frame.EscapeLock) && ValidStruggle(frame, roles) &&
        (frame.Style == ChefStyle.None || RoleKeys.Of(frame.Style) != 0) &&
        (frame.Style != ChefStyle.Gambler || frame.Job == Job.Chef) && ValidDuel(frame) && ValidExile(frame) &&
        frame.Cue is >= Cue.None and <= Cue.Listening &&
        (frame.Cue != Cue.MoleDown || (frame.BoostUntil == 0 && ShepherdFrame(frame, recipient))) &&
        (frame.Style != ChefStyle.Shepherd || frame.BoostUntil == 0 || ShepherdFrame(frame, recipient)) &&
        frame.CarryBoost <= 35 && ValidTime(frame.CueUntil) && ValidTime(frame.RotationAt) && ValidTime(frame.CloakAt) &&
        frame.Cloak <= CloakPhase.Leaving && (frame.PuppetActor == 0 || frame.PuppetActor != frame.PuppetShell) &&
        frame.BoostUntil >= 0 && ValidTime(frame.HuntUntil) &&
        frame.HuntTier <= HuntRules.MaxRats && frame.TrapMeters is -1 or 0 or TrapSignal.Injury;

    private static bool ValidDuel(in Frame frame)
    {
        if (!frame.Duel.Valid)
            return false;
        if (frame.Style == ChefStyle.Gunslinger
            ? frame.Job != Job.Chef || !ValidTime(frame.GunRecallUntil)
            : frame.GunRecallUntil != 0)
            return false;
        // 取消时身体可能已经更换，仍须把双方送回，清理临时场景。
        if (!frame.Duel.InRoom)
            return true;
        if (frame.Job == Job.Chef)
            return frame.Style == ChefStyle.Gunslinger && frame.Actor == frame.Duel.Chef;
        return frame.Actor != frame.Duel.Chef && frame.Actor != frame.Duel.Gun &&
            (frame.Actor != frame.Duel.Rat || frame.Job != Job.Ghost);
    }

    private static bool ValidExile(in Frame frame)
    {
        if (!frame.Exile.Valid || (frame.Style == ChefStyle.Exile && frame.Job != Job.Chef))
            return false;
        if (frame.Exile.Empty)
            return true;
        if (!frame.Duel.Empty)
            return false;
        if (frame.Job == Job.Chef)
            return frame.Style == ChefStyle.Exile && frame.Actor == frame.Exile.Chef;
        return frame.Actor != frame.Exile.Chef &&
            (frame.Actor != frame.Exile.Rat || frame.Job is not (Job.Ghost or Job.Mole));
    }

    private static bool ValidStruggle(in Frame frame, IReadOnlyList<RoleValues> roles) => frame.Job switch
    {
        Job.Chef or Job.Ghost => frame.Struggle == 0,
        Job.Fighter when frame.Wait == 0 && frame.EscapeLock == 0 =>
            frame.Struggle >= 0 && frame.Struggle < (StruggleLimit != null ? StruggleLimit(roles) : 8),
        _ => frame.Struggle is 0 or 1
    };

    private static bool ShepherdFrame(in Frame frame, ulong recipient) =>
        frame.Job == Job.Chef && frame.Style == ChefStyle.Shepherd &&
        frame.MoleOwnerPlusOne != 0 && frame.MoleOwnerPlusOne - 1 != recipient;

    private static bool ValidTime(double time) => time >= 0 && time < double.PositiveInfinity;

    private static bool ValidCast(in Cast cast) => cast.Kind switch
    {
        EffectKind.Tug => cast.ValidTug,
        EffectKind.Trap => ValidTrap(cast),
        EffectKind.SnarePrompt => ValidPrompt(cast),
        EffectKind.Bowl or EffectKind.Away => ValidTime(cast.Start) && ValidPosition(cast) && cast.Yaw is >= 0 and < 360,
        EffectKind.MoleMark => ValidMoleMark(cast),
        EffectKind.ShepherdJump => cast.Start > 0 && ValidTime(cast.Start) &&
            (cast.Yaw == -1 ? cast.X == 0 && cast.Y == 0 && cast.Z == 0 :
                cast.Yaw is >= 0 and < 360 && ValidPosition(cast)),
        EffectKind.ExileRing or EffectKind.GambleRing => ValidTime(cast.Start) && ValidPosition(cast) &&
            cast.Yaw is ExileRingSignal.Lit or ExileRingSignal.Taken or ExileRingSignal.Empty,
        EffectKind.ExileFine => ValidTime(cast.Start) && cast.X == 0 && cast.Y == 0 && cast.Z == 0 && cast.Yaw is > 0 and <= 100,
        EffectKind.PoisonAlarm or EffectKind.ExileFailed =>
            cast.Yaw == 0 && ValidTime(cast.Start) && ValidPosition(cast),
        EffectKind.DuelWarning => cast.Start > 0 && ValidTime(cast.Start) &&
            cast.X == 0 && cast.Y == 0 && cast.Z == 0 && cast.Yaw == 0,
        EffectKind.NoCageSite or EffectKind.ExileReturned or EffectKind.WardenEnd or EffectKind.WardenHold or EffectKind.FighterStun =>
            ValidTime(cast.Start) && cast.X == 0 && cast.Y == 0 && cast.Z == 0 && cast.Yaw == 0,
        EffectKind.Scarecrow or EffectKind.Patrol or EffectKind.Alert or EffectKind.RecallStart or EffectKind.RecallLand or
            EffectKind.RecallBlocked => ValidTime(cast.Start) && ValidPosition(cast) && cast.Yaw is >= -360 and <= 360,
        EffectKind.Rat or EffectKind.Swapped or EffectKind.Swapping or EffectKind.NoSwap or
            EffectKind.ThunderDrop or EffectKind.Echo or EffectKind.ChefChoice => true,
        _ => false
    };

    private static bool ValidTrap(in Cast cast) => ValidTime(cast.Start) && cast.Yaw switch
    {
        TrapSignal.Mark => ValidPosition(cast),
        TrapSignal.Cry or 0 => cast.X == 0 && cast.Y == 0 && cast.Z == 0,
        TrapSignal.Injury => cast.X is >= 0 and <= 1 && cast.Y switch
        {
            0 or TrapSignal.Done => cast.Z is >= 0 and <= 8,
            1 or 2 or 5 or 6 => cast.Z is >= 0 and <= 30,
            _ => false
        },
        TrapSignal.Poison => cast.Y is 0 or 1 && cast.Z >= PoisonClock.Range.Min && cast.Z <= PoisonClock.Range.Max &&
            cast.X >= 0 && cast.X <= cast.Z,
        _ => false
    };

    private static bool ValidPrompt(in Cast cast) => cast.Start > 0 && ValidTime(cast.Start) && cast.Yaw == 0 &&
        (cast.X == 0 ? cast.Y == 0 && cast.Z == 0 :
            cast.X is >= 1 and <= SnareRequest.MaxTurn && cast.X == (uint)cast.X &&
            cast.Y is 1 or 2 or 3 or 4 && cast.Z is 0 or 1 or 2 or 3);

    private static bool ValidPosition(in Cast cast) =>
        cast.X is > float.NegativeInfinity and < float.PositiveInfinity &&
        cast.Y is > float.NegativeInfinity and < float.PositiveInfinity &&
        cast.Z is > float.NegativeInfinity and < float.PositiveInfinity;

    private static bool ValidMoleMark(in Cast cast) => cast.Start > 0 && ValidTime(cast.Start) && cast.Yaw switch
    {
        0 => ValidPosition(cast),
        1 => cast.X == 0 && cast.Y == 0 && cast.Z == 0,
        _ => false
    };

    // 只有共享效果允许省略收件人。Trap 的夹口和伤势公开，治疗进度仍可单发。
    private static bool CanBroadcast(EffectKind kind) => kind is
        EffectKind.Rat or EffectKind.Scarecrow or EffectKind.RecallStart or
        EffectKind.RecallLand or EffectKind.RecallBlocked or EffectKind.Trap or EffectKind.Alert or
        EffectKind.Patrol or EffectKind.Bowl or EffectKind.WardenEnd or EffectKind.WardenHold or
        EffectKind.Away or EffectKind.ExileRing or EffectKind.GambleRing;

    public static void Emit(Cast cast, ulong? recipient = null)
    {
        if (!Roles || !_host || !ValidCast(cast) || (!recipient.HasValue && !CanBroadcast(cast.Kind)))
            return;
        if (recipient is ulong to && to != _network.LocalClientId)
        {
            if (_network.ConnectedClients.ContainsKey(to))
                SendPacket(to, Message.Effect, in cast);
            return;
        }
        // 房主直接驱动机器厨师，姿态只给客机插值。
        if (cast.Kind != EffectKind.Patrol)
            FieldEffects.Play(cast);
        if (recipient.HasValue)
            return;

        using var packet = Packet(Message.Effect, FastBufferWriter.GetWriteSize<Cast>());
        packet.WriteValueSafe(in cast);
        PostAll(packet);
    }

    private static bool CanSend(ulong to) => _host && Epoch != 0 && _network.ConnectedClients.ContainsKey(to);

    public static void SendTasks(ulong to, TaskFrame value)
    {
        if (!CanSend(to) || _phase != Phase.Tasks || !ValidTasks(value) ||
            (value.Features != TaskFeatures.None && value.Features != _features))
            return;
        value.Features = _features;
        if (to == _network.LocalClientId)
            LocalView.Receive(value.Expand());
        else
            SendPacket(to, Message.Tasks, in value);
    }

    public static void Send(ulong to, Frame value)
    {
        if (!CanSend(to) ||
            (value.Phase == Phase.Off ? !ValidOff(value) : _phase != Phase.Match || !ValidRoles(value, to)))
            return;
        if (value.Phase != Phase.Off)
            value.Features = _features;
        if (to == _network.LocalClientId)
            LocalView.Receive(value);
        else
            SendPacket(to, Message.State, new StateMessage(value));
    }

    private static void SendPacket<T>(ulong to, Message kind, in T value) where T : unmanaged, INetworkSerializeByMemcpy
    {
        using var packet = Packet(kind, FastBufferWriter.GetWriteSize<T>());
        packet.WriteValueSafe(in value);
        Post(to, packet);
    }

    private static FastBufferWriter Packet(Message kind, int bodyBytes)
    {
        var packet = new FastBufferWriter(HeadBytes + bodyBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteByteSafe((byte)kind);
        return packet;
    }

    private static void Post(ulong to, FastBufferWriter packet) =>
        _messages.SendNamedMessage(Channel, to, packet, NetworkDelivery.ReliableSequenced);

    private static void PostAll(FastBufferWriter packet, NetworkDelivery delivery = NetworkDelivery.ReliableSequenced)
    {
        foreach (ulong id in _network.ConnectedClientsIds)
            if (id != _network.LocalClientId)
                _messages.SendNamedMessage(Channel, id, packet, delivery);
    }

    // 长度不写进正文，读到包尾为止。
    private static byte[] Rest(FastBufferReader reader)
    {
        byte[] data = new byte[reader.Length - reader.Position];
        reader.ReadBytesSafe(ref data, data.Length);
        return data;
    }
}
