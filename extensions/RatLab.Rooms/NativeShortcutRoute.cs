namespace RatLab.Rooms;

// 原餐厅的 4～8 是五种扩建。9 只放桌间隔断，10～14 同时扩建。旧的移铃码 1、2 不再接受。
internal static class ShortcutRoute
{
    internal const int Rooms = 5;
    private const int First = 4, Divider = First + Rooms;
    internal static bool Restaurant(int code) => code is >= First and <= Divider + Rooms;
    internal static bool HasScreen(int code) => code is >= Divider and <= Divider + Rooms;
    internal static bool Passage(int code) => Restaurant(code) && code != Divider;

    internal static byte Encode(int room, bool screen = false) =>
        room is >= 0 and <= Rooms && (room != 0 || screen)
            ? (byte)((screen ? Divider : First - 1) + room)
            : throw new System.ArgumentOutOfRangeException(nameof(room));

    internal static int Room(int code) => Restaurant(code)
        ? code - (HasScreen(code) ? Divider : First - 1) : throw new System.ArgumentOutOfRangeException(nameof(code));

    // 复核房主当前的两行选择。扩建行依次为关闭、随机、房型 1～5，隔断行依次为关、随机、西、东。
    internal static bool Selected(int expansion, int screen, int code, int seed)
    {
        if (!Restaurant(code) || seed is < 0 or >= 999984)
            return false;
        int room = Room(code);
        bool match = expansion switch
        {
            0 => room == 0,
            1 => room != 0,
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
