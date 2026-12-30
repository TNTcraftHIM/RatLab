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
    public byte PackSeconds;
    public byte PackCooldown;
    public byte CurtainWindow;
    public byte CurtainSeconds;
    public byte CurtainCooldown;
    public byte TarotCooldown;
    public byte GambleRange;
    public byte GambleSeconds;
    public byte GambleCooldown;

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
        ScoutRest = 6,
        ScoutRecharge = 6,
        Spirit = 16,
        SpiritRest = 0,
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
        GunRecallCd = 90,
        PackSeconds = 6,
        PackCooldown = 30,
        CurtainWindow = 8,
        CurtainSeconds = 2,
        CurtainCooldown = 30,
        TarotCooldown = 30,
        GambleRange = 6,
        GambleSeconds = 5,
        GambleCooldown = 30
    };

    public static Tuning Current = Defaults;
}

// 按配置文件和线上字节的原始数值计。显示倍率只在设置面板使用。
internal readonly struct SkillRange
{
    internal readonly byte Min, Max, Step;

    internal SkillRange(byte min, byte max, byte step = 1) => (Min, Max, Step) = (min, max, step);

    // 只在读取预设时修正。格斗家每两次按键拉扯一次，手填奇数向下取整。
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
        TricksterCd = new(5, 120), SixDecoyBoostSeconds = new(1, 10),
        Acceleration = new(5, 100), SixDecoyTenths = new(5, 100),
        FighterCd = new(5, 120), Stamina = new(1, 15), FighterTugs = new(2, 30, 2),
        GlideCost = new(5, 100), GlideDescentTenths = new(3, 30);

    internal static readonly SkillRange
        Scout = new(2, 15), ScoutRest = new(0, 60), ScoutRecharge = new(1, 20),
        Spirit = new(4, 30), SpiritRest = new(0, 60), SpiritRecharge = new(1, 20),
        ThunderCd = new(10, 180), SwapCd = new(5, 120), SwapCost = new(0, 60);

    internal static readonly SkillRange
        ChefCd = new(5, 120), ChefMidCd = new(5, 120), ChefLargeCd = new(5, 120),
        Scarecrow = new(1, 20), WarningTenths = new(3, 30), EchoTenths = new(5, 100),
        BreathSeconds = new(1, 15), BreathCd = new(5, 120), CageCd = new(5, 180),
        RecallWindupTenths = new(3, 30);

    internal static readonly SkillRange
        WallCost = new(10, 60), RotationSeconds = new(10, 90),
        GlideSpeed = new(0, 100), GlideSprint = new(0, 100),
        PuppetCost = new(1, 30), PuppetDrainTenths = new(1, 50), PuppetCd = new(5, 120),
        HuntSeconds = new(2, 20), HuntSpeed = new(5, 60), HuntPressure = new(0, 20);

    internal static readonly SkillRange
        CloakCd = new(0, 90), CloakEnterTenths = new(4, 40), CloakExitTenths = new(6, 50),
        CloakSlow = new(0, 95), CloakSpeed = new(0, 100);

    internal static readonly SkillRange
        DuelSeconds = new(5, 30), DuelShots = new(1, 6), DuelStunTenths = new(5, 100),
        ExileSeconds = new(25, 60), ExileMissCost = new(0, 33),
        WispOpacity = new(0, 60), WispFullTenths = new(5, 40);

    internal static readonly SkillRange
        MoleSwapTenths = new(10, 100), MoleFood = new(1, 50), MoleBoost = new(0, 80),
        ListenScanTenths = new(5, 40), ListenFollow = new(1, 15),
        ListenCastTenths = new(2, 20), ListenRootTenths = new(1, 30), ListenExtraCd = new(0, 30);

    internal static readonly SkillRange
        HuntIntervalTenths = new(10, 50), HuntMarkerTenths = new(5, 30),
        PatrolSpeedTenths = new(5, 30), PatrolChaseTenths = new(10, 50),
        GunRecallCd = new(30, 180);

    internal static readonly SkillRange
        PackSeconds = new(1, 15), PackCooldown = new(5, 120),
        CurtainWindow = new(2, 20), CurtainSeconds = new(1, 5), CurtainCooldown = new(5, 120);

    internal static readonly SkillRange
        TarotCooldown = new(10, 120), GambleRange = new(2, 12),
        GambleSeconds = new(2, 10), GambleCooldown = new(15, 120);

    // 收包只检查，不把越界的房规改成另一套参数。
    internal static bool Valid(in Tuning t) =>
        TricksterCd.Contains(t.TricksterCd) && SixDecoyBoostSeconds.Contains(t.SixDecoyBoostSeconds) &&
        Acceleration.Contains(t.Acceleration) && SixDecoyTenths.Contains(t.SixDecoyTenths) &&
        FighterCd.Contains(t.FighterCd) && Stamina.Contains(t.Stamina) &&
        FighterTugs.Contains(t.FighterTugs) && GlideCost.Contains(t.GlideCost) &&
        GlideDescentTenths.Contains(t.GlideDescentTenths) && Scout.Contains(t.Scout) &&
        ScoutRest.Contains(t.ScoutRest) && ScoutRecharge.Contains(t.ScoutRecharge) &&
        Spirit.Contains(t.Spirit) && SpiritRest.Contains(t.SpiritRest) &&
        SpiritRecharge.Contains(t.SpiritRecharge) && ThunderCd.Contains(t.ThunderCd) &&
        SwapCd.Contains(t.SwapCd) && SwapCost.Contains(t.SwapCost) && ChefCd.Contains(t.ChefCd) &&
        ChefMidCd.Contains(t.ChefMidCd) && ChefLargeCd.Contains(t.ChefLargeCd) &&
        Scarecrow.Contains(t.Scarecrow) && WarningTenths.Contains(t.WarningTenths) &&
        EchoTenths.Contains(t.EchoTenths) && BreathSeconds.Contains(t.BreathSeconds) &&
        BreathCd.Contains(t.BreathCd) && CageCd.Contains(t.CageCd) &&
        RecallWindupTenths.Contains(t.RecallWindupTenths) && WallCost.Contains(t.WallCost) &&
        RotationSeconds.Contains(t.RotationSeconds) && GlideSpeed.Contains(t.GlideSpeed) &&
        GlideSprint.Contains(t.GlideSprint) && PuppetCost.Contains(t.PuppetCost) &&
        PuppetDrainTenths.Contains(t.PuppetDrainTenths) && PuppetCd.Contains(t.PuppetCd) &&
        HuntSeconds.Contains(t.HuntSeconds) && HuntSpeed.Contains(t.HuntSpeed) &&
        HuntPressure.Contains(t.HuntPressure) && CloakCd.Contains(t.CloakCd) &&
        CloakEnterTenths.Contains(t.CloakEnterTenths) && CloakExitTenths.Contains(t.CloakExitTenths) &&
        CloakSlow.Contains(t.CloakSlow) && CloakSpeed.Contains(t.CloakSpeed) &&
        DuelSeconds.Contains(t.DuelSeconds) && DuelShots.Contains(t.DuelShots) &&
        DuelStunTenths.Contains(t.DuelStunTenths) && ExileSeconds.Contains(t.ExileSeconds) &&
        ExileMissCost.Contains(t.ExileMissCost) && WispOpacity.Contains(t.WispOpacity) &&
        WispFullTenths.Contains(t.WispFullTenths) && MoleSwapTenths.Contains(t.MoleSwapTenths) &&
        MoleFood.Contains(t.MoleFood) && MoleBoost.Contains(t.MoleBoost) &&
        ListenScanTenths.Contains(t.ListenScanTenths) && ListenFollow.Contains(t.ListenFollow) &&
        ListenCastTenths.Contains(t.ListenCastTenths) && ListenRootTenths.Contains(t.ListenRootTenths) &&
        ListenExtraCd.Contains(t.ListenExtraCd) && HuntIntervalTenths.Contains(t.HuntIntervalTenths) &&
        HuntMarkerTenths.Contains(t.HuntMarkerTenths) && PatrolSpeedTenths.Contains(t.PatrolSpeedTenths) &&
        PatrolChaseTenths.Contains(t.PatrolChaseTenths) && GunRecallCd.Contains(t.GunRecallCd) &&
        PackSeconds.Contains(t.PackSeconds) && PackCooldown.Contains(t.PackCooldown) &&
        CurtainWindow.Contains(t.CurtainWindow) && CurtainSeconds.Contains(t.CurtainSeconds) &&
        CurtainCooldown.Contains(t.CurtainCooldown) && TarotCooldown.Contains(t.TarotCooldown) &&
        GambleRange.Contains(t.GambleRange) && GambleSeconds.Contains(t.GambleSeconds) &&
        GambleCooldown.Contains(t.GambleCooldown);
}
