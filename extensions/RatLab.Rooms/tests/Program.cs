using System;
using System.IO;
using System.Linq;
using RatLab.Rooms;

internal static class Program
{
    private const int Missing = 100;

    private static void Check(bool ok, string message)
    {
        if (!ok)
            throw new InvalidOperationException(message);
    }

    // 独立求最短路。反复松弛共边，不使用生成器的队列或邻居顺序。
    private static int[] Distances(RoomPlan plan, bool chef, int held = -1)
    {
        int[] distance = Enumerable.Repeat(Missing, 24).ToArray();
        distance[chef ? 17 : 6] = 0;
        for (int pass = 0; pass < 23; pass++)
        {
            bool changed = false;
            foreach (var edge in plan.Edges)
            {
                if (edge.A * 24 + edge.B == held || edge.Kind == RoomKind.Wall || (chef && edge.Kind == RoomKind.Hole))
                    continue;
                int a = edge.A, b = edge.B;
                if (distance[a] > distance[b])
                    (a, b) = (b, a);
                if (distance[b] <= distance[a] + 1)
                    continue;
                distance[b] = distance[a] + 1;
                changed = true;
            }
            if (!changed)
                break;
        }
        return distance;
    }

    private static void Verify(RoomPlan plan)
    {
        string tag = $"Seed {plan.Seed}, layout '{plan.LayoutName}'";
        Check(plan.Bell is 4 or 5 && plan.Valve is 21 or 22, tag);
        Check(plan.Rooms.Length == 24 && plan.Rooms.Distinct().Count() == 8, tag);
        Check(plan.Edges.Length == 38 && plan.Edges.Select(e => (e.A, e.B)).Distinct().Count() == 38, tag);
        Check(plan.Edges.Any(e => e.Kind == RoomKind.Hole), tag);
        var degree = new int[24];
        foreach (var edge in plan.Edges)
        {
            int a = edge.A, b = edge.B;
            Check(a >= 0 && b < 24 && (b == a + 6 || (b == a + 1 && b % 6 != 0)), tag);
            Check((edge.Kind == RoomKind.Open) == (plan.Rooms[a] == plan.Rooms[b]), tag);
            if (edge.Kind == RoomKind.Open)
            {
                degree[a]++;
                degree[b]++;
            }
            if (edge.Kind != RoomKind.Door)
                continue;
            var distance = Distances(plan, false, a * 24 + b);
            Check(new[] { plan.Bell, plan.Valve, 17 }.Count(i => distance[i] == Missing) < 2, tag);
        }
        int straight = 0;
        for (int room = 0; room < 8; room++)
        {
            int[] cells = Enumerable.Range(0, 24).Where(i => plan.Rooms[i] == room).ToArray();
            Check(cells.Select(i => degree[i]).OrderBy(i => i).SequenceEqual(new[] { 1, 1, 2 }), tag);
            if (cells[2] - cells[0] is 2 or 12)
                straight++;
        }
        Check(straight > 0 && straight < 8, tag);
        Check(!Distances(plan, true).Contains(Missing) && !Distances(plan, false).Contains(Missing), tag);
    }

    private static void CheckFiles()
    {
        var plan = RoomTemplates.Load(130, "Quayside", out string warning);
        Check(plan.LayoutName == "Quayside" && warning.Length == 0 && plan.Bell == 5 && plan.Valve == 21, warning);
        Verify(plan);
        foreach (string name in new[] { "../Quayside", ".\\Quayside", "C:Quayside", "Quayside.room", "x:y", "NUL",
            "lpt1", "COM1", new string('a', 49), "Missing" })
        {
            var fallback = RoomTemplates.Load(130, name, out warning);
            Check(warning.Length > 0 && fallback.LayoutName.Length == 0 && fallback.Seed == 130, name);
        }

        string data = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Layouts", "Quayside.room"));
        string isolated = data.Replace("A1-A2 ", "").Replace(" A3-A4 B2-C2", "");
        string[] broken =
        {
            data.Replace("/1", "/2"), data.Replace("AAABBC", "AABBC"), data.Replace("AAABBC", "IAABBC"),
            data.Replace("AAABBC", "BAABBC"), data.Replace("bell F1", "bell D1"), data.Replace("valve D4", "valve E1"),
            data.Replace("A1-A2", "F1-A2"), data.Replace("A1-A2", "A1-B1"), data.Replace("A1-A2", "A1-B2"),
            data.Replace("A1-A2", "A1-A2 A2-A1"), data.Replace("holes ", "holes A1-A2 "), data + "\nscript",
            isolated, isolated.Replace("holes ", "holes A1-A2 "), isolated.Replace("doors ", "doors A1-A2 ")
        };
        for (int i = 0; i < broken.Length; i++)
        {
            try
            {
                RoomTemplates.Parse(130, "Bad", broken[i]);
                throw new InvalidOperationException($"Bad layout {i} accepted.");
            }
            catch (InvalidDataException)
            {
                // 文件被拒绝，不应把半成品返回给场景。
            }
        }
    }

    private static void Main()
    {
        Check(RoomPlan.Nest == 6 && RoomPlan.Cage == 17 && RoomPlan.Food.SequenceEqual(new[] { 1, 14, 10, 19 }), "anchors");
        int accepted = 0;
        for (int seed = 0; seed < 1000; seed++)
        {
            if (RoomPlan.TrySeed(seed, out var first, out _))
            {
                Verify(first);
                accepted++;
            }
            var plan = RoomPlan.Generate(seed);
            var replay = RoomPlan.Generate(plan.Seed);
            Check(plan.Seed == replay.Seed && plan.Bell == replay.Bell && plan.Valve == replay.Valve &&
                plan.Rooms.SequenceEqual(replay.Rooms) && plan.Edges.SequenceEqual(replay.Edges), $"Replay {seed}");
        }
        Check(accepted == 336, $"Accepted {accepted}");
        foreach (var (seed, expected) in new[] { (0, 1), (4, 5), (8, 9), (21, 22), (2072, 7), (2073, 130), (4843, 12),
            (int.MaxValue, int.MinValue) })
            Check(RoomPlan.Generate(seed).Seed == expected, $"Fallback {seed}");
        var demo = RoomPlan.Generate(130);
        var held = Distances(demo, false, 2 * 24 + 3);
        Check(demo.Seed == 130 && demo.Bell == 4 && demo.Valve == 22 &&
            Distances(demo, false)[4] == 5 && held[4] == 9 && held[22] == 6, "C1-D1 guard");
        CheckFiles();
        Console.WriteLine($"Checked 1000 seeds, {accepted} original routes, replays, guard cases and layout loading.");
    }
}
