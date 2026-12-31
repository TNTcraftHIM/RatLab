using System.Runtime.InteropServices;

namespace RatLab.Advanced;

/// <summary>开局从房主的设置生成共享参数快照，厨师通用与基础冷却使用这一份数据。</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal partial struct Tuning
{
    public byte ChefCd;
    public byte ChefMidCd;
    public byte ChefLargeCd;
    public byte BreathSeconds;
    public byte BreathCd;
    public byte CageCd;

    public static Tuning Defaults => new()
    {
        ChefCd = 30,
        ChefMidCd = 26,
        ChefLargeCd = 22,
        BreathSeconds = 5,
        BreathCd = 20,
        CageCd = 60
    };

    public static Tuning Current = Defaults;
}

// 按配置文件和线上字节的原始数值计。显示倍率只在设置面板使用。
internal readonly struct SkillRange
{
    internal readonly byte Min, Max, Step;

    internal SkillRange(byte min, byte max, byte step = 1) => (Min, Max, Step) = (min, max, step);

    // 只在读取预设时修正，手填不合步进的值向下取整。
    internal byte Normalize(int value)
    {
        int clamped = System.Math.Max(Min, System.Math.Min(Max, value));
        return (byte)(clamped - (clamped - Min) % Step);
    }

    internal bool Contains(byte value) =>
        value >= Min && value <= Max && (Step == 1 || (value - Min) % Step == 0);
}

internal static class SkillRanges
{
    internal static readonly SkillRange
        ChefCd = new(5, 120), ChefMidCd = new(5, 120), ChefLargeCd = new(5, 120),
        BreathSeconds = new(1, 15), BreathCd = new(5, 120), CageCd = new(5, 180);

    // 收包只检查，不把越界的房规改成另一套参数。
    internal static bool Valid(in Tuning t) =>
        ChefCd.Contains(t.ChefCd) && ChefMidCd.Contains(t.ChefMidCd) && ChefLargeCd.Contains(t.ChefLargeCd) &&
        BreathSeconds.Contains(t.BreathSeconds) && BreathCd.Contains(t.BreathCd) && CageCd.Contains(t.CageCd);
}
