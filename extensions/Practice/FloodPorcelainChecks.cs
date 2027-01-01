using System.Collections;
using System.Linq;
using RatLab.Rooms;
using UnityEngine;
using UnityEngine.Rendering;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static (MeshRenderer Shard, Material[] Dry, Material[] Wet) _glassReset;

    // 同一帧拍完。只借两块碎片的外观，不动刚体，也不复制原版的回收和联网组件。
    private static IEnumerator FloodPorcelain()
    {
        if (!Room.HasArg("-ratlab-flood-porcelain-check"))
            yield break;

        // Build 27255890：6 号是大片白瓷，瓶身 2 号有两层 NiceGlass 和一层 WineBottleGlass。
        var pieces = Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None)
            .Where(body => body.name.StartsWith("Fracture Object", System.StringComparison.Ordinal))
            .Select(body => body.GetComponent<MeshRenderer>()).ToArray();
        var plate = pieces.Where(m => m.name == "Fracture Object 6" && m.TryGetComponent<SurfaceData>(out var surface) &&
            surface.DisplacementType == DisplacementType.PorcelainShards).OrderBy(m => m.bounds.size.y).FirstOrDefault();
        // 南边的原版破瓶在干地上。不能借已经换过材质的水下玻璃来验进水。
        var glass = pieces.Where(m => m.name == "Fracture Object 2" &&
            m.transform.parent.name.StartsWith("FracturedBottle", System.StringComparison.Ordinal) &&
            m.sharedMaterials.All(mat => mat.renderQueue == (int)RenderQueue.Transparent))
            .OrderByDescending(m => m.sharedMaterials.Any(mat => mat.name == "WineBottleGlass")).FirstOrDefault();
        Check("both stock porcelain and bottle glass are available", plate && glass);
        if (!plate || !glass)
            yield break;

        // 取第一次亮处实测的镜头。两块碎片分居画面左右，中间留出准星和折射偏移的空间。
        const int width = 640, height = 360;
        var eye = new Vector3(6.718f, 1.081f, 2.718f);
        var target = new Vector3(6.718f, .01f, 3.25f);
        var root = GameObject.Find(NativeFloodedBistro.RootName).transform;
        var water = root.Find(NativeFloodedBistro.WaterName).GetComponent<MeshRenderer>();
        var foam = root.Find(NativeFloodedBistro.FoamName).GetComponent<MeshRenderer>();
        var volume = root.Find(NativeFloodUnder.VolumeName).GetComponent<Volume>();
        var camera = GameCamera.instance.Cam;
        var view = camera.transform;
        var saved = new Pose(view.position, view.rotation);
        var todo = GameCanvas.instance.GetScreen<GameScreen>().TodoText.gameObject;
        bool shown = todo.activeSelf, waterOff = water.forceRenderingOff, foamOff = foam.forceRenderingOff;
        float weight = volume.weight;
        var originals = pieces.Where(m => !m.forceRenderingOff).ToArray();
        var pair = new GameObject("RatLab · Flood shard check");
        try
        {
            view.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            volume.weight = 0f;
            // 同一个地板点可能正好刷了别的碎盘或碎瓶。
            foreach (var original in originals)
                original.forceRenderingOff = true;
            var bottle = new GameObject("FracturedBottle").transform;
            bottle.SetParent(pair.transform, false);
            var ceramic = Copy(plate, pair.transform, -.36f);
            var shard = Copy(glass, bottle, .36f);
            var originalSlots = shard.sharedMaterials;
            Check("the water surface is visible for the shard comparison", water.enabled && !waterOff);
            water.forceRenderingOff = foam.forceRenderingOff = true;
            var dry = Measure("dry");
            water.forceRenderingOff = waterOff;
            foam.forceRenderingOff = foamOff;
            NativeFloodGlass.Watch(bottle.gameObject);
            NativeFloodGlass.Tick();
            var submerged = shard.sharedMaterials;
            Check($"flood glass enters refraction first, queues={string.Join(",", submerged.Select(m => m.renderQueue))}",
                submerged.Length == originalSlots.Length && submerged.All(m => m.renderQueue == 2750) &&
                originalSlots.All(m => m.renderQueue == (int)RenderQueue.Transparent) &&
                ceramic.sharedMaterials.SequenceEqual(plate.sharedMaterials));
            var wet = Measure("wet");
            // 修复前，玻璃透出棕地板，青色指标为 -10.8。只换队列但画面没变也要报错。
            Check("both porcelain and glass take on the water colour", wet.Plate > 0f && wet.Plate > dry.Plate &&
                wet.Glass > 0f && wet.Glass > dry.Glass);

            bottle.position = Vector3.up;
            NativeFloodGlass.Tick();
            Check("glass leaves water with every original material", shard.sharedMaterials.SequenceEqual(originalSlots));

            // 水位还会退到开局高度。放到北墙内侧，留一片始终在水下的玻璃给真正的换图复位。
            bottle.position = Vector3.forward * (NativeFloodedBistro.Bow - target.z - shard.bounds.extents.z);
            NativeFloodGlass.Tick();
            Check("glass re-enters the water before reset", shard.sharedMaterials.All(m => m.renderQueue == 2750));
            shard.forceRenderingOff = true;
            bottle.SetParent(null, true);
            _glassReset = (shard, originalSlots, shard.sharedMaterials);
        }
        finally
        {
            pair.SetActive(false);
            Object.Destroy(pair);
            foreach (var original in originals)
                original.forceRenderingOff = false;
            water.forceRenderingOff = waterOff;
            foam.forceRenderingOff = foamOff;
            volume.weight = weight;
            view.SetPositionAndRotation(saved.position, saved.rotation);
            todo.SetActive(shown);
        }

        MeshRenderer Copy(MeshRenderer source, Transform parent, float offset)
        {
            var obj = new GameObject(source.name, typeof(MeshFilter), typeof(MeshRenderer)) { layer = source.gameObject.layer };
            obj.transform.SetParent(parent, false);
            obj.transform.rotation = source.transform.rotation;
            obj.transform.localScale = source.transform.lossyScale;
            obj.GetComponent<MeshFilter>().sharedMesh = source.GetComponent<MeshFilter>().sharedMesh;
            var mesh = obj.GetComponent<MeshRenderer>();
            mesh.sharedMaterials = source.sharedMaterials;
            mesh.renderingLayerMask = source.renderingLayerMask;
            mesh.shadowCastingMode = source.shadowCastingMode;
            mesh.receiveShadows = source.receiveShadows;
            obj.transform.position += target + new Vector3(offset, mesh.bounds.extents.y, 0f) - mesh.bounds.center;
            var box = mesh.bounds;
            var uv = camera.WorldToViewportPoint(box.center);
            float depth = NativeFloodedBistro.Surface(box.min.z) - NativeFloodSurface.WaveHeight - box.max.y;
            string slots = string.Join(",", mesh.sharedMaterials.Select(m => $"{m.name}@{m.renderQueue}"));
            Check($"Flood shard {source.transform.parent.name}/{source.name} world={box.center:F3} " +
                $"png=({uv.x * width:F1},{(1f - uv.y) * height:F1}) eyeDepth={uv.z:F3} " +
                $"minWaterDepth={depth:F3} layer={obj.layer} slots={slots}", depth > 0f);
            return mesh;
        }

        (float Plate, float Glass) Measure(string state)
        {
            string id = "flood-porcelain-" + state;
            var baseline = Snapshot(null, true, width, height);
            var picture = Snapshot(id, true, width, height);
            pair.SetActive(false);
            var empty = Snapshot(id + "-empty", true, width, height);
            pair.SetActive(true);
            return (Sample("porcelain", width / 4), Sample("glass", width / 2));

            float Sample(string material, int start)
            {
                // 第二次实测的暗处，目标外的同帧 RGB 差值之和最大为 12。玻璃有明有暗，两个方向都计入。
                static int Difference(Color32 a, Color32 b) =>
                    Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
                int pixels = 0, noise = 0;
                var rgb = Vector3.zero;
                var center = Vector2.zero;
                for (int y = 0; y < height; y++)
                    for (int x = start; x < start + width / 4; x++)
                    {
                        int i = y * width + x;
                        var pixel = picture[i];
                        int drift = Difference(pixel, baseline[i]);
                        if (drift > 12)
                            noise++;
                        if (Difference(pixel, empty[i]) <= 12 + 3 * drift)
                            continue;
                        pixels++;
                        rgb += new Vector3(pixel.r, pixel.g, pixel.b);
                        center += new Vector2(x, height - 1 - y);
                    }
                // 和 ReorderVisible 一样，噪点之外至少还要有 80 个可辨像素。
                Check($"flood-{material}-{state} visible pixels={pixels} noise={noise}", pixels > noise + 80);
                if (pixels == 0)
                    return float.NaN;
                float cyan = ((rgb.y + rgb.z) * .5f - rgb.x) / pixels;
                Room.Trace($"flood-{material}-{state} center={center / pixels:F1} rgb={rgb / pixels:F1} cyan={cyan:F1}");
                return cyan;
            }
        }
    }

    private static void FloodPorcelainRestored()
    {
        if (!Room.HasArg("-ratlab-flood-porcelain-check"))
            return;
        var (shard, dry, wet) = _glassReset;
        _glassReset = default;
        Check("map reset returns the original glass and destroys the temporary materials",
            shard && shard.sharedMaterials.SequenceEqual(dry) && wet.All(m => !m));
        if (shard)
            Object.Destroy(shard.transform.parent.gameObject);
    }
}
