using System;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>用原图西侧空地连接办公室与储藏室。传菜间另有通向厨房的鼠洞，原后厨路线保持开放。</summary>
[HarmonyPatch]
internal static class NativeAnnex
{
    private static GameObject _root;
    private static Transform _supply;
    private static Vector3 _supplyHome;
    private static NativeFloorPlan _map;
    private static Transform _storage;
    private static (GameGoal Goal, Transform Root) _oven;

    public const int Slots = 3;
    public static int Spot { get; private set; }
    internal static int Room { get; private set; }
    internal static event Action AnnexReady;

    private static bool Storage(int room) => room is 1 or 3 or 4 or ShortcutRoute.Pantry;
    internal static string OvenRoomName(int room) => Storage(room) ? AnnexNames.Added(room) : null;
    internal static string AnnexOvenRoomName => OvenRoomName(Room);

    internal static bool MoveAnnexOven(GameGoal goal, Action<Transform, Vector3, Quaternion> move)
    {
        if (!_storage || move == null)
            return false;
        var oven = NativeOvenMove.Place(_storage, move);
        if (!oven)
            return false;
        _oven = (goal, oven);
        return true;
    }

    // 同一局也可能撤回任务摆位。任务书按真机当前位置取名，不把原库的其他目标改到扩建房。
    internal static bool IsAnnexOven(GameGoal goal) =>
        goal == _oven.Goal && _oven.Root && Inside(_oven.Root.position);

    // 两台炉子的任务仍使用原版地点枚举。仅剩库房炉时，以实际搬到的房间标注这一行。
    internal static string AnnexLocation(GameGoal goal, Location room) =>
        room == Location.StorageRoom && IsAnnexOven(goal)
            ? AnnexOvenRoomName : AnnexNames.Resolve(Room, room);

    // 原生铃的落点与巡览朝向在同一行。每个插槽都要从地面实际跳上去，再用原版按键按响。
    private static readonly (Vector3 Point, Vector3 Facing)[,] Seats =
    {
        {
            (new Vector3(-9.775f, .384f, -14.70f), Vector3.left),
            (new Vector3(-6.695f, .384f, -12.08f), Vector3.right),
            (new Vector3(-13.28f, .384f, -13.62f), Vector3.left)
        },
        {
            (new Vector3(-11.855f, .452f, -9.67f), Vector3.left),
            (new Vector3(-10.855f, .842f, -16.595f), Vector3.back),
            (new Vector3(-7.17f, 1.10f, -10.275f), Vector3.right)
        }
    };

    public static Vector3 BellPoint(int room, int slot) => Seats[room, slot].Point;
    public static Vector3 Approach(int room, int slot) => Seats[room, slot].Facing;

    public static void Build(bool office, int slot = 0) => Assemble(office ? 2 : 1, slot, false);

    internal static void BuildPassage(bool office) => BuildPassage(office ? 2 : 1);

    // 接收房型编号。纯通道只改通路，不占用原生铃。
    internal static void BuildPassage(int room, Action<NativeFloorPlan> dining = null) =>
        Assemble(room, -1, true, dining);

    // 原生 Any 点在封口的箱堆上，原版 InitializeWorld 会先抽枪、子弹等物品。
    // 只在纯通道局、抽取之前保留这一个名额，落到仓库内部的实心地板上。
    internal static void ReserveSupply()
    {
        if (_supply)
            return;
        var home = new Vector3(-5.34f, 1.074f, -15.34f);
        foreach (var item in Object.FindObjectsByType<ItemSpawn>(FindObjectsSortMode.None))
        {
            if (item.transform.parent || item.name != "ItemSpawn (15)" ||
                item.MySpawnType != ItemSpawnType.Any || (item.transform.position - home).sqrMagnitude > .0001f)
                continue;
            _supply = item.transform;
            _supplyHome = _supply.position;
            _supply.position = new Vector3(-.65f, .30f, -18.95f);
            return;
        }
        throw new System.InvalidOperationException("Missing storage supply point.");
    }

    internal static void RestoreSupply()
    {
        if (_supply)
            _supply.position = _supplyHome;
        _supply = null;
    }

    // 两种重排共用扩建的外壳、门套和声音回收。都保留原房名称、炉位与服务铃。
    internal static void BuildReorderedRoom(NativeReorder.Plan plan)
    {
        Clear();
        Spot = -1;
        bool east = NativeReorder.WithEastLoop;
        _root = new GameObject(east ? NativeEastLoop.RootName : NativeDispatch.RootName);
        _root.SetActive(false);
        try
        {
            NativeRoomComposer.ReorderedShell(_root.transform, east);
            if (east)
                NativeDoorways.OpenEast(plan, _root.transform);
            _root.SetActive(true);
            if (east)
                NativeEastMap.Signs(_root.transform);
            else
            {
                NativeDoorways.Open(pantry: false);
                AnnexSigns.Place(_root.transform, Room);
            }
            // 旧墙、管道与格栅已经隐藏。只接管新门洞能望见的原场景网格。
            RoomStations.RevealOpenings(plan);
        }
        catch
        {
            Clear();
            throw;
        }
    }

    private static void Assemble(int room, int slot, bool passage, Action<NativeFloorPlan> dining = null)
    {
        if (room is < 1 or > ShortcutRoute.Rooms || room > 2 && !passage)
            throw new System.ArgumentOutOfRangeException(nameof(room));
        bool office = room is 2 or 5;
        Clear();
        Spot = slot;
        _root = new GameObject("RatLab · Annex");
        _root.SetActive(false);
        try
        {
            var center = office ? new Vector3(-10, 2.4f, -2) : new Vector3(-2, 2.4f, -18);
            var source = new Bounds(center, new Vector3(8, 5.2f, 10));
            var group = NativeRoomComposer.BuildAnnex(_root.transform, source,
                office ? new Vector3(-9, 0, 3) : new Vector3(-1, 0, -13), NativeDoorways.Office,
                office ? new Vector3(-6, 0, -6) : new Vector3(2, 0, -22), passage ? room : 0);
            if (room == ShortcutRoute.Pantry)
                NativePantry.Build(_root.transform);
            _root.SetActive(true);
            NativeDoorways.Open(room == ShortcutRoute.Pantry);
            if (!passage)
                RoomStations.PlaceBell(BellPoint(office ? 1 : 0, slot));
            else
            {
                Room = room;
                AnnexSigns.Place(_root.transform, room);
                var origin = group.transform.Find("RatLab · Structure");
                _map = NativeFloorPlan.Draw(plan =>
                {
                    dining?.Invoke(plan);
                    Draw(plan, new Bounds(origin.TransformPoint(source.center), source.size), room, office);
                });
                // 房主在 InitializeWorld 抽签。等 InitLevel 搭好承重箱后再交给任务模块搬原件。
                if (Storage(room))
                {
                    _storage = origin;
                    AnnexReady?.Invoke();
                }
            }
        }
        catch
        {
            Clear();
            throw;
        }
    }

    internal static void DrawOutline(NativeFloorPlan plan, Bounds room)
    {
        // 两处房门沿用原生门框的 1.20 米净宽。底图为手绘线，沿墙厚方向多裁一段以免门内留下旧笔迹。
        plan.Cut(NativeDoorways.Office, 1.20f, 1.30f);
        plan.Cut(NativeDoorways.Store, 1.30f, 1.20f);
        var corner = room.min;
        plan.Line(corner, corner + Vector3.forward * room.size.z);
        plan.Line(corner, corner + Vector3.right * (room.size.x + .35f));
        // 图例本来就在通风管上。原图西南角空白，向南移八米仍能完整落在原相机内。
        plan.Move(plan.Map.Find("Legend"), Vector3.back * 8);
    }

    private static void Draw(NativeFloorPlan plan, Bounds room, int number, bool office)
    {
        DrawOutline(plan, room);
        if (number == ShortcutRoute.Pantry)
        {
            var arch = _root.transform.Find("RatLab · Pantry hatch/RatLab · Cube.240");
            float gap = NativeFloorPlan.HoleWidth(arch);
            plan.Cut(arch.position, 1.30f, gap);
            plan.RatHole(arch.position, Vector3.forward, gap);
        }

        // 库房标签让开本局和后续移笼可能使用的笼位，也避开东南地板下的鼠窝。
        var storage = plan.Map.Find("Text (TMP) (2)");
        plan.Move(storage, new Vector3(-2.9f, storage.position.y, -19.75f) - storage.position);
        var original = office ? plan.Map.Find("Text (TMP)") : storage;
        plan.Hide(original);
        plan.Label(original.position, () => AnnexNames.Original(number), office ? 6.6f : 4.9f, 1.55f);
        plan.Label(room.center, () => AnnexNames.Added(number), 6.6f, 1.7f);
    }

    public static void Clear()
    {
        if (_root is null)
            return;
        // 断开时场景可能已经卸载，Unity 对象等于 null，仍要释放两端通道的缓存。
        var root = _root;
        bool ownBell = Spot != -1;
        bool storage = _storage is not null;
        _root = null;
        _storage = null;
        _oven = default;
        Spot = 0;
        Room = 0;
        try
        {
            if (storage)
                SwapSlots.RestoreTasks();
        }
        finally
        {
            ClearRoom(root, ownBell);
        }
    }

    private static void ClearRoom(GameObject root, bool ownBell)
    {
        _map?.Clear();
        _map = null;
        if (root)
        {
            root.SetActive(false);
            Object.Destroy(root);
        }
        try
        {
            NativeDoorways.Restore();
        }
        finally
        {
            if (ownBell)
                RoomStations.Restore();
        }
    }

    private static bool SoundActive => _root || NativeOpenKitchen.Active;

    // 旧声音网格只认识原来的通风管。新增房间的声音改查实际隔墙，其他房间继续走原烘焙。
    private static bool Inside(Vector3 p)
    {
        if (NativeReorder.WithEastLoop || NativeReorder.WithOpenKitchen || NativeOpenKitchen.Active)
            return NativeEastLoop.Area.Contains(p) && p.y is >= 0 and <= 4.4f;
        if (!_root)
            return false;
        if (NativeReorder.WithDispatch && p.x <= NativeDispatch.Area.min.x)
            return false;
        return p.x is > -14 and < -6 && p.z is < -7 and > -17 && p.y is >= 0 and <= 4.4f;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(SoundOcclusionManager), "GetOcclusionForPoint", typeof(Vector3), typeof(Vector3))]
    private static bool Sound(Vector3 listenerPosition, Vector3 soundPosition,
        ref SoundOcclusionManager.OcclusionResult __result) =>
        Evaluate(listenerPosition, soundPosition, ref __result);

    [HarmonyPrefix, HarmonyPatch(typeof(SoundOcclusionManager), "GetOcclusionForPoint", typeof(Vector3))]
    private static bool CameraSound(Vector3 soundPosition, ref SoundOcclusionManager.OcclusionResult __result) =>
        !SoundActive || !GameCamera.instance || Evaluate(GameCamera.instance.transform.position, soundPosition, ref __result);

    private static bool Evaluate(Vector3 ear, Vector3 source, ref SoundOcclusionManager.OcclusionResult result)
    {
        if (!SoundActive || !(Inside(ear) || Inside(source)))
            return true;
        bool wall = Physics.Linecast(ear, source, out var hit, 1, QueryTriggerInteraction.Ignore) &&
            (hit.point - source).sqrMagnitude > .04f;
        result = new SoundOcclusionManager.OcclusionResult { Occlusion = wall ? 1f : 0f };
        return false;
    }
}
