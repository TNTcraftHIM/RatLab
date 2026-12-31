using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>四个原生房间组成独立环路。开口的两侧共用一副木门套，未连接的墙格由各房间闭合。</summary>
internal static class NativeRemix
{
    private static readonly Bounds Kitchen = new(new Vector3(-2, 2.4f, -5), new Vector3(8, 5.2f, 16));
    private static readonly Bounds Office = new(new Vector3(-10, 2.4f, -2), new Vector3(8, 5.2f, 10));
    private static readonly Bounds Store = new(new Vector3(-2, 2.4f, -18), new Vector3(8, 5.2f, 10));
    private static readonly List<(Bounds Area, Location Name)> _floors = new(4);
    internal static IReadOnlyList<(Bounds Area, Location Name)> Floors => _floors;
    private static readonly Vector3[] Headings = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
#if RATLAB_PRACTICE
    // 南北双厨只从单独的练习入口进入，普通练习轮换、联机种子都仍为 A～F。
    internal const int NorthSouth = Layouts;
    private static readonly (Vector3 Point, Vector3 Facing)[] NorthSouthDoors =
    {
        (new Vector3(3, 0, 8), Vector3.forward),
        (new Vector3(7, 0, 18), Vector3.forward),
        (new Vector3(13, 0, 18), Vector3.back),
        (new Vector3(9, 0, 8), Vector3.back)
    };
#endif
    internal static readonly Vector3 Origin = new(40, 1, 35);
    internal const int Layouts = 6;
    internal const int DoubleLoop = 4;
    internal const int MousePassage = 5;
    internal const float DoorWidth = 1.2f, HoleWidth = .34f;
    internal static int PassageCount => Layout == MousePassage ? 5 : DoorCount;
    internal static int DoorCount => Layout == DoubleLoop ? 5 : 4;
    internal static GameObject Root { get; private set; }
    internal static int Layout { get; private set; }
    internal static int Spot { get; private set; }
    internal static Vector3 StartPoint => Door(0) - Facing * 1.35f;
    internal static Vector3 Facing => Direction(0);
    internal static Vector3 Direction(int index) =>
#if RATLAB_PRACTICE
        Layout == NorthSouth ? NorthSouthDoors[index].Facing :
#endif
        index == 4 && PassageCount == 5 ? Vector3.right : Headings[index];
    internal static Vector3 BellPoint => BellAt(Spot);
    internal static Vector3 Approach =>
#if RATLAB_PRACTICE
        Layout == NorthSouth && Spot == 1 ? Vector3.left :
#endif
        Layout is 1 or 2 && Spot == 0 ? Vector3.left : Vector3.right;

    internal static Vector3 Door(int index) => Origin + (index switch
    {
#if RATLAB_PRACTICE
        _ when Layout == NorthSouth => NorthSouthDoors[index].Point,
#endif
        0 => new Vector3(3, 0, 16),
        1 => new Vector3(8, 0, 19),
        2 => Layout is 0 or DoubleLoop or MousePassage ? new Vector3(13, 0, 10) : new Vector3(11, 0, 16),
        4 when PassageCount == 5 => new Vector3(8, 0, 13),
        3 => Layout switch
        {
            1 => new Vector3(8, 0, 9),
            3 => new Vector3(6, 0, 13),
            _ => new Vector3(8, 0, 7)
        },
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    });

    internal static Vector3 BellAt(int spot) => Origin + ((Layout, spot) switch
    {
        (0 or DoubleLoop or MousePassage, 0) => new Vector3(13.855f, .452f, 2.67f),
        (0 or 2 or DoubleLoop or MousePassage, 1) => new Vector3(3.775f, .384f, 23.70f),
        (1, 0) => new Vector3(2.145f, .452f, 23.33f),
        (1 or 3, 1) => new Vector3(11.775f, .384f, 23.70f),
        (2, 0) => new Vector3(10.145f, .452f, 23.33f),
        (3, 0) => new Vector3(11.855f, .452f, 8.67f),
#if RATLAB_PRACTICE
        (NorthSouth, 0) => new Vector3(5.855f, .452f, 10.67f),
        (NorthSouth, 1) => new Vector3(10.145f, .452f, 15.33f),
#endif
        _ => throw new ArgumentOutOfRangeException(nameof(spot))
    });

    internal static void Build(int layout = 0, int spot = 0)
    {
#if RATLAB_PRACTICE
        if (layout is < 0 or > NorthSouth)
#else
        if (layout is < 0 or >= Layouts)
#endif
            throw new ArgumentOutOfRangeException(nameof(layout));
        if (spot is not (0 or 1))
            throw new ArgumentOutOfRangeException(nameof(spot));
        Clear();
        Layout = layout;
        Root = new GameObject("RatLab · Remix");
        Root.SetActive(false);
        try
        {
            var frame = SceneManager.GetActiveScene().GetRootGameObjects().Single(go =>
                go.name == "doorframe (1)" && (go.transform.position - new Vector3(-1, 0, -13)).sqrMagnitude < .0001f);
            if (frame.GetComponentsInChildren<Component>(true).Any(c =>
                c is not (Transform or MeshFilter or MeshRenderer or MeshCollider)) ||
                !frame.GetComponent<MeshCollider>() || !frame.transform.Find("Cube.330"))
                throw new InvalidOperationException("Unexpected native door frame.");

            // 输入是原房间的两处出口。先用其中一处定位，再检查第二处在同一刚体变换下也完全对齐。
            switch (layout)
            {
                case 0:
                case DoubleLoop:
                case MousePassage:
                    Add(Kitchen, 180, 0, new Vector3(-1, 0, -13), 3, new Vector3(-6, 0, -4));
                    Add(Store, 180, 0, new Vector3(-1, 0, -13), 1, new Vector3(-6, 0, -16));
                    Add(Kitchen, 0, 1, new Vector3(-6, 0, -4), 2, new Vector3(-1, 0, -13));
                    Add(Office, 180, 2, new Vector3(-11, 0, -7), 3, new Vector3(-6, 0, -4));
                    break;
                case 1:
                    Add(Kitchen, 0, 0, new Vector3(-3, 0, 3), 3, new Vector3(2, 0, -4));
                    Add(Office, 0, 0, new Vector3(-11, 0, -7), 1, new Vector3(-6, 0, -4));
                    Add(Store, 180, 1, new Vector3(2, 0, -16), 2, new Vector3(-1, 0, -13));
                    Add(Kitchen, 0, 2, new Vector3(-3, 0, 3), 3, new Vector3(-6, 0, -4));
                    break;
                case 2:
                    Add(Kitchen, 180, 0, new Vector3(-1, 0, -13), 3, new Vector3(-6, 0, -4));
                    Add(Store, 180, 0, new Vector3(-1, 0, -13), 1, new Vector3(-6, 0, -16));
                    Add(Office, 0, 1, new Vector3(-14, 0, -4), 2, new Vector3(-11, 0, -7));
                    Add(Kitchen, 180, 2, new Vector3(-1, 0, -13), 3, new Vector3(2, 0, -4));
                    break;
                case 3:
                    Add(Store, 0, 0, new Vector3(-1, 0, -13), 3, new Vector3(2, 0, -16));
                    Add(Office, 0, 0, new Vector3(-11, 0, -7), 1, new Vector3(-6, 0, -4));
                    Add(Store, 180, 1, new Vector3(2, 0, -16), 2, new Vector3(-1, 0, -13));
                    Add(Office, 180, 2, new Vector3(-11, 0, -7), 3, new Vector3(-6, 0, -4));
                    break;
#if RATLAB_PRACTICE
                case NorthSouth:
                    // 南北厨房各有两扇门。两间办公室背靠背，各自连到两座厨房。
                    Add(Kitchen, 90, 0, new Vector3(-6, 0, -10), 3, new Vector3(-6, 0, -4));
                    Add(Office, 180, 0, new Vector3(-9, 0, 3), 1, new Vector3(-13, 0, -7));
                    Add(Kitchen, 270, 2, new Vector3(-6, 0, -10), 1, new Vector3(-6, 0, -4));
                    Add(Office, 0, 2, new Vector3(-9, 0, 3), 3, new Vector3(-13, 0, -7));
                    break;
#endif
            }
            for (int i = 0; i < DoorCount; i++)
                Frame(frame, i);
            // 鼠洞本身由两侧原生拱墙组成，接缝只在脚下补齐碰撞。
            if (Layout == MousePassage)
                Bridge(Door(4), Quaternion.LookRotation(Direction(4)), HoleWidth);
            Root.SetActive(true);
            PlaceBell(spot);
        }
        catch
        {
            Clear();
            throw;
        }
    }

    private static void Add(Bounds source, int yaw, int first, Vector3 a, int second, Vector3 b)
    {
        var target = Door(first);
        if ((target + Quaternion.Euler(0, yaw, 0) * (b - a) - Door(second)).sqrMagnitude > .00001f)
            throw new InvalidOperationException($"Misaligned restaurant connection {first}/{second}.");
        bool passage = (Layout is DoubleLoop or MousePassage) && source == Kitchen;
        var link = new Vector3(-6, 0, -10);
        if (passage && (target + Quaternion.Euler(0, yaw, 0) * (link - a) - Door(4)).sqrMagnitude > .00001f)
            throw new InvalidOperationException("Misaligned kitchen passage.");
        var room =
#if RATLAB_PRACTICE
            source == Kitchen && Layout == NorthSouth ?
                NativeRoomComposer.BuildKitchenPassage(Root.transform, source, a, target, yaw, b) :
#endif
            passage ? NativeRoomComposer.BuildKitchenPassage(Root.transform, source, a, target, yaw, b, link, Layout == MousePassage)
                    : NativeRoomComposer.Build(Root.transform, source, a, target, yaw, b);
        room.name = $"RatLab · Room {first}-{second}";
        // 以实际装配的源门和旋转投影地板，避免给小地图另写六套房间坐标。
        var center = room.transform.TransformPoint(source.center - a);
        var size = source.size;
        if (yaw % 180 != 0)
            size = new Vector3(size.z, size.y, size.x);
        _floors.Add((new Bounds(center, size),
            source == Kitchen ? Location.Kitchen : source == Store ? Location.StorageRoom : Location.BackOffice));
    }

    private static void Frame(GameObject source, int index)
    {
        var center = Door(index);
        var turn = Quaternion.LookRotation(Direction(index));
        var frame = Object.Instantiate(source, center, turn * source.transform.rotation, Root.transform);
        frame.name = $"RatLab · Door {index}";
        // 门楣与门柱应包住 25 cm 踢脚线。局部 X 为进深，宽度和开口高度保留原值。
        frame.transform.localScale = Vector3.Scale(source.transform.lossyScale, new Vector3(.57f, 1, 1));
        foreach (var mesh in frame.GetComponentsInChildren<MeshRenderer>(true))
        {
            mesh.forceRenderingOff = false;
            mesh.allowOcclusionWhenDynamic = false;
        }
        var sill = frame.transform.Find("Cube.330");
        sill.position -= Vector3.up * .029f;
        sill.GetComponent<MeshCollider>().enabled = false;
        Bridge(center, turn, DoorWidth);
    }

    private static void Bridge(Vector3 center, Quaternion turn, float width)
    {
        var bridge = new GameObject("Flush threshold");
        bridge.transform.SetParent(Root.transform, false);
        bridge.transform.SetPositionAndRotation(center - Vector3.up * .05f, turn);
        bridge.AddComponent<BoxCollider>().size = new Vector3(width, .1f, .18f);
    }

    internal static void PlaceBell(int spot)
    {
        if (!Root)
            throw new InvalidOperationException("The remixed restaurant is not loaded.");
        RoomStations.PlaceBell(BellAt(spot));
        Spot = spot;
    }

    internal static void Clear()
    {
        _floors.Clear();
        if (Root is null)
            return;
        // 断开时场景可能已经卸载，Unity 对象等于 null，仍要清空静态状态并还原站点缓存。
        if (Root)
        {
            Root.SetActive(false);
            Object.Destroy(Root);
        }
        Root = null;
        Layout = Spot = 0;
        RoomStations.Restore();
    }
}
