using System;
using Unity.Collections;
using Unity.Netcode;

namespace RatLab.Advanced;

/// <summary>房主直接开局。客机从服务器的首份有效角色状态取得本局编号。</summary>
internal static class Session
{
    internal const string Channel = "ratlab.advanced.v12";
    private static readonly int FrameBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Frame>();
    private static readonly int CastBytes = sizeof(uint) + FastBufferWriter.GetWriteSize<Cast>();
    private const int ActionBytes = sizeof(uint) + sizeof(byte);
    private const int DecoyBytes = sizeof(uint) + sizeof(float);
    private static NetworkManager _network;
    private static CustomMessagingManager _messages;
    private static uint _previous;

    internal static uint Epoch { get; private set; }

    private static bool Playing => _network && _network == NetworkManager.Singleton && _network.IsConnectedClient &&
        !_network.ShutdownInProgress && GameManager.instance && GameManager.instance.CurrentGameState.Value == GameState.InGame &&
        GameManager.instance.GameModeVar.Value == GameMode.Versus && !GameManager.instance.InTestModeVar.Value &&
        GameManager.instance.CurrentGameResult.Value == GameResult.None;

    public static void Poll()
    {
        var net = NetworkManager.Singleton;
        var current = net && net.IsConnectedClient && !net.ShutdownInProgress ? net.CustomMessagingManager : null;
        if (_messages != current)
        {
            ClearMatch();
            _previous = 0;
            _messages?.UnregisterNamedMessageHandler(Channel);
            _network = current == null ? null : net;
            _messages = current;
            _messages?.RegisterNamedMessageHandler(Channel, Receive);
        }
        if (Epoch != 0 && !Playing)
            ClearMatch();
    }

    public static bool BeginMatch(bool enabled)
    {
        Poll();
        if (!Playing || !_network.IsHost)
            return false;
        // 即便两局之间没有轮询到大厅，关闭进阶也必须结束上一局。
        ClearMatch();
        if (!enabled)
            return false;
        do
        {
            Epoch = unchecked((uint)Guid.NewGuid().GetHashCode());
        }
        while (Epoch == 0 || Epoch == _previous);
        return true;
    }

    private static void ClearMatch()
    {
        if (Epoch == 0)
            return;
        // 同一连接重开时，上一局的迟到状态不能抢先成为新局首帧。
        _previous = Epoch;
        Epoch = 0;
        FieldEffects.Clear();
    }

    public static void RequestAction()
    {
        if (Epoch == 0 || !Playing)
            return;
        if (_network.IsHost)
        {
            Plugin.RequestAction(_network.LocalClientId);
            return;
        }
        using var packet = new FastBufferWriter(ActionBytes, Allocator.Temp);
        packet.WriteValueSafe(Epoch);
        packet.WriteByteSafe(0);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    public static void RequestDecoy(float yaw)
    {
        if (Epoch == 0 || !Playing || _network.IsHost || !(yaw >= 0 && yaw < 360))
            return;
        using var packet = new FastBufferWriter(DecoyBytes, Allocator.Temp);
        packet.WriteValueSafe(Epoch);
        packet.WriteValueSafe(yaw);
        _messages.SendNamedMessage(Channel, NetworkManager.ServerClientId, packet);
    }

    private static void Receive(ulong sender, FastBufferReader reader)
    {
        if (!Playing)
            return;
        int size = reader.Length - reader.Position;
        if (_network.IsHost)
        {
            if (Epoch == 0 || sender == _network.LocalClientId || !_network.ConnectedClients.ContainsKey(sender) ||
                (size != ActionBytes && size != DecoyBytes))
                return;
        }
        else if (sender != NetworkManager.ServerClientId || (size != FrameBytes && size != CastBytes))
            return;

        reader.ReadValueSafe(out uint epoch);
        if (epoch == 0 || (Epoch != 0 ? epoch != Epoch : epoch == _previous || size != FrameBytes))
            return;

        if (_network.IsHost)
        {
            if (size == DecoyBytes)
            {
                reader.ReadValueSafe(out float yaw);
                if (yaw >= 0 && yaw < 360)
                    Plugin.RequestDecoy(sender, yaw);
            }
            else
            {
                reader.ReadByteSafe(out byte action);
                if (action == 0)
                    Plugin.RequestAction(sender);
            }
            return;
        }

        if (size == CastBytes)
        {
            reader.ReadValueSafe(out Cast cast);
            if (cast.Kind is >= EffectKind.Rat and <= EffectKind.Springboard)
                FieldEffects.Play(cast);
            return;
        }

        reader.ReadValueSafe(out Frame frame);
        if (frame.Phase == Phase.Off && Epoch != 0)
        {
            ClearMatch();
            LocalView.Receive(default);
            return;
        }
        if (frame.Phase != Phase.Match || !ValidRole(frame) ||
            frame.Style is < ChefStyle.Listen or > ChefStyle.None || !Seating.Valid(frame.Layout) ||
            frame.Cue is < Cue.None or > Cue.Quiet || frame.HuntPhase is < 0 or > 3 ||
            frame.Ovens is < OvenProgress.Off or > OvenProgress.Done)
            return;
        Epoch = epoch;
        LocalView.Receive(frame);
    }

    // Wildcard 只参与房主抽签，客机收到当前技能或 None。
    private static bool ValidRole(in Frame frame) => frame.Job is >= Job.None and <= Job.Spring &&
        frame.CarryBoost <= 35 &&
        frame.RotationAt >= 0 && frame.RotationAt < double.PositiveInfinity;

    public static void Emit(Cast cast, ulong? recipient = null)
    {
        if (Epoch == 0 || !Playing || !_network.IsHost)
            return;
        if (!recipient.HasValue || recipient == _network.LocalClientId)
        {
            FieldEffects.Play(cast);
            if (recipient.HasValue)
                return;
        }
        using var packet = new FastBufferWriter(CastBytes, Allocator.Temp);
        packet.WriteValueSafe(Epoch);
        packet.WriteValueSafe(in cast);
        foreach (ulong id in _network.ConnectedClientsIds)
            if (id != _network.LocalClientId && (!recipient.HasValue || id == recipient))
                _messages.SendNamedMessage(Channel, id, packet);
    }

    public static void Send(ulong to, Frame value)
    {
        if (Epoch == 0 || !Playing || !_network.IsHost || !_network.ConnectedClients.ContainsKey(to) || !ValidRole(value))
            return;
        if (to == _network.LocalClientId)
        {
            LocalView.Receive(value);
            return;
        }
        using var packet = new FastBufferWriter(FrameBytes, Allocator.Temp);
        packet.WriteValueSafe(Epoch);
        packet.WriteValueSafe(in value);
        _messages.SendNamedMessage(Channel, to, packet);
    }
}
