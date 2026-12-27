using System.Collections.Generic;

namespace RatLab.Advanced;

internal sealed class SwapRules
{
    public const float Cost = .15f;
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

    private readonly Dictionary<ulong, float> _protectedUntil = new();

    public bool Available(ulong actor, float now) =>
        !_protectedUntil.TryGetValue(actor, out float until) || now >= until;

    public void Protect(ulong caster, ulong target, float now) =>
        _protectedUntil[caster] = _protectedUntil[target] = now + 3f;

    public void Reset() => _protectedUntil.Clear();
}
