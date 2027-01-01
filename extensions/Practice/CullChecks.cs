using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Koenigz.PerfectCulling;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 四个 90° 方向拼成一圈，每个方向 512×512。
    private const int CullFace = 512;
    // 窗帘另查实际画面。其余原件漏画最多的一件是 ceiling_wall (30)，实测 55 像素，取两倍。
    private const int CullLimit = 110;

    // 原版按拆墙前的房间烘焙了一张遮挡表。在每个站得下的地方环视一圈，
    // 找出表里藏起、实际没有东西挡住的原件。换回原图再看一遍，只算这张图多出来的。
    private static IEnumerator CheckCull()
    {
        var map = new Dictionary<MeshRenderer, (int Pixels, string Body, Vector3 Eye)>();
        yield return CullScan("map", map);
        if (!NativeReorder.Active)
            yield break;

        int layout = NativeReorder.Layout;
        NativeReorder.Reset();
        yield return Delay(.3f);
        var stock = new Dictionary<MeshRenderer, (int Pixels, string Body, Vector3 Eye)>();
        yield return CullScan("stock", stock);

        int Before(MeshRenderer mesh) => stock.TryGetValue(mesh, out var home) ? home.Pixels : 0;
        var lost = map.Where(p => p.Value.Pixels > Before(p.Key) + CullLimit).OrderByDescending(p => p.Value.Pixels).ToArray();
        int faint = map.Where(p => p.Value.Pixels <= Before(p.Key) + CullLimit)
            .Select(p => p.Value.Pixels - Before(p.Key)).DefaultIfEmpty().Max();
        Room.Trace($"Cull {layout} lost={lost.Length}, largest left under the limit={faint} px");
        foreach (var (mesh, (pixels, body, eye)) in lost)
            Room.Trace($"Cull {layout} hides {CullName(mesh)} at {mesh.bounds.center:F2}, {pixels} px from {body} eye {eye:F2}");
        Check($"cull {layout} hides nothing in plain sight, got {lost.Length}", lost.Length == 0);
        if (lost.Length == 0 || !Room.HasArg("-ratlab-preview"))
            yield break;

        NativeReorder.Begin(layout);
        NativeReorder.Place();
        for (int i = 0; i < Mathf.Min(3, lost.Length); i++)
            yield return CullPicture($"cull-{layout}-{i + 1}", lost[i].Value.Eye, lost[i].Key.bounds.center);
        NativeReorder.Reset();
    }

    private static byte CullMark(int index) => (byte)(index * 151 + 89);

    private static string CullName(Component item) =>
        item.transform.parent ? CullName(item.transform.parent) + "/" + item.name : item.name;

    // 原图和重排会漏掉同一片帘，不能只比两张图的差。Build 27255890 的遮挡表中，
    // 这三扇窗从格 373 到 374、517 到 553、512 到 548 时，窗框一直在，帘从不画变成画。
    private static IEnumerator CullCurtains(string phase, PerfectCullingCamera culling)
    {
        var camera = GameCamera.instance.Cam;
        var view = camera.transform;
        var home = new Pose(view.position, view.rotation);
        var curtains = new HashSet<Renderer>();
        var edges = new[]
        {
            (Window: 2, Eye: new Vector3(12, 2.1f, -3), Across: Vector3.right),
            (Window: 4, Eye: new Vector3(11, 2.1f, 6), Across: Vector3.forward),
            (Window: 7, Eye: new Vector3(1, 2.1f, 6), Across: Vector3.forward)
        };
        try
        {
            foreach (var (window, eye, across) in edges)
            {
                var root = GameObject.Find($"/BigWindow ({window})");
                var curtain = root ? root.transform.Find("curtain_test_2") : null;
                var frame = root ? root.transform.Find("WindowModel") : null;
                if (!curtain || !curtain.TryGetComponent<MeshRenderer>(out var cloth) ||
                    !frame || !frame.TryGetComponent<MeshRenderer>(out var border))
                {
                    Check($"cull {phase} window {window} has its curtain and frame", false);
                    continue;
                }
                curtains.Add(cloth);
                var unused = new[] { "curtain_test", "curtain_test_2 (1)", "curtain_test_3" }
                    .Select(name => root.transform.Find(name)).ToArray();
                foreach (int side in new[] { -1, 1 })
                {
                    // 跨格前后各离格线一厘米。分两帧触发原版查表，不能先关掉剔除再读可见性。
                    yield return null;
                    var at = eye + across * (.01f * side);
                    view.SetPositionAndRotation(at, Quaternion.LookRotation(cloth.bounds.center - at));
                    Snapshot(null, true, 64, 36);
                    string id = $"curtain-{phase}-{window}-{(side < 0 ? "before" : "after")}";
                    Check($"{id} keeps only the original curtain visible beside its frame",
                        culling && culling.isActiveAndEnabled &&
                        border.enabled && border.gameObject.activeInHierarchy && !border.forceRenderingOff &&
                        cloth.enabled && cloth.gameObject.activeInHierarchy && !cloth.forceRenderingOff &&
                        unused.All(item => item && !item.gameObject.activeSelf));
                    ReorderVisible(id, curtain);
                }
            }
        }
        finally
        {
            view.SetPositionAndRotation(home.position, home.rotation);
        }
        var groups = PerfectCullingVolume.AllVolumes.SelectMany(v => v.bakeGroups).ToArray();
        Check($"cull {phase} keeps the three curtains out of their original culling groups",
            curtains.Count == 3 && curtains.All(r => groups.Any(g => g.renderers.Contains(r)) &&
                groups.All(g => !g.ContainsRuntimeRenderer(r))));
        if (!NativeReorder.Active)
            Check($"cull {phase} table contains every original renderer except the three curtains",
                groups.All(g => g.renderers.All(r => !r || curtains.Contains(r) || g.ContainsRuntimeRenderer(r)) &&
                    g.GetRuntimeRendererCount() == g.renderers.Count(r => r && !curtains.Contains(r))));
    }

    private static IEnumerator CullScan(string phase, Dictionary<MeshRenderer, (int Pixels, string Body, Vector3 Eye)> worst)
    {
        var view = GameCamera.instance;
        var cam = view.Cam;
        var culling = cam.GetComponent<PerfectCullingCamera>();
        // 门随时会打开，按门扇不挡视线算。角色会走动，也不算遮挡。
        var meshes = Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None).Where(m => m.enabled &&
            (cam.cullingMask & 1 << m.gameObject.layer) != 0 && m.shadowCastingMode != ShadowCastingMode.ShadowsOnly &&
            m.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh &&
            !m.GetComponentInParent<PlayerController>() && !m.GetComponentInParent<BigRotatingDoorInteractable>()).ToArray();
        // 透明件只有窗玻璃一类，不挡后面的东西，少画了也看不出来。
        var solid = meshes.Select(m => !m.sharedMaterials.Any(s => s && s.renderQueue >= (int)RenderQueue.GeometryLast)).ToArray();
        // 每件涂一种纯色，读回颜色就知道最前面是谁。
        var shader = Shader.Find("Hidden/Internal-Colored");
        var paints = meshes.Select((m, i) =>
        {
            var source = m.sharedMaterials.FirstOrDefault(s => s);
            var paint = new Material(shader);
            paint.SetInt("_SrcBlend", (int)BlendMode.One);
            paint.SetInt("_DstBlend", (int)BlendMode.Zero);
            paint.SetInt("_ZWrite", solid[i] ? 1 : 0);
            paint.SetInt("_Cull", source && source.HasProperty("_CullMode") ? (int)source.GetFloat("_CullMode") : (int)CullMode.Back);
            // 蓝色放校验。少数网格自带顶点色，会把编号染乱，读回时靠它认出来。
            paint.color = new Color32((byte)(i + 1), (byte)(i + 1 >> 8), CullMark(i), 255);
            return paint;
        }).ToArray();
        var order = Enumerable.Range(0, meshes.Length).OrderByDescending(i => solid[i]).ToArray();
        var target = new RenderTexture(CullFace * 2, CullFace * 2, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        var frame = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false);
        var lens = Matrix4x4.Perspective(90, 1, cam.nearClipPlane, cam.farClipPlane);
        var hidden = new bool[meshes.Length];
        var counts = new int[meshes.Length];
        var eyes = CullEyes();
        view.enabled = false;
        try
        {
            yield return CullCurtains(phase, culling);
            foreach (var (body, eye) in eyes)
            {
                // 原版在每次渲染前按相机位置查表，每帧只清一次旧结果。无窗口时不会自己渲染，用一张小图触发。
                yield return null;
                cam.transform.position = eye;
                Snapshot(null, true, 64, 36);
                for (int i = 0; i < meshes.Length; i++)
                    hidden[i] = meshes[i].forceRenderingOff && solid[i];
                culling.enabled = false;
                var draw = new CommandBuffer();
                draw.SetRenderTarget(target);
                draw.ClearRenderTarget(true, true, Color.clear);
                for (int side = 0; side < 4; side++)
                {
                    var look = Matrix4x4.Scale(new Vector3(1, 1, -1)) *
                        Matrix4x4.TRS(eye, Quaternion.Euler(0, 90 * side, 0), Vector3.one).inverse;
                    var planes = GeometryUtility.CalculateFrustumPlanes(lens * look);
                    draw.SetViewport(new Rect(side % 2 * CullFace, side / 2 * CullFace, CullFace, CullFace));
                    draw.SetViewProjectionMatrices(look, lens);
                    foreach (int i in order)
                        if (!meshes[i].forceRenderingOff && GeometryUtility.TestPlanesAABB(planes, meshes[i].bounds))
                            for (int part = 0; part < meshes[i].sharedMaterials.Length; part++)
                                draw.DrawRenderer(meshes[i], paints[i], part);
                }
                Graphics.ExecuteCommandBuffer(draw);
                draw.Release();
                culling.enabled = true;
                var saved = RenderTexture.active;
                RenderTexture.active = target;
                frame.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                RenderTexture.active = saved;

                System.Array.Clear(counts, 0, counts.Length);
                foreach (var pixel in frame.GetPixelData<Color32>(0))
                {
                    int i = (pixel.r | pixel.g << 8) - 1;
                    if (i >= 0 && i < meshes.Length && pixel.b == CullMark(i))
                        counts[i]++;
                }
                for (int i = 0; i < meshes.Length; i++)
                    if (hidden[i] && counts[i] > (worst.TryGetValue(meshes[i], out var last) ? last.Pixels : 0))
                        worst[meshes[i]] = (counts[i], body, eye);
            }
        }
        finally
        {
            view.enabled = true;
            foreach (var paint in paints)
                Object.Destroy(paint);
            Object.Destroy(target);
            Object.Destroy(frame);
        }
        Room.Trace($"Cull {phase} eyes={eyes.Count} meshes={meshes.Length} hidden in sight={worst.Count(w => w.Value.Pixels > CullLimit)} " +
            $"worst={(worst.Count == 0 ? 0 : worst.Values.Max(w => w.Pixels))}");
    }

    // 餐厅地面每隔 1 米取一处。遮挡表每格 2 米，每格能查到四处。鼠另查桌面和柜面。
    private static List<(string Body, Vector3 Eye)> CullEyes()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        // 碰撞体离地还隔着一层皮厚。
        static float Rise(PlayerController actor, Transform eye) =>
            eye.position.y - actor.CharacterController.bounds.min.y + actor.CharacterController.skinWidth;
        var chefEye = Vector3.up * Rise(chef, chef.CameraPositionTransform);
        var ratEye = Vector3.up * Rise(rat, rat.FirstPersonCameraPosition);
        static bool Solid(Collider c) => !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>() &&
            !c.GetComponentInParent<BigRotatingDoorInteractable>();
        static bool Fits(PlayerController actor, Vector3 feet)
        {
            var size = actor.CharacterController.bounds.extents;
            var low = feet + Vector3.up * (size.x + .06f);
            return !Physics.OverlapCapsule(low, feet + Vector3.up * Mathf.Max(size.x + .06f, 2 * size.y - size.x), size.x,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(Solid);
        }

        var eyes = new List<(string, Vector3)>();
        for (float x = -14.5f; x < 18; x++)
            for (float z = -23.5f; z < 11; z++)
            {
                var tops = Physics.RaycastAll(new Vector3(x, 2.4f, z), Vector3.down, 2.5f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore).Where(h => Solid(h.collider) && h.normal.y > .9f)
                    .Select(h => h.point).OrderBy(p => p.y).ToArray();
                if (tops.Length == 0 || Mathf.Abs(tops[0].y) > .1f)
                    continue;
                if (Fits(chef, tops[0]))
                    eyes.Add(("chef", tops[0] + chefEye));
                if (Fits(rat, tops[0]))
                    eyes.Add(("rat", tops[0] + ratEye));
                if (tops[^1].y > .4f && Fits(rat, tops[^1]))
                    eyes.Add(("rat on furniture", tops[^1] + ratEye));
            }
        return eyes;
    }

    // 同一个位置存两张：原版查表的画面，和全部显示的画面。
    private static IEnumerator CullPicture(string name, Vector3 eye, Vector3 target)
    {
        var view = GameCamera.instance;
        var culling = view.Cam.GetComponent<PerfectCullingCamera>();
        view.enabled = false;
        try
        {
            view.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            // 换位置后曝光要几帧才稳。
            for (int i = 0; i < 20; i++)
            {
                Snapshot(null, true);
                yield return null;
            }
            var table = Snapshot(name + "-table", true);
            culling.enabled = false;
            for (int i = 0; i < 20; i++)
            {
                Snapshot(null, true);
                yield return null;
            }
            var open = Snapshot(name + "-open", true);
            int changed = table.Where((p, i) => Mathf.Abs(p.r - open[i].r) + Mathf.Abs(p.g - open[i].g) +
                Mathf.Abs(p.b - open[i].b) > 40).Count();
            Room.Trace($"Cull picture {name} eye={eye:F2} target={target:F2} changed={changed}/{table.Length}");
        }
        finally
        {
            culling.enabled = true;
            view.enabled = true;
        }
    }
}
