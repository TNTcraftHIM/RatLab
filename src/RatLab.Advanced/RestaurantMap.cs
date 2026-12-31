using UnityEngine;
#if RATLAB_PRACTICE
using RatLab.Rooms;
#else
using BepInEx.Bootstrap;
using RatLab.API;
#endif

namespace RatLab.Advanced;

/// <summary>任务换场在整屋搬迁之后执行。每端从实际生效的房型读取基准，不读取本机大厅设置。</summary>
internal static class RestaurantMap
{
#if RATLAB_PRACTICE
    internal static string RoomName(Location location, bool oven = false) =>
        oven && Seating.AnnexOven(Restaurant.Layout) ? NativeAnnex.AnnexOvenRoomName :
        AnnexNames.Resolve(NativeAnnex.Room, location);
    internal static bool SupportsAnnexOven => NativeAnnex.AnnexOvenRoomName != null;
    internal static bool MoveAnnexOven(System.Action<Transform, Vector3, Quaternion> move) =>
        NativeAnnex.MoveAnnexOven(ServiceTask.Ovens, move);
    private static int Layout => NativeReorder.Layout;
#else
    private const string RoomsId = "ratlab.rooms";
    private static IRestaurantLayout _bound;
    internal static IRestaurantLayout Current
    {
        get
        {
            // 一次只用一家。多个插件同时接管时优先随包地图，其余按 GUID 序选择。
            string selected = null;
            IRestaurantLayout result = null;
            foreach (var pair in Chainloader.PluginInfos)
            {
                var plugin = pair.Value?.Instance;
                if (!plugin || !plugin.isActiveAndEnabled || plugin is not IRestaurantLayout map || !map.Active)
                    continue;
                if (pair.Key == RoomsId)
                    return map;
                if (selected == null || string.CompareOrdinal(pair.Key, selected) < 0)
                {
                    selected = pair.Key;
                    result = map;
                }
            }
            return result;
        }
    }

    // 扩建可以单开，任务摆位和整厅重排均为零时也要按本局地图区分原房。
    internal static string RoomName(Location location, bool oven = false)
    {
        var map = Current;
        return oven && Seating.AnnexOven(Restaurant.Layout) ? map?.AnnexOvenRoomName : map?.RoomName(location);
    }

    internal static bool SupportsAnnexOven => Current?.AnnexOvenRoomName != null;
    internal static bool MoveAnnexOven(System.Action<Transform, Vector3, Quaternion> move) =>
        Current?.MoveAnnexOven(ServiceTask.Ovens, move) == true;
    private static int Layout => Current?.ReorderLayout ?? 0;
#endif

    // 练习和联机使用同一套落点约束。布局号来自实际建成的餐厅。
    private static bool BackRoomsSwapped => Layout is 1 or 3 or 4 or 9;
    internal static bool LongTableMoved => Layout is 2 or 3 or 4 or 5;
    internal static bool IslandMoved => Layout is 13 or 16;
    internal static bool EastRamp => Layout is 15 or 16;
    // 没有加点位限制的布局：8、11、12、17、21、22、23。新布局先按 docs/slot-review.md 走一遍，再写进上面的条件或这一行。

    internal static string AlternateStation(GameGoal goal, Location room, out Vector3 point)
    {
#if RATLAB_PRACTICE
        return NativeDispatch.AlternateStation(goal, room, out point);
#else
        point = default;
        return Current?.AlternateStation(goal, room, out point);
#endif
    }

    private static bool _back;
    private static Vector3 _cabinet;
    // null 尚未绑定，false 只等还原，true 同时等扩建炉位。重复帧不重复订阅。
    private static bool? _waitingForOven;
    internal static bool WaitingForOven => _waitingForOven == true;

    internal static bool Prepare(bool tables)
    {
        _back = BackRoomsSwapped;
        if (!_back || !tables)
            return true;
        // 矮柜为了让开新门另有一段平移。按柜体原点换算，不从可能已被搬走的戒指读坐标。
        var cabinet = GameObject.Find("/kast_laag");
        if (!cabinet)
            return false;
        _cabinet = cabinet.transform.position - TurnPoint(new Vector3(-10.947f, .42f, -6.577f));
        return true;
    }

    internal static void Bind(bool waitForOven)
    {
#if RATLAB_PRACTICE
        if (_waitingForOven == waitForOven)
            return;
        if (!_waitingForOven.HasValue)
        {
            if (Layout == 0 && NativeAnnex.Room == 0 && !waitForOven)
                return;
            SwapSlots.Restoring += Restore;
        }
        if (waitForOven)
            NativeAnnex.AnnexReady += PlaceOven;
        else if (WaitingForOven)
            NativeAnnex.AnnexReady -= PlaceOven;
#else
        var map = Current;
        if (_bound != null && !ReferenceEquals(map, _bound))
            Clear();
        if (map == null || _waitingForOven == waitForOven)
            return;
        if (_bound == null)
        {
            _bound = map;
            _bound.Restoring += Restore;
        }
        if (waitForOven)
            _bound.AnnexReady += PlaceOven;
        else if (WaitingForOven)
            _bound.AnnexReady -= PlaceOven;
#endif
        _waitingForOven = waitForOven;
    }

    private static void PlaceOven()
    {
#if !RATLAB_PRACTICE
        if (_bound == null || !ReferenceEquals(_bound, Current))
            return;
#endif
        Restaurant.Apply(Seating.SetOven(Restaurant.Layout, true));
    }
    private static void Restore() => Restaurant.Apply(0);

    internal static void Clear()
    {
#if RATLAB_PRACTICE
        SwapSlots.Restoring -= Restore;
        if (WaitingForOven)
            NativeAnnex.AnnexReady -= PlaceOven;
#else
        if (_bound != null)
        {
            _bound.Restoring -= Restore;
            if (WaitingForOven)
                _bound.AnnexReady -= PlaceOven;
        }
        _bound = null;
#endif
        _waitingForOven = null;
        _back = false;
        _cabinet = Vector3.zero;
    }

    private static Vector3 TurnPoint(Vector3 point) => new(-12 - point.x, point.y, -20 - point.z);

    private static bool Turned(int site) => _back &&
        Restaurant.Room(site) is Location.BackOffice or Location.StorageRoom;

    internal static Vector3 Point(int site, Vector3 point)
    {
        if (!Turned(site))
            return point;
        var offset = site switch
        {
            9 or 23 or 34 => _cabinet,
            35 => new Vector3(.20f, 0, -.90f), // 保险箱让开新仓库北侧的地板洞。
            _ => Vector3.zero
        };
        return TurnPoint(point) + offset;
    }

    internal static Quaternion Turn(int site) =>
        Turned(site) ? new Quaternion(0, 1, 0, 0) : Quaternion.identity;
}
