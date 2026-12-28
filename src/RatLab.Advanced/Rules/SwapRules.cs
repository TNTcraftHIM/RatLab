namespace RatLab.Advanced;

internal static class SwapRules
{
    public static float Cost => Tuning.Current.SwapCost / 100f;
    public static bool CanPay(float hunger) => hunger >= Cost;

    // 只在可选时跳过上次人选，将一次等概率抽签映射到剩余下标。
    public static int Draw(int count, int previous, System.Func<int, int> pick)
    {
        if (count == 1)
            return 0;
        if (previous < 0)
            return pick(count);
        int index = pick(count - 1);
        return index < previous ? index : index + 1;
    }

    public static string DisplayName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var text = new System.Globalization.StringInfo(name.Trim().Replace('\r', ' ').Replace('\n', ' '));
        return text.LengthInTextElements <= 12 ? text.String : text.SubstringByTextElements(0, 11) + "…";
    }

    public static bool CanTrade(bool casterInside, bool targetInside, float squaredDistance) =>
        !(casterInside && targetInside) && squaredDistance > .0001f;
}
