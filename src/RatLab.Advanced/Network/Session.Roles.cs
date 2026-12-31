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
    // 格斗家挣脱上限随本局职业数值走，检帧时优先读同批送来的那一份。
    internal static System.Func<IReadOnlyList<RoleValues>, int> StruggleLimit { get; set; }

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
                Inbox?.OnSend(_network.LocalClientId, role, code, data);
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

        public void Refuse(ulong to, ulong role, string key)
        {
            if (!CanSend(to) || !Roles)
                return;
            if (to == _network.LocalClientId)
            {
                Inbox?.OnRefuse(role, key);
                return;
            }
            byte[] text = Encoding.UTF8.GetBytes(key);
            using var packet = Packet(Message.Refuse, sizeof(ulong) + text.Length);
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
                // 共享的厨师通用参数放在 Tuning，随后是各登记职业自己的数值。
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

    private static void OnPress(ulong sender, in RolePress press) => Inbox?.OnPress(sender, press);

    private static List<RoleValues> ReadNumbers(FastBufferReader reader)
    {
        var roles = new List<RoleValues>();
        while (reader.Position < reader.Length)
        {
            if (reader.Length - reader.Position < sizeof(ulong) + sizeof(int))
                return null;
            reader.ReadValueSafe(out ulong role);
            reader.ReadValueSafe(out int count);
            if (count < 0 || count > (reader.Length - reader.Position) / sizeof(int))
                return null;
            int[] values = new int[count];
            for (int i = 0; i < count; i++)
                reader.ReadValueSafe(out values[i]);
            roles.Add(new RoleValues(role, values));
        }
        return roles;
    }
}
