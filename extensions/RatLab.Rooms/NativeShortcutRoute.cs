namespace RatLab.Rooms;

// 4～8、10～14 沿用前五间房，9 只放隔断。手选房从 15 追加，不挪动已有的房型码。
internal static class ShortcutRoute
{
    internal const int RandomRooms = 5, Pantry = 6, Rooms = Pantry;
    private const byte First = 4, Divider = 9, PantryOnly = 15, PantryWithScreen = 16;
    internal static bool Restaurant(int code) => code is >= First and <= PantryWithScreen;
    internal static bool HasScreen(int code) => code is >= Divider and < PantryOnly or PantryWithScreen;
    internal static bool Passage(int code) => Restaurant(code) && code != Divider;

    internal static byte Encode(int room, bool screen = false) => room switch
    {
        0 when screen => Divider,
        >= 1 and <= RandomRooms => (byte)((screen ? Divider : First - 1) + room),
        Pantry => screen ? PantryWithScreen : PantryOnly,
        _ => throw new System.ArgumentOutOfRangeException(nameof(room))
    };

    internal static int Room(int code) => code switch
    {
        >= First and < Divider => code - First + 1,
        >= Divider and < PantryOnly => code - Divider,
        PantryOnly or PantryWithScreen => Pantry,
        _ => throw new System.ArgumentOutOfRangeException(nameof(code))
    };

    // 复核房主当前的两行选择。随机不含传菜间，提议后改回随机也不能沿用这张图。
    internal static bool Selected(int expansion, int screen, int code, int seed)
    {
        if (!Restaurant(code) || seed is < 0 or >= 999984)
            return false;
        int room = Room(code);
        bool match = expansion switch
        {
            0 => room == 0,
            1 => room is >= 1 and <= RandomRooms,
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

    // 电视、电视柜和号码纸的原版位置在初始化与进阶首帧之间可能改变。
    // 仅过滤副本，原件和同名子物件由原本的控制器管理。
    internal static bool Variable(string name, string parent) =>
        parent == null && name is ("table_small" or "Tv (1)" or "PlayTapeInteractable" or "PlugWithCord (1)" or
            "Outlet (2)" or "postit (1)") ||
        parent == "ActiveForHolidays" && name == "gift2 (7)";
}
