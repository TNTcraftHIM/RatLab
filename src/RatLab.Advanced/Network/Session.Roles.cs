using System;
using System.Collections.Generic;
using System.Text;
using RatLab.API;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 职业底子收发的消息。收件人是本机时直接交给 Inbox，不走网络。
internal static partial class Session
{
    internal static readonly IRoleWire Wire = new RoleWire();
    // 由运行职业的代码在启动时填上。
    internal static IRoleInbox Inbox { get; set; }

    private sealed class RoleWire : IRoleWire
    {
        public void Press(in RolePress press)
        {
            if (!Roles)
                return;
            if (_host)
                OnPress(_network.LocalClientId, press);
            else
                SendPacket(NetworkManager.ServerClientId, Message.Press, new PressMessage(press));
        }

        public void Send(ulong role, byte code, byte[] data)
        {
            if (!Roles)
                return;
            if (_host)
            {
                OnSend(_network.LocalClientId, role, code, data);
                return;
            }
            using var packet = Packet(Message.Send, sizeof(ulong) + sizeof(byte) + data.Length);
            packet.WriteValueSafe(role);
            packet.WriteByteSafe(code);
            packet.WriteBytesSafe(data);
            Post(NetworkManager.ServerClientId, packet);
        }

        // 数据的 256 字节上限在 RoleData.Pack 里，超了当场抛错，到不了这里。
        public void Signal(ulong to, ulong role, ulong owner, byte code, byte[] data)
        {
            // 收件人可能刚掉线。
            if (!CanSend(to) || !Roles)
                return;
            if (to == _network.LocalClientId)
            {
                Inbox?.OnSignal(role, owner, code, data);
                return;
            }
            using var packet = SignalPacket(role, owner, code, data);
            Post(to, packet);
        }

        public void SignalAll(ulong role, ulong owner, byte code, byte[] data)
        {
            if (!Roles || !_host)
                return;
            using (var packet = SignalPacket(role, owner, code, data))
                PostAll(packet);
            Inbox?.OnSignal(role, owner, code, data);
        }

        private static FastBufferWriter SignalPacket(ulong role, ulong owner, byte code, byte[] data)
        {
            var packet = Packet(Message.Signal, 2 * sizeof(ulong) + sizeof(byte) + data.Length);
            packet.WriteValueSafe(role);
            packet.WriteValueSafe(owner);
            packet.WriteByteSafe(code);
            packet.WriteBytesSafe(data);
            return packet;
        }

        public void Say(ulong to, ulong role, string key)
        {
            if (!CanSend(to) || !Roles)
                return;
            if (to == _network.LocalClientId)
            {
                Inbox?.OnSay(role, key);
                return;
            }
            byte[] text = Encoding.UTF8.GetBytes(key);
            using var packet = Packet(Message.Say, sizeof(ulong) + text.Length);
            packet.WriteValueSafe(role);
            packet.WriteBytesSafe(text);
            Post(to, packet);
        }

        public void Numbers(IReadOnlyList<RoleValues> roles)
        {
            if (!Roles || !_host)
                return;
            int size = FastBufferWriter.GetWriteSize<Tuning>();
            foreach (var role in roles)
                size += sizeof(ulong) + sizeof(int) + role.Values.Length * sizeof(int);
            using (var packet = Packet(Message.Numbers, size))
            {
                // 还没搬的自带职业从 Tuning 读数值，全搬完就删掉。
                packet.WriteValueSafe(in Tuning.Current);
                foreach (var role in roles)
                {
                    packet.WriteValueSafe(role.Role);
                    packet.WriteValueSafe(role.Values.Length);
                    foreach (int value in role.Values)
                        packet.WriteValueSafe(value);
                }
                // 装了很多职业时会超过单包上限 1296 字节，分片仍走同一条可靠通道，和别的消息不会乱序。
                PostAll(packet, NetworkDelivery.ReliableFragmentedSequenced);
            }
            Inbox?.OnNumbers(roles);
        }

        public void Away(ulong body, bool away)
        {
            if (!Roles || !_host)
                return;
            using (var packet = Packet(Message.Away, sizeof(ulong) + sizeof(byte)))
            {
                packet.WriteValueSafe(body);
                packet.WriteByteSafe(away ? (byte)1 : (byte)0);
                PostAll(packet);
            }
            Inbox?.OnAway(body, away);
        }
    }

    // 下面这一段是还没搬的自带职业的适配。按键改成和别人一样的请求，到了房主那边再转给原来的入口。
    // 搬完的职业还用着旧枚举里的编号，所以搬一个就要删掉它在 OnPress、OnSend 里的那一支和对应的 Request 方法，按键才会到 Inbox。
    private const byte Shot = 1;

    private static void OnPress(ulong sender, in RolePress press)
    {
        ulong target = press.TargetPlusOne - 1;
        switch (RoleKeys.Job(press.Role))
        {
            case Job.Trickster:
                Plugin.RequestAimed(sender, Yaw(press.Aim));
                return;
            case Job.Tarot when press.TargetPlusOne != 0:
                Plugin.RequestTarot(sender, target, press.At);
                return;
            case Job.Puppeteer when press.TargetPlusOne != 0:
                Plugin.RequestPuppet(sender, new PuppetRequest
                {
                    Target = target,
                    At = press.At,
                    X = press.Eye.x,
                    Y = press.Eye.y,
                    Z = press.Eye.z,
                    Dx = press.Aim.x,
                    Dy = press.Aim.y,
                    Dz = press.Aim.z
                });
                return;
        }
        if (RoleKeys.Style(press.Role) is ChefStyle.Gunslinger or ChefStyle.Exile)
            Plugin.RequestDuel(sender, new DuelRequest
            {
                // 放逐者不选目标，带着 0 过去也没人读。
                Target = press.TargetPlusOne == 0 ? 0 : target,
                X = press.Eye.x,
                Y = press.Eye.y,
                Z = press.Eye.z,
                Dx = press.Aim.x,
                Dy = press.Aim.y,
                Dz = press.Aim.z
            });
        else
            Inbox?.OnPress(sender, press);
    }

    private static void OnSend(ulong sender, ulong role, byte code, byte[] data)
    {
        if (RoleKeys.Style(role) != ChefStyle.Gunslinger)
        {
            Inbox?.OnSend(sender, role, code, data);
            return;
        }
        var request = RoleData.Read<DuelRequest>(data);
        if (code == Shot && request.Valid)
            Plugin.RequestDuel(sender, request);
    }

    // 房主本人的分身直接走原版嘲讽，只有客机要另报朝向。
    public static void RequestAimed(float yaw)
    {
        if (!Roles || _host || !(yaw >= 0 && yaw < 360))
            return;
        double angle = yaw * Math.PI / 180;
        Wire.Press(new RolePress(RoleKeys.Of(Job.Trickster), _network.ServerTime.Time, default,
            new Vector3((float)Math.Sin(angle), 0, (float)Math.Cos(angle)), 0));
    }

    private static float Yaw(Vector3 aim)
    {
        float yaw = (float)(Math.Atan2(aim.x, aim.z) * 180 / Math.PI);
        if (yaw < 0)
            yaw += 360;
        // 略小于 0 的角加上 360 会进位成整圈。
        return yaw < 360 ? yaw : 0;
    }

    public static void RequestTarot(ulong target, double at) => Wire.Press(
        new RolePress(RoleKeys.Of(Job.Tarot), at, default, new Vector3(0, 0, 1), target + 1));

    // 房主本人沿用本地嘲讽，只有远端需要提交原版准星选中的物品。
    public static void RequestPuppet(PuppetRequest request)
    {
        if (!_host)
            Wire.Press(new RolePress(RoleKeys.Of(Job.Puppeteer), request.At, new Vector3(request.X, request.Y, request.Z),
                new Vector3(request.Dx, request.Dy, request.Dz), request.Target + 1));
    }

    // 挑战和落圈是一次按键，决斗里的每一枪是另外的操作。落圈不选目标。
    public static void RequestDuel(ChefStyle style, DuelRequest request)
    {
        if (!Roles || !request.Valid)
            return;
        if (request.Shot == 0)
            Wire.Press(new RolePress(RoleKeys.Of(style), _network.ServerTime.Time, new Vector3(request.X, request.Y, request.Z),
                new Vector3(request.Dx, request.Dy, request.Dz), style == ChefStyle.Exile ? 0 : request.Target + 1));
        else
            Wire.Send(RoleKeys.Of(style), Shot, RoleData.Pack(request));
    }

    private static List<RoleValues> ReadNumbers(FastBufferReader reader)
    {
        var roles = new List<RoleValues>();
        while (reader.Position < reader.Length)
        {
            reader.ReadValueSafe(out ulong role);
            reader.ReadValueSafe(out int count);
            int[] values = new int[count];
            for (int i = 0; i < count; i++)
                reader.ReadValueSafe(out values[i]);
            roles.Add(new RoleValues(role, values));
        }
        return roles;
    }
}
