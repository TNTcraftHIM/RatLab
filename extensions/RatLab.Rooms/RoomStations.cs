using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Koenigz.PerfectCulling;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>各端搬动同一对原版机关。按铃、开关水龙头和溢水计分仍走原版网络对象。</summary>
internal static class RoomStations
{
    public static BellInteractable Bell { get; private set; }
    public static SinkOverflow Sink { get; private set; }
    public static Interactable Tap { get; private set; }

    private static Pose _bellHome, _sinkHome;
    private static Vector3 _waterHome;
    private static GameObject _furniture;
    private static int _bellCell, _valveCell;
    private static readonly List<(Renderer Mesh, bool Hidden, bool Occlusion)> Visibility = new();
    private static readonly List<(PerfectCullingBakeGroup Group, Renderer Mesh)> Detached = new();

    public static void PlaceBell(Vector3 position)
    {
        Restore();
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        if (!Ready(bell))
            throw new InvalidOperationException("Service bell is missing.");
        Bell = bell;
        _bellHome = new Pose(bell.transform.position, bell.transform.rotation);
        bell.transform.position = position;
        Reveal();
        Physics.SyncTransforms();
        UpdateBellAlert();
    }

    public static void Place(RoomPlan plan)
    {
        if (plan == null)
            throw new ArgumentNullException(nameof(plan));
        if (_furniture && Ready(Bell) && Ready(Sink) && Ready(Tap) && _bellCell == plan.Bell && _valveCell == plan.Valve)
            return;
        Restore();
        var bell = Object.FindObjectsByType<BellInteractable>(FindObjectsSortMode.None).SingleOrDefault();
        var sink = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None)
            .SingleOrDefault(s => s.GameGoal == GameGoal.OverflowSinkKitchen);
        var tap = sink ? sink.GetComponentInChildren<OpenFaucetInteractable>() : null;
        if (!Ready(bell) || !Ready(sink) || !Ready(tap) ||
            !Attached(bell.BellTop, bell) || !Attached(bell.AlertTransform, bell) ||
            !Attached(sink.WaterPlane, sink) || !Attached(sink.WaterPlaneTarget, sink) ||
            !Attached(sink.Water, sink) || !Attached(sink.WaterTapRunningSound, sink) ||
            !Attached(tap.FaucetTransform, sink))
            throw new InvalidOperationException("The original service bell or kitchen sink is not ready.");

        _waterHome = WaterStart(sink);
        _bellHome = new Pose(bell.transform.position, bell.transform.rotation);
        _sinkHome = new Pose(sink.transform.position, sink.transform.rotation);
        try
        {
            var counter = RoomProps.Cell(plan.Bell);
            var wash = RoomProps.Cell(plan.Valve);
            _furniture = new GameObject("RatLab · Station furniture");
            _furniture.SetActive(false);
            var models = new RoomFurnishings(_furniture.transform);
            // 小几在北墙。南墙从左往右为矮凳、备餐台和水槽，两次起跳后能沿台面走到旋钮。
            // 这三件场景家具沿模型的局部 Z 轴增高。备餐台的局部 X 为进深，Y 为宽度。
            models.Put("table_small", counter + new Vector3(0, .492f, 1.025f), new Vector3(.84f, .84f, 1));
            models.Put("kruk_round", wash + new Vector3(-1.28f, .635f, -1.12f), new Vector3(.9f, .9f, .6f));
            models.Put("preptable (2)", wash + new Vector3(-.49f, 1.372f, -1.18f), new Vector3(.575f, .33f, 1.225f));

            Bell = bell;
            Sink = sink;
            Tap = tap;
            _bellCell = plan.Bell;
            _valveCell = plan.Valve;
            bell.transform.position = counter + new Vector3(0, .511f, 1.025f);
            var turn = Quaternion.Euler(0, -90, 0);
            sink.transform.SetPositionAndRotation(wash + new Vector3(.47f, .2332f, -1.405f), turn * _sinkHome.rotation);
            SetWater(sink.transform.position + turn * (_waterHome - _sinkHome.position));
            Reveal();
            _furniture.SetActive(true);
            Physics.SyncTransforms();
            UpdateBellAlert();
        }
        catch
        {
            Restore();
            throw;
        }
    }

    private static bool Ready(NetworkBehaviour item) =>
        item && item.IsSpawned && item.NetworkManager == NetworkManager.Singleton;

    private static bool Attached(Component item, Component owner) =>
        item && item.transform.IsChildOf(owner.transform);

    // 原版以开局缓存的世界坐标为水位零点。按当前进度重算，不能把半满的水面当成槽底。
    private static ref Vector3 WaterStart(SinkOverflow sink) =>
        ref AccessTools.FieldRefAccess<SinkOverflow, Vector3>(sink, "waterPlaneStart");

    private static void SetWater(Vector3 start)
    {
        WaterStart(Sink) = start;
        if (Sink.WaterPlane && Sink.WaterPlaneTarget)
            Sink.WaterPlane.position = Vector3.Lerp(start, Sink.WaterPlaneTarget.position, Sink.FillAmountVar.Value);
    }

    private static void UpdateBellAlert()
    {
        if (!Bell || !Bell.AlertTransform || !GameCanvas.instance)
            return;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var alert = screen ? screen.GetAlertWithId("bell") : null;
        if (alert)
            alert.WorldPos = Bell.AlertTransform.position;
    }

    private static void Reveal()
    {
        var moved = new HashSet<Renderer>(Bell.GetComponentsInChildren<Renderer>(true));
        if (Sink)
            moved.UnionWith(Sink.GetComponentsInChildren<Renderer>(true));
        Reveal(moved);
    }

    internal static void Reveal(HashSet<Renderer> moved)
    {
        foreach (var area in Object.FindObjectsByType<PerfectCullingBakingBehaviour>(FindObjectsSortMode.None))
            foreach (var group in area.bakeGroups)
                foreach (var mesh in group.renderers)
                    if (mesh && moved.Contains(mesh))
                        Detach(group, mesh);
        Show(moved);
    }

    // 旧烘焙表把后廊当作封闭管道。选定主题、移完家具后只补一次，退图统一由 Plan.Restore 交还。
    internal static void RevealOpenings(NativeReorder.Plan plan, HashSet<Renderer> hidden = null)
    {
        // 配货间从 x=-8 向厨房看，保护门正对的一排地板、吊灯和对面三格柜台。
        // 洗杯后廊与开放厨房共用储藏室和洗手间两扇门。墙轴各内收 1 cm，避开相邻房间。
        var (first, second) = NativeReorder.WithDispatch
            ? (new Bounds(new(-2f, 2.2f, -10f), new(7.98f, 4.4f, 1.98f)),
               new Bounds(new(1f, 2.2f, -10f), new(1.98f, 4.4f, 5.98f)))
            : (new Bounds(new(-2f, 2.2f, -18f), new(7.98f, 4.4f, 9.98f)),
               new Bounds(new(9f, 2.2f, -15f), new(5.98f, 4.4f, 7.98f)));

        var visible = new HashSet<Renderer>();
        foreach (var area in Object.FindObjectsByType<PerfectCullingBakingBehaviour>(FindObjectsSortMode.None))
            foreach (var group in area.bakeGroups)
                foreach (var mesh in group.renderers)
                {
                    if (!mesh || mesh.gameObject.scene != plan.Scene)
                        continue;
                    bool remove = hidden?.Contains(mesh) == true;
                    if (!remove)
                    {
                        if (mesh is not MeshRenderer || !mesh.enabled || !mesh.gameObject.activeInHierarchy)
                            continue;
                        var bounds = mesh.bounds;
                        if (!first.Intersects(bounds) && !second.Intersects(bounds))
                            continue;
                    }
                    // Init 可早于原版 Start。已摘除的移位件不能重复记录，待拆墙门只摘除、不显示。
                    group.Init();
                    if (Detach(group, mesh) && !remove)
                        visible.Add(mesh);
                }
        Show(visible);
    }

    private static bool Detach(PerfectCullingBakeGroup group, Renderer mesh)
    {
        if (!group.PopRuntimeRenderer(mesh))
            return false;
        Detached.Add((group, mesh));
        return true;
    }

    private static void Show(HashSet<Renderer> meshes)
    {
        foreach (var mesh in meshes)
        {
            Visibility.Add((mesh, mesh.forceRenderingOff, mesh.allowOcclusionWhenDynamic));
            RoomFurnishings.Show(mesh);
        }
    }

    public static void Restore()
    {
        if (_furniture)
        {
            _furniture.SetActive(false);
            Object.Destroy(_furniture);
        }
        _furniture = null;
        if (Bell)
            Bell.transform.SetPositionAndRotation(_bellHome.position, _bellHome.rotation);
        if (Sink)
        {
            Sink.transform.SetPositionAndRotation(_sinkHome.position, _sinkHome.rotation);
            SetWater(_waterHome);
        }
        foreach (var (group, mesh) in Detached)
            if (mesh)
                group.PushRuntimeRenderer(mesh);
        Detached.Clear();
        foreach (var (mesh, hidden, occlusion) in Visibility)
            if (mesh)
            {
                mesh.forceRenderingOff = hidden;
                mesh.allowOcclusionWhenDynamic = occlusion;
            }
        Visibility.Clear();
        if (Bell || Sink)
            Physics.SyncTransforms();
        UpdateBellAlert();
        Bell = null;
        Sink = null;
        Tap = null;
    }
}
