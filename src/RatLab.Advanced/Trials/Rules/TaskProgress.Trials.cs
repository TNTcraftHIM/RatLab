using System;

namespace RatLab.Advanced;

// 旧练习和离线回归保留门缝、接酒的进度格式。前两字节与正式任务共用。
internal static partial class TaskProgress
{
    public const int DoorSeconds = 8;
    public const int DoorMax = 10 + DoorSeconds * 10;

    public static int Pack(int ovens, int toilets, int doors, int pour = 0, int relight = 0)
    {
        int common = PackCommon(ovens, toilets, relight);
        if (!ValidDoors(doors))
            throw new ArgumentOutOfRangeException(nameof(doors));
        if (!ValidPour(pour))
            throw new ArgumentOutOfRangeException(nameof(pour));
        return common | (doors << 16) | (pour << 24);
    }

    public static int Doors(int value) => (value >> 16) & 255;
    public static int Pour(int value) => (value >> 24) & 255;

    public static bool Valid(int value) => ValidCommon(value) && ValidDoors(Doors(value)) && ValidPour(Pour(value));

    private static bool ValidDoors(int code) => code is >= 0 and <= 3 or >= 8 and <= DoorMax;
    private static bool ValidPour(int code) => code is >= 0 and <= MeteredPour.Complete;
}
