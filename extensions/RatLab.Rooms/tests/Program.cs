using System;
using System.IO;
using System.Linq;
using System.Text;
using RatLab.MapLoader;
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

    private static void CheckCatalog()
    {
        // 按发布的槽位、格子和 38 条边独立检查。两端使用不同的实例，不能靠缓存误过。
        var drawings = new[]
        {
            ("Quayside", 5, 21, "000112334122354466557776", "01031100320001330110313120011302001001"),
            ("TwinLocks", 4, 22, "001222011334566634557774", "00131003021110312031001003031112001001"),
            ("Switchback", 5, 22, "011122003332455566447776", "10010113030012201031211003032101001001")
        };
        Check(RoomCatalog.Count == drawings.Length, "room catalog count");
        Check(RoomCatalog.HostDrawing == 4 && RoomCatalog.Count < RoomCatalog.HostDrawing,
            "saved Drawing 4 is reserved for the host map, outside the built-in range");
        for (int i = 1; i <= drawings.Length; i++)
        {
            var (name, bell, valve, rooms, edges) = drawings[i - 1];
            int code = 1_000_000 + i;
            Check(RoomCatalog.Choice(code) == i && RoomCatalog.Choice(i) == 0, name);
            Check(RoomCatalog.TryChoose(i, 123456, out var host), "host " + name);
            Check(RoomCatalog.Choice(host.Seed) != RoomCatalog.HostDrawing && !RoomCatalog.IsHostCode(host.Seed),
                "built-in drawing stays outside host slot " + name);
            Check(RoomCatalog.TryResolve(code, out var client), "client " + name);
            Check(!ReferenceEquals(host, client), "distinct plans");
            foreach (var plan in new[] { host, client })
            {
                Check(plan.Seed == code && plan.LayoutName == name && plan.Bell == bell && plan.Valve == valve &&
                    string.Concat(plan.Rooms) == rooms && string.Concat(plan.Edges.Select(e => (int)e.Kind)) == edges, name);
                Verify(plan);
            }
            Console.WriteLine($"Drawing {i} {name}: host and client agree on 24 cells, 38 edges and two stations.");
        }
        foreach (int code in new[] { int.MinValue, -1, 1000000, 1000004, int.MaxValue })
            Check(RoomCatalog.Choice(code) == -1 && !RoomCatalog.TryResolve(code, out var invalid) && invalid == null,
                "reserved or malformed drawing " + code);
        foreach (int i in new[] { -1, 4, int.MaxValue })
            Check(!RoomCatalog.TryChoose(i, 123, out _), "invalid drawing choice");
        Check(RoomPlan.CandidateLimit % (6 * 2 * 2) == 0 &&
            RoomPlan.CandidateLimit - 1 + (RoomPlan.GenerationAttempts - 1) < RoomPlan.SeedLimit,
            "complete remix cycles and room for every generation attempt");
        Check(!RoomCatalog.TryChoose(0, 999984, out _) && RoomCatalog.TryChoose(0, 999983, out var last) &&
            last.Seed == 999983, "random candidate boundary");
        Check(RoomCatalog.TryResolve(999987, out var tail) && tail.Seed == 999987 &&
            RoomCatalog.Choice(999999) == 0 && !RoomCatalog.TryResolve(999999, out _),
            "the replay range includes the tail but never advances an invalid seed into a built-in drawing");
        for (int seed = 0; seed < 1000; seed++)
        {
            var stock = RoomPlan.Generate(seed);
            Check(RoomCatalog.TryChoose(0, seed, out var host) && host.Seed == stock.Seed &&
                host.LayoutName.Length == 0 && host.Edges.SequenceEqual(stock.Edges), "random generation " + seed);
            Check(RoomCatalog.TryResolve(host.Seed, out var peer) && peer.Seed == host.Seed &&
                peer.Rooms.SequenceEqual(stock.Rooms) && peer.Edges.SequenceEqual(stock.Edges), "random peer " + seed);
            Check(RoomCatalog.TryResolve(seed, out _) == RoomPlan.TrySeed(seed, out _, out _), "no reroll " + seed);
        }
    }

    private static void CheckGuestDrawings(string root)
    {
        string folder = Path.Combine(root, "RatLab", "Layouts");
        string path = Path.Combine(folder, "Practice.room");
        Check(!RoomTemplates.TryHostMap(RoomCatalog.NextHostCode(), root, out _, out _), "missing drawing");
        Directory.CreateDirectory(folder);
        int previous = -1;
        foreach (var (name, bell, valve) in new[] { ("ScreenedHatch", 4, 21), ("SplitDining", 5, 21) })
        {
            var source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Samples", name + ".room"));
            File.WriteAllBytes(path, source);
            int code = RoomCatalog.NextHostCode();
            Check(code != previous && RoomCatalog.Choice(code) == RoomCatalog.HostDrawing &&
                !RoomCatalog.TryResolve(code, out _), "an external layout needs this round's bytes");
            previous = code;
            Check(RoomTemplates.TryHostMap(code, root, out var host, out var sent), "load " + name);
            File.WriteAllText(path, "invalid");
            Check(sent.SequenceEqual(source) && host.Seed == code && host.Bell == bell && host.Valve == valve, name);
            Check(RoomTemplates.TryHostBytes(code, sent, out var guest), "guest " + name);
            Check(host.Rooms.SequenceEqual(guest.Rooms) && host.Edges.SequenceEqual(guest.Edges) &&
                guest.Bell == bell && guest.Valve == valve && guest.Seed == code, name + " snapshot");
            Verify(guest);
            foreach (var door in guest.Edges.Where(edge => edge.Kind == RoomKind.Door))
                foreach (bool chef in new[] { true, false })
                    Check(!Distances(guest, chef, door.A * 24 + door.B).Contains(Missing), name + " blocked door");
            Check(!RoomTemplates.TryHostMap(RoomCatalog.NextHostCode(), root, out _, out _), "new round rereads");
            var text = "\uFEFF" + Encoding.UTF8.GetString(sent).ReplaceLineEndings("\r\n").TrimEnd();
            var exact = Encoding.UTF8.GetBytes(text.PadRight(text.Length + RoomTemplates.MaxBytes - Encoding.UTF8.GetByteCount(text)));
            Check(exact.Length == 1024 && RoomTemplates.TryHostBytes(code, exact, out _), "valid 1024-byte UTF-8");
            foreach (var bad in new[] { Array.Empty<byte>(), new byte[] { 255 }, exact.Append((byte)32).ToArray(),
                Encoding.UTF8.GetBytes(text + "\nextra") })
                Check(!RoomTemplates.TryHostBytes(code, bad, out var rejected) && rejected == null, "invalid offer");
        }
        Console.WriteLine("Checked both player maps, all single-door closures and guest snapshots.");
    }

    private static void CheckShortcuts()
    {
        // 独立列出约定的线上编号，不能把移铃的旧 1、2 或重组的 3 当成扩建。
        byte[] routes = { 4, 5, 6, 7, 8, 15 };
        byte[] screened = { 9, 10, 11, 12, 13, 14, 16 };
        (int Room, byte Code, int Layout)[] reordered =
        {
            (7, 17, 1), (8, 18, 2), (9, 19, 3), (10, 20, 4),
            (12, 21, 8), (13, 22, 9), (14, 23, 11), (15, 24, 12),
            (16, 25, 13), (17, 26, 15), (18, 27, 17),
            (20, 29, 22), (21, 30, 23), (22, 31, 16), (23, 32, 24)
        };
        Check(ShortcutRoute.Rooms == routes.Length, "passage room count");
        Check(ShortcutRoute.RandomRooms == 5 && ShortcutRoute.Pantry == 6, "pantry stays out of random draws");
        Check(ShortcutRoute.FirstReorder == 7 && ShortcutRoute.LastReorder == 10 &&
            ShortcutRoute.RandomReorder == 11 && ShortcutRoute.LastRoom == 23,
            "stable restaurant configuration numbers");
        // 手选顺序与配置号不同。独立核对每一行的标题、保存值和读档后的选中位置。
        (int Room, string Title)[] manual =
        {
            (17, "rooms.gravity-layout"), (7, "rooms.furniture-layout"),
            (18, "rooms.storm-layout"), (20, "rooms.mirror-layout"),
            (21, "rooms.flooded-layout"), (23, "rooms.unfinished-layout")
        };
        Check(ShortcutRoute.ManualMaps.Length == manual.Length, "six manual maps cover fifteen physical layouts");
        for (int index = 0; index < manual.Length; index++)
        {
            var expected = reordered.Single(r => r.Room == manual[index].Room);
            var actual = ShortcutRoute.ManualMaps[index];
            Check((actual.Room, actual.Code, actual.Layout) == expected && actual.Title == manual[index].Title &&
                ShortcutRoute.ManualIndex(expected.Room) == index && ShortcutRoute.ReorderTitle(expected.Room) == actual.Title,
                $"manual map {index} returns to room {expected.Room}");
        }
        Check(ShortcutRoute.ReorderTitle(16) == "rooms.open-kitchen-layout" &&
            ShortcutRoute.ReorderTitle(22) == "rooms.closing-layout", "standalone practice keeps its map titles");
        foreach (int other in new[] { -1, 0, 1, 6, 8, 9, 10, 11, 12, 13, 14, 15, 16, 19, 22, 24, 256, int.MaxValue })
            Invalid(() => ShortcutRoute.ManualIndex(other));

        int[] choices = ShortcutRoute.ConfigRooms();
        Check(choices.SequenceEqual(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 11, 17, 18, 20, 21, 23 }),
            "the configuration keeps the default first and lists one furniture choice");
        foreach (int invalid in new[] { int.MinValue, -1, 19, 24, int.MaxValue })
            Check(!choices.Contains(ShortcutRoute.NormalizeRoom(invalid)), $"invalid saved room {invalid}");

        // 每个等概率下标只抽一次。枚举前局房型，覆盖首抽十种摆法和连续两局的全部 90 种组合。
        var furniture = reordered.Where(map => map.Code is >= 17 and <= 25 or 31).ToArray();
        foreach (var source in furniture)
        {
            Invalid(() => ShortcutRoute.Choose(source.Room, true, (_, _) => 0));
            for (int previous = 0; previous <= byte.MaxValue; previous++)
            {
                var eligible = furniture.Where(map => map.Code != previous).ToArray();
                for (int slot = 0; slot < eligible.Length; slot++)
                {
                    int calls = 0;
                    int Pick(int min, int limit)
                    {
                        Check(++calls == 1 && min == 0 && limit == eligible.Length,
                            $"furniture room {source.Room} after route {previous} needs one draw of {eligible.Length}");
                        return slot;
                    }
                    byte wire = previous == 0 ? ShortcutRoute.Choose(source.Room, false, Pick)
                        : ShortcutRoute.Choose(source.Room, false, Pick, (byte)previous);
                    Check(calls == 1 && wire == eligible[slot].Code,
                        $"furniture room {source.Room} after route {previous}, slot {slot} returned {wire}");
                }
            }
        }

        int[] pool = manual.Select(map => map.Room).ToArray();
        foreach (var map in reordered)
            Check(ShortcutRoute.Selected(12, 0, map.Code, 42) &&
                ShortcutRoute.Selected(8, 0, map.Code, 42) == furniture.Contains(map),
                $"random overhaul accepts every layout and furniture keeps its own row for route {map.Code}");
        // 随机大改先排除上一类，再等概率抽。抽中 7 时，逐一核对第二次抽签的十个下标。
        for (int previous = 0; previous <= byte.MaxValue; previous++)
        {
            var last = reordered.FirstOrDefault(map => map.Code == previous);
            int lastRoom = furniture.Contains(last) ? 7 : last.Room;
            int[] rooms = pool.Where(room => room != lastRoom).ToArray();
            for (int slot = 0; slot < rooms.Length; slot++)
            {
                bool drawAgain = rooms[slot] == 7;
                var variants = drawAgain ? furniture : reordered.Where(map => map.Room == rooms[slot]).ToArray();
                for (int pick = 0; pick < variants.Length; pick++)
                {
                    int calls = 0;
                    byte wire = ShortcutRoute.Choose(11, false, (min, limit) =>
                    {
                        Check(min == 0 && limit == (calls == 0 ? rooms.Length : variants.Length),
                            $"equal chances after route {previous}");
                        return calls++ == 0 ? slot : pick;
                    }, (byte)previous);
                    Check(calls == (drawAgain ? 2 : 1) && wire != previous && wire == variants[pick].Code &&
                        ShortcutRoute.Selected(12, 0, wire, 0) && ShortcutRoute.NormalizeRoom(ShortcutRoute.Room(wire)) == rooms[slot],
                        $"random overhaul after route {previous}, slot {slot}, variant {pick} returned {wire}");
                }
            }
        }
        static int NoDraw(int min, int limit) => throw new InvalidOperationException("Manual map selection drew a room.");
        for (int room = 0; room <= byte.MaxValue; room++)
        {
            int wire = room is >= 1 and <= 6 ? routes[room - 1] : reordered.SingleOrDefault(r => r.Room == room).Code;
            int normalized = room is 8 or 9 or 10 or 12 or 13 or 14 or 15 or 16 or 22 ? 7 : room;
            Check(ShortcutRoute.NormalizeRoom(room) == normalized, $"saved room {room} maps to {normalized}");
            Check(choices.Contains(normalized) == (room is 0 or 11 || wire != 0), $"configured room {room}");
            if (wire == 0)
            {
                Invalid(() => ShortcutRoute.Encode(room));
                if (room is not (0 or 11))
                    Invalid(() => ShortcutRoute.Choose(room, false, NoDraw));
            }
            else if (normalized == 7)
                Check(ShortcutRoute.Encode(room) == wire && ShortcutRoute.Selected(8, 0, wire, 999983),
                    $"saved furniture room {room} keeps its wire code and shares one menu choice");
            else
                Check(ShortcutRoute.Encode(room) == wire && ShortcutRoute.Choose(room, false, NoDraw) == wire &&
                    ShortcutRoute.Selected(room + 1, 0, wire, 999983), $"manual room {room}");
            if (room < screened.Length)
                Check(ShortcutRoute.Encode(room, true) == screened[room], $"screened room {room}");
            else
                Invalid(() => ShortcutRoute.Encode(room, true));
            if (room is >= 1 and <= 5)
                foreach (bool divider in new[] { false, true })
                    Check(ShortcutRoute.Choose(0, divider, (min, limit) =>
                    {
                        Check(min == 1 && limit == 6, "random expansion excludes pantry and restaurant layouts");
                        return room;
                    }) == (divider ? screened[room] : wire), $"random expansion {room} with divider {divider}");
        }
        for (int code = 0; code <= byte.MaxValue; code++)
        {
            int plainRoom = Array.IndexOf(routes, (byte)code) + 1;
            int screenRoom = Array.IndexOf(screened, (byte)code);
            var reorder = reordered.SingleOrDefault(r => r.Code == code);
            bool screen = screenRoom >= 0, annex = plainRoom > 0 || screenRoom > 0;
            bool full = screen || annex || reorder.Layout != 0, known = code is 0 or 3 || full;
            int room = reorder.Layout != 0 ? reorder.Room : screen ? screenRoom : plainRoom;
            bool shuffled = furniture.Contains(reorder);
            Check(ShortcutRoute.Restaurant(code) == full && ShortcutRoute.Known(code) == known &&
                ShortcutRoute.Passage(code) == annex && ShortcutRoute.HasScreen(code) == screen &&
                ShortcutRoute.IsFurniture(code) == shuffled && ShortcutRoute.ReorderLayout(code) == reorder.Layout, $"route {code}");
            if (full)
                Check(ShortcutRoute.Encode(room, screen) == code && ShortcutRoute.Room(code) == room, $"room {code}");
            else
                Invalid(() => ShortcutRoute.Room(code));
            for (int expansion = -1; expansion <= 24; expansion++)
                for (int choice = -1; choice <= 4; choice++)
                    for (int seed = 0; seed < 4; seed++)
                    {
                        // 十种摆法既可从手选 7 进入，也可由随机大改 11 抽中。
                        bool roomMatch = shuffled ? expansion is 8 or 12 :
                            room == 0 ? expansion == 0 :
                            expansion == room + 1 || (room <= 5 && expansion == 1) || (pool.Contains(room) && expansion == 12);
                        bool holeMatch = screen ? choice == 1 || choice == (seed < 2 ? 2 : 3) : choice == 0;
                        Check(ShortcutRoute.Selected(expansion, choice, code, seed) == (full && roomMatch && holeMatch),
                            $"expansion {expansion}, screen {choice}, route {code}, seed {seed}");
                    }
            for (int players = 0; players <= 17; players++)
                Check(ShortcutRoute.Supports(code, players) == (known && players >= 2 && players <= (full ? 16 : 4)),
                    $"players {players} route {code}");
        }
        static void Invalid(Action call)
        {
            try
            {
                call();
            }
            catch (ArgumentOutOfRangeException)
            {
                return;
            }
            throw new InvalidOperationException("Invalid restaurant choice accepted.");
        }
        foreach (int invalid in new[] { int.MinValue, -1, 256, int.MaxValue })
        {
            Invalid(() => ShortcutRoute.Encode(invalid));
            Invalid(() => ShortcutRoute.Encode(invalid, true));
            Invalid(() => ShortcutRoute.Room(invalid));
            Check(!ShortcutRoute.Known(invalid) && !ShortcutRoute.IsFurniture(invalid) &&
                !ShortcutRoute.Selected(8, 0, invalid, 0) && ShortcutRoute.ReorderLayout(invalid) == 0,
                $"out-of-range route {invalid}");
        }
        foreach (int invalid in new[] { -1, 4, int.MaxValue })
            Invalid(() => ShortcutRoute.Seed(1, true, invalid));
        for (int choice = 0; choice < 4; choice++)
            foreach (bool holiday in new[] { true, false })
                foreach (int candidate in new[] { 0, 1, 2, 3, 42, 43, 999980, 999981, 999982, 999983 })
                {
                    int seed = ShortcutRoute.Seed(candidate, holiday, choice);
                    bool east = choice < 2 ? candidate % 4 >= 2 : choice == 3;
                    Check(seed == candidate / 4 * 4 + (east ? 2 : 0) + (holiday ? 1 : 0) &&
                        ShortcutRoute.East(seed) == east && ShortcutRoute.Fits(seed, !holiday, holiday) &&
                        !ShortcutRoute.Fits(seed, holiday, !holiday) && !ShortcutRoute.Fits(seed, false, false) &&
                        !ShortcutRoute.Fits(seed, true, true), "theme or hole mismatch");
                }
        foreach (int invalid in new[] { int.MinValue, -1, 999984, 999985, 999999, int.MaxValue })
            Check(!ShortcutRoute.Fits(invalid, true, false) && !ShortcutRoute.Fits(invalid, false, true) &&
                !ShortcutRoute.Selected(0, 1, 9, invalid) && reordered.All(m => !ShortcutRoute.Selected(12, 0, m.Code, invalid)) &&
                furniture.All(m => !ShortcutRoute.Selected(8, 0, m.Code, invalid)) &&
                reordered.All(m => !ShortcutRoute.Selected(m.Room + 1, 0, m.Code, invalid)),
                "invalid restaurant seed");
        foreach (string device in new[] { "Microwave", "Microwave (1)", "PlugWithCord (3)", "Outlet (13)",
            "ComputerInteractable", "ThickPlugWithCord (5)", "postit (1)", "table_small", "Tv (1)",
            "PlayTapeInteractable", "PlugWithCord (1)", "Outlet (2)" })
            Check(ShortcutRoute.SkipAnnexCopy(device, null) && !ShortcutRoute.SkipAnnexCopy(device, "Shelf"),
                $"exclude only the original root of {device} from annex copies");
        foreach (string item in new[] { "kratje (8)", "kratje (9)", "kratje (11)", "kratje (12)", "computerTable",
            "Stekkerdoos", "PlugWithCord (7)", "ThickPlugWithCord (2)" })
            Check(!ShortcutRoute.SkipAnnexCopy(item, null), $"preserve unrelated furniture and power cords {item}");
        foreach (string gift in new[] { "gift2 (6)", "gift2 (7)" })
            Check(ShortcutRoute.SkipAnnexCopy(gift, "ActiveForHolidays") &&
                !ShortcutRoute.SkipAnnexCopy(gift, null), $"exclude only the holiday prop above a device {gift}");
        Check(!ShortcutRoute.SkipAnnexCopy("gift2", "ActiveForHolidays"), "keep shelf decorations");
        Console.WriteLine($"Checked 256 room values and route bytes, six expansions with or without a divider, " +
            $"{manual.Length} manual maps, {reordered.Length} layouts, all 90 furniture transitions, " +
            "three random pools, 0-17 players, both themes and both sides.");
    }

    private static void CheckErrorCodes()
    {
        RoomImportErrorCode[] codes =
        {
            RoomImportErrorCode.None,
            RoomImportErrorCode.InvalidName,
            RoomImportErrorCode.SourceNotFound,
            RoomImportErrorCode.ReparsePointRejected,
            RoomImportErrorCode.IoError,
            RoomImportErrorCode.EmptyFile,
            RoomImportErrorCode.FileTooLarge,
            RoomImportErrorCode.InvalidUtf8,
            RoomImportErrorCode.InvalidHeader,
            RoomImportErrorCode.InvalidGridDimensions,
            RoomImportErrorCode.InvalidRoomId,
            RoomImportErrorCode.InvalidRoomShape,
            RoomImportErrorCode.MissingRoomVariety,
            RoomImportErrorCode.InvalidObjectiveLine,
            RoomImportErrorCode.InvalidCell,
            RoomImportErrorCode.InvalidObjectiveCell,
            RoomImportErrorCode.InvalidOpeningLine,
            RoomImportErrorCode.InvalidOpeningToken,
            RoomImportErrorCode.InvalidOpeningBoundary,
            RoomImportErrorCode.UnexpectedTrailingData,
            RoomImportErrorCode.UnreachableFromNest,
            RoomImportErrorCode.ChefCannotCarryToCage,
            RoomImportErrorCode.SingleDoorBlocksObjectives,
            RoomImportErrorCode.MissingRatHole,
            RoomImportErrorCode.DestinationExists,
            RoomImportErrorCode.InvalidDestination
        };
        Check(codes.Length == 26 && Enum.GetValues<RoomImportErrorCode>().SequenceEqual(codes),
            "pinned RoomImportErrorCode member list");
        for (int i = 0; i < codes.Length; i++)
            Check((int)codes[i] == i, $"pinned RoomImportErrorCode.{codes[i]} == {i}");
    }

    private static void Main()
    {
        Check(RoomPlan.Nest == 6 && RoomPlan.Cage == 17 && RoomPlan.Food.SequenceEqual(new[] { 1, 14, 10, 19 }), "anchors");
        CheckErrorCodes();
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
        CheckCatalog();
        var scratch = Directory.CreateTempSubdirectory("ratlab-drawings-");
        try
        { CheckGuestDrawings(scratch.FullName); }
        finally { scratch.Delete(true); }
        CheckShortcuts();
        Console.WriteLine($"Checked 1000 seeds, {accepted} original routes, replays, guard cases and layout loading.");
    }
}
