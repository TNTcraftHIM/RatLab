namespace RatLab.Advanced;

internal static class Balance
{
    public const float BoostSeconds = 2f;
    public const float ExtraAcceleration = 0.35f;
    public const float GrabLockSeconds = 1.25f;
    public const float EscapeImmunitySeconds = 10f;
    public const float ProtectionSeconds = 0.5f;
    public const float CageRadius = 1.8f;
    public const float ScanSeconds = 4f;
    public const float SpiritSeconds = 10f;
    public const float DecoySeconds = 2.2f;
    public const float DecoySpeed = 1.75f;
    public const float CageMoveReach = 2.5f;
    public const float InterceptRadius = 1.35f;
    public const float ScarecrowSeconds = 6f;

    public static bool CanEscape(float distance) => distance > CageRadius;
}
