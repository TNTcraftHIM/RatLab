using System.Collections;
using System.Linq;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只在隔离的本机诊断运行。第一个取样使用原巡览的 .40s，后续取样不改相机、灯和判据。
    private static IEnumerator CheckRemixViews()
    {
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active || !GameManager.instance.InTestModeVar.Value)
        {
            Check("remix views require isolated muted practice", false);
            yield break;
        }
        var old = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            foreach (int layout in new[] { NativeRemix.MousePassage, NativeRemix.DoubleLoop })
            {
                RemixLab.Select(layout, 0);
                yield return Delay(.65f);
                if (Room.Current != Course.Remix || !NativeRemix.Root ||
                    NativeRemix.Layout != layout || !Exercises.Mice[0].IsControlled)
                {
                    Check($"view probe {layout} starts", false);
                    yield break;
                }
                // 每次严格按 1→2→3→4→0 的原顺序巡览。第二轮重访不重新组房。
                for (int pass = 0; pass < 2; pass++)
                {
                    for (int i = 1; i <= NativeRemix.PassageCount; i++)
                    {
                        int gate = i % NativeRemix.PassageCount;
                        string id = $"probe-{layout}-{pass}-{gate}";
                        RemixLab.Focus();
                        yield return Delay(.40f);
                        TraceRemixView(id + "-early");
                        bool early = AnnexPicture(id + "-early");
                        // 不降阈值，不把二次成功当作首张成功。记录两个画面及采集后的状态。
                        yield return Delay(.50f);
                        TraceRemixView(id + "-late");
                        bool late = AnnexPicture(id + "-late");
                        var feet = NativeRemix.Door(gate) - NativeRemix.Direction(gate) * 1.35f;
                        bool at = RemixLab.Gate == gate && LayoutDrills.Standing(Exercises.Mice[0], feet);
                        Check($"{id} expected eye and both take samples early={early} late={late}", at && early && late);
                    }
                }
            }
        }
        finally
        {
            DrillInput.Move = old;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.4f);
        Check("remix view probe cleaned up", !NativeRemix.Root);
    }

    private static void TraceRemixView(string id)
    {
        var camera = GameCamera.instance.Cam;
        var pose = camera.transform;
        var rat = Exercises.Mice[0];
        var eye = rat.FirstPersonCameraPosition;
        var root = NativeRemix.Root;
        var origin = pose.position;
        var planes = GeometryUtility.CalculateFrustumPlanes(camera);
        var meshes = root.GetComponentsInChildren<MeshRenderer>(true);
        var visible = meshes.Where(m => m.gameObject.activeInHierarchy && m.enabled &&
            !m.forceRenderingOff && (camera.cullingMask & (1 << m.gameObject.layer)) != 0 &&
            GeometryUtility.TestPlanesAABB(planes, m.bounds)).ToArray();
        var lights = root.GetComponentsInChildren<Light>(true);
        var active = lights.Where(l => l.isActiveAndEnabled && l.intensity > 0 &&
            (l.cullingMask & 1) != 0).ToArray();
        var hit = Physics.RaycastAll(origin, pose.forward, 30, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore).Where(h => !h.collider.GetComponentInParent<RatController>())
            .OrderBy(h => h.distance).FirstOrDefault();
        var info = hit.collider
            ? $"{hit.collider.name}@{hit.distance:F4} owner={hit.collider.transform.root.name} point={hit.point:F4}"
            : "no-hit";
        var closest = active.OrderBy(l => Vector3.Distance(l.transform.position, origin)).Take(3);
        string values = string.Join(" | ", closest.Select(l =>
            $"{l.name} {l.transform.position:F2} I={l.intensity:F2} R={l.range:F2}"));
        Room.Trace($"[view] {id} frame={Time.frameCount} time={Time.time:F3} rat={rat.CharacterController.bounds.center:F4} " +
            $"eye={eye.position:F4} look={eye.forward:F4} cam={origin:F4} forward={pose.forward:F4} " +
            $"delta={Vector3.Distance(eye.position, origin):F4} mask={camera.cullingMask:X8} " +
            $"clip={camera.nearClipPlane:F3}..{camera.farClipPlane:F2} fov={camera.fieldOfView:F2} " +
            $"occlusion={camera.useOcclusionCulling} layer={camera.gameObject.layer} ray={info}");
        Room.Trace($"[view] {id} meshes={meshes.Length} disabled={meshes.Count(r => !r.enabled)} " +
            $"forced={meshes.Count(r => r.forceRenderingOff)} frustum={visible.Length} " +
            $"visible={visible.Count(r => r.isVisible)} offscreen={visible.Count(r => !r.isVisible)} " +
            $"light={active.Length}/{lights.Length} reachesEye={active.Count(l => Vector3.Distance(origin, l.transform.position) < l.range)} " +
            $"reachesHit={active.Count(l => hit.collider && Vector3.Distance(hit.point, l.transform.position) < l.range)} near={values}");
    }
}
