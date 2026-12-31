using System;

namespace RatLab.Advanced;

// 职业帧与纯任务帧共用四字节。首字节低四位双炉、高四位回头点灯，后三字节仍是双厕、门缝、接酒。
internal static class TaskProgress
{
    public const int DoorSeconds = 8;
    public const int DoorMax = 10 + DoorSeconds * 10;
    public const int PerToilet = 4;
    private const int Radix = PerToilet + 1;
    public const int ToiletsDone = Radix * Radix;

    // 零表示尚未揭晓或机关未就绪。其余 25 种组合仍在原双厕字节内。
    public static int ToiletCode(int male, int female)
    {
        if (male is < 0 or > PerToilet)
            throw new ArgumentOutOfRangeException(nameof(male));
        if (female is < 0 or > PerToilet)
            throw new ArgumentOutOfRangeException(nameof(female));
        return 1 + male + Radix * female;
    }

    public static int Male(int status) => status > 0 && ValidToilets(status) ? (status - 1) % Radix : 0;
    public static int Female(int status) => status > 0 && ValidToilets(status) ? (status - 1) / Radix : 0;

    public static int Pack(int ovens, int toilets, int doors, int pour = 0, int relight = 0)
    {
        if (!ValidOvens(ovens))
            throw new ArgumentOutOfRangeException(nameof(ovens));
        if (!ValidToilets(toilets))
            throw new ArgumentOutOfRangeException(nameof(toilets));
        if (!ValidDoors(doors))
            throw new ArgumentOutOfRangeException(nameof(doors));
        if (!ValidPour(pour))
            throw new ArgumentOutOfRangeException(nameof(pour));
        if (!ValidRelight(relight))
            throw new ArgumentOutOfRangeException(nameof(relight));
        return ovens | (relight << 4) | (toilets << 8) | (doors << 16) | (pour << 24);
    }

    public static int Ovens(int value) => value & 15;
    public static int Relight(int value) => (value >> 4) & 15;
    public static int Toilets(int value) => (value >> 8) & 255;
    public static int Doors(int value) => (value >> 16) & 255;
    public static int Pour(int value) => (value >> 24) & 255;
    // 正式局不再抽接酒，这一字节改记抽纸次数。隔离试验仍按接酒读。
    public static int Paper(int value) => Pour(value);

    public static bool Valid(int value) => ValidOvens(Ovens(value)) && ValidRelight(Relight(value)) &&
        ValidToilets(Toilets(value)) && ValidDoors(Doors(value)) && ValidPour(Pour(value));

    private static bool ValidOvens(int code) => code is >= 0 and <= 4 or 9;
    private static bool ValidRelight(int code) => code is >= 0 and <= 4;
    private static bool ValidToilets(int code) => code is >= 0 and <= ToiletsDone;
    private static bool ValidDoors(int code) => code is >= 0 and <= 3 or >= 8 and <= DoorMax;
    private static bool ValidPour(int code) => code is >= 0 and <= MeteredPour.Complete;
}
