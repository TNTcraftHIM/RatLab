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

    public const int Slots = 3;
    public static int Spot { get; private set; }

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
    internal static void BuildPassage(int room) => Assemble(room, -1, true);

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

    private static void Assemble(int room, int slot, bool passage)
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
            NativeRoomComposer.BuildAnnex(_root.transform, new Bounds(center, new Vector3(8, 5.2f, 10)),
                office ? new Vector3(-9, 0, 3) : new Vector3(-1, 0, -13), NativeDoorways.Office,
                office ? new Vector3(-6, 0, -6) : new Vector3(2, 0, -22), passage ? room : 0);
            if (room == ShortcutRoute.Pantry)
                NativePantry.Build(_root.transform);
            _root.SetActive(true);
            NativeDoorways.Open(room == ShortcutRoute.Pantry);
            if (!passage)
                RoomStations.PlaceBell(BellPoint(office ? 1 : 0, slot));
        }
        catch
        {
            Clear();
            throw;
        }
    }

    public static void Clear()
    {
        if (_root is null)
            return;
        // 断开时场景可能已经卸载，Unity 对象等于 null，仍要释放两端通道的缓存。
        var root = _root;
        bool ownBell = Spot != -1;
        _root = null;
        Spot = 0;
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

    // 旧声音网格只认识原来的通风管。新增房间的声音改查实际隔墙，其他房间继续走原烘焙。
    private static bool Inside(Vector3 p) => p.x is > -14 and < -6 && p.z is < -7 and > -17 && p.y is >= 0 and <= 4.4f;

    [HarmonyPrefix, HarmonyPatch(typeof(SoundOcclusionManager), "GetOcclusionForPoint", typeof(Vector3), typeof(Vector3))]
    private static bool Sound(Vector3 listenerPosition, Vector3 soundPosition,
        ref SoundOcclusionManager.OcclusionResult __result) =>
        Evaluate(listenerPosition, soundPosition, ref __result);

    [HarmonyPrefix, HarmonyPatch(typeof(SoundOcclusionManager), "GetOcclusionForPoint", typeof(Vector3))]
    private static bool CameraSound(Vector3 soundPosition, ref SoundOcclusionManager.OcclusionResult __result) =>
        !_root || !GameCamera.instance || Evaluate(GameCamera.instance.transform.position, soundPosition, ref __result);

    private static bool Evaluate(Vector3 ear, Vector3 source, ref SoundOcclusionManager.OcclusionResult result)
    {
        if (!_root || !(Inside(ear) || Inside(source)))
            return true;
        bool wall = Physics.Linecast(ear, source, out var hit, 1, QueryTriggerInteraction.Ignore) &&
            (hit.point - source).sqrMagnitude > .04f;
        result = new SoundOcclusionManager.OcclusionResult { Occlusion = wall ? 1f : 0f };
        return false;
    }
}
