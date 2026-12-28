namespace RatLab.Rooms;

// 普通捷径沿用 1、2。纯通道保留进阶任务所有权，客机从本局提议识别，不能读取自己的房规代替房主。
internal static class ShortcutRoute
{
    internal const byte Stockroom = 4, Office = 5;
    internal static bool Passage(int code) => code is Stockroom or Office;
    internal static bool IsShortcut(int code) => code is 1 or 2 || Passage(code);
    internal static bool IsOffice(int code) => code is 2 or Office;
    internal static byte Encode(int room, bool advanced) => (room, advanced) switch
    {
        (1, false) => 1,
        (2, false) => 2,
        (1, true) => Stockroom,
        (2, true) => Office,
        _ => throw new System.ArgumentOutOfRangeException(nameof(room))
    };

    internal static bool Selected(int choice, bool advanced, int code) =>
        IsShortcut(code) && Passage(code) == advanced &&
        (choice == 0 || choice == (IsOffice(code) ? 2 : 1));

    // 两类房间的原生季节组必须一致。纯通道不用原来的铃位余数，用最低位确认主题。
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
