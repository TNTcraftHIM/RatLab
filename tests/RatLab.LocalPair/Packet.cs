using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;

namespace RatLab;

// 一条对局消息的副本。长度和字段位置都照待测插件里的结构算，不经过它的收发代码。格式见 docs/protocol.md。
internal sealed class Packet
{
    // 局次和种类。
    private const int Head = sizeof(uint) + sizeof(byte);
    // 没有正文结构的消息按 Size 中的字段顺序直接写。
    private static readonly Dictionary<string, string> Bodies = new()
    {
        ["State"] = "StateMessage",
        ["Tasks"] = "TaskFrame",
        ["Numbers"] = "Tuning",
        ["Effect"] = "Cast",
        ["Gamble"] = "GambleNotice",
        ["Card"] = "TarotResult",
        ["Press"] = "PressMessage",
        ["Choice"] = null,
        ["Report"] = "MoleView",
        ["Exile"] = "ExileReport",
        ["Ready"] = "GambleReady",
        ["Care"] = "CareRequest",
        ["Snare"] = "SnareRequest",
        ["Cage"] = "CageReport",
        ["Paper"] = "PaperRequest",
        ["Sight"] = "ScoutSignal",
        ["Kick"] = "KickRequest",
        ["KickCounts"] = "KickCounts",
        ["Kitchen"] = "KitchenRequest",
        ["SabotageSound"] = null,
        ["Slip"] = null
    };

    private readonly byte[] _data;
    internal readonly uint Epoch;
    internal readonly string Kind;
    // 种类认得，长度正好，职业散列在本机查得到。
    internal readonly bool Valid;
    // 正文的结构。个人状态已经按散列还原出职业。
    internal readonly object Body;
    // 状态、按键和职业操作请求里的职业。0 表示没有职业，Role 是它在本机的名字。
    internal readonly ulong RoleKey;
    internal readonly string Role;
    // Send 消息的操作编号和附加数据长度。
    internal readonly byte Code;
    internal readonly int DataBytes;
    // Away 消息的身体编号和暂离标志。
    internal readonly ulong AwayBody;
    internal readonly bool AwayFlag;
    // 开局数值里登记职业的那一段：小写职业名和它的数值。
    internal readonly List<KeyValuePair<string, int[]>> Roles = new();

    internal int Bytes => _data.Length;
    internal byte Choice => _data[Head];
    internal byte Action => _data[Head];
    internal ulong SabotageTarget => BitConverter.ToUInt64(_data, Head);
    internal (ulong Actor, byte Action) Slip => (BitConverter.ToUInt64(_data, Head), _data[Head + sizeof(ulong)]);

    internal Packet(FastBufferReader reader, bool fromServer)
    {
        // 按值传进来的 reader 和 NGO 共用游标，只能抄一份，不能往前读。
        _data = reader.ToArray().Skip(reader.Position).ToArray();
        if (_data.Length < Head)
            return;
        Epoch = BitConverter.ToUInt32(_data, 0);
        Kind = Enum.GetName(Find("Message"), _data[sizeof(uint)]);
        // 20 号仅在房主发给客机时没有正文。反向仍按 PaperRequest 严格核对。
        if (Kind == "Paper" && fromServer)
        {
            Valid = Bytes == Head;
            return;
        }
        if (Kind == "Send")
        {
            const int sendHead = Head + sizeof(ulong) + sizeof(byte);
            if (Bytes < sendHead)
                return;
            RoleKey = BitConverter.ToUInt64(_data, Head);
            Role = RoleName(RoleKey);
            Code = _data[Head + sizeof(ulong)];
            DataBytes = Bytes - sendHead;
            Valid = RoleKey != 0 && Role != null && DataBytes <= 256;
            return;
        }
        if (Kind == "Away")
        {
            const int awaySize = Head + sizeof(ulong) + sizeof(byte);
            if (Bytes != awaySize || _data[Head + sizeof(ulong)] > 1)
                return;
            AwayBody = BitConverter.ToUInt64(_data, Head);
            AwayFlag = _data[Head + sizeof(ulong)] != 0;
            Valid = true;
            return;
        }
        if (Kind is "Say" or "Refuse")
        {
            const int textHead = Head + sizeof(ulong);
            if (Bytes <= textHead)
                return;
            RoleKey = BitConverter.ToUInt64(_data, Head);
            Role = RoleName(RoleKey);
            Valid = RoleKey != 0 && Role != null;
            return;
        }
        if (Kind == "Signal")
        {
            const int signalHead = Head + 2 * sizeof(ulong) + sizeof(byte);
            if (Bytes < signalHead)
                return;
            RoleKey = BitConverter.ToUInt64(_data, Head);
            Role = RoleName(RoleKey);
            Code = _data[Head + 2 * sizeof(ulong)];
            DataBytes = Bytes - signalHead;
            Valid = RoleKey != 0 && Role != null && DataBytes <= 256;
            return;
        }
        if (Kind == null || !Bodies.TryGetValue(Kind, out string body) || Bytes < Size(Kind))
            return;
        int end = Size(Kind);
        // 登记职业的数值接在后面，每段是散列、个数和数值。
        while (Kind == "Numbers" && end < Bytes)
        {
            if (end + sizeof(ulong) + sizeof(int) > Bytes)
                return;
            ulong key = BitConverter.ToUInt64(_data, end);
            int count = BitConverter.ToInt32(_data, end + sizeof(ulong));
            end += sizeof(ulong) + sizeof(int);
            if (count < 0 || end + sizeof(int) * count > Bytes)
                return;
            int[] values = new int[count];
            Buffer.BlockCopy(_data, end, values, 0, sizeof(int) * values.Length);
            end += sizeof(int) * values.Length;
            Roles.Add(new(RoleName(key)?.ToLowerInvariant() ?? key.ToString("x16"), values));
        }
        Valid = end == Bytes;
        if (body == null)
            return;
        var pin = GCHandle.Alloc(_data, GCHandleType.Pinned);
        Body = Marshal.PtrToStructure(pin.AddrOfPinnedObject() + Head, Find(body));
        pin.Free();
        if (Kind is not ("State" or "Press"))
            return;
        RoleKey = Get<ulong>("Role");
        Role = RoleName(RoleKey);
        Valid &= RoleKey == 0 || Role != null;
        if (Kind != "State")
            return;
        Valid &= AccessTools.Field(Find("Frame"), "Job").GetValue(Get<object>("Frame")).ToString() is "None" or "Chef" or "Ghost";
        Body = AccessTools.Method(Body.GetType(), "Read").Invoke(Body, null);
    }

    internal T Get<T>(string field) => (T)AccessTools.Field(Body.GetType(), field).GetValue(Body);
    internal string Name(string field) => Get<object>(field).ToString();

    // 状态里从一个字段到另一个字段之前全是 0，不写终点就查到包尾。没启动的技能不能串进来。
    internal bool Idle(string from, string to = null)
    {
        static int At(string field) => Head + Offset("StateMessage", "Frame") + Offset("Frame", field);
        return _data.Take(to == null ? Bytes : At(to)).Skip(At(from)).All(value => value == 0);
    }

    // 写进日志的一行，核对脚本拿 Wire.ps1 里的预期来比。
    internal static string Layout()
    {
        var messages = Find("Message");
        if (Enum.GetName(messages, (byte)20) != "Paper" || Enum.GetUnderlyingType(Find("TaskFeatures")) != typeof(ushort))
            throw new InvalidOperationException("Expected Paper at 20 and 16-bit task features.");
        if (Enum.GetName(messages, (byte)22) != "Kick" || Enum.GetName(messages, (byte)23) != "KickCounts" ||
            Enum.GetName(messages, (byte)24) != "Kitchen" || Enum.GetName(messages, (byte)25) != "SabotageSound" ||
            Enum.GetName(messages, (byte)26) != "Slip")
            throw new InvalidOperationException("Unexpected message IDs for kick, kitchen, sabotage sound or cage slip.");
        int shot = Head + sizeof(ulong) + sizeof(byte) + Marshal.SizeOf(Find("DuelRequest"));
        int settings = Find("Tuning").GetFields(BindingFlags.Public | BindingFlags.Instance).Length;
        static string Describe(string kind) => kind == "Paper"
            ? $"Paper:{Size(kind)},PaperEffect:{Head}" : $"{kind}:{Size(kind)}";
        return $"wire={string.Join(",", Bodies.Keys.Select(Describe))},Send:{shot} settings={settings}";
    }

    private static int Size(string kind) => Head + (kind switch
    {
        "Choice" => sizeof(byte),
        "SabotageSound" => sizeof(ulong),
        "Slip" => sizeof(ulong) + sizeof(byte),
        _ => Marshal.SizeOf(Find(Bodies[kind]))
    });
    private static int Offset(string type, string field) => Marshal.OffsetOf(Find(type), field).ToInt32();
    private static Type Find(string name) => Chainloader.PluginInfos["ratlab.advanced"].Instance.GetType().Assembly
        .GetType("RatLab.Advanced." + name, true);

    private static string RoleName(ulong key) => new[] { "Job", "Style" }
        .Select(side => AccessTools.Method(Find("RoleKeys"), side).Invoke(null, new object[] { key }).ToString())
        .FirstOrDefault(name => name != "None");
}
