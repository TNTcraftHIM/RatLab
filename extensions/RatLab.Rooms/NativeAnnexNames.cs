using RatLab.API;

namespace RatLab.Rooms;

// 地图、门牌和任务书按本局已建好的单间认名。旋转改变走法，房名不变。
internal static class AnnexNames
{
#if RATLAB_PRACTICE
    internal static readonly TextTable Words = new(typeof(AnnexNames), "rooms");
#else
    internal static TextTable Words => RoomsPlugin.Words;
#endif

    private static bool Office(int room) => room is 2 or 5;

    internal static string Original(int room) => room is >= 1 and <= ShortcutRoute.Rooms
        ? Words[Office(room) ? "rooms.main-office" : "rooms.main-storage"]
        : null;

    internal static string Added(int room) => room switch
    {
        1 or 4 => Words["rooms.store"],
        2 or 5 => Words["rooms.office"],
        3 => Words["rooms.sorting"],
        ShortcutRoute.Pantry => Words["rooms.pantry"],
        _ => null
    };

    internal static string Resolve(int room, Location location) =>
        location == (Office(room) ? Location.BackOffice : Location.StorageRoom) ? Original(room) : null;
}
