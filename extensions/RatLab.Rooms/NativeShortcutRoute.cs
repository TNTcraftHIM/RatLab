namespace RatLab.Rooms;

// 4～8、10～14 沿用前五间房，9 只放隔断。15、16 是传菜间，17～26 是整厅重排。
internal static class ShortcutRoute
{
    internal const int RandomRooms = 5, Pantry = 6, Rooms = Pantry;
    // 连号的 7～10 沿用原编码。随机整厅按配置号抽签，房主复核同一份名单。
    private static readonly int[] ReorderPool = { 7, 8, 9, 10, 16, 17 };
    internal const int FirstReorder = 7, LastReorder = 10, RandomReorder = 11;
    internal const int LastRoom = 17;
    internal const int DispatchLayout = 11, EastLayout = 12, OpenKitchenLayout = 13, GravityAnomalyLayout = 15;
    private const byte First = 4, Divider = 9, PantryOnly = 15, PantryWithScreen = 16;
    private const byte ReorderStart = 17, ReorderEnd = 20, FourTables = 21, SwapFourTables = 22, Dispatch = 23,
        EastLoop = 24, OpenKitchen = 25, GravityAnomaly = 26;
    internal static bool Restaurant(int code) => code is >= First and <= GravityAnomaly;
    internal static bool HasScreen(int code) => code is >= Divider and < PantryOnly or PantryWithScreen;
    internal static bool Passage(int code) => code is >= First and <= PantryWithScreen && code != Divider;
    internal static int ReorderLayout(int code) => code switch
    {
        >= ReorderStart and <= ReorderEnd => code - ReorderStart + 1,
        FourTables => 8,
        SwapFourTables => 9,
        Dispatch => DispatchLayout,
        EastLoop => EastLayout,
        OpenKitchen => OpenKitchenLayout,
        GravityAnomaly => GravityAnomalyLayout,
        _ => 0
    };

    // 房主在本局提议前抽一次。配置里的随机选项不占用线上房型编号。
    internal static byte Choose(int room, bool screen, System.Func<int, int, int> range) =>
        Encode(room switch
        {
            0 => range(1, RandomRooms + 1),
            RandomReorder => ReorderPool[range(0, ReorderPool.Length)],
            _ => room
        }, screen);

    internal static byte Encode(int room, bool screen = false) => room switch
    {
        0 when screen => Divider,
        >= 1 and <= RandomRooms => (byte)((screen ? Divider : First - 1) + room),
        Pantry => screen ? PantryWithScreen : PantryOnly,
        >= FirstReorder and <= LastReorder when !screen => (byte)(ReorderStart + room - FirstReorder),
        12 when !screen => FourTables,
        13 when !screen => SwapFourTables,
        14 when !screen => Dispatch,
        15 when !screen => EastLoop,
        16 when !screen => OpenKitchen,
        17 when !screen => GravityAnomaly,
        _ => throw new System.ArgumentOutOfRangeException(nameof(room))
    };

    internal static int Room(int code) => code switch
    {
        >= First and < Divider => code - First + 1,
        >= Divider and < PantryOnly => code - Divider,
        PantryOnly or PantryWithScreen => Pantry,
        >= ReorderStart and <= ReorderEnd => FirstReorder + code - ReorderStart,
        FourTables => 12,
        SwapFourTables => 13,
        Dispatch => 14,
        EastLoop => 15,
        OpenKitchen => 16,
        GravityAnomaly => 17,
        _ => throw new System.ArgumentOutOfRangeException(nameof(code))
    };

    // 复核房主当前选择。随机单间和随机整厅各自只接受本池内已抽出的实际房型。
    internal static bool Selected(int expansion, int screen, int code, int seed)
    {
        if (!Restaurant(code) || seed is < 0 or >= 999984)
            return false;
        int room = Room(code);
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

    internal static bool Known(int code) => code is 0 or 3 || Restaurant(code);
    internal static bool Supports(int code, int players) =>
        Known(code) && players >= 2 && players <= (Restaurant(code) ? 16 : 4);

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
        seed is >= 0 and < 999984 && regular != holidays && ((seed & 1) == 0 ? regular : holidays);

    // 餐厅扩建只借用家具。按设备根排除整棵子树，连门、旋钮和碰撞一起跳过，保留底下的货箱和书桌。
    // 电源线、插座、号码纸是独立根。电脑和电视上的礼物另挂在节日节点下。
    internal static bool SkipAnnexCopy(string name, string parent) =>
        parent == null && name is ("Microwave" or "Microwave (1)" or "PlugWithCord (3)" or "Outlet (13)" or
            "table_small" or "Tv (1)" or "PlayTapeInteractable" or "PlugWithCord (1)" or "Outlet (2)" or
            "ComputerInteractable" or "ThickPlugWithCord (5)" or "postit (1)") ||
        parent == "ActiveForHolidays" && name is ("gift2 (6)" or "gift2 (7)");
}
