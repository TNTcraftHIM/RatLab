using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>由本机侦察员的有效状态帧驱动，沿用原版任务轮廓的渲染通道。</summary>
internal static class ScoutVision
{
    private static readonly Dictionary<Transform, SkinnedMeshRenderer[]> Bodies = new();
    private static readonly HashSet<Renderer> Added = new();
    private static List<Renderer> _targets;
    private static int _frame = -1;

    public static void Show()
    {
        var game = GameManager.instance;
        var camera = GameCamera.instance;
        if (!game || !camera || camera.InFreeModeOrEndOfGame ||
            game.CurrentGameState.Value != GameState.InGame || game.GameModeVar.Value != GameMode.Versus ||
            game.GetControlledPlayerController() is not RatController rat ||
            !rat.IsSpawned || !rat.IsControlled || rat.RatStateVar.Value == RatController.RatState.Dead)
        {
            Hide();
            return;
        }

        var pass = camera.SmellovisionPass;
        var updater = pass ? pass.GetComponent<SmellovisionUpdater>() : null;
        if (!updater || !updater.isActiveAndEnabled || updater.CustomPass?.HighlightRenderers == null)
        {
            Hide();
            return;
        }

        // SmellovisionUpdater.Update 每帧重建列表，LateUpdate 只追加，保留任务目标及原版角色高亮。
        var targets = updater.CustomPass.HighlightRenderers;
        if (_targets != targets)
            Hide();
        if (_frame == Time.frameCount)
            return;
        _frame = Time.frameCount;
        _targets = targets;
        Added.Clear();
        int originalCount = targets.Count;
        foreach (var chef in game.ChefControllers)
        {
            if (!chef || !chef.IsSpawned || !chef.Visuals)
                continue;
            if (!Bodies.TryGetValue(chef.Visuals, out var meshes))
            {
                meshes = chef.Visuals.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                Bodies.Add(chef.Visuals, meshes);
            }
            foreach (var mesh in meshes)
            {
                if (mesh && mesh.enabled && mesh.gameObject.activeInHierarchy &&
                    targets.IndexOf(mesh, 0, originalCount) < 0 && Added.Add(mesh))
                    targets.Add(mesh);
            }
        }
    }

    public static void Hide()
    {
        if (_targets == null)
            return;
        _targets.RemoveAll(Added.Contains);
        _targets = null;
        _frame = -1;
        Added.Clear();
        Bodies.Clear();
    }
}
