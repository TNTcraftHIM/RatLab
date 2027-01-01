#if !RATLAB_TEST_ROOM
using System;
using System.Collections.Generic;

namespace RatLab.Rooms;

// 旧练习房才生成随机拼房。正式房主只使用已经通过地图基座校验的外部文件。
internal sealed partial class RoomPlan
{
    private const int GenerationAttempts = 16;

    // 以最靠上的一行中最左格为锚点，列出直廊两向、折廊四向的另外两格。
    private static readonly (int X1, int Y1, int X2, int Y2)[] Forms =
    {
        (1, 0, 2, 0), (0, 1, 0, 2),
        (1, 0, 0, 1), (1, 0, 1, 1), (0, 1, 1, 1), (-1, 1, 0, 1)
    };

    private static readonly int[] Reserves = { 130, 12, 7 };

    private RoomPlan(int seed, int[] rooms, int bell, int valve, Func<int, int> pick)
    {
        (Seed, LayoutName, Rooms, Bell, Valve) = (seed, string.Empty, rooms, bell, valve);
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
            // 与离线编辑器对齐，同房格也占一次抽取。
            int roll = pick(100);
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
        var candidate = new RoomPlan(seed, rooms, 4 + Pick(2), 21 + Pick(2), Pick);
        problem = candidate.Problem();
        plan = problem == null ? candidate : null;
        return plan != null;
    }
}
#endif
