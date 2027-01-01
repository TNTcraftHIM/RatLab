#if RATLAB_PRACTICE
using System;
using System.Collections.Generic;
using System.Linq;
#endif
using UnityEngine;
#if RATLAB_PRACTICE
using Object = UnityEngine.Object;
using static RatLab.Rooms.RoomPlan;
using static RatLab.Rooms.RoomProps;
#endif

namespace RatLab.Rooms;

/// <summary>借用当前餐厅的普通家具。每格最多分配一处，跨格的长台只能跨过同房的敞开边。</summary>
internal sealed class RoomFurnishings
{
#if RATLAB_PRACTICE
    private readonly Dictionary<string, GameObject> _models = new();
    private readonly Transform _root;
    public RoomFurnishings(Transform root) => _root = root;

    // 只复制原场景中不带脚本逻辑的家具。交互原件移交给 RoomStations 处理。
    public void Put(string name, Vector3 point, Vector3 scale, float angle = 0)
    {
        if (!_models.TryGetValue(name, out var model))
        {
            model = GameObject.Find(name);
            if (!model || !model.GetComponent<Collider>() || !model.GetComponent<Renderer>() ||
                model.GetComponentInChildren<Rigidbody>(true) ||
                model.GetComponentsInChildren<MonoBehaviour>(true).Any(script => script is not SurfaceData))
                throw new InvalidOperationException($"Missing or interactive restaurant furniture: {name}.");
            _models.Add(name, model);
        }
        var copy = Object.Instantiate(model, point,
            Quaternion.Euler(0, angle, 0) * model.transform.rotation, _root);
        copy.transform.localScale = Vector3.Scale(copy.transform.localScale, scale);
        foreach (var mesh in copy.GetComponentsInChildren<Renderer>(true))
            Show(mesh);
    }
#endif

    public static void Show(Renderer mesh)
    {
        mesh.forceRenderingOff = false;
        mesh.allowOcclusionWhenDynamic = false;
    }

#if RATLAB_PRACTICE
    private const string Group = "RatLab · Restaurant furniture";
    private const float Offset = 1.29f;
    private static readonly (int X, int Z)[] Corners = { (1, 1), (-1, 1), (-1, -1), (1, -1) };

    public static void Place(RoomPlan plan, Transform root)
    {
        if (root.Find(Group))
            return;
        // 几何根仍可能未启用。墙、柱和原有桌椅都是轴对齐盒，直接读生成的数据即可。
        var occupied = root.GetComponentsInChildren<BoxCollider>(true)
            .Select(box => new Bounds(box.transform.TransformPoint(box.center), box.size)).ToList();
        foreach (int cell in Food)
            occupied.Add(new Bounds(FoodPoint(cell), new Vector3(.9f, .56f, .9f)));
        var used = new bool[Count];
        used[RoomPlan.Nest] = used[Cage] = used[plan.Bell] = used[plan.Valve] = true;
        var group = new GameObject(Group);
        group.transform.SetParent(root, false);
        var furniture = new RoomFurnishings(group.transform);

        foreach (var edge in plan.Edges)
        {
            if (edge.Kind != RoomKind.Open || used[edge.A] || used[edge.B])
                continue;
            var side = edge.AlongX ? Vector3.forward : Vector3.right;
            var across = edge.AlongX ? Vector3.right : Vector3.forward;
            for (int sign = 1; sign >= -1; sign -= 2)
            {
                var point = new Vector3(edge.X, FloorY, edge.Z) + side * (Offset * sign);
                if (!Fits(point, edge.AlongX ? 1.76f : .76f, edge.AlongX ? .76f : 1.76f))
                    continue;
                int room = plan.Rooms[edge.A];
                if (room is 5 or 7)
                    Add("stellingkast (2)", point, .28f, edge.AlongX ? 90 : 0, new Vector3(.89f, .62f, .8f));
                else
                {
                    // 留空的下层能穿行。盘子和杯子靠两端放，中间可落脚。
                    Add("preptable (2)", point, .9632f, edge.AlongX ? 0 : 90, new Vector3(.435f, .715f, .86f));
                    Add("plate_stack", point + across * .5f, 1.063f, 0, Vector3.one);
                    Add("mug_new (4)", point - across * .5f, 1.064f, 0, Vector3.one);
                }
                used[edge.A] = used[edge.B] = true;
                break;
            }
        }

        var counts = new int[Count / 3];
        for (int cell = 0; cell < Count; cell++)
        {
            if (used[cell])
                continue;
            // 优先布置走廊尽头的墙角，椅背靠墙。格心两轴各侧至少留出 .91。
            int room = plan.Rooms[cell], score = -1;
            float yaw = 0;
            var best = Vector3.zero;
            foreach (var (x, z) in Corners)
            {
                var point = Cell(cell) + new Vector3(x * Offset, 0, z * Offset);
                bool side = cell % Width + x is < 0 or >= Width || plan.Rooms[cell + x] != room;
                bool end = cell / Width - z is < 0 or >= Height || plan.Rooms[cell - z * Width] != room;
                int walls = (side ? 1 : 0) + (end ? 1 : 0);
                if (walls <= score || !Fits(point, .76f, .76f))
                    continue;
                score = walls;
                best = point;
                yaw = end ? (z > 0 ? 0 : 180) : x * 90;
            }
            if (score < 0)
                continue;
            if (counts[room]++ % 2 == 1)
                Add("chair_v2 (26)", best, .604f, yaw, Vector3.one * .96f);
            else if (room is 5 or 7)
                Add("barrel (1)", best, .45f, 0, Vector3.one * .79f);
            else if (room is 2 or 3 or 6)
                Add("kruk_round", best, .8464f, 0, new Vector3(.84f, .84f, .8f));
            else
            {
                Add("table_small", best, .6691f, 0, new Vector3(.55f, .55f, 1.36f));
                Add("mug_new (4)", best + Quaternion.Euler(0, yaw, 0) * new Vector3(.11f, 0, .08f),
                    .776f, yaw, Vector3.one);
            }
        }

        bool Fits(Vector3 center, float width, float depth)
        {
            var slot = new Bounds(center + Vector3.up * 1.3f, new Vector3(width, 2.58f, depth));
            return !occupied.Exists(slot.Intersects);
        }

        void Add(string name, Vector3 point, float height, float angle, Vector3 scale) =>
            furniture.Put(name, point + Vector3.up * height, scale, angle);
    }
#endif
}
