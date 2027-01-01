using System;
using System.Collections.Generic;
using System.Linq;
#if RATLAB_PRACTICE
using HarmonyLib;
#endif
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

    private static Pose _bellHome;
#if RATLAB_PRACTICE
    private static Pose _sinkHome;
    private static Vector3 _waterHome;
    private static GameObject _furniture;
    private static int _bellCell, _valveCell;
#endif
    private static readonly Visibility Layout = new();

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

#if RATLAB_PRACTICE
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
#endif

    private static bool Ready(NetworkBehaviour item) =>
        item && item.IsSpawned && item.NetworkManager == NetworkManager.Singleton;

#if RATLAB_PRACTICE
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
#endif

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
#if RATLAB_PRACTICE
        if (Sink)
            moved.UnionWith(Sink.GetComponentsInChildren<Renderer>(true));
#endif
        Reveal(moved);
    }

    internal static void Reveal(HashSet<Renderer> moved) => Layout.Reveal(moved);

    // 原版各房间的范围。墙轴各内收 1 cm，避开相邻房间。
    private static readonly Bounds Kitchen = Area(-6, 2, -13, 3), Hall = Area(-6, 16, 3, 9),
        Bar = Area(2, 16, -11, 3), Office = Area(-14, -6, -7, 3),
        Storage = Area(-6, 2, -23, -13), Washroom = Area(6, 12, -19, -11);

    private static Bounds Area(float west, float east, float south, float north) =>
        new(new((west + east) / 2, 2.2f, (south + north) / 2), new(east - west - .02f, 4.4f, north - south - .02f));

    // 旧烘焙表仍按拆掉的墙和管道遮挡。选定主题、移完家具后只补一次，退图统一由 Plan.Restore 交还。
    internal static void RevealOpenings(NativeReorder.Plan plan, HashSet<Renderer> hidden = null)
    {
        // 列出从新门洞望得见的房间。开放厨房的两道拱门把厨房、前厅和吧台连成一间，西门开着时还能望进办公室。
        var rooms = NativeReorder.WithDispatch ? new[] { Kitchen } :
            NativeReorder.WithOpenKitchen ? new[] { Storage, Washroom, Office, Hall, Kitchen, Bar } :
            new[] { Storage, Washroom, Office, Hall };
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
                        if (!rooms.Any(room => room.Intersects(bounds)))
                            continue;
                    }
                    // 已摘除的移位件不能重复记录，待拆墙门只摘除、不显示。
                    if (Layout.Detach(group, mesh) && !remove)
                        visible.Add(mesh);
                }
        Layout.Show(visible);
    }

    // 家具和门洞随布局还原。原版窗帘在切回原图后仍需要显示，两者分别归还自己摘下的网格。
    internal sealed class Visibility
    {
        private readonly List<(Renderer Mesh, bool Hidden, bool Occlusion)> _shown = new();
        private readonly List<(PerfectCullingBakeGroup Group, Renderer Mesh)> _detached = new();

        internal void Reveal(HashSet<Renderer> meshes)
        {
            foreach (var area in Object.FindObjectsByType<PerfectCullingBakingBehaviour>(FindObjectsSortMode.None))
                foreach (var group in area.bakeGroups)
                    foreach (var mesh in group.renderers)
                        if (mesh && meshes.Contains(mesh))
                            Detach(group, mesh);
            Show(meshes);
        }

        internal bool Detach(PerfectCullingBakeGroup group, Renderer mesh)
        {
            // 初始化可能早于原版 Start。Init 只填一次运行时列表。
            group.Init();
            if (!group.PopRuntimeRenderer(mesh))
                return false;
            _detached.Add((group, mesh));
            return true;
        }

        internal void Show(HashSet<Renderer> meshes)
        {
            foreach (var mesh in meshes)
            {
                _shown.Add((mesh, mesh.forceRenderingOff, mesh.allowOcclusionWhenDynamic));
                RoomFurnishings.Show(mesh);
            }
        }

        internal void Restore()
        {
            foreach (var (group, mesh) in _detached)
                if (mesh)
                    group.PushRuntimeRenderer(mesh);
            _detached.Clear();
            foreach (var (mesh, hidden, occlusion) in _shown)
                if (mesh)
                {
                    mesh.forceRenderingOff = hidden;
                    mesh.allowOcclusionWhenDynamic = occlusion;
                }
            _shown.Clear();
        }
    }

    public static void Restore()
    {
#if RATLAB_PRACTICE
        if (_furniture)
        {
            _furniture.SetActive(false);
            Object.Destroy(_furniture);
        }
        _furniture = null;
#endif
        if (Bell)
            Bell.transform.SetPositionAndRotation(_bellHome.position, _bellHome.rotation);
#if RATLAB_PRACTICE
        if (Sink)
        {
            Sink.transform.SetPositionAndRotation(_sinkHome.position, _sinkHome.rotation);
            SetWater(_waterHome);
        }
#endif
        Layout.Restore();
        if (Bell || Sink)
            Physics.SyncTransforms();
        UpdateBellAlert();
        Bell = null;
#if RATLAB_PRACTICE
        Sink = null;
        Tap = null;
#endif
    }
}
