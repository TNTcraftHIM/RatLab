using System;
using System.Collections.Generic;

namespace RatLab.Rooms;

internal enum RoomKind
{
    Open = 0,
    Door = 1,
    Hole = 2,
    Wall = 3
}

// 每对相邻格只记录一次，共用门中心。沿 X 相邻的两格之间，墙沿 Z 延伸。
internal readonly struct RoomEdge
{
    public int A { get; }
    public int B { get; }
    public RoomKind Kind { get; }
    public bool AlongX => B == A + 1;
    public float X => (RoomPlan.X(A) + RoomPlan.X(B)) * .5f;
    public float Z => (RoomPlan.Z(A) + RoomPlan.Z(B)) * .5f;

    public RoomEdge(int a, int b, RoomKind kind) => (A, B, Kind) = (a, b, kind);
}

internal sealed partial class RoomPlan
{
    public const int Width = 6, Height = 4, Count = Width * Height;
    public const int Nest = 6, Cage = 17;
    public const float Step = 3.6f, CenterX = 48f, CenterZ = 48f, FloorY = 1f;
    public const float WallHeight = 2.9f, WallDepth = .18f;
    public const float DoorWidth = 1.8f, DoorHeight = 2.55f, HoleWidth = .65f, HoleHeight = .42f;
    public static IReadOnlyList<int> Food { get; } = Array.AsReadOnly(new[] { 1, 14, 10, 19 });

    public static float X(int cell) => CenterX + (cell % Width - (Width - 1) * .5f) * Step;
    public static float Z(int cell) => CenterZ - (cell / Width - (Height - 1) * .5f) * Step;

    public int Seed { get; }
    public string LayoutName { get; }
    public int Bell { get; }
    public int Valve { get; }
    public int[] Rooms { get; }
    public RoomEdge[] Edges { get; }

#if !RATLAB_TEST_ROOM
    // 地图基座已经校验过格子和通路，现场只转换机关使用的坐标与边。
    internal static RoomPlan FromLayout(int seed, MapLoader.RoomLayout layout) => new(seed, layout);

    private RoomPlan(int seed, MapLoader.RoomLayout layout)
    {
        Seed = seed;
        LayoutName = layout.Name;
        Bell = layout.BellCell;
        Valve = layout.ValveCell;
        Rooms = new int[Count];
        for (int i = 0; i < Rooms.Length; i++)
            Rooms[i] = layout.Rooms[i];
        Edges = new RoomEdge[layout.Boundaries.Count];
        for (int i = 0; i < Edges.Length; i++)
        {
            var edge = layout.Boundaries[i];
            Edges[i] = new RoomEdge(edge.CellA, edge.CellB, (RoomKind)edge.Kind);
        }
    }

    internal string Problem()
    {
        var kinds = new MapLoader.RoomOpeningKind[Edges.Length];
        for (int i = 0; i < Edges.Length; i++)
            kinds[i] = (MapLoader.RoomOpeningKind)Edges[i].Kind;
        return MapLoader.RoomFile.TryValidateLayout(Rooms, Bell, Valve, kinds, out var error) ? null : error.Message;
    }
#endif
}
