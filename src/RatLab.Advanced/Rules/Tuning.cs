using System.Runtime.InteropServices;

namespace RatLab.Advanced;

/// <summary>开局从房主的设置生成快照，所有效果使用这一份数据。Tenths 为十分之一单位。</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct Tuning
{
    public byte TricksterCd;
    public byte Boost;
    public byte Acceleration;
    public byte DecoyTenths;
    public byte FighterCd;
    public byte Stamina;
    public byte StrongTugs;
    public byte GlideCost;
    public byte GlideDescentTenths;

    public byte Scout;
    public byte ScoutRest;
    public byte ScoutRecharge;
    public byte Spirit;
    public byte SpiritRest;
    public byte SpiritRecharge;
    public byte ThunderCd;
    public byte SwapCd;
    public byte SwapCost;

    public byte ChefCd;
    public byte ChefMidCd;
    public byte ChefLargeCd;
    public byte Scarecrow;
    public byte WarningTenths;
    public byte EchoTenths;
    public byte BreathSeconds;
    public byte BreathCd;
    public byte CageCd;
    public byte RecallWindupTenths;
    public byte PullCost;
    public const byte PullCostMin = 1, PullCostMax = 20;
    public const int MaxPower = 100;
    public byte WallCost;
    public byte RotationSeconds;
    public byte GlideSpeed;
    public byte GlideSprint;
    public byte PuppetCost;
    public byte PuppetDrainTenths;
    public byte PuppetCd;
    public byte StrongCd;
    public byte StrongCost;
    public byte HuntSeconds;
    public byte HuntSpeed;
    public byte HuntPressure;

    internal const byte PuppetCostMin = 1, PuppetCostMax = 30;
    internal const byte PuppetDrainTenthsMin = 1, PuppetDrainTenthsMax = 50;
    internal const byte PuppetCdMin = 5, PuppetCdMax = 120;
    internal const byte StrongCdMin = 1, StrongCdMax = 60;
    internal const byte StrongCostMin = 10, StrongCostMax = 100;
    internal const byte HuntSecondsMin = 2, HuntSecondsMax = 20;
    internal const byte HuntSpeedMin = 5, HuntSpeedMax = 60;
    internal const byte HuntPressureMin = 0, HuntPressureMax = 20;

    public static Tuning Defaults => new()
    {
        TricksterCd = 30,
        Boost = 2,
        Acceleration = 35,
        DecoyTenths = 22,
        FighterCd = 45,
        Stamina = 4,
        StrongTugs = 20,
        GlideCost = 18,
        GlideDescentTenths = 6,
        Scout = 4,
        ScoutRest = 12,
        ScoutRecharge = 6,
        Spirit = 16,
        SpiritRest = 10,
        SpiritRecharge = 3,
        ThunderCd = 90,
        SwapCd = 20,
        SwapCost = 15,
        ChefCd = 30,
        ChefMidCd = 26,
        ChefLargeCd = 22,
        Scarecrow = 10,
        WarningTenths = 18,
        EchoTenths = 15,
        BreathSeconds = 5,
        BreathCd = 20,
        CageCd = 60,
        RecallWindupTenths = 8,
        PullCost = 5,
        WallCost = 25,
        RotationSeconds = 30,
        GlideSpeed = 25,
        GlideSprint = 45,
        PuppetCost = 5,
        PuppetDrainTenths = 10,
        PuppetCd = 20,
        StrongCd = 5,
        StrongCost = 35,
        HuntSeconds = 20,
        HuntSpeed = 25,
        HuntPressure = 15
    };

    public static Tuning Current = Defaults;
}
