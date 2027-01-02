using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>扩展任务沿用原版的任务描边，每项只描<see cref="TaskStep">下一步</see>要碰的那一件。</summary>
[HarmonyPatch]
internal static class TaskOutline
{
    private static readonly TaskStep Steps = new();
    private static readonly List<Renderer> Lines = new();
    private static PickUpInteractable _held;
    private static int _progress, _heistCarried;
    private static float _next;

    // 原版每帧清空描边名单再按任务重填，跟在后面补。幽灵和厨师原版就不描。内鬼看不到任务。
    [HarmonyPostfix, HarmonyPatch(typeof(SmellovisionUpdater), "Update")]
    private static void Add(SmellovisionUpdater __instance)
    {
        if (!(Plugin.Active || LocalView.InMatch) || LocalView.IsMole ||
            GameManager.instance.GetControlledPlayerController() is not RatController rat)
            return;
        // 队友叼起或放下戒指、预订牌时，自己的持物和任务进度都可能不变。
        int heistCarried = ServiceHeist.CarriedMask;
        if (rat.HeldObject != _held || ServiceTask.Progress != _progress || heistCarried != _heistCarried)
            _next = 0;
        if (ServiceGoals.ScanDue(ref _next))
        {
            (_held, _progress, _heistCarried) = (rat.HeldObject, ServiceTask.Progress, heistCarried);
            Lines.Clear();
            foreach (var goal in Steps.CurrentGoals())
            {
                if (!ServiceTask.IsCustom(goal))
                    continue;
                var target = TaskStep.Find(goal, rat);
                if (!target)
                    continue;
                // 双厕和烧纸可能同时指向同一团纸。原版会按名单逐个绘制。
                foreach (var part in target.GetComponentsInChildren<Renderer>())
                    if (!Lines.Contains(part))
                        Lines.Add(part);
            }
        }
        foreach (var line in Lines)
            if (line)
                __instance.CustomPass.HighlightRenderers.Add(line);
    }
}
