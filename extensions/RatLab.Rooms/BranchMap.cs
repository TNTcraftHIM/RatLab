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
        var cage = remix == null ? RoomProps.CagePoint : RemixStage.CagePoint;
        var area = remix == null ? DrawRooms(map, plan) : NativeRemixMap.DrawRooms(map, cage);
        var margin = Vector3.forward * (area.extents.z + 1.6f);
        map.Label(area.center + margin, map.Map.Find("Text (TMP) (6)"), 12f, 1.4f);
        var legend = area.center - margin;
        map.Label(legend + Vector3.right * .9f, map.Map.Find("Legend/Text (TMP) (8)"), 4f);
        var circle = map.Map.Find("Legend/MapCircle (2)");
        Mark(cage);
        Mark(legend - Vector3.right * 2f);
        NativeRemixMap.Focus(map, area);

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

    internal static void Clear()
    {
        _drawing?.Clear();
        _drawing = null;
    }
}
