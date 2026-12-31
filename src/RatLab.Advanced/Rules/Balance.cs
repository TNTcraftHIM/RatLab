namespace RatLab.Advanced;

internal static class Balance
{
    public const float PuppetBoostSeconds = 2f;
    public const int PuppetBoostPercent = 35;
    public const float GrabLockSeconds = 1.25f;
    public const float EscapeImmunitySeconds = 10f;
    public const float ProtectionSeconds = 0.5f;
    public static float ScanSeconds => Tuning.Current.Scout;
    public static float SpiritSeconds => Tuning.Current.Spirit;
    public static float StaminaSeconds => Tuning.Current.Stamina;
    public static float FighterStunSeconds => Tuning.Current.FighterStunTenths / 10f;
    public const float CageMoveReach = 2.5f;
    public static float ScarecrowSeconds => Tuning.Current.Scarecrow;
}
