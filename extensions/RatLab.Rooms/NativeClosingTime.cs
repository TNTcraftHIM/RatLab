using System;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;
using Object = UnityEngine.Object;
using static RatLab.Rooms.NativeGravityAnomaly;

namespace RatLab.Rooms;

/// <summary>打烊搬家。原餐桌和刷物点已随重排计划收边，前厅只搭没有交互脚本的家具副本。</summary>
internal static class NativeClosingTime
{
    internal const int Layout = ShortcutRoute.ClosingLayout;
    internal const string RootName = "RatLab · Closing time";
    internal const string TableGroupName = "RatLab · Nested tables";
    internal const string ChairGroupName = "RatLab · Chair stack";
    internal const string RampGroupName = "RatLab · Loading ramp";
    internal const float RampX = 11.17f;
    internal const float RampStart = .34f;
    internal const float RampCrest = 3.08f;
    internal const float RampHeight = .99f;
    internal const float RampWidth = 1.16f;
    private const float TableX = 8.06f;
    private const float TableZ = 1.16f;

    private static GameObject _root;
    internal static bool Active => _root && _root.activeSelf;
    internal static Bounds TableBounds { get; private set; }
    internal static Bounds ChairBounds { get; private set; }
    internal static Bounds RampBounds { get; private set; }

    internal static void Build(NativeReorder.Plan plan)
    {
        Reset();
        Transform Root(string name) => plan.Roots.Single(go => go && go.name == name).transform;
        Transform Need(string name, string child = null)
        {
            var item = child == null ? Root(name) : Root(name).Find(child);
            if (!IsStaticCloneSafe(item))
                throw new InvalidOperationException($"Missing static moving furniture: {name}/{child}.");
            return item;
        }

        var table = Need("ReadyTable (6)", "table_rectangular (3)");
        var chair = Need("stoel_thick (7)");
        var cabinet = Need("kast_laag");
        var carton = Need("cardboardbox (17)");
        var parcel = Need("box_1");
        var wood = Root("WorkingDoor (6)").Find("door_inside/Cube.320");
        var trim = Root("wall (23)").Find("Plane.021/Cube.332");
        var across = Quaternion.Euler(0f, 90f, 0f) * table.rotation;
        var upright = Quaternion.Euler(-90f, 0f, 0f);
        var sideways = Quaternion.AngleAxis(90f, Vector3.up) * upright;

        _root = new GameObject(RootName);
        _root.SetActive(false);
        Transform Group(string name)
        {
            var group = new GameObject(name).transform;
            group.SetParent(_root.transform, false);
            return group;
        }

        try
        {
            // 桌面对桌面。原桌底中央比桌面低 95 mm，翻过来托住两箱，封好的包裹跨缝压在上面。
            var tables = Group(TableGroupName);
            var baseTable = Place(tables, table, TableX, 0f, TableZ, .98f, across);
            var upsideDown = Place(tables, table, TableX, baseTable.max.y, TableZ, .98f,
                Quaternion.AngleAxis(180f, Vector3.right) * across);
            float tray = upsideDown.min.y + .095f * upsideDown.size.y / 1.199f;
            var left = Place(tables, carton, TableX - .40f, tray, TableZ, .45f, upright);
            Place(tables, carton, TableX + .40f, tray, TableZ, .45f, upright);
            Place(tables, parcel, TableX, left.max.y, TableZ, .40f, upright);
            TableBounds = MeasureMeshBounds(tables);

            // 椅座倒扣在柜沿，靠背悬在外侧。原椅总高 1.519 m，靠背顶到座面相差 .717 m。
            var chairs = Group(ChairGroupName);
            var front = Place(chairs, cabinet, 5.20f, 0f, 4.68f, .76f, upright);
            var back = Place(chairs, cabinet, 5.20f, 0f, front.max.z + front.extents.z, .76f,
                Quaternion.AngleAxis(180f, Vector3.up) * upright);
            const float chairHeight = 1.24f;
            float bottom = front.max.y - chairHeight * .717f / 1.519f;
            foreach (float x in new[] { 4.59f, 5.20f, 5.81f })
            {
                Place(chairs, chair, x, bottom, front.min.z + .09f, chairHeight, Quaternion.Euler(90f, -90f, 0f));
                Place(chairs, chair, x, bottom, back.max.z - .09f, chairHeight, Quaternion.Euler(90f, 90f, 0f));
            }
            ChairBounds = MeasureMeshBounds(chairs);

            // 搬运坡接另一张朝上的长桌，桌面中间留空，货箱沿两边压住桌角。
            var ramp = Group(RampGroupName);
            var landing = Place(ramp, table, RampX, 0f, 3.72f, RampHeight, across);
            var crest = new Vector3(RampX, landing.max.y, landing.min.z + .010f);
            BuildSlope(ramp, wood, crest, crest.z - RampStart, RampWidth);
            var span = crest - new Vector3(RampX, 0f, RampStart);
            var slope = Quaternion.LookRotation(span, Vector3.up);
            foreach (float side in new[] { -1f, 1f })
            {
                // 深木包边贴在浅木坡板两侧，顶面与坡面齐平。高出一点就会挡住从侧面上下坡的鼠。
                var edge = crest - span * .5f + Vector3.right * (side * (RampWidth * .5f + .04f)) - slope * Vector3.up * .08f;
                NativeRoomComposer.Panel(ramp, trim, slope, edge, slope * new Vector3(.08f, .16f, span.magnitude));
                Place(ramp, carton, RampX + side * .74f, landing.max.y, 3.80f, .42f, sideways);
            }
            // 搬运道东边留出装货阶梯。向西的厨师拦截线和桌下通路均保持原宽。
            Place(ramp, carton, RampX + 1.40f, 0f, 1.83f, .46f, sideways);
            var load = Place(ramp, carton, RampX + 1.40f, 0f, 2.65f, .46f, sideways);
            Place(ramp, carton, load.center.x, load.max.y, load.center.z, .46f, sideways);
            var high = Place(ramp, carton, RampX + 1.40f, 0f, 3.47f, .46f, sideways);
            high = Place(ramp, carton, high.center.x, high.max.y, high.center.z, .46f, sideways);
            Place(ramp, parcel, high.center.x, high.max.y, high.center.z, .38f, sideways);
            RampBounds = MeasureMeshBounds(ramp);

            // 后厨已封箱的备货只放西墙柜顶，柜门、柜内食物点和操作台保持开放。
            var stock = Group("RatLab · Packed stock");
            foreach (var name in new[] { "Cabinet (2)", "Cabinet (3)", "Cabinet (10)" })
            {
                var top = Root(name).Find("cabinet (3)").GetComponent<MeshRenderer>().bounds;
                Place(stock, carton, top.center.x, top.max.y, top.center.z, .46f, sideways);
            }

            // 储藏室 Lamp (6) 的灯罩与顶盖渲染器默认关闭。借前厅完整灯具，只复制可见部件。
            var lamp = Root("Lamp (7)");
            var source = Root("OfficePoint").GetComponent<Light>();
            WorkLight(lamp, source, 6.26f, 5.31f);
            WorkLight(lamp, source, 9.50f, 1.35f);

            _root.SetActive(true);
            Physics.SyncTransforms();
        }
        catch
        {
            Reset();
            throw;
        }
    }

    // 仅借灯罩、灯泡和独立点光源。两盏搬运灯随场景根撤销，不触碰餐厅开关和原灯组。
    private static void WorkLight(Transform lamp, Light source, float x, float z)
    {
        if (!source || source.type != LightType.Point || source.transform.childCount != 0 ||
            !source.GetComponent<HDAdditionalLightData>() || source.GetComponents<Component>().Length != 3)
            throw new InvalidOperationException("Unexpected closing time light donor.");
        var holder = new GameObject("RatLab · Work light").transform;
        holder.SetParent(_root.transform, false);
        holder.SetPositionAndRotation(new Vector3(x, lamp.position.y, z), lamp.rotation);
        holder.localScale = lamp.lossyScale;
        CloneVisualOnly(lamp.Find("lampje"), holder);
        CloneVisualOnly(lamp.Find("Sphere"), holder);
        // 灯具轴心不同，保留原搬运道补光的世界高度。
        var light = Object.Instantiate(source, new Vector3(x, 3.526f, z), Quaternion.identity, holder);
        light.useColorTemperature = false;
        light.color = new Color(1f, .79f, .57f);
        light.intensity = source.intensity * 2.6f;
        light.range = 5.7f;
        light.shadows = LightShadows.None;
        light.GetComponent<HDAdditionalLightData>().EnableShadows(false);
        light.enabled = true;
        light.gameObject.SetActive(true);
    }

    // 原碰撞与网格一起等比缩放，桌腿之间保持贯通。
    private static Bounds Place(Transform group, Transform source, float x, float bottom, float z,
        float height, Quaternion rotation)
    {
        var piece = CloneStaticTree(source, group);
        piece.SetPositionAndRotation(Vector3.zero, rotation);
        piece.localScale = source.lossyScale;
        var raw = MeasureMeshBounds(piece);
        if (raw.size.y < .01f || !piece.GetComponentInChildren<Collider>(true))
            throw new InvalidOperationException($"Missing furniture support: {source.name}.");
        float scale = height / raw.size.y;
        piece.localScale *= scale;
        piece.position = new Vector3(x, bottom, z) - new Vector3(raw.center.x, raw.min.y, raw.center.z) * scale;
        return MeasureMeshBounds(piece);
    }

    internal static void Draw(NativeFloorPlan plan)
    {
        if (!Active)
            return;
        plan.Furniture(TableBounds.center, TableBounds.size.x, TableBounds.size.z);
        plan.Furniture(ChairBounds.center, ChairBounds.size.x, ChairBounds.size.z);
        // 坡道中间留白，露出搬运方向。
        plan.FurnitureOutline(RampBounds.center, RampBounds.size.x, RampBounds.size.z, stroke: .12f);
        var tip = new Vector3(RampX, 0f, RampCrest);
        plan.RampLine(new Vector3(RampX, 0f, RampStart), tip, .10f);
        foreach (float dx in new[] { -.38f, .38f })
            plan.RampLine(tip, tip + new Vector3(dx, 0f, -.48f), .10f);
    }

    internal static void Reset()
    {
        if (_root)
        {
            _root.SetActive(false);
            Object.Destroy(_root);
        }
        _root = null;
        TableBounds = ChairBounds = RampBounds = default;
    }
}
