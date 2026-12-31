using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>房主直接开局。客机从服务器的首份有效职业或任务帧取得本局编号。</summary>
internal static class Session
{
    // 旧房主可能先发角色帧，客机不能只依靠房主的版本核对。
    internal const string Channel = "ratlab.advanced." + RatLab.API.Panel.Version;
    // 离体归位仍用 0。单独标记真死后的借尸，避免迟到的归位键消耗还魂机会。
    internal const byte Afterlife = 5;
    private const TaskFeatures RoleOnly = TaskFeatures.CageCheck | TaskFeatures.FastPoison | TaskFeatures.PoisonTraps;
    private static readonly int FrameBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Frame>();
    private static readonly int TaskFrameBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<TaskFrame>();
    private static readonly int CastBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Cast>();
    private static readonly int ReportBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<MoleView>();
    private static readonly int SightBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<ScoutSignal>();
    private static readonly int DuelBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<DuelRequest>();
    private static readonly int ExileBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<ExileReport>();
    private static readonly int ReadyBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<GambleReady>();
    private static readonly int GambleNoticeBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<GambleNotice>();
    private static readonly int TarotRequestBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<TarotRequest>();
    private static readonly int TarotResultBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<TarotResult>();
    private static readonly int PuppetBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<PuppetRequest>();
    private static readonly int CareBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<CareRequest>();
    private static readonly int SnareBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<SnareRequest>();
    private static readonly int CageReportBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<CageReport>();
    private const int ActionBytes = sizeof(uint) + sizeof(byte);
    private const int AimedBytes = sizeof(uint) + sizeof(float);
    private static NetworkManager _network;
    private static CustomMessagingManager _messages;
    private static GameManager _game;
    private static bool _host;
    private static uint _epoch, _previous;
    private static Phase _phase;
    private static TaskFeatures _features;
    private static readonly Dictionary<ulong, double> LastSight = new();

    // 本地物理步可能早于 Poll。连接、世界或主客身份变化后，旧帧立即失效。
    internal static uint Epoch => _epoch != 0 && Playing ? _epoch : 0;
    internal static bool Roles => _phase == Phase.Match && Epoch != 0;
    internal static TaskFeatures Features => Epoch == 0 ? TaskFeatures.None : _features;

    private static bool Playing
    {
        get
        {
            var game = GameManager.instance;
            return _network && ReferenceEquals(_network, NetworkManager.Singleton) && _network.IsConnectedClient &&
                !_network.ShutdownInProgress && _messages == _network.CustomMessagingManager &&
                game && game.IsSpawned && ReferenceEquals(game.NetworkManager, _network) &&
                (_epoch == 0 || (ReferenceEquals(_game, game) && _host == _network.IsHost)) &&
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
        // 判题用房主的线色。首帧发出前只尝试一次，不能在已经咬线后换色。
        if ((features & TaskFeatures.Cables) != 0 && !LocalView.ApplyWires())
            _features &= ~TaskFeatures.Cables;
        // 号码和便签都就绪后才向客机启用，失败时整局沿用原版号码。
        if ((features & TaskFeatures.Phone) != 0 && !LocalView.ApplyPhone())
            _features &= ~TaskFeatures.Phone;
        return true;
    }

    private static void Open(uint epoch, Phase phase, TaskFeatures features)
    {
        _epoch = epoch;
        _phase = phase;
        _features = features;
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
        if (_epoch == 0)
            return;
        _game.CurrentGameState.OnValueChanged -= StateChanged;
        _game = null;
        // 同一连接重开时，上一局的迟到状态不能抢先成为新局首帧。
        _previous = _epoch;
        _epoch = 0;
        _phase = Phase.Off;
        _features = TaskFeatures.None;
        LastSight.Clear();
        // 视图复位可能同步开新局。只在仍未开局时回收旧房主状态，保留两步的异常。
        bool wasHost = _host;
        _host = false;
        var cleanup = new Cleanup();
        cleanup.Run(() => LocalView.Receive(default));
        if (wasHost && _epoch == 0)
            cleanup.Run(Plugin.Exit);
        cleanup.Finish();
    }

    // 0 为厨师主技能或离体归位，1～3 选流派，4 请求候选，5 为死后借尸。
    public static void RequestAction(byte action = 0)
    {
        if (!Roles || action > Afterlife)
            return;
        if (_host)
        {
            if (action is 0 or Afterlife)
                Plugin.RequestAction(_network.LocalClientId, action == Afterlife);
            else
                Plugin.RequestChoice(_network.LocalClientId, action);
            return;
        }
        using var packet = new FastBufferWriter(ActionBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteByteSafe(action);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    public static void RequestAimed(float yaw)
    {
        if (!Roles || _host || !(yaw >= 0 && yaw < 360))
            return;
        using var packet = new FastBufferWriter(AimedBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(yaw);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    public static void RequestReport(MoleView view)
    {
        if (!Roles || !view.Valid)
            return;
        if (_host)
            Plugin.RequestReport(_network.LocalClientId, view);
        else
            SendPacket(NetworkManager.ServerClientId, in view);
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
            SendSight(NetworkManager.ServerClientId, signal);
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
            SendSight(to, signal);
    }

    private static void SendSight(ulong to, in ScoutSignal signal)
    {
        using var packet = new FastBufferWriter(SightBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in signal);
        _messages.SendNamedMessage(Channel, to, packet, NetworkDelivery.ReliableSequenced);
    }

    public static void RequestDuel(DuelRequest request)
    {
        if (!Roles || !request.Valid)
            return;
        if (_host)
            Plugin.RequestDuel(_network.LocalClientId, request);
        else
            SendPacket(NetworkManager.ServerClientId, in request);
    }

    public static void RequestExile(ExileReport report)
    {
        if (!Roles || !report.Valid)
            return;
        if (_host)
            Plugin.RequestExile(_network.LocalClientId, report);
        else
            SendPacket(NetworkManager.ServerClientId, in report);
    }

    public static void ReadyGamble(uint turn, ulong actor)
    {
        var ready = new GambleReady { Turn = turn, Actor = actor };
        if (!Roles || !ready.Valid)
            return;
        if (_host)
            Plugin.ReadyGamble(_network.LocalClientId, turn, actor);
        else
            SendPacket(NetworkManager.ServerClientId, in ready);
    }

    public static void RequestTarot(ulong caster, ulong target, double at)
    {
        var request = new TarotRequest { Caster = caster, Target = target, At = at };
        if (!Roles || !request.Valid(_network.ServerTime.Time))
            return;
        if (_host)
            Plugin.RequestTarot(_network.LocalClientId, caster, target, at);
        else
            SendPacket(NetworkManager.ServerClientId, in request);
    }

    // 房主本人沿用本地嘲讽，只有远端需要提交原版准星选中的物品。
    public static void RequestPuppet(PuppetRequest request)
    {
        if (Roles && !_host && request.Valid(_network.ServerTime.Time))
            SendPacket(NetworkManager.ServerClientId, in request);
    }

    // 房主只给当事人单发本轮阶段。真碗的物权与占用仍由原版同步。
    public static void SendGamble(ulong to, GambleNotice notice)
    {
        if (!CanSend(to) || _phase != Phase.Match || !notice.Valid)
            return;
        if (to == _network.LocalClientId)
            GambleView.Receive(notice);
        else
            SendPacket(to, in notice);
    }

    // Tarot.Draw 在房主侧选出鼠方收件人。个人牌面按事件交付，不随周期帧重发。
    public static void SendTarot(ulong to, TarotResult result)
    {
        if (!CanSend(to) || _phase != Phase.Match || !result.Valid)
            return;
        if (to == _network.LocalClientId)
            Tarot.Receive(result);
        else
            SendPacket(to, in result);
    }

    public static void RequestCare(ulong actor, ulong target, double start, byte action, byte detail)
    {
        var care = new CareRequest { Actor = actor, Target = target, Start = start, Action = action, Detail = detail };
        if (!Roles || !care.Valid)
            return;
        if (_host)
            TrapSnare.Receive(_network.LocalClientId, care);
        else
            SendPacket(NetworkManager.ServerClientId, in care);
    }

    public static void RequestSnare(ulong actor, uint turn, byte direction)
    {
        var answer = new SnareRequest { Actor = actor, Turn = turn, Direction = direction };
        if (!Roles || !answer.Valid)
            return;
        if (_host)
            CaughtTrap.Answer(_network.LocalClientId, actor, turn, direction);
        else
            SendPacket(NetworkManager.ServerClientId, in answer);
    }

    public static void RequestCage(ulong actor, ulong door, byte result)
    {
        var report = new CageReport { Actor = actor, Door = door, Result = result };
        if (!Roles || (_features & TaskFeatures.CageCheck) == 0 || !report.Valid)
            return;
        if (_host)
            CageCheck.Report(_network.LocalClientId, actor, door, result);
        else
            SendPacket(NetworkManager.ServerClientId, in report);
    }

    private static void Receive(ulong sender, FastBufferReader reader)
    {
        if (!Playing)
            return;
        int size = reader.Length - reader.Position;
        bool isFrame = size == FrameBytes || size == TaskFrameBytes;
        if (_network.IsHost)
        {
            if (_phase != Phase.Match || sender == _network.LocalClientId || !_network.ConnectedClients.ContainsKey(sender))
                return;
            if (size != ActionBytes && size != AimedBytes &&
                size != ReportBytes && size != SightBytes && size != DuelBytes && size != ExileBytes &&
                size != ReadyBytes && size != TarotRequestBytes && size != PuppetBytes &&
                size != CareBytes && size != SnareBytes && size != CageReportBytes)
                return;
        }
        else if (sender != NetworkManager.ServerClientId ||
            (!isFrame && (_phase != Phase.Match || (size != CastBytes && size != SightBytes &&
                size != GambleNoticeBytes && size != TarotResultBytes))))
            return;

        reader.ReadValueSafe(out uint epoch);
        if (epoch == 0 || (_epoch != 0 ? epoch != _epoch : epoch == _previous || !isFrame))
            return;

        if (size == SightBytes)
        {
            reader.ReadValueSafe(out ScoutSignal signal);
            if (!signal.Valid(_network.ServerTime.Time))
                return;
            if (_host)
                RelaySight(sender, signal);
            else
                ScoutAlert.Receive(signal.Chef, signal.Rat, signal.SampledAt, signal.Seen != 0);
            return;
        }

        if (_network.IsHost)
        {
            if (size == CareBytes)
            {
                reader.ReadValueSafe(out CareRequest care);
                if (care.Valid)
                    TrapSnare.Receive(sender, care);
            }
            else if (size == SnareBytes)
            {
                reader.ReadValueSafe(out SnareRequest answer);
                if (answer.Valid)
                    CaughtTrap.Answer(sender, answer.Actor, answer.Turn, answer.Direction);
            }
            else if (size == CageReportBytes)
            {
                reader.ReadValueSafe(out CageReport report);
                if ((_features & TaskFeatures.CageCheck) != 0 && report.Valid)
                    CageCheck.Report(sender, report.Actor, report.Door, report.Result);
            }
            else if (size == ReadyBytes)
            {
                reader.ReadValueSafe(out GambleReady ready);
                if (ready.Valid)
                    Plugin.ReadyGamble(sender, ready.Turn, ready.Actor);
            }
            else if (size == TarotRequestBytes)
            {
                reader.ReadValueSafe(out TarotRequest tarot);
                if (tarot.Valid(_network.ServerTime.Time))
                    Plugin.RequestTarot(sender, tarot.Caster, tarot.Target, tarot.At);
            }
            else if (size == PuppetBytes)
            {
                reader.ReadValueSafe(out PuppetRequest puppet);
                if (puppet.Valid(_network.ServerTime.Time))
                    Plugin.RequestPuppet(sender, puppet);
            }
            else if (size == ExileBytes)
            {
                reader.ReadValueSafe(out ExileReport report);
                if (report.Valid)
                    Plugin.RequestExile(sender, report);
            }
            else if (size == DuelBytes)
            {
                reader.ReadValueSafe(out DuelRequest request);
                if (request.Valid)
                    Plugin.RequestDuel(sender, request);
            }
            else if (size == ReportBytes)
            {
                reader.ReadValueSafe(out MoleView view);
                if (view.Valid)
                    Plugin.RequestReport(sender, view);
            }
            else if (size == AimedBytes)
            {
                reader.ReadValueSafe(out float yaw);
                if (yaw >= 0 && yaw < 360)
                    Plugin.RequestAimed(sender, yaw);
            }
            else
            {
                reader.ReadByteSafe(out byte action);
                if (action is 0 or Afterlife)
                    Plugin.RequestAction(sender, action == Afterlife);
                else if (action <= 4)
                    Plugin.RequestChoice(sender, action);
            }
            return;
        }

        if (size == GambleNoticeBytes)
        {
            reader.ReadValueSafe(out GambleNotice notice);
            if (notice.Valid)
                GambleView.Receive(notice);
            return;
        }

        if (size == TarotResultBytes)
        {
            reader.ReadValueSafe(out TarotResult result);
            if (result.Valid)
                Tarot.Receive(result);
            return;
        }

        if (size == CastBytes)
        {
            reader.ReadValueSafe(out Cast cast);
            if (ValidCast(cast))
                FieldEffects.Play(cast);
            return;
        }

        if (size == TaskFrameBytes)
        {
            reader.ReadValueSafe(out TaskFrame tasks);
            if (ValidTasks(tasks) && AcceptFrame(epoch, tasks.Phase, tasks.Features))
                LocalView.Receive(tasks.Expand());
            return;
        }

        reader.ReadValueSafe(out Frame frame);
        if (frame.Phase == Phase.Off)
        {
            if (_epoch != 0 && ValidOff(frame))
                EndMatch();
            return;
        }
        if (ValidRoles(frame, _network.LocalClientId) && AcceptFrame(epoch, frame.Phase, frame.Features))
            LocalView.Receive(frame);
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

    private static bool ValidMatch(int layout, int progress, double until, TaskFeatures features) =>
        (features & ~TaskFeatures.All) == 0 && Seating.Valid(layout) && TaskProgress.Valid(progress) && ValidTime(until);

    private static bool ValidTasks(in TaskFrame frame) => frame.Phase == Phase.Tasks &&
        (frame.Features & RoleOnly) == 0 &&
        ValidMatch(frame.Layout, frame.TaskProgress, frame.GoalLockUntil, frame.Features);

    // Wildcard 只参与房主抽签，客机收到当前技能或 None。
    private static bool ValidRoles(in Frame frame, ulong recipient) =>
        frame.Phase == Phase.Match && ValidMatch(frame.Layout, frame.TaskProgress, frame.GoalLockUntil, frame.Features) &&
        frame.Job is >= Job.None and <= Job.Mole or Job.Wisp or Job.Tarot &&
        (frame.CageMultiplier == 0 || (frame.CageMultiplier is 2 or 4 or 6 &&
            frame.Job is not (Job.Chef or Job.Ghost))) &&
        // 全员看到同一只幽影。有目标时，仅本人帧会指向自己的身体。
        (frame.WispActorPlusOne == 0 || (frame.WispActorPlusOne - 1 == frame.Actor) == (frame.Job == Job.Wisp)) &&
        (frame.Job == Job.Chef ? ValidTime(frame.HiddenUntil) : frame.HiddenUntil == 0) &&
        (frame.Job != Job.Mole || (frame.MoleOwnerPlusOne != 0 && frame.MoleOwnerPlusOne - 1 == recipient)) &&
        frame.Energy is >= 0 and < float.PositiveInfinity &&
        ValidTime(frame.Wait) && ValidTime(frame.Cooldown) && ValidTime(frame.EscapeLock) && ValidStruggle(frame) &&
        frame.Style is >= ChefStyle.Listen and <= ChefStyle.Gambler &&
        (frame.Style != ChefStyle.Gambler || frame.Job == Job.Chef) && ValidDuel(frame) && ValidExile(frame) &&
        frame.Cue is >= Cue.None and <= Cue.Listening &&
        (frame.Cue != Cue.MoleDown || (frame.BoostUntil == 0 && ShepherdFrame(frame, recipient))) &&
        (frame.Job != Job.Chef || frame.BoostUntil == 0 || ShepherdFrame(frame, recipient)) &&
        frame.CarryBoost <= 35 && ValidTime(frame.CueUntil) && ValidTime(frame.RotationAt) && ValidTime(frame.CloakAt) &&
        frame.Cloak <= CloakPhase.Leaving && (frame.PuppetActor == 0 || frame.PuppetActor != frame.PuppetShell) &&
        ValidTime(frame.BoostUntil) && ValidTime(frame.HuntUntil) &&
        frame.HuntTier <= HuntRules.MaxRats && frame.TrapMeters is -1 or 0 or TrapSignal.Injury &&
        SkillRanges.Valid(frame.Tuning);

    private static bool ValidDuel(in Frame frame)
    {
        // 首帧通过校验后才会安装本局参数，不能用接收端旧的弹数上限。
        if (!frame.Duel.ValidFor(frame.Tuning.DuelShots))
            return false;
        if (frame.Style == ChefStyle.Gunslinger
            ? frame.Job != Job.Chef || !ValidTime(frame.GunRecallUntil)
            : frame.GunRecallUntil != 0)
            return false;
        // 取消时身体可能已经更换，仍须把双方送回，清理临时场景。
        if (frame.Duel.Phase != DuelPhase.Active)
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

    private static bool ValidStruggle(in Frame frame) => frame.Job switch
    {
        Job.Chef or Job.Ghost => frame.Struggle == 0,
        Job.Fighter when frame.Wait == 0 && frame.EscapeLock == 0 =>
            frame.Struggle >= 0 && frame.Struggle < frame.Tuning.FighterTugs,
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
        EffectKind.ExileRing => ValidTime(cast.Start) && ValidPosition(cast) &&
            cast.Yaw is ExileRingSignal.Lit or ExileRingSignal.Taken or ExileRingSignal.Empty,
        EffectKind.PoisonAlarm or EffectKind.ExileFailed =>
            cast.Yaw == 0 && ValidTime(cast.Start) && ValidPosition(cast),
        EffectKind.NoCageSite or EffectKind.ExileReturned or EffectKind.WardenEnd or EffectKind.WardenHold =>
            ValidTime(cast.Start) && cast.X == 0 && cast.Y == 0 && cast.Z == 0 && cast.Yaw == 0,
        EffectKind.Scarecrow or EffectKind.Patrol or EffectKind.Alert or EffectKind.RecallStart or EffectKind.RecallLand or
            EffectKind.RecallBlocked => ValidTime(cast.Start) && ValidPosition(cast) && cast.Yaw is >= -360 and <= 360,
        _ => cast.Kind is >= EffectKind.Rat and <= EffectKind.ChefChoice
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
        EffectKind.Rat or EffectKind.Scarecrow or EffectKind.Breath or EffectKind.RecallStart or
        EffectKind.RecallLand or EffectKind.RecallBlocked or EffectKind.Trap or EffectKind.Alert or
        EffectKind.Patrol or EffectKind.Bowl or EffectKind.WardenEnd or EffectKind.WardenHold or
        EffectKind.Away or EffectKind.ExileRing;

    public static void Emit(Cast cast, ulong? recipient = null)
    {
        if (!Roles || !_host || !ValidCast(cast) || (!recipient.HasValue && !CanBroadcast(cast.Kind)))
            return;
        if (recipient is ulong to && to != _network.LocalClientId)
        {
            if (_network.ConnectedClients.ContainsKey(to))
                SendPacket(to, in cast);
            return;
        }
        // 房主直接驱动机器厨师，姿态只给客机插值。
        if (cast.Kind != EffectKind.Patrol)
            FieldEffects.Play(cast);
        if (recipient.HasValue)
            return;

        using var packet = new FastBufferWriter(CastBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in cast);
        foreach (ulong id in _network.ConnectedClientsIds)
            if (id != _network.LocalClientId)
                _messages.SendNamedMessage(Channel, id, packet, NetworkDelivery.ReliableSequenced);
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
            SendPacket(to, in value);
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
            SendPacket(to, in value);
    }

    private static void SendPacket<T>(ulong to, in T value) where T : unmanaged, INetworkSerializeByMemcpy
    {
        using var packet = new FastBufferWriter(sizeof(uint) + FastBufferWriter.GetWriteSize<T>(), Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in value);
        _messages.SendNamedMessage(Channel, to, packet, NetworkDelivery.ReliableSequenced);
    }
}
