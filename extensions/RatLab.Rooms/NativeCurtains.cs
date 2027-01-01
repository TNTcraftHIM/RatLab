using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Rooms;

// 原餐厅的可见性表在 x=12 或 z=6 两边会把这三幅窗帘单独藏掉，窗框仍在。
[HarmonyPatch]
internal static class NativeCurtains
{
    private static readonly RoomStations.Visibility Curtains = new();
    private static Scene _scene;

    // 在重排接管门洞之前摘下原件。切换布局时仍在同一间餐厅，不重复登记。
    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), "InitLevel")]
    private static void Place(GameManager __instance)
    {
        var scene = SceneManager.GetActiveScene();
        if (scene == _scene || __instance.CurrentLevel.Id != LevelId.Restaurant ||
            __instance.CurrentLevel.SceneName != scene.name)
            return;

        var meshes = new HashSet<Renderer>();
        foreach (int window in new[] { 2, 4, 7 })
        {
            // Find 只取启用的原件。相邻的 curtain_test_2 (1) 是另一种窗帘。
            var curtain = GameObject.Find($"/BigWindow ({window})/curtain_test_2");
            if (curtain && curtain.scene == scene && curtain.TryGetComponent<MeshRenderer>(out var mesh) && mesh.enabled)
                meshes.Add(mesh);
        }
        if (meshes.Count == 0)
            return;

        _scene = scene;
        SceneManager.sceneUnloaded += Unloaded;
        Curtains.Reveal(meshes);
    }

    // 直接断开或练习房换场景时没有联机返厅回调。
    private static void Unloaded(Scene scene)
    {
        if (scene == _scene)
            Restore();
    }

    internal static void Restore()
    {
        SceneManager.sceneUnloaded -= Unloaded;
        _scene = default;
        Curtains.Restore();
    }
}
