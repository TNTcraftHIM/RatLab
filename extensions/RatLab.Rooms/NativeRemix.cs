using System;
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
    private static readonly Vector3[] Headings = { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
    internal static readonly Vector3 Origin = new(40, 1, 35);
    internal const int Layouts = 6;
    internal const int DoubleLoop = 4;
    internal const int MousePassage = 5;
    internal static int PassageCount => Layout == MousePassage ? 5 : DoorCount;
    internal static int DoorCount => Layout == DoubleLoop ? 5 : 4;
    internal static GameObject Root { get; private set; }
    internal static int Layout { get; private set; }
    internal static int Spot { get; private set; }
    internal static Vector3 StartPoint => Door(0) - Facing * 1.35f;
    internal static Vector3 Facing => Direction(0);
    internal static Vector3 Direction(int index) => index == 4 && PassageCount == 5 ? Vector3.right : Headings[index];
    internal static Vector3 BellPoint => BellAt(Spot);
    internal static Vector3 Approach => Layout is 1 or 2 && Spot == 0 ? Vector3.left : Vector3.right;

    internal static Vector3 Door(int index) => Origin + (index switch
    {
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
        _ => throw new ArgumentOutOfRangeException(nameof(spot))
    });

    internal static void Build(int layout = 0, int spot = 0)
    {
        if (layout is < 0 or >= Layouts)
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
            }
            for (int i = 0; i < DoorCount; i++)
                Frame(frame, i);
            // 鼠洞本身由两侧原生拱墙组成，接缝只在脚下补齐碰撞。
            if (Layout == MousePassage)
                Bridge(Door(4), Quaternion.LookRotation(Direction(4)), .34f);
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
        var room = passage
            ? NativeRoomComposer.BuildKitchenPassage(Root.transform, source, a, target, yaw, b, link, Layout == MousePassage)
            : NativeRoomComposer.Build(Root.transform, source, a, target, yaw, b);
        room.name = $"RatLab · Room {first}-{second}";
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
        Bridge(center, turn, 1.2f);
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
        if (!Root)
            return;
        Root.SetActive(false);
        Object.Destroy(Root);
        Root = null;
        Layout = Spot = 0;
        RoomStations.Restore();
    }
}
