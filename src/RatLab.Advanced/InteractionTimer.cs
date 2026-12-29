using System.Collections.Generic;
using HarmonyLib;

namespace RatLab.Advanced;

// 各端都在原版计时入口观察已经开始的读条。主线暂停只影响房主能否推进进度。
[HarmonyPatch]
internal static class InteractionTimer
{
    private static readonly List<Interactable> Timers = new();

    // 读条由原版机关同步。幽影鼠显形和傀儡师提示都只查已开始的长按交互。
    internal static IReadOnlyList<Interactable> Active
    {
        get
        {
            Prune();
            return Timers;
        }
    }

    internal static void Reset() => Timers.Clear();

    private static void Prune()
    {
        for (int i = Timers.Count - 1; i >= 0; i--)
        {
            var action = Timers[i];
            if (!action || !action.IsSpawned || !action.isActiveAndEnabled || !action.IsTimingVar.Value)
                Timers.RemoveAt(i);
        }
    }

    internal static void Observe(Interactable action)
    {
        if (action.InteractionType != InteractionType.Status_RequireInteraction ||
            !LocalView.HasRoles || action.InteractingPlayer is not RatController || Timers.Contains(action))
            return;
        // 本局可能没有这两种职业，新增时也要回收已停止的机关。
        Prune();
        Timers.Add(action);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Interactable), nameof(Interactable.LateUpdate))]
    private static bool Advance(Interactable __instance)
    {
        if (!__instance.IsTimingVar.Value)
            return true;
        Observe(__instance);
        return __instance is not IGameGoalObject goal || GoalLock.CanAdvance(goal);
    }
}
