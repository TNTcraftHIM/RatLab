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
    public byte EscapePresses;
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
    public byte HuntTenths;
    public byte Track;
    public byte Scarecrow;
    public byte WarningTenths;
    public byte EchoTenths;
    public byte BreathSeconds;
    public byte BreathCd;
    public byte CageCd;

    public static Tuning Defaults => new()
    {
        TricksterCd = 30,
        Boost = 2,
        Acceleration = 35,
        DecoyTenths = 22,
        FighterCd = 45,
        Stamina = 4,
        EscapePresses = 10,
        GlideCost = 25,
        GlideDescentTenths = 9,
        Scout = 4,
        ScoutRest = 12,
        ScoutRecharge = 6,
        Spirit = 10,
        SpiritRest = 12,
        SpiritRecharge = 4,
        ThunderCd = 90,
        SwapCd = 20,
        SwapCost = 15,
        ChefCd = 30,
        ChefMidCd = 26,
        ChefLargeCd = 22,
        HuntTenths = 5,
        Track = 7,
        Scarecrow = 6,
        WarningTenths = 10,
        EchoTenths = 25,
        BreathSeconds = 5,
        BreathCd = 20,
        CageCd = 60
    };

    public static Tuning Current = Defaults;
}
