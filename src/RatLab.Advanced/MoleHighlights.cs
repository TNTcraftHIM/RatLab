using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

internal static class MoleHighlights
{
    private static readonly HashSet<Renderer> TaskRenderers = new();

    // 原版 Update 每帧重建列表。渲染前只删任务物件，鼠身和帽子的描边仍由原版决定。
    internal static void HideTasks()
    {
        TaskOutline.Reset();
        var camera = GameCamera.instance;
        if (!camera || !camera.SmellovisionPass.TryGetComponent<SmellovisionUpdater>(out var updater) ||
            updater.CustomPass?.HighlightRenderers is not { Count: > 0 } shown)
            return;

        foreach (var target in HighlightIfActive.All)
            foreach (var part in target.MyRenderers)
                TaskRenderers.Add(part);
        shown.RemoveAll(static part => TaskRenderers.Contains(part));
        TaskRenderers.Clear();
    }
}
