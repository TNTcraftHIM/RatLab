using System.Runtime.InteropServices;

namespace RatLab.Advanced;

/// <summary>开局从房主的设置生成快照，所有效果使用这一份数据。Tenths 为十分之一单位。</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
internal struct Tuning
{
    public byte TricksterCd;
    public byte SixDecoyBoostSeconds;
    public byte Acceleration;
    public byte SixDecoyTenths;
    public byte FighterCd;
    public byte Stamina;
    public byte FighterTugs;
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
    public byte WallCost;
    public byte RotationSeconds;
    public byte GlideSpeed;
    public byte GlideSprint;
    public byte PuppetCost;
    public byte PuppetDrainTenths;
    public byte PuppetCd;
    public byte HuntSeconds;
    public byte HuntSpeed;
    public byte HuntPressure;

    public byte CloakCd;
    public byte CloakEnterTenths;
    public byte CloakExitTenths;
    public byte CloakSlow;
    public byte CloakSpeed;
    public byte DuelSeconds;
    public byte DuelShots;
    public byte DuelStunTenths;
    public byte ExileSeconds;
    public byte ExileMissCost;
    public byte WispOpacity;
    public byte WispFullTenths;
    public byte MoleSwapTenths;
    public byte MoleFood;
    public byte MoleBoost;
    public byte ListenScanTenths;
    public byte ListenFollow;
    public byte ListenCastTenths;
    public byte ListenRootTenths;
    public byte ListenExtraCd;
    public byte HuntIntervalTenths;
    public byte HuntMarkerTenths;
    public byte PatrolSpeedTenths;
    public byte PatrolChaseTenths;
    public byte GunRecallCd;

    internal const byte FighterTugsMin = 2, FighterTugsMax = 30;
    internal const byte PuppetCostMin = 1, PuppetCostMax = 30;
    internal const byte PuppetDrainTenthsMin = 1, PuppetDrainTenthsMax = 50;
    internal const byte PuppetCdMin = 5, PuppetCdMax = 120;
    internal const byte HuntSecondsMin = 2, HuntSecondsMax = 20;
    internal const byte HuntSpeedMin = 5, HuntSpeedMax = 60;
    internal const byte HuntPressureMin = 0, HuntPressureMax = 20;
    internal const byte CloakCdMin = 0, CloakCdMax = 90;
    internal const byte CloakEnterTenthsMin = 4, CloakEnterTenthsMax = 40;
    internal const byte CloakExitTenthsMin = 6, CloakExitTenthsMax = 50;
    internal const byte CloakSlowMin = 0, CloakSlowMax = 95;
    internal const byte CloakSpeedMin = 0, CloakSpeedMax = 100;
    internal const byte DuelSecondsMin = 5, DuelSecondsMax = 30;
    internal const byte DuelShotsMin = 1, DuelShotsMax = 6;
    internal const byte DuelStunTenthsMin = 5, DuelStunTenthsMax = 100;
    internal const byte ExileSecondsMin = 25, ExileSecondsMax = 60;
    internal const byte ExileMissCostMin = 0, ExileMissCostMax = 33;
    internal const byte WispOpacityMin = 0, WispOpacityMax = 60;
    internal const byte WispFullTenthsMin = 5, WispFullTenthsMax = 40;
    internal const byte MoleSwapTenthsMin = 10, MoleSwapTenthsMax = 100;
    internal const byte MoleFoodMin = 1, MoleFoodMax = 50;
    internal const byte MoleBoostMin = 0, MoleBoostMax = 80;
    internal const byte ListenScanTenthsMin = 5, ListenScanTenthsMax = 40;
    internal const byte ListenFollowMin = 1, ListenFollowMax = 15;
    internal const byte ListenCastTenthsMin = 2, ListenCastTenthsMax = 20;
    internal const byte ListenRootTenthsMin = 1, ListenRootTenthsMax = 30;
    internal const byte ListenExtraCdMin = 0, ListenExtraCdMax = 30;
    internal const byte HuntIntervalTenthsMin = 10, HuntIntervalTenthsMax = 50;
    internal const byte HuntMarkerTenthsMin = 5, HuntMarkerTenthsMax = 30;
    internal const byte PatrolSpeedTenthsMin = 5, PatrolSpeedTenthsMax = 30;
    internal const byte PatrolChaseTenthsMin = 10, PatrolChaseTenthsMax = 50;
    internal const byte GunRecallCdMin = 30, GunRecallCdMax = 180;

    public static Tuning Defaults => new()
    {
        TricksterCd = 30,
        SixDecoyBoostSeconds = 3,
        Acceleration = 35,
        SixDecoyTenths = 30,
        FighterCd = 45,
        Stamina = 4,
        FighterTugs = 10,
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
        WarningTenths = 5,
        EchoTenths = 15,
        BreathSeconds = 5,
        BreathCd = 20,
        CageCd = 60,
        RecallWindupTenths = 8,
        WallCost = 25,
        RotationSeconds = 30,
        GlideSpeed = 25,
        GlideSprint = 45,
        PuppetCost = 5,
        PuppetDrainTenths = 10,
        PuppetCd = 20,
        HuntSeconds = 20,
        HuntSpeed = 25,
        HuntPressure = 15,
        CloakCd = 8,
        CloakEnterTenths = 15,
        CloakExitTenths = 15,
        CloakSlow = 65,
        CloakSpeed = 30,
        DuelSeconds = 10,
        DuelShots = 3,
        DuelStunTenths = 30,
        ExileSeconds = 30,
        ExileMissCost = 20,
        WispOpacity = 10,
        WispFullTenths = 15,
        MoleSwapTenths = 30,
        MoleFood = 10,
        MoleBoost = 25,
        ListenScanTenths = 25,
        ListenFollow = 6,
        ListenCastTenths = 4,
        ListenRootTenths = 12,
        ListenExtraCd = 5,
        HuntIntervalTenths = 30,
        HuntMarkerTenths = 15,
        PatrolSpeedTenths = 16,
        PatrolChaseTenths = 28,
        GunRecallCd = 90
    };

    public static Tuning Current = Defaults;
}
