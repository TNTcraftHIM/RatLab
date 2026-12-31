using System.Collections.Generic;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>重组挑战和单人练习按已装配的房间画图，只有联机挑战需要给鼠笼留位。</summary>
internal static class NativeRemixMap
{
    internal static Bounds DrawRooms(NativeFloorPlan map, Vector3? cage = null)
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
            if (cage.HasValue)
            {
                var delta = point - cage.Value;
                if (Mathf.Abs(delta.x) < floor.extents.x && Mathf.Abs(delta.z) < 2f)
                    point.z += delta.z < 0 ? -2f : 2f;
            }
            bool east = point.x > area.center.x;
            string key = name switch
            {
#if RATLAB_PRACTICE
                Location.Kitchen when NativeRemix.Layout == NativeRemix.NorthSouth =>
                    point.z > area.center.z ? "rooms.map-north" : "rooms.map-south",
                Location.BackOffice when NativeRemix.Layout == NativeRemix.NorthSouth =>
                    east ? "rooms.map-office-east" : "rooms.map-office-west",
#endif
                Location.Kitchen => east ? "rooms.map-east" : "rooms.map-west",
                Location.BackOffice when NativeRemix.Layout == 3 => east ? "rooms.map-office-se" : "rooms.map-office-nw",
                Location.StorageRoom when NativeRemix.Layout == 3 => east ? "rooms.map-store-ne" : "rooms.map-store-sw",
                Location.StorageRoom => "rooms.store",
                _ => null
            };
            if (key == null)
                map.Label(point, map.Map.Find("Text (TMP)"));
            else
                map.Label(point, () => AnnexNames.Words[key]);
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

    internal static void Focus(NativeFloorPlan map, Bounds area)
    {
        // 原版描边会捕捉场景模型。把整张图和镜头一起平移一幅图宽，避开实体关卡，
        // 不把人物或机关渲染进任务书。切换语言时原版相机仍可直接重拍。
        float radius = Mathf.Max(area.extents.x + 1f, area.extents.z + 2.8f);
        var offset = Vector3.right * (radius * 2f);
        map.View(new Vector3(area.center.x, map.Camera.transform.position.y, area.center.z) + offset, radius);
        map.Root.position += offset;
    }
}
