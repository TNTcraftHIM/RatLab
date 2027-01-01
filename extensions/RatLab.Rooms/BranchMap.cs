using UnityEngine;
using static RatLab.Rooms.RoomPlan;

namespace RatLab.Rooms;

/// <summary>用原版任务书的小地图相机绘制自制图的房间、通路和鼠笼。</summary>
internal static class BranchMap
{
    private static NativeFloorPlan _drawing;

    internal static void Place(RoomPlan plan) =>
        _drawing = NativeFloorPlan.Draw(map => Draw(map, plan));

    private static void Draw(NativeFloorPlan map, RoomPlan plan)
    {
        var area = DrawRooms(map, plan);
        var margin = Vector3.forward * (area.extents.z + 1.6f);
        map.Label(area.center + margin, map.Map.Find("Text (TMP) (6)"), 12f, 1.4f);
        var legend = area.center - margin;
        map.Label(legend + Vector3.right * .9f, map.Map.Find("Legend/Text (TMP) (8)"), 4f);
        var circle = map.Map.Find("Legend/MapCircle (2)");
        Mark(RoomProps.CagePoint);
        Mark(legend - Vector3.right * 2f);
        // 把平面图和镜头一起平移一幅图宽，避免原版描边把现场的人和机关拍进任务书。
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
        map.Outline(center, size.x, size.z);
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

    internal static void Clear()
    {
        _drawing?.Clear();
        _drawing = null;
    }
}
