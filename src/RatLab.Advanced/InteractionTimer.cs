using HarmonyLib;

namespace RatLab.Advanced;

// 各端都在原版计时入口观察已经开始的读条。主线暂停只影响房主能否推进进度。
[HarmonyPatch]
internal static class InteractionTimer
{
    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.LateUpdate))]
    private static bool Advance(Interactable __instance)
    {
        if (!__instance.IsTimingVar.Value)
            return true;
        Wisp.Observe(__instance);
        return __instance is not IGameGoalObject goal || GoalLock.CanAdvance(goal);
    }
}
