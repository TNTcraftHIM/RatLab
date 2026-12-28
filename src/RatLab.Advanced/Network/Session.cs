using System;
using Unity.Collections;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>房主直接开局。客机从服务器的首份有效角色状态取得本局编号。</summary>
internal static class Session
{
    internal const string Channel = "ratlab.advanced.v22";
    private static readonly int FrameBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Frame>();
    private static readonly int CastBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Cast>();
    private static readonly int ReportBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<MoleView>();
    private static readonly int MealBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<MealIntent>();
    private const int ActionBytes = sizeof(uint) + sizeof(byte);
    private const int AimedBytes = sizeof(uint) + sizeof(float);
    private static NetworkManager _network;
    private static CustomMessagingManager _messages;
    private static GameManager _game;
    private static bool _host;
    private static uint _epoch, _previous;

    // 本地物理步可能早于 Poll。连接、世界或主客身份变化后，旧帧立即失效。
    internal static uint Epoch => _epoch != 0 && Playing ? _epoch : 0;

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
            Jobs.EndStruggle(id);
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

    public static bool BeginMatch(bool enabled)
    {
        Poll();
        if (!Playing || !_network.IsHost)
            return false;
        // 即便两局之间没有轮询到大厅，关闭进阶也必须结束上一局。
        EndMatch();
        if (!enabled)
            return false;
        uint epoch;
        do
        {
            epoch = unchecked((uint)Guid.NewGuid().GetHashCode());
        }
        while (epoch == 0 || epoch == _previous);
        Open(epoch);
        return true;
    }

    private static void Open(uint epoch)
    {
        _epoch = epoch;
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
        LocalView.Receive(default);
        if (_host)
            Plugin.Exit();
        _host = false;
    }

    // 0 沿用原主技能。1～3 选择本局候选，4 表示厨师本人已能操作。
    public static void RequestAction(byte action = 0)
    {
        if (Epoch == 0 || action > 4)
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
        if (Epoch == 0 || _host || !(yaw >= 0 && yaw < 360))
            return;
        using var packet = new FastBufferWriter(AimedBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(yaw);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    public static void RequestMeal(MealIntent meal)
    {
        if (Epoch == 0 || !meal.Valid)
            return;
        if (_host)
        {
            Plugin.RequestMeal(_network.LocalClientId, meal);
            return;
        }
        using var packet = new FastBufferWriter(MealBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in meal);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    public static void RequestReport(MoleView view)
    {
        if (Epoch == 0 || !view.Valid)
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

    private static void Receive(ulong sender, FastBufferReader reader)
    {
        if (!Playing)
            return;
        int size = reader.Length - reader.Position;
        if (_network.IsHost)
        {
            if (_epoch == 0 || sender == _network.LocalClientId || !_network.ConnectedClients.ContainsKey(sender) ||
                (size != ActionBytes && size != AimedBytes && size != MealBytes && size != ReportBytes))
                return;
        }
        else if (sender != NetworkManager.ServerClientId || (size != FrameBytes && size != CastBytes))
            return;

        reader.ReadValueSafe(out uint epoch);
        if (epoch == 0 || (_epoch != 0 ? epoch != _epoch : epoch == _previous || size != FrameBytes))
            return;

        if (_network.IsHost)
        {
            if (size == ReportBytes)
            {
                reader.ReadValueSafe(out MoleView view);
                if (view.Valid)
                    Plugin.RequestReport(sender, view);
            }
            else if (size == MealBytes)
            {
                reader.ReadValueSafe(out MealIntent meal);
                if (meal.Valid)
                    Plugin.RequestMeal(sender, meal);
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
            if (cast.Kind is >= EffectKind.Rat and <= EffectKind.ShepherdSwap ||
                (cast.Kind == EffectKind.MoleMark && ValidMoleMark(cast)))
                FieldEffects.Play(cast);
            return;
        }

        reader.ReadValueSafe(out Frame frame);
        if (frame.Phase == Phase.Off && _epoch != 0)
        {
            EndMatch();
            return;
        }
        if (!ValidMatch(frame, _network.LocalClientId))
            return;
        if (_epoch == 0)
            Open(epoch);
        LocalView.Receive(frame);
    }

    // Wildcard 只参与房主抽签，客机收到当前技能或 None。
    private static bool ValidMatch(in Frame frame, ulong recipient) => frame.Phase == Phase.Match &&
        frame.Job is >= Job.None and <= Job.Strongman &&
        (frame.Job != Job.Mole || (frame.MoleOwnerPlusOne != 0 && frame.MoleOwnerPlusOne - 1 == recipient)) &&
        (frame.Job != Job.Strongman || frame.Energy is >= 0 and <= Tuning.MaxPower) &&
        frame.Style is >= ChefStyle.Listen and <= ChefStyle.None && Seating.Valid(frame.Layout) &&
        frame.Cue is >= Cue.None and <= Cue.Devour && TaskProgress.Valid(frame.TaskProgress) &&
        (frame.Cue != Cue.MoleDown || (frame.BoostUntil == 0 && ShepherdFrame(frame, recipient))) &&
        (frame.Job != Job.Chef || frame.BoostUntil == 0 || ShepherdFrame(frame, recipient)) &&
        frame.CarryBoost <= 35 && ValidTime(frame.CueUntil) && ValidTime(frame.RotationAt) && ValidTime(frame.CloakAt) &&
        frame.Cloak <= CloakPhase.Leaving && (frame.PuppetActor == 0 || frame.PuppetActor != frame.PuppetShell) &&
        ValidTime(frame.BoostUntil) && ValidTime(frame.GoalLockUntil) && ValidTime(frame.HuntUntil) &&
        frame.HuntTier <= HuntRules.MaxRats && frame.TrapMeters is -1 or (>= 0 and <= SnareRules.Distance) &&
        ValidTuning(frame.Tuning);

    private static bool ShepherdFrame(in Frame frame, ulong recipient) =>
        frame.Job == Job.Chef && frame.Style == ChefStyle.Shepherd &&
        frame.MoleOwnerPlusOne != 0 && frame.MoleOwnerPlusOne - 1 != recipient;

    private static bool ValidTuning(in Tuning tuning) => tuning.GlideSpeed <= 100 && tuning.GlideSprint <= 100 &&
        tuning.PuppetCost is >= Tuning.PuppetCostMin and <= Tuning.PuppetCostMax &&
        tuning.PuppetDrainTenths is >= Tuning.PuppetDrainTenthsMin and <= Tuning.PuppetDrainTenthsMax &&
        tuning.PuppetCd is >= Tuning.PuppetCdMin and <= Tuning.PuppetCdMax &&
        tuning.StrongCd is >= Tuning.StrongCdMin and <= Tuning.StrongCdMax &&
        tuning.StrongTugs is >= 1 and <= 30 &&
        tuning.PullCost is >= Tuning.PullCostMin and <= Tuning.PullCostMax &&
        tuning.StrongCost is >= Tuning.StrongCostMin and <= Tuning.StrongCostMax &&
        tuning.HuntSeconds is >= Tuning.HuntSecondsMin and <= Tuning.HuntSecondsMax &&
        tuning.HuntSpeed is >= Tuning.HuntSpeedMin and <= Tuning.HuntSpeedMax &&
        tuning.HuntPressure is >= Tuning.HuntPressureMin and <= Tuning.HuntPressureMax;

    private static bool ValidTime(double time) => time >= 0 && time < double.PositiveInfinity;

    private static bool ValidMoleMark(in Cast cast) => cast.Start > 0 && ValidTime(cast.Start) && cast.Yaw switch
    {
        0 => cast.X is > float.NegativeInfinity and < float.PositiveInfinity &&
             cast.Y is > float.NegativeInfinity and < float.PositiveInfinity &&
             cast.Z is > float.NegativeInfinity and < float.PositiveInfinity,
        1 => cast.X == 0 && cast.Y == 0 && cast.Z == 0,
        _ => false
    };

    public static void Emit(Cast cast, ulong? recipient = null)
    {
        if (Epoch == 0 || !_host || (cast.Kind == EffectKind.MoleMark && (!recipient.HasValue || !ValidMoleMark(cast))))
            return;
        if (!recipient.HasValue || recipient == _network.LocalClientId)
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
                _messages.SendNamedMessage(Channel, id, packet);
    }

    public static void Send(ulong to, Frame value)
    {
        if (Epoch == 0 || !_host || !_network.ConnectedClients.ContainsKey(to) ||
            (value.Phase != Phase.Off && !ValidMatch(value, to)))
            return;
        if (to == _network.LocalClientId)
        {
            LocalView.Receive(value);
            return;
        }
        using var packet = new FastBufferWriter(FrameBytes, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in value);
        _messages.SendNamedMessage(Channel, to, packet);
    }
}
