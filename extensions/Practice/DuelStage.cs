using System;
using RatLab.Advanced;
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

    // 左桶出发，右桶出发则镜像。依次为钻桌底、穿桌前、同侧折返，桶后换线时保持同一切向。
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
            // 练习房用世界坐标搭建，共用的掩体布局以地板中心为原点。
            var table = GameObject.Find("preptable (3)").transform;
            var box = GameObject.Find("box_big (1)").transform;
            _covers = DuelStageRoom.Cover(Root.transform, barrel, table, box);
            _covers.localPosition = Center;
            Root.SetActive(true);
            Physics.SyncTransforms();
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
