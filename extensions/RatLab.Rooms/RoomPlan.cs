using System;
using System.Collections.Generic;

namespace RatLab.Rooms;

internal enum RoomKind
{
    Open,
    Door,
    Hole,
    Wall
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

internal sealed class RoomPlan
{
    // 联机种子上限均不含本数。重组按 6 布局 × 2 铃位 × 2 主题分组，候选只取完整的 24 个一组。
    // 999984 = 41666 × 24，末尾留 16 个编号，足够拼房从最后一个候选再顺延 15 次。
    internal const int SeedLimit = 1_000_000;
    internal const int CandidateLimit = 999_984;
    internal const int GenerationAttempts = 16;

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

    // 以最靠上的一行中最左格为锚点，列出直廊两向、折廊四向的另外两格。
    private static readonly (int X1, int Y1, int X2, int Y2)[] Forms =
    {
        (1, 0, 2, 0), (0, 1, 0, 2),
        (1, 0, 0, 1), (1, 0, 1, 1), (0, 1, 1, 1), (-1, 1, 0, 1)
    };

    private static readonly int[] Reserves = { 130, 12, 7 };

    internal RoomPlan(int seed, string name, int[] rooms, int bell, int valve, Func<int, int> pick = null)
    {
        (Seed, LayoutName, Rooms, Bell, Valve) = (seed, name, rooms, bell, valve);
        Edges = new RoomEdge[(Width - 1) * Height + Width * (Height - 1)];
        int next = 0;
        for (int i = 0; i < Count; i++)
        {
            if (i % Width != Width - 1)
                Connect(i, i + 1);
            if (i + Width < Count)
                Connect(i, i + Width);
        }

        void Connect(int a, int b)
        {
            // 与 room-lab.html 对齐，同房格也占一次抽取。手绘图未标出的房间边界一律封墙。
            int roll = pick?.Invoke(100) ?? 100;
            var kind = rooms[a] == rooms[b] ? RoomKind.Open :
                roll < 43 ? RoomKind.Door : roll < 56 ? RoomKind.Hole : RoomKind.Wall;
            Edges[next++] = new RoomEdge(a, b, kind);
        }
    }

    public static RoomPlan Generate(int seed)
    {
        // 对外返回实际采用的种子，复跑时第一轮即可还原。
        for (int attempt = 0; attempt < GenerationAttempts; attempt++)
        {
            if (TrySeed(unchecked(seed + attempt), out var plan, out _))
                return plan;
        }
        int reserve = Reserves[unchecked((uint)seed) % Reserves.Length];
        if (TrySeed(reserve, out var fallback, out string problem))
            return fallback;
        throw new InvalidOperationException($"Room seed {reserve} failed verification: {problem}");
    }

    private static int Offset(int start, int dx, int dy)
    {
        int column = start % Width + dx, row = start / Width + dy;
        return column >= 0 && column < Width && row < Height ? row * Width + column : -1;
    }

    internal static bool TrySeed(int seed, out RoomPlan plan, out string problem)
    {
        // 固定 32 位回绕及取数顺序，同一个编号可在离线路线图中复核。
        uint state = unchecked((uint)seed);
        int Pick(int count)
        {
            unchecked
            {
                uint x = state += 0x6d2b79f5u;
                x = (x ^ (x >> 15)) * (x | 1u);
                x ^= x + (x ^ (x >> 7)) * (x | 61u);
                return (int)(((ulong)(x ^ (x >> 14)) * (uint)count) >> 32);
            }
        }

        var rooms = new int[Count];
        Array.Fill(rooms, -1);
        // 至多八层。每层只试六种朝向各一次，摆不下就撤回整间。
        bool Tile(int room, int seen)
        {
            int start = Array.IndexOf(rooms, -1);
            if (start < 0)
                return seen == 3;
            var choices = new List<int> { 0, 1, 2, 3, 4, 5 };
            while (choices.Count > 0)
            {
                int index = Pick(choices.Count);
                int orientation = choices[index];
                choices.RemoveAt(index);
                var f = Forms[orientation];
                int b = Offset(start, f.X1, f.Y1), c = Offset(start, f.X2, f.Y2);
                if (b < 0 || c < 0 || rooms[b] >= 0 || rooms[c] >= 0)
                    continue;
                rooms[start] = rooms[b] = rooms[c] = room;
                if (Tile(room + 1, seen | (orientation < 2 ? 1 : 2)))
                    return true;
                rooms[start] = rooms[b] = rooms[c] = -1;
            }
            return false;
        }

        if (!Tile(0, 0))
            throw new InvalidOperationException("Cannot tile the room grid.");
        var candidate = new RoomPlan(seed, string.Empty, rooms, 4 + Pick(2), 21 + Pick(2), Pick);
        problem = candidate.Problem();
        plan = problem == null ? candidate : null;
        return plan != null;
    }

    internal string Problem()
    {
        if (Bell is not (4 or 5) || Valve is not (21 or 22))
            return "Bell must be at E1/F1 and valve at D4/E4.";
        int seen = 0;
        for (int room = 0; room < Count / 3; room++)
        {
            int first = Array.IndexOf(Rooms, room);
            int match = -1;
            for (int i = 0; first >= 0 && i < Forms.Length; i++)
            {
                var f = Forms[i];
                int b = Offset(first, f.X1, f.Y1), c = Offset(first, f.X2, f.Y2);
                if (b >= 0 && c >= 0 && Rooms[b] == room && Rooms[c] == room)
                {
                    match = i;
                    break;
                }
            }
            // 八个不同编号各匹配三格后，24 格恰好用完。
            if (match < 0)
                return $"Room {(char)('A' + room)} needs three connected cells.";
            seen |= match < 2 ? 1 : 2;
        }
        if (seen != 3)
            return "Both straight and corner rooms are required.";
        if (Array.IndexOf(Reach(false), false) >= 0)
            return "A room is unreachable from the nest.";
        if (Array.IndexOf(Reach(true), false) >= 0)
            return "A chef cannot carry a rat back to the cage.";
        for (int i = 0; i < Edges.Length; i++)
        {
            if (Edges[i].Kind != RoomKind.Door)
                continue;
            var reachable = Reach(false, i);
            int lost = (reachable[Bell] ? 0 : 1) + (reachable[Valve] ? 0 : 1) + (reachable[Cage] ? 0 : 1);
            if (lost >= 2)
                return "Guarding one door blocks multiple objectives.";
        }
        if (!Array.Exists(Edges, edge => edge.Kind == RoomKind.Hole))
            return "At least one rat hole is required.";
        return null;
    }

    private bool[] Reach(bool chef, int held = -1)
    {
        int start = chef ? Cage : Nest;
        var reached = new bool[Count];
        reached[start] = true;
        var queue = new Queue<int>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            int cell = queue.Dequeue();
            for (int i = 0; i < Edges.Length; i++)
            {
                var edge = Edges[i];
                if (i == held || edge.Kind == RoomKind.Wall || (chef && edge.Kind == RoomKind.Hole))
                    continue;
                int other = edge.A == cell ? edge.B : edge.B == cell ? edge.A : -1;
                if (other < 0 || reached[other])
                    continue;
                reached[other] = true;
                queue.Enqueue(other);
            }
        }
        return reached;
    }
}
