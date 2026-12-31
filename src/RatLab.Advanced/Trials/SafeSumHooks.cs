using HarmonyLib;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static partial class SafeSum
{
    // 纸条和房主首帧可能以任意顺序到达。原版重填纸条后重新核对两张，避免简单难度另一张泄题。
    [HarmonyPostfix, HarmonyPatch(typeof(PostIt), nameof(PostIt.SetTextClientRpc))]
    private static void Filled()
    {
        Reset();
        Apply();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(SafeButtonInteractable), nameof(SafeButtonInteractable.GetText))]
    private static void AtKey(SafeButtonInteractable __instance, PlayerController po, ref string __result)
    {
        if (_safe && po is RatController && __instance.GetComponentInParent<SafeInteractable>() == _safe)
            Append(ref __result);
    }
}
