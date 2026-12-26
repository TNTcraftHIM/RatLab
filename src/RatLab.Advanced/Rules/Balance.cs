namespace RatLab.Advanced;

internal static class Balance
{
    public const float BoostSeconds = 0.9f;
    public const float ExtraAcceleration = 0.35f;
    public const float GrabLockSeconds = 1.25f;
    public const float ProtectionSeconds = 0.5f;
    public const float CageRadius = 1.8f;
    public const float ComputerRadius = 1.8f;
    public const float ScanRadius = 4f;
    public const float ScanSeconds = 4f;

    public static bool CanEscape(float distance) => distance > CageRadius;
    public static bool CanScan(int trapped) => trapped >= 2;
}
