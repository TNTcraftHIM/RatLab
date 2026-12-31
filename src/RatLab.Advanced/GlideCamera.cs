using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>滑翔时只在本机放宽视野、转弯侧倾。原版每帧重设镜头，这里不改它的字段。</summary>
[HarmonyPatch]
internal static class GlideCamera
{
    private static GlideLens _lens;
    private static float _stock, _shown;

    // 原版第一人称从上一帧的视野角接着插值。先换回没加过的那个数，不然会一帧帧叠大。
    // 别处在这之间改过视野角时，以它为准。
    [HarmonyPrefix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static void Restore(GameCamera __instance)
    {
        if (_shown > 0f && Mathf.Abs(__instance.Cam.fieldOfView - _shown) < .01f)
            __instance.Cam.fieldOfView = _stock;
        _shown = 0f;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static void Apply(GameCamera __instance)
    {
        // 收翼和落地走平滑复原。被抱、眩晕、开菜单或换了镜头对象时当帧撤掉。
        if (__instance.InFreeModeOrEndOfGame || GameCanvas.instance.CurrentScreen is not GameScreen ||
            GameManager.instance.GetControlledPlayerController() is not RatController rat ||
            rat.IsHeldByChef || rat.IsStunnedOrDead())
        {
            _lens = default;
            return;
        }
        var wing = Movement.Wing;
        _lens.Step(Movement.Gliding, wing.Pace, wing.Bank, Time.deltaTime);
        if (!_lens.Active)
            return;
        var camera = __instance.Cam;
        _stock = camera.fieldOfView;
        _shown = camera.fieldOfView = _stock + _lens.Fov(rat.InFirstPersonVar.Value);
        camera.transform.rotation *= Quaternion.Euler(0f, 0f, _lens.Roll);
    }
}
