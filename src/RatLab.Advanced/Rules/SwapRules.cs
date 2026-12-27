namespace RatLab.Advanced;

internal static class SwapRules
{
    public const float Cost = .15f;
    public static bool CanPay(float hunger) => hunger >= Cost;

    public static bool CanTrade(bool casterInside, bool targetInside, float squaredDistance) =>
        !(casterInside && targetInside) && squaredDistance > .0001f;
}
