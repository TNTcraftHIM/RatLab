namespace RatLab.Rooms;

// 房主菜单的 1～5 对应线上 4～8。旧的 1、2 会搬动服务铃，联机不再接受。
internal static class ShortcutRoute
{
    internal const int Rooms = 5;
    private const int First = 4;
    internal static bool Passage(int code) => code >= First && code < First + Rooms;
    internal static byte Encode(int room) => room is >= 1 and <= Rooms
        ? (byte)(First + room - 1) : throw new System.ArgumentOutOfRangeException(nameof(room));
    internal static int Room(int code) => Passage(code)
        ? code - First + 1 : throw new System.ArgumentOutOfRangeException(nameof(code));

    internal static bool Selected(int choice, int code) =>
        Passage(code) && (choice == 0 || choice == Room(code));

    // 拼房 0 和重组 3 仍限四人。扩建只改变地形，双方按种子最低位确认原生季节组。
    internal static bool Known(int code) => code is 0 or 3 || Passage(code);
    internal static bool Supports(int code, int players) =>
        Known(code) && players >= 2 && players <= (Passage(code) ? 16 : 4);
    internal static int Seed(int candidate, bool holidays) => (candidate & ~1) | (holidays ? 1 : 0);
    internal static bool Fits(int seed, bool regular, bool holidays) =>
        seed is >= 0 and < 999984 && regular != holidays && ((seed & 1) == 0 ? regular : holidays);

    // 电视、电视柜和号码纸的原版位置在初始化与进阶首帧之间可能改变。
    // 仅过滤副本，原件和同名子物件由原本的控制器管理。
    internal static bool Variable(string name, string parent) =>
        parent == null && name is ("table_small" or "Tv (1)" or "PlayTapeInteractable" or "PlugWithCord (1)" or
            "Outlet (2)" or "postit (1)") ||
        parent == "ActiveForHolidays" && name == "gift2 (7)";
}
