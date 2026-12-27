namespace RatLab.Advanced;

internal static class SwapRules
{
    public static float Cost => Tuning.Current.SwapCost / 100f;
    public static bool CanPay(float hunger) => hunger >= Cost;

    public static string DisplayName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "队友";
        var text = new System.Globalization.StringInfo(name.Trim().Replace('\r', ' ').Replace('\n', ' '));
        return text.LengthInTextElements <= 12 ? text.String : text.SubstringByTextElements(0, 11) + "…";
    }

    public static bool CanTrade(bool casterInside, bool targetInside, float squaredDistance) =>
        !(casterInside && targetInside) && squaredDistance > .0001f;
}
