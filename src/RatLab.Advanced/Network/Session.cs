using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>房主直接开局。客机从服务器的首份有效角色状态取得本局编号。</summary>
internal static class Session
{
    internal const string Channel = "ratlab.advanced.v39";
    private static readonly int FrameBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Frame>();
    private static readonly int CastBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Cast>();
    private static readonly int ReportBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<MoleView>();
    private static readonly int SightBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<ScoutSignal>();
    private static readonly int DuelBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<DuelRequest>();
    private static readonly int ExileBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<ExileReport>();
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
        if (!enabled || (features & ~TaskFeatures.All) != 0)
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
        LocalView.Receive(default);
        if (_host)
            Plugin.Exit();
        _host = false;
    }

    // 0 沿用原主技能。1～3 选择本局候选，4 表示厨师本人已能操作。
    public static void RequestAction(byte action = 0)
    {
        if (!Roles || action > 4)
            return;
        if (_host)
        {
            if (action == 0)
                Plugin.RequestAction(_network.LocalClientId);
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
        {
            Plugin.RequestReport(_network.LocalClientId, view);
            return;
        }
        using var packet = new FastBufferWriter(ReportBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in view);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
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
        {
            Plugin.RequestDuel(_network.LocalClientId, request);
            return;
        }
        using var packet = new FastBufferWriter(DuelBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in request);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet, NetworkDelivery.ReliableSequenced);
    }

    public static void RequestExile(ExileReport report)
    {
        if (!Roles || !report.Valid)
            return;
        if (_host)
        {
            Plugin.RequestExile(_network.LocalClientId, report);
            return;
        }
        using var packet = new FastBufferWriter(ExileBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in report);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet, NetworkDelivery.ReliableSequenced);
    }

    private static void Receive(ulong sender, FastBufferReader reader)
    {
        if (!Playing)
            return;
        int size = reader.Length - reader.Position;
        if (_network.IsHost)
        {
            if (_phase != Phase.Match || sender == _network.LocalClientId || !_network.ConnectedClients.ContainsKey(sender) ||
                (size != ActionBytes && size != AimedBytes && size != ReportBytes && size != SightBytes &&
                    size != DuelBytes && size != ExileBytes))
                return;
        }
        else if (sender != NetworkManager.ServerClientId ||
            (size != FrameBytes && (_phase != Phase.Match || (size != CastBytes && size != SightBytes))))
            return;

        reader.ReadValueSafe(out uint epoch);
        if (epoch == 0 || (_epoch != 0 ? epoch != _epoch : epoch == _previous || size != FrameBytes))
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
            if (size == ExileBytes)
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
                if (action == 0)
                    Plugin.RequestAction(sender);
                else if (action <= 4)
                    Plugin.RequestChoice(sender, action);
            }
            return;
        }

        if (size == CastBytes)
        {
            reader.ReadValueSafe(out Cast cast);
            if (ValidCast(cast))
                FieldEffects.Play(cast);
            return;
        }

        reader.ReadValueSafe(out Frame frame);
        if (frame.Phase == Phase.Off)
        {
            if (_epoch != 0 && ValidOff(frame))
                EndMatch();
            return;
        }
        // 首帧锁定本局模式和任务开关，后续帧不得改变。
        if ((_epoch != 0 && (frame.Phase != _phase || frame.Features != _features)) ||
            !ValidMatch(frame, _network.LocalClientId))
            return;
        if (_epoch == 0)
            Open(epoch, frame.Phase, frame.Features);
        LocalView.Receive(frame);
    }

    private static bool ValidOff(in Frame frame) => frame.Features == TaskFeatures.None &&
        frame.WispActorPlusOne == 0 && frame.Duel.Empty && frame.Exile.Empty && frame.GunRecallUntil == 0 &&
        frame.CageMultiplier == 0;

    private static bool ValidMatch(in Frame frame, ulong recipient) =>
        (frame.Features & ~TaskFeatures.All) == 0 && Seating.Valid(frame.Layout) &&
        TaskProgress.Valid(frame.TaskProgress) && ValidTime(frame.GoalLockUntil) &&
        (frame.Phase == Phase.Tasks ? NoRoles(frame) : frame.Phase == Phase.Match && ValidRoles(frame, recipient));

    // 纯任务局只发送身体编号、布局、任务进度、暂停时刻和内容开关。
    private static bool NoRoles(in Frame f) =>
        f.Job == Job.None && f.Style == ChefStyle.None && f.TrapMeters == -1 && f.BreathWait == -1 &&
        f.BoostUntil == 0 && f.EscapeLock == 0 && f.Wait == 0 && f.GripLock == 0 && f.Cooldown == 0 &&
        f.Cue == Cue.None && f.Sequence == 0 && f.X == 0 && f.Y == 0 && f.Z == 0 && f.CueUntil == 0 &&
        f.WispActorPlusOne == 0 && f.HiddenUntil == 0 && f.BreathCharge == 0 && f.Energy == 0 && f.Struggle == 0 &&
        f.MoveWait == 0 && f.CageSite == 0 && f.CloakActor == 0 && f.CloakAt == 0 && f.Cloak == CloakPhase.None &&
        f.RotationAt == 0 && f.CarryBoost == 0 && f.PuppetActor == 0 && f.PuppetShell == 0 &&
        f.MoleOwnerPlusOne == 0 && f.HuntUntil == 0 && f.HuntTier == 0 && f.Duel.Empty && f.Exile.Empty &&
        f.GunRecallUntil == 0 && f.CageMultiplier == 0 && f.Tuning.Equals(Tuning.Defaults);

    // Wildcard 只参与房主抽签，客机收到当前技能或 None。
    private static bool ValidRoles(in Frame frame, ulong recipient) =>
        frame.Job is >= Job.None and <= Job.Mole or Job.Wisp &&
        (frame.CageMultiplier == 0 || (frame.CageMultiplier is 2 or 4 or 6 &&
            frame.Job is not (Job.Chef or Job.Ghost or Job.Mole))) &&
        // 全员看到同一只幽影鼠。有目标时，仅本人帧会指向自己的身体。
        (frame.WispActorPlusOne == 0 || (frame.WispActorPlusOne - 1 == frame.Actor) == (frame.Job == Job.Wisp)) &&
        (frame.Job == Job.Chef ? ValidTime(frame.HiddenUntil) : frame.HiddenUntil == 0) &&
        (frame.Job != Job.Mole || (frame.MoleOwnerPlusOne != 0 && frame.MoleOwnerPlusOne - 1 == recipient)) &&
        frame.Energy is >= 0 and < float.PositiveInfinity &&
        ValidTime(frame.Wait) && ValidTime(frame.Cooldown) && ValidTime(frame.EscapeLock) && ValidStruggle(frame) &&
        frame.Style is >= ChefStyle.Listen and <= ChefStyle.Exile && ValidDuel(frame) && ValidExile(frame) &&
        frame.Cue is >= Cue.None and <= Cue.Listening &&
        (frame.Cue != Cue.MoleDown || (frame.BoostUntil == 0 && ShepherdFrame(frame, recipient))) &&
        (frame.Job != Job.Chef || frame.BoostUntil == 0 || ShepherdFrame(frame, recipient)) &&
        frame.CarryBoost <= 35 && ValidTime(frame.CueUntil) && ValidTime(frame.RotationAt) && ValidTime(frame.CloakAt) &&
        frame.Cloak <= CloakPhase.Leaving && (frame.PuppetActor == 0 || frame.PuppetActor != frame.PuppetShell) &&
        ValidTime(frame.BoostUntil) && ValidTime(frame.HuntUntil) &&
        frame.HuntTier <= HuntRules.MaxRats && frame.TrapMeters is -1 or (>= 0 and <= SnareRules.Distance) &&
        ValidTuning(frame.Tuning);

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

    private static bool ValidTuning(in Tuning tuning) => tuning.GlideSpeed <= 100 && tuning.GlideSprint <= 100 &&
        tuning.ScoutRest <= 60 && tuning.SpiritRest <= 60 &&
        tuning.ScoutRecharge is >= 1 and <= 20 && tuning.SpiritRecharge is >= 1 and <= 20 &&
        tuning.PuppetCost is >= Tuning.PuppetCostMin and <= Tuning.PuppetCostMax &&
        tuning.PuppetDrainTenths is >= Tuning.PuppetDrainTenthsMin and <= Tuning.PuppetDrainTenthsMax &&
        tuning.PuppetCd is >= Tuning.PuppetCdMin and <= Tuning.PuppetCdMax &&
        tuning.FighterTugs is >= Tuning.FighterTugsMin and <= Tuning.FighterTugsMax && tuning.FighterTugs % 2 == 0 &&
        tuning.HuntSeconds is >= Tuning.HuntSecondsMin and <= Tuning.HuntSecondsMax &&
        tuning.HuntSpeed is >= Tuning.HuntSpeedMin and <= Tuning.HuntSpeedMax &&
        tuning.HuntPressure is >= Tuning.HuntPressureMin and <= Tuning.HuntPressureMax &&
        tuning.CloakCd is >= Tuning.CloakCdMin and <= Tuning.CloakCdMax &&
        tuning.CloakEnterTenths is >= Tuning.CloakEnterTenthsMin and <= Tuning.CloakEnterTenthsMax &&
        tuning.CloakExitTenths is >= Tuning.CloakExitTenthsMin and <= Tuning.CloakExitTenthsMax &&
        tuning.CloakSlow is >= Tuning.CloakSlowMin and <= Tuning.CloakSlowMax &&
        tuning.CloakSpeed is >= Tuning.CloakSpeedMin and <= Tuning.CloakSpeedMax &&
        tuning.DuelSeconds is >= Tuning.DuelSecondsMin and <= Tuning.DuelSecondsMax &&
        tuning.DuelShots is >= Tuning.DuelShotsMin and <= Tuning.DuelShotsMax &&
        tuning.DuelStunTenths is >= Tuning.DuelStunTenthsMin and <= Tuning.DuelStunTenthsMax &&
        tuning.GunRecallCd is >= Tuning.GunRecallCdMin and <= Tuning.GunRecallCdMax &&
        tuning.ExileSeconds is >= Tuning.ExileSecondsMin and <= Tuning.ExileSecondsMax &&
        tuning.ExileMissCost is >= Tuning.ExileMissCostMin and <= Tuning.ExileMissCostMax &&
        tuning.WispOpacity is >= Tuning.WispOpacityMin and <= Tuning.WispOpacityMax &&
        tuning.WispFullTenths is >= Tuning.WispFullTenthsMin and <= Tuning.WispFullTenthsMax &&
        tuning.MoleSwapTenths is >= Tuning.MoleSwapTenthsMin and <= Tuning.MoleSwapTenthsMax &&
        tuning.MoleFood is >= Tuning.MoleFoodMin and <= Tuning.MoleFoodMax &&
        tuning.MoleBoost is >= Tuning.MoleBoostMin and <= Tuning.MoleBoostMax &&
        tuning.ListenScanTenths is >= Tuning.ListenScanTenthsMin and <= Tuning.ListenScanTenthsMax &&
        tuning.ListenFollow is >= Tuning.ListenFollowMin and <= Tuning.ListenFollowMax &&
        tuning.ListenCastTenths is >= Tuning.ListenCastTenthsMin and <= Tuning.ListenCastTenthsMax &&
        tuning.ListenRootTenths is >= Tuning.ListenRootTenthsMin and <= Tuning.ListenRootTenthsMax &&
        tuning.ListenExtraCd is >= Tuning.ListenExtraCdMin and <= Tuning.ListenExtraCdMax &&
        tuning.HuntIntervalTenths is >= Tuning.HuntIntervalTenthsMin and <= Tuning.HuntIntervalTenthsMax &&
        tuning.HuntMarkerTenths is >= Tuning.HuntMarkerTenthsMin and <= Tuning.HuntMarkerTenthsMax &&
        tuning.PatrolSpeedTenths is >= Tuning.PatrolSpeedTenthsMin and <= Tuning.PatrolSpeedTenthsMax &&
        tuning.PatrolChaseTenths is >= Tuning.PatrolChaseTenthsMin and <= Tuning.PatrolChaseTenthsMax;

    private static bool ValidTime(double time) => time >= 0 && time < double.PositiveInfinity;

    private static bool ValidCast(in Cast cast) => cast.Kind switch
    {
        EffectKind.Tug => cast.ValidTug,
        EffectKind.MoleMark => ValidMoleMark(cast),
        EffectKind.ShepherdJump => cast.Start > 0 && ValidTime(cast.Start) &&
            (cast.Yaw == -1 ? cast.X == 0 && cast.Y == 0 && cast.Z == 0 :
                cast.Yaw is >= 0 and < 360 && ValidPosition(cast)),
        EffectKind.PoisonAlarm or EffectKind.ExileFailed =>
            cast.Yaw == 0 && ValidTime(cast.Start) && ValidPosition(cast),
        EffectKind.NoCageSite => ValidTime(cast.Start) && cast.X == 0 && cast.Y == 0 && cast.Z == 0 && cast.Yaw == 0,
        EffectKind.Scarecrow or EffectKind.Patrol or EffectKind.RecallStart or EffectKind.RecallLand or
            EffectKind.RecallBlocked => ValidTime(cast.Start) && ValidPosition(cast) && cast.Yaw is >= -360 and <= 360,
        _ => cast.Kind is >= EffectKind.Rat and <= EffectKind.ChefChoice
    };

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

    public static void Emit(Cast cast, ulong? recipient = null)
    {
        if (!Roles || !_host || !ValidCast(cast) ||
            (!recipient.HasValue && cast.Kind is EffectKind.Tug or EffectKind.MoleMark or EffectKind.ShepherdJump or
                EffectKind.PoisonAlarm or EffectKind.ExileFailed or EffectKind.NoCageSite))
            return;
        // 房主直接驱动机器厨师，姿态只给客机插值。与放置、折返共用有序消息。
        if (cast.Kind != EffectKind.Patrol && (!recipient.HasValue || recipient == _network.LocalClientId))
        {
            FieldEffects.Play(cast);
            if (recipient.HasValue)
                return;
        }
        using var packet = new FastBufferWriter(CastBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in cast);
        foreach (ulong id in _network.ConnectedClientsIds)
            if (id != _network.LocalClientId && (!recipient.HasValue || id == recipient))
                _messages.SendNamedMessage(Channel, id, packet, NetworkDelivery.ReliableSequenced);
    }

    public static void Send(ulong to, Frame value)
    {
        if (Epoch == 0 || !_host || !_network.ConnectedClients.ContainsKey(to) ||
            (value.Phase == Phase.Off ? !ValidOff(value) : value.Phase != _phase || !ValidMatch(value, to)))
            return;
        if (value.Phase != Phase.Off)
            value.Features = _features;
        if (to == _network.LocalClientId)
        {
            LocalView.Receive(value);
            return;
        }
        using var packet = new FastBufferWriter(FrameBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in value);
        _messages.SendNamedMessage(Channel, to, packet, NetworkDelivery.ReliableSequenced);
    }
}
