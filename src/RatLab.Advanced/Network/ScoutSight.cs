using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Advanced;

/// <summary>只有真人厨师本机能读取最终镜头。向房主报可见身体，不接收侦察员名单。</summary>
[HarmonyPatch]
internal static class ScoutSight
{
    private static Dictionary<ulong, long> _seen = new(), _next = new();
    private static uint _epoch;
    private static ulong _chef;
    private static long _sample = -1;

    // 原版在 LateUpdate 平滑眼位并叠加震屏。每秒最多取 15 次，低帧率时不补扫。
    [HarmonyPostfix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static void Observe(GameCamera __instance)
    {
        long sample = (long)(Time.unscaledTimeAsDouble * 15d);
        if (_sample == sample || __instance != GameCamera.instance)
            return;
        _sample = sample;
        uint epoch = Session.Epoch;
        if (_epoch != epoch)
        {
            _epoch = epoch;
            _seen.Clear();
        }
        if (epoch == 0 || !Session.Roles)
            return;

        var game = GameManager.instance;
        var chef = game.GetControlledPlayerController() as ChefController;
        if (!chef && _seen.Count == 0)
            return;
        double now = game.NetworkManager.ServerTime.Time;
        _next.Clear();
        var camera = __instance.Cam;
        if (chef && chef.IsSpawned && chef.CharacterController && chef.Bot && camera && camera.isActiveAndEnabled &&
            GameCanvas.instance && !GameCanvas.instance.ShowLoadingScreen && chef.CanControlCharacter() &&
            LocalView.TryGetState(chef, out _) && !Duel.Contains(chef) && !LocalView.FullyHidden(chef))
        {
            if (_chef != chef.NetworkObjectId)
            {
                _chef = chef.NetworkObjectId;
                _seen.Clear();
            }
            var eye = camera.transform.position;
            var check = (Mask: 0, Blocked: true);
            int scenery = ScoutAlert.Scenery | chef.Bot.VisibilityMask;
            foreach (var rat in game.RatControllers)
            {
                if (!rat || !rat.IsSpawned || !rat.CharacterController || !rat.CharacterController.enabled ||
                    rat.ControllingClientIdVar.Value != rat.OwnerClientId || rat.IsStunnedOrDead() ||
                    !rat.AllVisuals || !rat.AllVisuals.gameObject.activeInHierarchy ||
                    !Visible(rat, camera, eye, scenery | rat.VisibilityCheckMask, ref check) ||
                    !RatStatus.CanLocate(rat))
                    continue;

                ulong actor = rat.NetworkObjectId;
                // 亮起马上报，持续可见时每两个采样周期续一次。
                if (!_seen.TryGetValue(actor, out long renew) || sample >= renew)
                {
                    Session.ReportSight(_chef, actor, now, true);
                    renew = sample + 2;
                }
                _next[actor] = renew;
            }
        }
        foreach (var pair in _seen)
            if (!_next.ContainsKey(pair.Key))
                Session.ReportSight(_chef, pair.Key, now, false);
        (_seen, _next) = (_next, _seen);
    }

    private static bool Visible(RatController rat, Camera camera, Vector3 eye, int mask,
        ref (int Mask, bool Blocked) check)
    {
        int needed = 2;
        bool checkedBody = false;
        var points = rat.VisibilityCheckPoints;
        // 此前一个点都没看见时，剩下的最后一点即使无遮挡也不够。
        for (int i = 0; points.Count - i >= needed; i++)
        {
            var point = points[i];
            if (!point)
                continue;
            var position = point.position;
            var p = camera.WorldToViewportPoint(position);
            if (!(p.x is >= 0f and <= 1f && p.y is >= 0f and <= 1f &&
                p.z >= camera.nearClipPlane && p.z <= camera.farClipPlane))
                continue;
            if (!checkedBody)
            {
                // 先排除画外的鼠。相同遮挡层共用本次眼位的球查，不能从墙内发射线。
                if (check.Mask != mask)
                    check = (mask, Physics.CheckSphere(eye, .01f, mask, QueryTriggerInteraction.Ignore));
                var hiding = rat.HideInObjectHelper;
                if (check.Blocked || !hiding || !hiding.IsVisible ||
                    (hiding.IsInObject && !hiding.VisibleToCamera(eye)) || !Rendered(rat, camera.cullingMask))
                    return false;
                checkedBody = true;
            }
            if (!Physics.Linecast(eye, position, out _, mask, QueryTriggerInteraction.Ignore) && --needed == 0)
                return true;
        }
        return false;
    }

    private static bool Rendered(RatController rat, int layers)
    {
        if (!rat.RatAnimation)
            return false;
        foreach (var part in rat.RatAnimation.RatRenderers)
            if (part && part.enabled && !part.forceRenderingOff && part.gameObject.activeInHierarchy &&
                part.shadowCastingMode != ShadowCastingMode.ShadowsOnly && (layers & (1 << part.gameObject.layer)) != 0)
                return true;
        return false;
    }
}
