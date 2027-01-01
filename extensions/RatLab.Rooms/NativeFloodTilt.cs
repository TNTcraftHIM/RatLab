using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>
/// 沉船餐厅的倾斜只在本机画面上。绕镜头正前方侧倾，准星指哪还是哪。
/// 倾多少只看朝向：横着看最歪，顺着船身看不歪。不跟走动，也不来回晃。
/// </summary>
[HarmonyPatch]
internal static class NativeFloodTilt
{
    private static (Transform Lamp, Pose Home, Vector3 Hook)[] _lamps = { };

    // 吊灯不跟着屋子歪，照样垂直于水面挂着。墙和灯一对比，才看得出是屋子歪了。
    internal static void Hang()
    {
        _lamps = Object.FindObjectsByType<Lamp>(FindObjectsSortMode.None).Select(lamp =>
        {
            var pose = lamp.transform;
            float top = lamp.GetComponentsInChildren<Renderer>().Max(part => part.bounds.max.y);
            return (pose, new Pose(pose.position, pose.rotation), new Vector3(pose.position.x, top, pose.position.z));
        }).ToArray();
        Place();
    }

    internal static void Place()
    {
        var plumb = Quaternion.FromToRotation(Vector3.up, NativeFloodedBistro.Up);
        foreach (var (lamp, home, hook) in _lamps)
            lamp.SetPositionAndRotation(hook + plumb * (home.position - hook), plumb * home.rotation);
    }

    internal static void Reset()
    {
        // 中途返厅时灯先随场景销毁。
        foreach (var (lamp, home, _) in _lamps)
            if (lamp)
                lamp.SetPositionAndRotation(home.position, home.rotation);
        _lamps = new (Transform, Pose, Vector3)[0];
    }

    internal static Quaternion Lean(Quaternion level)
    {
        var right = level * Vector3.right;
        return level * Quaternion.Euler(0f, 0f, -Mathf.Asin(Vector3.Dot(NativeFloodedBistro.Up, right)) * Mathf.Rad2Deg);
    }

    // 原版每帧重摆镜头，所以每帧从摆正的朝向算起。自由视角和结算画面不重摆，再倾会越转越歪。
    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static void Tilt(GameCamera __instance)
    {
        if (!NativeFloodedBistro.Active)
            return;
        // 原版和观战视角都已摆好镜头。移出船外也要更新水下效果，才能退掉上一帧的颜色。
        NativeFloodUnder.Tick(__instance);
        if (!__instance.Cam || __instance.InFreeModeOrEndOfGame)
            return;
        var view = __instance.Cam.transform;
        if (!NativeFloodedBistro.Aboard(view.position))
            return;
        // 滑翔转弯的侧倾也绕同一根轴，先后都能叠加。
        var level = Quaternion.LookRotation(view.forward);
        view.rotation = Lean(level) * (Quaternion.Inverse(level) * view.rotation);
    }

    /// <summary>鼠和幽灵按镜头的右方向算 A、D 往哪走，低头又侧倾时会偏几度。只在它们走路那一步摆正。</summary>
    [HarmonyPatch]
    private static class Steering
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(RatController), "FixedUpdate");
            yield return AccessTools.Method(typeof(GhostController), "FixedUpdate");
        }

        [HarmonyPrefix]
        private static void Level(PlayerController __instance, out Quaternion? __state)
        {
            __state = null;
            if (!NativeFloodedBistro.Active || !__instance.IsControlled || GameCamera.instance.InFreeModeOrEndOfGame)
                return;
            var view = GameCamera.instance.Cam.transform;
            __state = view.rotation;
            view.rotation = Quaternion.LookRotation(view.forward);
        }

        [HarmonyPostfix]
        private static void Restore(Quaternion? __state)
        {
            if (__state.HasValue)
                GameCamera.instance.Cam.transform.rotation = __state.Value;
        }
    }
}
