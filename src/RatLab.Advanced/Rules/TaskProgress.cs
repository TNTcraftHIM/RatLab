using System;

namespace RatLab.Advanced;

// 复用个人状态帧中的四字节槽。三个任务各占一字节，最高字节保留为零。
internal static class TaskProgress
{
    public static int Pack(int ovens, int toilets, int doors)
    {
        if (!ValidOvens(ovens))
            throw new ArgumentOutOfRangeException(nameof(ovens));
        if (!ValidToilets(toilets))
            throw new ArgumentOutOfRangeException(nameof(toilets));
        if (!ValidDoors(doors))
            throw new ArgumentOutOfRangeException(nameof(doors));
        return ovens | (toilets << 8) | (doors << 16);
    }

    public static int Ovens(int value) => value & 255;
    public static int Toilets(int value) => (value >> 8) & 255;
    public static int Doors(int value) => (value >> 16) & 255;

    public static bool Valid(int value) => (value >> 24) == 0 &&
        ValidOvens(Ovens(value)) && ValidToilets(Toilets(value)) && ValidDoors(Doors(value));

    private static bool ValidOvens(int code) => code is >= 0 and <= 4 or 9;
    private static bool ValidToilets(int code) => code is 0 or >= 5 and <= 8;
    private static bool ValidDoors(int code) => code is >= 0 and <= 3 or >= 8 and <= 30;
}
