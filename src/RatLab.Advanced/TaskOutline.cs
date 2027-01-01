using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>扩展任务沿用原版的任务描边，每项只描<see cref="TaskStep">下一步</see>要碰的那一件。</summary>
[HarmonyPatch]
internal static class TaskOutline
{
    private static readonly List<Renderer> Lines = new();
    private static PickUpInteractable _held;
    private static int _progress;
    private static float _next;

    // 原版每帧清空描边名单再按任务重填，跟在后面补。幽灵和厨师原版就不描。内鬼看不到任务。
    [HarmonyPostfix, HarmonyPatch(typeof(SmellovisionUpdater), "Update")]
    private static void Add(SmellovisionUpdater __instance)
    {
        if (!(Plugin.Active || LocalView.InMatch) || LocalView.IsMole ||
            GameManager.instance.GetControlledPlayerController() is not RatController rat)
            return;
        // 找散落的东西要扫全场，限频。叼起、放下或任务有进度时马上换下一步。
        if (rat.HeldObject != _held || ServiceTask.Progress != _progress)
            _next = 0;
        if (ServiceGoals.ScanDue(ref _next))
        {
            (_held, _progress) = (rat.HeldObject, ServiceTask.Progress);
            Lines.Clear();
            foreach (var goal in GameManager.instance.GetCurrentGoals())
                if (ServiceTask.IsCustom(goal) && TaskStep.Find(goal, rat) is { } target)
                    Lines.AddRange(target.GetComponentsInChildren<Renderer>());
        }
        foreach (var line in Lines)
            if (line)
                __instance.CustomPass.HighlightRenderers.Add(line);
    }
}
