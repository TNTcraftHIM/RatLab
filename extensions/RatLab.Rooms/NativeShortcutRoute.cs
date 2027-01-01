using System.Linq;

namespace RatLab.Rooms;

// 4～8、10～14 沿用前五间房，9 只放隔断。15、16 是传菜间，整厅重排按下表编码。
internal static class ShortcutRoute
{
    // 餐厅提议沿用现有种子范围，最大合法值为 999983。
    internal const int CandidateLimit = 999_984;
    internal const int RandomRooms = 5, Pantry = 6, Rooms = Pantry;
    internal const int FirstReorder = 7, LastReorder = 10, RandomReorder = 11;
    internal const int LastRoom = 23;
    internal const int DispatchLayout = 11, EastLayout = 12, OpenKitchenLayout = 13, GravityLayout = 15, ClosingLayout = 16,
        StormLayout = 17, MirrorLayout = 22, FloodedLayout = 23, UnfinishedLayout = 24;
#if RATLAB_TRIALS
    internal const int LoftLayout = 25;
#endif
    private const byte First = 4, Divider = 9, PantryOnly = 15, PantryWithScreen = 16;

    // 手选顺序和随机大改共用这份名单。旧配置、线上字节和场景布局各用自己的编号。
    internal static readonly (int Room, byte Code, int Layout, string Title)[] ManualMaps =
    {
        (17, 26, GravityLayout, "rooms.gravity-layout"),
        (7, 17, 1, "rooms.furniture-layout"),
        (18, 27, StormLayout, "rooms.storm-layout"),
        (20, 29, MirrorLayout, "rooms.mirror-layout"),
        (21, 30, FloodedLayout, "rooms.flooded-layout"),
        (23, 32, UnfinishedLayout, "rooms.unfinished-layout")
    };
    private static readonly int[] ReorderPool = ManualMaps.Select(map => map.Room).ToArray();

    // 「每晚都不一样」沿用 7 号的第一种布局，其余摆法保留旧配置与联机映射。
    private static readonly (int Room, byte Code, int Layout)[] ExtraFurniture =
    {
        (8, 18, 2), (9, 19, 3), (10, 20, 4), (12, 21, 8), (13, 22, 9),
        (14, 23, DispatchLayout), (15, 24, EastLayout),
        (16, 25, OpenKitchenLayout), (22, 31, ClosingLayout)
    };
    private static readonly (int Room, byte Code, int Layout)[] Reorders =
        ManualMaps.Select(map => (map.Room, map.Code, map.Layout)).Concat(ExtraFurniture).ToArray();
    private static readonly int[] FurnitureCodes = Reorders.Where(map => NormalizeRoom(map.Room) == FirstReorder)
        .Select(map => (int)map.Code).ToArray();

    internal static int NormalizeRoom(int room) => ExtraFurniture.Any(map => map.Room == room) ? FirstReorder : room;
    // 已移除的巨人宴厅只在读旧配置时归入 7。19 号不参与选图，网络房型 28 仍无效。
    internal static int NormalizeSavedRoom(int room) => room == 19 ? FirstReorder : NormalizeRoom(room);
    internal static bool IsFurniture(int code) => System.Array.IndexOf(FurnitureCodes, code) >= 0;

    // 合并的旧配置在校验前归到 7。无效配置仍回到首项 0（随机扩建）。
    internal static int[] ConfigRooms() => Enumerable.Range(0, LastRoom + 1)
        .Where(room => room <= Rooms || room == RandomReorder || ManualMaps.Any(map => map.Room == room))
        .ToArray();

    internal static int ManualIndex(int room)
    {
        for (int i = 0; i < ManualMaps.Length; i++)
            if (ManualMaps[i].Room == room)
                return i;
        throw new System.ArgumentOutOfRangeException(nameof(room));
    }

    // 单练仍可直达并入「每晚都不一样」的开放厨房和打烊搬家。
    internal static string ReorderTitle(int room) => room switch
    {
        16 => "rooms.open-kitchen-layout",
        22 => "rooms.closing-layout",
        _ => ManualMaps[ManualIndex(room)].Title
    };

    private static (int Room, int Layout) Reorder(int code)
    {
        if (code > PantryWithScreen)
            foreach (var map in Reorders)
                if (map.Code == code)
                    return (map.Room, map.Layout);
        return default;
    }

    internal static bool Restaurant(int code) => code is >= First and <= PantryWithScreen || ReorderLayout(code) != 0;
    internal static bool HasScreen(int code) => code is >= Divider and < PantryOnly or PantryWithScreen;
    internal static bool Passage(int code) => code is >= First and <= PantryWithScreen && code != Divider;
    internal static int ReorderLayout(int code) => Reorder(code).Layout;

    // 房主在本局提议前抽一次。配置里的随机选项不占用线上房型编号。
    internal static byte Choose(int room, bool screen, System.Func<int, int, int> range, byte previous = 0)
    {
        if (room == RandomReorder)
            room = Draw(ReorderPool, NormalizeRoom(Reorder(previous).Room), range);
        if (!screen && NormalizeRoom(room) == FirstReorder)
            return (byte)Draw(FurnitureCodes, previous, range);
        return Encode(room == 0 ? range(1, RandomRooms + 1) : room, screen);
    }

    // 把上一局的位置从抽签范围中扣掉，抽到它以后的位置顺延一格。
    private static int Draw(int[] pool, int previous, System.Func<int, int, int> range)
    {
        int skip = System.Array.IndexOf(pool, previous);
        int index = range(0, pool.Length - (skip >= 0 ? 1 : 0));
        return pool[skip >= 0 && index >= skip ? index + 1 : index];
    }

    internal static byte Encode(int room, bool screen = false)
    {
        if (!screen && room >= FirstReorder)
            foreach (var map in Reorders)
                if (map.Room == room)
                    return map.Code;
        return room switch
        {
            0 when screen => Divider,
            >= 1 and <= RandomRooms => (byte)((screen ? Divider : First - 1) + room),
            Pantry => screen ? PantryWithScreen : PantryOnly,
            _ => throw new System.ArgumentOutOfRangeException(nameof(room))
        };
    }

    internal static int Room(int code)
    {
        if (code is >= First and < Divider)
            return code - First + 1;
        if (code is >= Divider and < PantryOnly)
            return code - Divider;
        if (code is PantryOnly or PantryWithScreen)
            return Pantry;
        int room = Reorder(code).Room;
        return room != 0 ? room : throw new System.ArgumentOutOfRangeException(nameof(code));
    }

    // 复核房主当前选择。十种摆法归同一项，手选和随机大改都可选中。
    internal static bool Selected(int expansion, int screen, int code, int seed)
    {
        if (!Restaurant(code) || seed is < 0 or >= CandidateLimit)
            return false;
        int room = NormalizeRoom(Room(code));
        bool match = expansion switch
        {
            0 => room == 0,
            1 => room is >= 1 and <= RandomRooms,
            RandomReorder + 1 => System.Array.IndexOf(ReorderPool, room) >= 0,
            _ => expansion == room + 1
        };
        if (!match || HasScreen(code) != (screen != 0))
            return false;
        return screen is 0 or 1 || screen == (East(seed) ? 3 : 2);
    }

    internal static bool Known(int code) => Restaurant(code);
    internal static bool Supports(int code, int players) => Restaurant(code) && players is >= 2 and <= 16;

    // 最低位表示节日，次低位在有隔断时表示靠窗开洞。随机保留原候选的朝向位。
    internal static bool East(int seed) => (seed & 2) != 0;
    internal static int Seed(int candidate, bool holidays, int screen = 0)
    {
        int value = (candidate & ~1) | (holidays ? 1 : 0);
        return screen switch
        {
            0 or 1 => value,
            2 => value & ~2,
            3 => value | 2,
            _ => throw new System.ArgumentOutOfRangeException(nameof(screen))
        };
    }

    internal static bool Fits(int seed, bool regular, bool holidays) =>
        seed is >= 0 and < CandidateLimit && regular != holidays && ((seed & 1) == 0 ? regular : holidays);

    // 餐厅扩建只借用家具。按设备根排除整棵子树，连门、旋钮和碰撞一起跳过，保留底下的货箱和书桌。
    // 电源线、插座、号码纸是独立根。电脑和电视上的礼物另挂在节日节点下。
    internal static bool SkipAnnexCopy(string name, string parent) =>
        parent == null && name is ("Microwave" or "Microwave (1)" or "PlugWithCord (3)" or "Outlet (13)" or
            "table_small" or "Tv (1)" or "PlayTapeInteractable" or "PlugWithCord (1)" or "Outlet (2)" or
            "ComputerInteractable" or "ThickPlugWithCord (5)" or "postit (1)") ||
        parent == "ActiveForHolidays" && name is ("gift2 (6)" or "gift2 (7)");
}
