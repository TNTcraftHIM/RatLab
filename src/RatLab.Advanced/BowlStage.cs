using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;
using static RatLab.Advanced.DuelStageRoom;

namespace RatLab.Advanced;

/// <summary>封闭备餐间。各端只搭建相同的静态布景，不复制玩家或可揭起的碗。</summary>
internal static class BowlStage
{
    internal static readonly Vector3 Center = new(128, 1, 112);
    internal static GameObject Root { get; private set; }
    internal static Vector3 ChefSpawn => Center + Vector3.back * 3.35f;
    internal const float ChefYaw = 0;
    private const float Height = 1.05f, Row = .50f, Step = 1.16f;
    private static readonly Quaternion Flat = Quaternion.LookRotation(Vector3.up, Vector3.back);
    private static readonly Quaternion Across = Quaternion.LookRotation(Vector3.up, Vector3.left);

    // 1～3 从厨师左手到右手。Point 是碗沿承托面，Approach 是走近后脚底的位置。
    private static float Slot(int index) => index is >= 1 and <= 3
        ? (index - 2) * Step : throw new ArgumentOutOfRangeException(nameof(index));
    internal static Vector3 Point(int index) => Center + new Vector3(Slot(index), Height, Row);
    internal static Vector3 Approach(int index) => Center + new Vector3(Slot(index), 0, -.83f);

    internal static bool Contains(Vector3 world) => Root && InBounds(world);

    // 回场时布景可能已拆，远端身体的位置还没同步回来。
    internal static bool InBounds(Vector3 point)
    {
        var local = point - Center;
        return Mathf.Abs(local.x) <= 4 && Mathf.Abs(local.z) <= 5 && local.y is >= -.10f and <= 4.4f;
    }

    internal static bool Ensure()
    {
        if (Root && Root.activeInHierarchy)
            return true;
        Clear();
        try
        {
            Root = new GameObject("RatLab · Bowl kitchen");
            Root.SetActive(false);
            var room = Root.transform;
            room.position = Center;
            var table = DuelStageRoom.Build(room, cover: false, prop: "preptable (3)");
            var originals = Root.scene.GetRootGameObjects();
            Transform Find(string name)
            {
                var item = Array.Find(originals, go => go.name == name);
                return item ? item.transform : throw new InvalidOperationException($"Missing kitchen part: {name}.");
            }

            var board = Find("plankje (4)");
            var counter = Counter(room, table, 4.32f, 1.65f, Row, Height - .08f);
            // 一块木板跨过三个碗位。用原网格承托碗沿和鼠脚，避免三块台面之间的碰撞缝。
            Panel(counter, board, Flat, new Vector3(0, Height - .04f, Row), new Vector3(4.4f, .08f, 1.72f));
            var top = counter.GetChild(counter.childCount - 1);
            top.gameObject.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Wood;
            Screens(room, Find("wall (29)").Find("Plane.021"));
            Fill(room, Find("OfficePoint"));

            // 北墙备餐区留在逃跑线之外。桌后有 2.4 米落脚区，两侧各有约 1.5 米绕行道。
            Counter(room, table, 3.80f, 1.14f, 4.38f, 1.12f);
            Panel(room, board, Flat, new Vector3(0, 2.32f, 4.69f), new Vector3(3.28f, .08f, .60f));
            Panel(room, board.Find("Cube.183"), Flat, new Vector3(0, 2.19f, 4.86f), new Vector3(2.80f, .20f, .20f));
            Set(Find("plant3"), room, -1.53f, 1.12f, 4.51f);
            Set(Find("plate_stack"), room, -.99f, 1.12f, 4.24f);
            Set(Find("mug_new (4)"), room, -.56f, 1.12f, 4.14f);
            Set(Find("mayo (3)"), room, 1.28f, 1.12f, 4.45f);
            Set(Find("sunflower_oil"), room, -1.21f, 2.36f, 4.64f);
            Set(Find("rice (9)"), room, -.87f, 2.36f, 4.70f);
            Set(Find("coffee_filters"), room, .74f, 2.36f, 4.66f);
            Set(Find("plate_stack_2 (3)"), room, 1.13f, 2.36f, 4.69f);
            Root.SetActive(true);
            Physics.SyncTransforms();
            CheckSurface(top.GetComponent<MeshCollider>());
            return true;
        }
        catch (Exception error)
        {
            Clear();
            Debug.LogException(error);
            return false;
        }
    }

    private static Transform Counter(Transform room, Transform source, float width, float depth, float z, float top)
    {
        var counter = new GameObject("RatLab · Prep counter").transform;
        counter.SetParent(room, false);
        counter.gameObject.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Metal;
        Panel(counter, source, Across, new Vector3(0, top - .089f, z), new Vector3(width, .178f, depth));
        float legs = top - .07f;
        Panel(counter, source.Find("Cube.146"), Across, new Vector3(0, legs * .5f, z),
            new Vector3(width - .18f, legs, depth - .12f));
        Panel(counter, source.Find("Cube.147"), Across, new Vector3(0, .40f, z),
            new Vector3(width - .14f, .10f, depth - .09f));
        return counter;
    }

    // 隔墙紧贴木板两端，瓷砖朝向两侧。厨师绕到外侧时，视线和交互射线都要先碰到墙。
    private static void Screens(Transform room, Transform wall)
    {
        var tiles = wall.Find("Plane.042");
        var baseboard = wall.Find("Cube.332");
        foreach (int sign in new[] { -1, 1 })
        {
            var center = new Vector3(sign * 2.31f, 0, Row);
            Panel(room, wall, Flat, center + Vector3.up * 2.15f, new Vector3(.20f, 4.40f, 2.40f));
            foreach (var face in new[] { Vector3.right, Vector3.left })
            {
                var along = Vector3.Cross(face, Vector3.up);
                Panel(room, tiles, Quaternion.LookRotation(face, along),
                    center + face * .105f + Vector3.up * .86f, new Vector3(.01f, 1.56f, 2.40f));
                Panel(room, baseboard, Quaternion.LookRotation(Vector3.up, along),
                    center + face * .12f + Vector3.up * .045f, new Vector3(.04f, .09f, 2.40f));
            }
        }
    }

    // 原吊灯在碗后上方。补光沿台前对称放置，不随选中的碗改变方向或强度。
    private static void Fill(Transform room, Transform donor)
    {
        if (!donor.TryGetComponent<Light>(out var light) || light.type != LightType.Point ||
            !donor.GetComponent<HDAdditionalLightData>() || donor.childCount != 0 ||
            donor.GetComponents<Component>().Length != 3)
            throw new InvalidOperationException("Unexpected kitchen fill light.");
        foreach (float x in new[] { -Step, Step })
        {
            var copy = Object.Instantiate(light, room.TransformPoint(new Vector3(x, 2.76f, -.72f)), donor.rotation, room);
            copy.enabled = true;
            copy.gameObject.SetActive(true);
        }
    }

    private static void Set(Transform donor, Transform room, float x, float y, float z)
    {
        // 保留碟沿、瓶盖和盆栽叶片的相对位置，不复制原版脚本、声音或联网对象。
        if (!donor.TryGetComponent<MeshCollider>(out var solid) || !solid.enabled || !donor.gameObject.activeInHierarchy ||
            donor.GetComponentsInChildren<Component>(true).Any(c => c is not (Transform or MeshFilter or MeshRenderer or MeshCollider)))
            return;
        var copy = Object.Instantiate(donor.gameObject, room, false);
        copy.transform.localPosition = new Vector3(x, y + donor.position.y - solid.bounds.min.y, z);
        foreach (var mesh in copy.GetComponentsInChildren<MeshRenderer>(true))
        {
            mesh.forceRenderingOff = false;
            mesh.allowOcclusionWhenDynamic = false;
        }
    }

    private static void CheckSurface(MeshCollider table)
    {
        // 除了中心，逐碗检查口沿四个方位。碰撞面必须与摆放接口给出的高度一致。
        for (int index = 1; index <= 3; index++)
            foreach (var offset in new[] { Vector3.zero, Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
            {
                var point = Point(index) + offset * .25f;
                var ray = new Ray(point + Vector3.up * .10f, Vector3.down);
                if (!table.Raycast(ray, out var hit, .20f) || hit.normal.y < .99f || Mathf.Abs(point.y - hit.point.y) > .002f)
                    throw new InvalidOperationException($"No level support at bowl {index}.");
            }
    }

    internal static void Clear()
    {
        var room = Root;
        Root = null;
        if (!room)
            return;
        room.SetActive(false);
        Object.Destroy(room);
        Physics.SyncTransforms();
    }
}
