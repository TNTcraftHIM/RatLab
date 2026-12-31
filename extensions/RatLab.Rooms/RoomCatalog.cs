using System;
using System.IO;
using System.Text;

namespace RatLab.Rooms;

// 拼房回放按实际种子直接验证，允许使用候选范围后的顺延编号。
// 内置图从程序集读取。房主自带图有独立局次编号，不能仅凭编号还原。
internal static class RoomCatalog
{
    internal const int Count = 3;
    // 已保存的 [Match] Drawing = 4 始终表示房主自带图。
    internal const int HostDrawing = 4;
    private const int HostRange = 0x4000_0000, SerialMask = 0x1fff_ffff;
    private static int _serial = Guid.NewGuid().GetHashCode() & SerialMask;

    // 在主线程每次开局分配新编号。即使文件相同，上一局的 Ready / Built 也不适用于新局。
    internal static int NextHostCode()
    {
        _serial = (_serial + 1) & SerialMask;
        return HostRange + _serial;
    }

    internal static bool IsHostCode(int code) => code is >= HostRange and <= HostRange + SerialMask;
    private const int Offset = RoomPlan.SeedLimit;
    private static readonly string[] Names = { "Quayside", "TwinLocks", "Switchback" };

    internal static int Choice(int code) => code switch
    {
        >= 0 and < Offset => 0,
        > Offset and <= Offset + Count => code - Offset,
        _ when IsHostCode(code) => HostDrawing,
        _ => -1
    };

    internal static bool TryChoose(int choice, int candidate, out RoomPlan plan)
    {
        plan = null;
        if (choice is < 0 or > Count || candidate is < 0 or >= RoomPlan.CandidateLimit)
            return false;
        if (choice != 0)
            return TryResolve(Offset + choice, out plan);
        plan = RoomPlan.Generate(candidate);
        return true;
    }

    internal static bool TryResolve(int code, out RoomPlan plan)
    {
        plan = null;
        int choice = Choice(code);
        if (choice is < 0 or > Count)
            return false;
        if (choice == 0)
            return RoomPlan.TrySeed(code, out plan, out _);
        string name = Names[choice - 1];
        try
        {
            using var stream = typeof(RoomCatalog).Assembly.GetManifestResourceStream("RatLab.Rooms." + name + ".room");
            if (stream == null)
                return false;
            using var reader = new BinaryReader(stream);
            plan = RoomTemplates.Decode(code, name, reader.ReadBytes(RoomTemplates.MaxBytes + 1));
            return true;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or DecoderFallbackException)
        {
            // 模板损坏时不发提议或回执，不能各自回退到另一张图。
            return false;
        }
    }
}
