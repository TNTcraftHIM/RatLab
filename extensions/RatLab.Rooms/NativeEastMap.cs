using System;
using UnityEngine;

namespace RatLab.Rooms;

internal static class NativeEastMap
{
    // 洗杯后廊和南巷共用储藏室、洗手间两面原墙。只裁门洞，别在原墙上再描一笔。
    internal static void DrawPassage(NativeFloorPlan plan, float doorway)
    {
        plan.Cut(NativeEastLoop.Storage, 1.30f, doorway);
        plan.Cut(NativeEastLoop.Wash, 1.30f, doorway);
        var room = NativeEastLoop.Area;
        var east = Vector3.right * room.size.x;
        var corner = room.min + east;
        plan.Line(room.min, corner);
        plan.Line(room.max - east, room.max + Vector3.right * .20f);
        // 手绘洗手间西墙在南角前约半米收笔，补齐这一段，避免看成另一扇门。
        plan.Line(corner, corner + Vector3.forward * .65f);
    }

    internal static void Draw(NativeFloorPlan plan)
    {
        DrawPassage(plan, NativeEastLoop.Width);
        plan.Furniture(new Vector3(4, 0, -16), .986f, 1.746f);
        // 沿用传菜间的空位，避开储藏室笼位和鼠窝图例。只移原标签，翻译仍交给游戏。
        var storage = plan.Map.Find("Text (TMP) (2)");
        plan.Move(storage, new Vector3(-2.9f, storage.position.y, -19.75f) - storage.position);
        plan.Label(new Vector3(4, 0, -13.85f), () => NativeEastLoop.Name, 3.35f, 1.80f);
    }

    internal static void Signs(Transform root) => AnnexSigns.Install(root, mount =>
    {
        var parts = root.GetComponentsInChildren<Transform>();
        var west = Frame(NativeEastLoop.Storage);
        var east = Frame(NativeEastLoop.Wash);
        static string Passage() => NativeEastLoop.Name;
        mount(west, Vector3.left, Passage);
        mount(west, Vector3.right, static () => Location.StorageRoom.TranslateEnum());
        mount(east, Vector3.right, Passage);
        mount(east, Vector3.left, static () => Location.RestRoom.TranslateEnum());

        Transform Frame(Vector3 point)
        {
            foreach (var part in parts)
                if (part.parent == root && part.name == "doorframe (1)(Clone)" &&
                    (part.position - point).sqrMagnitude < .0001f && part.Find("Cube.330"))
                    return part;
            throw new InvalidOperationException($"Missing glasswash doorframe at {point}.");
        }
    });
}
