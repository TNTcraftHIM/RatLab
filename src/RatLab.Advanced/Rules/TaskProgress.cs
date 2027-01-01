using System;

namespace RatLab.Advanced;

// 前两字节是双炉、回头点灯和双厕。后两字节在正式局和隔离试验中分别解释。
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

    private static int PackCommon(int ovens, int toilets, int relight)
    {
        if (!ValidOvens(ovens))
            throw new ArgumentOutOfRangeException(nameof(ovens));
        if (!ValidToilets(toilets))
            throw new ArgumentOutOfRangeException(nameof(toilets));
        if (!ValidRelight(relight))
            throw new ArgumentOutOfRangeException(nameof(relight));
        return ovens | (relight << 4) | (toilets << 8);
    }

    // 正式局第三字节低四位按袋记割口，高四位记餐巾数。
    public static int PackMatch(int ovens, int toilets, int flour, int napkins, int paper, int relight = 0)
    {
        int common = PackCommon(ovens, toilets, relight);
        if (flour is < 0 or > 15)
            throw new ArgumentOutOfRangeException(nameof(flour));
        if (!ValidNapkins(napkins, relight))
            throw new ArgumentOutOfRangeException(nameof(napkins));
        if (paper is < 0 or > PaperTaskRules.Pulls)
            throw new ArgumentOutOfRangeException(nameof(paper));
        return common | (flour << 16) | (napkins << 20) | (paper << 24);
    }

    // 旧试验仍按门缝和接酒读写。
    public static int Pack(int ovens, int toilets, int doors, int pour = 0, int relight = 0)
    {
        int common = PackCommon(ovens, toilets, relight);
        if (!ValidDoors(doors))
            throw new ArgumentOutOfRangeException(nameof(doors));
        if (!ValidPour(pour))
            throw new ArgumentOutOfRangeException(nameof(pour));
        return common | (doors << 16) | (pour << 24);
    }

    public static int Ovens(int value) => value & 15;
    public static int Relight(int value) => (value >> 4) & 15;
    public static int Toilets(int value) => (value >> 8) & 255;
    public static int Flour(int value) => (value >> 16) & 15;
    public static int Napkins(int value) => (value >> 20) & 15;
    public static int Doors(int value) => (value >> 16) & 255;
    public static int Pour(int value) => (value >> 24) & 255;
    // 正式局不再抽接酒，这一字节改记抽纸次数。隔离试验仍按接酒读。
    public static int Paper(int value) => Pour(value);

    private static bool ValidCommon(int value) => ValidOvens(Ovens(value)) && ValidRelight(Relight(value)) &&
        ValidToilets(Toilets(value));

    public static bool ValidMatch(int value) => ValidCommon(value) &&
        ValidNapkins(Napkins(value), Relight(value)) && Paper(value) <= PaperTaskRules.Pulls;

    public static bool Valid(int value) => ValidCommon(value) && ValidDoors(Doors(value)) && ValidPour(Pour(value));

    private static bool ValidOvens(int code) => code is >= 0 and <= 4 or 9;
    // 点灯先灭后亮各记一遍，餐巾只记烧掉几团。上限取最难一档。
    private static bool ValidRelight(int code) => code is >= 0 and <= 2 * (TaskAmounts.Hardest + TaskAmounts.MoreCandles);
    private static bool ValidNapkins(int code, int relight) =>
        code == 0 || code is >= 1 and <= TaskAmounts.Hardest + TaskAmounts.MoreNapkins && relight == 0;
    private static bool ValidToilets(int code) => code is >= 0 and <= ToiletsDone;
    private static bool ValidDoors(int code) => code is >= 0 and <= 3 or >= 8 and <= DoorMax;
    private static bool ValidPour(int code) => code is >= 0 and <= MeteredPour.Complete;
}
