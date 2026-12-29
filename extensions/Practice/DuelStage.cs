using System;
using RatLab.Rooms;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

/// <summary>临时决斗间。出生点和靶线都取脚底坐标，角色的传送与回场由课程处理。</summary>
internal static class DuelStage
{
    // 与原餐厅相距超过一发枪的射程。厨师从南端入场，鼠从任一侧的桶后起跑。
    private static readonly Vector3 Center = new(96, 1, 112);
    private static Transform _covers;
    internal static GameObject Root { get; private set; }
    internal static Vector3 ChefStart => Center + Vector3.back * 3.35f;
    internal static Vector3 RatStart => Center + Vector3.forward * .4f;
    internal static bool IsCover(Collider hit) => _covers && hit && hit.transform.parent == _covers;

    internal static bool Contains(Vector3 point)
    {
        var p = point - Center;
        return Root && Mathf.Abs(p.x) <= 4 && Mathf.Abs(p.z) <= 5 && p.y >= -.1f && p.y <= 4.4f;
    }

    // 左桶出发，右桶出发则镜像。三个出口都沿侧墙向前，换线时保留同一切向。
    private static readonly Vector2 Left = new(-2.86f, 1.87f), Right = new(2.86f, 1.87f);
    private static readonly Lane[] Lanes =
    {
        new(Left, new(-2.86f, 3.7f), new(-1.35f, 3.26f), new(-1.34f, 1.64f), new(1.22f, 1.64f),
            new(1.26f, .12f), new(1.95f, -.32f), new(2.86f, -.35f), Right),
        new(Left, new(-2.86f, 3.25f), new(-1.12f, 3.7f), new(-1.1f, .52f), new(-1.28f, -.35f),
            new(.5f, -.27f), new(1.65f, .06f), new(2.86f, -.68f), Right),
        new(Left, new(-2.86f, 3.66f), new(-.60f, 3.45f), new(-1.28f, 1.54f), new(-1.20f, -.18f),
            new(-2.86f, -.52f), Left)
    };
    internal const int Routes = 3;
    internal static bool Crosses(int route) => route != 2;
    internal static float Length(int route) => Lanes[route].Length;
    internal static Vector3 Track(int route, float metres, bool fromRight)
    {
        var p = Lanes[route].Point(metres);
        return Center + new Vector3(fromRight ? -p.x : p.x, 0, p.y);
    }

    // 只在首次进入时采样相接的二次曲线。每帧按弧长查表，紧弯不会让鼠突然减速。
    private sealed class Lane
    {
        private readonly Vector2[] _points;
        private readonly float[] _distance;
        internal float Length => _distance[^1];

        internal Lane(params Vector2[] knots)
        {
            const int steps = 12;
            _points = new Vector2[(knots.Length - 2) * steps + 1];
            _distance = new float[_points.Length];
            _points[0] = knots[0];
            int n = 0;
            for (int i = 1; i < knots.Length - 1; i++)
            {
                var a = _points[n];
                var b = i == knots.Length - 2 ? knots[^1] : (knots[i] + knots[i + 1]) * .5f;
                for (int j = 1; j <= steps; j++)
                {
                    float t = (float)j / steps;
                    var p = Vector2.Lerp(Vector2.Lerp(a, knots[i], t), Vector2.Lerp(knots[i], b, t), t);
                    _distance[n + 1] = _distance[n] + Vector2.Distance(_points[n], p);
                    _points[++n] = p;
                }
            }
        }

        internal Vector2 Point(float metres)
        {
            int i = Array.BinarySearch(_distance, Mathf.Clamp(metres, 0, Length));
            if (i >= 0)
                return _points[i];
            i = ~i;
            return Vector2.Lerp(_points[i - 1], _points[i], Mathf.InverseLerp(_distance[i - 1], _distance[i], metres));
        }
    }

    internal static void Build()
    {
        Clear();
        Root = new GameObject("RatLab · Duel");
        Root.SetActive(false);
        try
        {
            var barrel = TrialRoom.BuildShell(Root.transform, Center, "barrel (1)");
            var bands = barrel.Find("Cylinder.193");
            if (!bands || !barrel.TryGetComponent<MeshCollider>(out var wood) ||
                !bands.TryGetComponent<MeshCollider>(out var steel))
                throw new InvalidOperationException("Missing restaurant barrel or hoops.");

            _covers = new GameObject("RatLab · Cover").transform;
            _covers.SetParent(Root.transform, false);
            // 左桶立放靠前，右桶横放靠后。分别由桶底与铁箍落地，准星和碰撞沿用同一网格。
            var left = Center + new Vector3(-2.07f, wood.bounds.extents.y, .78f);
            var right = Center + new Vector3(2.1f, steel.bounds.extents.x, 1.04f);
            Place(wood);
            Place(steel);
            var table = GameObject.Find("preptable (3)").transform;
            var box = GameObject.Find("box_big (1)").transform;
            Panel(table, 0, 1.05f, 1.62f, 1.20f, .178f, 2.10f);
            Panel(table.Find("Cube.146"), 0, .54f, 1.62f, 1.11f, 1.08f, 2f);
            Panel(table.Find("Cube.147"), 0, .40f, 1.62f, 1.13f, .10f, 2.03f);
            foreach (float x in new[] { -1.05f, 1.05f })
                foreach (float y in new[] { 0f, .591f })
                {
                    Panel(box, x, y + .288f, -.94f, .646f, .576f, .562f);
                    Panel(box.Find("Cube.581"), x, y + .582f, -.94f, .646f, .024f, .562f);
                }
            Root.SetActive(true);
            Physics.SyncTransforms();

            void Panel(Transform donor, float x, float y, float z, float w, float h, float d) =>
                NativeRoomComposer.Panel(_covers, donor, Quaternion.LookRotation(Vector3.up, Vector3.back),
                    Center + new Vector3(x, y, z), new Vector3(w, h, d));

            void Place(MeshCollider part)
            {
                var size = part.bounds.size;
                var up = part.transform.rotation;
                NativeRoomComposer.Panel(_covers, part.transform, up, left, size);
                NativeRoomComposer.Panel(_covers, part.transform, Quaternion.Euler(90, 0, 0) * up,
                    right, new Vector3(size.x, size.z, size.y));
            }
        }
        catch
        {
            Clear();
            throw;
        }
    }

    internal static void Clear()
    {
        if (Root)
        {
            Root.SetActive(false);
            Object.Destroy(Root);
        }
        Root = null;
        _covers = null;
    }
}
