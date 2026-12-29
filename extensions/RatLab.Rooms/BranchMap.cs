using System.Collections.Generic;
using UnityEngine;
using static RatLab.Rooms.RoomPlan;

namespace RatLab.Rooms;

/// <summary>独立挑战共用原版任务书与小地图相机，只绘制房间、通路和鼠笼。</summary>
internal static class BranchMap
{
    private static NativeFloorPlan _drawing;

    internal static void Place(RoomPlan plan, RemixPlan remix) =>
        _drawing = NativeFloorPlan.Draw(map => Draw(map, plan, remix));

    private static void Draw(NativeFloorPlan map, RoomPlan plan, RemixPlan remix)
    {
        var area = remix == null ? DrawRooms(map, plan) : DrawRemix(map, remix);
        var cage = remix == null ? RoomProps.CagePoint : RemixStage.CagePoint;
        var margin = Vector3.forward * (area.extents.z + 1.6f);
        map.Label(area.center + margin, map.Map.Find("Text (TMP) (6)"), 12f, 1.4f);
        var legend = area.center - margin;
        map.Label(legend + Vector3.right * .9f, map.Map.Find("Legend/Text (TMP) (8)"), 4f);
        var circle = map.Map.Find("Legend/MapCircle (2)");
        Mark(cage);
        Mark(legend - Vector3.right * 2f);

        // 原版描边会捕捉场景模型。把整张图和镜头一起平移一幅图宽，避开实体关卡，
        // 不把人物或机关渲染进任务书。切换语言时原版相机仍可直接重拍。
        float radius = Mathf.Max(area.extents.x + 1f, area.extents.z + 2.8f);
        var offset = Vector3.right * (radius * 2f);
        map.View(new Vector3(area.center.x, map.Camera.transform.position.y, area.center.z) + offset, radius);
        map.Root.position += offset;

        void Mark(Vector3 point)
        {
            var marker = Object.Instantiate(circle, map.Root, true);
            marker.position = new Vector3(point.x, circle.position.y, point.z);
            marker.localScale = Vector3.one * 1.5f;
        }
    }

    private static Bounds DrawRooms(NativeFloorPlan map, RoomPlan plan)
    {
        var center = new Vector3(CenterX, FloorY, CenterZ);
        var size = new Vector3(Width * Step, 0, Height * Step);
        map.Outline(center, size.x, size.z, stroke: .24f);
        var adjacent = new int[Count];
        foreach (var edge in plan.Edges)
        {
            if (edge.Kind == RoomKind.Open)
            {
                adjacent[edge.A]++;
                adjacent[edge.B]++;
                continue;
            }
            var point = new Vector3(edge.X, FloorY, edge.Z);
            var half = (edge.AlongX ? Vector3.forward : Vector3.right) * (Step * .5f);
            if (edge.Kind == RoomKind.Wall)
                map.Line(point - half, point + half);
            else
            {
                bool hole = edge.Kind == RoomKind.Hole;
                map.Wall(point - half, point + half, point, hole ? HoleWidth : DoorWidth, hole);
            }
        }

        // 每个三格房间的中间一格恰有两条无墙连接。若鼠笼占了中格就挪到相邻格。
        for (int i = 0; i < Count; i++)
        {
            if (adjacent[i] != 2)
                continue;
            int room = plan.Rooms[i];
            int cell = i == Cage ? System.Array.IndexOf(plan.Rooms, room) : i;
            if (cell == Cage)
                cell = System.Array.LastIndexOf(plan.Rooms, room);
            map.Label(RoomProps.Cell(cell), () => ((char)('A' + room)).ToString(), 2f, 1.4f);
        }
        return new Bounds(center, size);
    }

    private static Bounds DrawRemix(NativeFloorPlan map, RemixPlan remix)
    {
        var area = NativeRemix.Floors[0].Area;
        foreach (var room in NativeRemix.Floors)
            area.Encapsulate(room.Area);

        // 原墙每段两米，共墙只画一遍。开口以建图时使用的门心为准，F 的第五个只供鼠钻。
        var walls = new HashSet<(int X, int Z)>();
        foreach (var (floor, name) in NativeRemix.Floors)
        {
            var lo = floor.min;
            var hi = floor.max;
            for (float x = lo.x + 1; x < hi.x; x += 2)
            {
                Panel(x, lo.z, Vector3.right);
                Panel(x, hi.z, Vector3.right);
            }
            for (float z = lo.z + 1; z < hi.z; z += 2)
            {
                Panel(lo.x, z, Vector3.forward);
                Panel(hi.x, z, Vector3.forward);
            }
            var point = floor.center;
            var delta = point - RemixStage.CagePoint;
            if (Mathf.Abs(delta.x) < floor.extents.x && Mathf.Abs(delta.z) < 2f)
                point.z += delta.z < 0 ? -2f : 2f;
            bool east = point.x > area.center.x;
            string key = name switch
            {
                Location.Kitchen => east ? "rooms.map-east" : "rooms.map-west",
                Location.BackOffice when remix.Layout == 3 => east ? "rooms.map-office-se" : "rooms.map-office-nw",
                Location.StorageRoom when remix.Layout == 3 => east ? "rooms.map-store-ne" : "rooms.map-store-sw",
                Location.StorageRoom => "rooms.store",
                _ => null
            };
            if (key == null)
                map.Label(point, map.Map.Find("Text (TMP)"));
            else
                map.Label(point, () => RoomsPlugin.Words[key]);
        }
        return area;

        void Panel(float x, float z, Vector3 half)
        {
            if (!walls.Add((Mathf.RoundToInt(x), Mathf.RoundToInt(z))))
                return;
            var point = new Vector3(x, NativeRemix.Origin.y, z);
            for (int i = 0; i < NativeRemix.PassageCount; i++)
            {
                var opening = NativeRemix.Door(i);
                if ((opening - point).sqrMagnitude > .0001f)
                    continue;
                bool hole = i >= NativeRemix.DoorCount;
                map.Wall(point - half, point + half, opening, hole ? NativeRemix.HoleWidth : NativeRemix.DoorWidth, hole);
                return;
            }
            map.Line(point - half, point + half);
        }
    }

    internal static void Clear()
    {
        _drawing?.Clear();
        _drawing = null;
    }
}
