using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using RatLab.Advanced;
using RatLab.API;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

// 对局消息的拼包和拆包。每条依次是局次编号、种类和正文，长度和偏移都从结构算。
internal static partial class Scenarios
{
    private const int Head = sizeof(uint) + sizeof(byte);
    private static readonly int FrameBytes = Size<StateMessage>(), TaskFrameBytes = Size<TaskFrame>();

    private static readonly Dictionary<Type, Message> Kinds = new()
    {
        [typeof(StateMessage)] = Message.State,
        [typeof(TaskFrame)] = Message.Tasks,
        [typeof(Tuning)] = Message.Numbers,
        [typeof(Cast)] = Message.Effect,
        [typeof(GambleNotice)] = Message.Gamble,
        [typeof(TarotResult)] = Message.Card,
        [typeof(PressMessage)] = Message.Press,
        [typeof(MoleView)] = Message.Report,
        [typeof(ExileReport)] = Message.Exile,
        [typeof(GambleReady)] = Message.Ready,
        [typeof(CareRequest)] = Message.Care,
        [typeof(SnareRequest)] = Message.Snare,
        [typeof(CageReport)] = Message.Cage,
        [typeof(PaperRequest)] = Message.Paper,
        [typeof(KickRequest)] = Message.Kick,
        [typeof(KickCounts)] = Message.KickCounts,
        [typeof(KitchenRequest)] = Message.Kitchen,
        [typeof(ScoutSignal)] = Message.Sight
    };

    private static int Size<T>() where T : unmanaged => Head + Marshal.SizeOf<T>();

    private static int At<T>(string field) where T : unmanaged => Head + Marshal.OffsetOf<T>(field).ToInt32() +
        (typeof(T) == typeof(Frame) ? Marshal.OffsetOf<StateMessage>(nameof(StateMessage.Frame)).ToInt32() : 0);

    private static bool Is<T>(byte[] bytes) => bytes[4] == (byte)Kinds[typeof(T)];

    private static bool IsState(byte[] bytes) => (Message)bytes[4] is Message.State or Message.Tasks;

    // Both snapshot formats carry the same two-byte mask at different offsets.
    private static int FeaturesOffset(byte[] snapshot) => Is<TaskFrame>(snapshot)
        ? At<TaskFrame>(nameof(TaskFrame.Features)) : At<Frame>(nameof(Frame.Features));

    private static byte[] WithFeatures(byte[] snapshot, TaskFeatures features)
    {
        var copy = (byte[])snapshot.Clone();
        BitConverter.GetBytes((ushort)features).CopyTo(copy, FeaturesOffset(snapshot));
        return copy;
    }

    private static byte[] ActionPacket<T>(T payload) where T : unmanaged, INetworkSerializeByMemcpy
    {
        using var packet = new FastBufferWriter(Size<T>(), Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteByteSafe((byte)Kinds[typeof(T)]);
        packet.WriteValueSafe(in payload);
        return packet.Data;
    }

    private static byte[] Command(byte command) =>
        BitConverter.GetBytes(_epoch).Concat(new[] { (byte)Message.Choice, command }).ToArray();

    private static byte[] SabotagePacket(ulong target) =>
        BitConverter.GetBytes(_epoch).Concat(new[] { (byte)Message.SabotageSound }).Concat(BitConverter.GetBytes(target)).ToArray();

    // How many refusals the host sent since a mark, or -1 if it sent anything else.
    private static int Refusals(int from) => Bus.Sent.Skip(from).All(m => m.Bytes[4] == (byte)Message.Refuse)
        ? Bus.Sent.Count - from : -1;

    private static void Request(ulong id, byte command) => Bus.Inject(id, Command(command));

    private static void PressChefSkill(ulong id, ChefStyle style)
    {
        if (Registered(style.ToString()) is not { } role)
        {
            Request(id, 0);
            return;
        }
        var lens = GameCamera.instance.Cam.transform;
        Bus.Inject(id, PressPacket(role.Key, Net.ServerTime.Time, lens.position, lens.forward));
    }

    private static byte[] PressPacket(ulong role, double at, Vector3 eye, Vector3 aim, ulong target = 0) =>
        ActionPacket(new PressMessage(new RolePress(role, at, eye, aim, target)));

    private static byte[] ListenPacket()
    {
        var lens = GameCamera.instance.Cam.transform;
        return PressPacket(RoleKeys.Of(ChefStyle.Listen), Net.ServerTime.Time, lens.position, lens.forward);
    }

    private static void PressListen(ulong id) => Bus.Inject(id, ListenPacket());

    private static byte[] MediumPacket(ulong target = 0)
    {
        var lens = GameCamera.instance.Cam.transform;
        return PressPacket(RoleKeys.Of(Job.Medium), Net.ServerTime.Time, lens.position, lens.forward, target);
    }

    private static void PressMedium(ulong id, ulong target = 0) => Bus.Inject(id, MediumPacket(target));

    // One press of the Taunt key. The stock taunt always goes out. A registered role reads its own press after it,
    // unless a chef holds the rat and the role leaves that press to the struggle.
    private static void PressTaunt(this RatController rat)
    {
        bool held = rat.IsHeldByChef;
        rat.TauntServerRpc();
        if (_advanced == null)
            return;
        var plugin = _advanced.GetType().Assembly;
        object Ask(string type, string method, object value) => plugin.GetType("RatLab.Advanced." + type, throwOnError: true)
            .GetMethod(method, BindingFlags.Static | BindingFlags.NonPublic, null, new[] { value.GetType() }, null)
            .Invoke(null, new[] { value });
        if (Ask("RoleRuntime", "Of", Ask("Jobs", "Assigned", rat.OwnerClientId)) is not RatLab.API.Role role ||
            (held && !(bool)Ask("RoleGate", "TakesTug", role)))
            return;
        // The host reads its own key and ignores packets from itself. Refresh the view target first as LateUpdate does.
        if (rat.OwnerClientId == Net.LocalClientId)
        {
            plugin.GetType("RatLab.Advanced.RoleRuntime", throwOnError: true)
                .GetMethod("TickView", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Ask("RoleRuntime", "Press", role);
            return;
        }
        var camera = rat.FirstPersonCameraPosition;
        Bus.Inject(rat.OwnerClientId, PressPacket(role.Key, Net.ServerTime.Time, camera.position, camera.forward));
    }

    private static byte[] PuppetPacket(RatController rat, ulong targetPlusOne, double? at = null,
        Vector3? eye = null, Vector3? aim = null)
    {
        var camera = rat.FirstPersonCameraPosition;
        return PressPacket(RoleKeys.Of(Job.Puppeteer), at ?? Net.ServerTime.Time,
            eye ?? camera.position, aim ?? camera.forward, targetPlusOne);
    }

    private static void PressPuppet(this RatController rat, NetworkObject target = null)
    {
        rat.TauntServerRpc();
        if (rat.OwnerClientId == Net.LocalClientId)
        {
            var plugin = _advanced.GetType().Assembly;
            var runtime = plugin.GetType("RatLab.Advanced.RoleRuntime", throwOnError: true);
            runtime.GetMethod("TickView", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            runtime.GetMethod("Press", BindingFlags.Static | BindingFlags.NonPublic, null, new[] { typeof(RatLab.API.Role) }, null)
                .Invoke(null, new object[] { Registered("Puppeteer") });
            return;
        }
        Bus.Inject(rat.OwnerClientId, PuppetPacket(rat, target ? target.NetworkObjectId + 1 : 0));
    }

    private static byte[] AimedRequest(float yaw)
    {
        double angle = yaw * Math.PI / 180;
        return PressPacket(RoleKeys.Of(Job.Trickster), NetworkManager.Singleton.ServerTime.Time, default,
            new Vector3((float)Math.Sin(angle), 0, (float)Math.Cos(angle)));
    }

    private static float Heading(byte[] press)
    {
        var aim = Decode<PressMessage>(press).Read().Aim;
        return Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
    }

    private static byte[] DrawPacket(PlayerController target, double at) =>
        PressPacket(RoleKeys.Of(Job.Tarot), at, default, Vector3.forward, target.NetworkObjectId + 1);

    // 挑战和落圈是一次按键，决斗里的每一枪另外发。
    private static byte[] DuelPacket(ulong target, byte shot = 0, double until = 0, ChefStyle style = ChefStyle.Gunslinger)
    {
        var lens = GameCamera.instance.Cam.transform;
        if (shot == 0)
            return PressPacket(RoleKeys.Of(style), NetworkManager.Singleton.ServerTime.Time, lens.position, lens.forward,
                style == ChefStyle.Exile ? 0 : target + 1);
        var request = new DuelRequest
        {
            Target = target,
            X = lens.position.x,
            Y = lens.position.y,
            Z = lens.position.z,
            Dx = lens.forward.x,
            Dy = lens.forward.y,
            Dz = lens.forward.z,
            Shot = shot,
            Until = until
        };
        return BitConverter.GetBytes(_epoch).Concat(new[] { (byte)Message.Send })
            .Concat(BitConverter.GetBytes(RoleKeys.Of(style))).Concat(new byte[] { 1 }).Concat(RoleData.Pack(request)).ToArray();
    }

    private static T Body<T>(byte[] bytes) where T : unmanaged, INetworkSerializeByMemcpy
    {
        var reader = new FastBufferReader(bytes);
        reader.ReadValueSafe(out uint epoch);
        reader.ReadByteSafe(out byte kind);
        if (epoch != _epoch || kind != (byte)Kinds[typeof(T)])
            throw new InvalidOperationException($"Stale or foreign {typeof(T).Name} packet.");
        reader.ReadValueSafe(out T value);
        return value;
    }

    private static T Decode<T>(byte[] bytes) where T : unmanaged, INetworkSerializeByMemcpy
    {
        if (typeof(T) == typeof(Frame))
            return (T)(object)Decode<StateMessage>(bytes).Read();
        if (bytes.Length != Size<T>())
            throw new InvalidOperationException($"Incomplete {typeof(T).Name} packet.");
        return Body<T>(bytes);
    }

    // Only wire snapshots can be compact. The HUD probe records the full state drawn by LocalView.
    private static Frame DecodeSnapshot(byte[] bytes) =>
        Is<TaskFrame>(bytes) ? Decode<TaskFrame>(bytes).Expand() : Decode<Frame>(bytes);

    // 本局锁定的数值，开局发一次。后面跟着各职业自己的数值。
    private static byte[] NumbersPacket() =>
        Bus.Sent.Last(m => m.Channel == TestProtocol.Channel && Is<Tuning>(m.Bytes)).Bytes;
    private static Tuning Locked() => Body<Tuning>(NumbersPacket());

    // A registered role's own number, named "role.number" like its setting.
    private static int Locked(string name)
    {
        int dot = name.IndexOf('.');
        var role = Registered(name.Substring(0, dot));
        return LockedValues(role.Key)[role.Numbers.TakeWhile(number => number.Key != name.Substring(dot + 1)).Count()];
    }

    private static int[] LockedValues(ulong roleKey)
    {
        var reader = new FastBufferReader(NumbersPacket().Skip(Size<Tuning>()).ToArray());
        while (true)
        {
            reader.ReadValueSafe(out ulong key);
            reader.ReadValueSafe(out int count);
            var values = new int[count];
            for (int i = 0; i < count; i++)
                reader.ReadValueSafe(out values[i]);
            if (key == roleKey)
                return values;
        }
    }

    // 客机凑齐数值和首份状态才进局。给每个新局次的首份状态先补上房主真的发过的那一份数值。
    private static void DeliverNumbers(CustomMessagingManager messages)
    {
        byte[] numbers = (byte[])NumbersPacket().Clone();
        uint delivered = 0;
        messages.Injecting = (from, bytes, channel) =>
        {
            if (from != 0 || channel != TestProtocol.Channel || bytes[4] != (byte)Message.State)
                return;
            uint epoch = BitConverter.ToUInt32(bytes, 0);
            if (epoch == delivered)
                return;
            delivered = epoch;
            BitConverter.GetBytes(epoch).CopyTo(numbers, 0);
            messages.Inject(0, numbers);
        };
    }
}
