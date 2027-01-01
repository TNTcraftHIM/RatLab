using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Koenigz.PerfectCulling;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RatLab.Rooms;

/// <summary>在原版抽签与生成角色、鼠笼、食物前迁移原餐厅的物件。各端保留同一批网络根和引用。</summary>
internal static class NativeReorder
{
    private static Plan _current;
    private static NativeFloorPlan _map;
    private static bool _placed;
    internal static bool Active => _current != null;
    internal static int Layout { get; private set; }
    // 布局 9 在同一份计划里叠加 1 的后场和 8 的四桌，长桌保持原位。
    // 原版前厅的地砖自带顶板，底面高 4.30 米（Build 27255890）。房梁再低 13 厘米。
    internal const float CeilingY = 4.30f;
    internal static bool BackRoomsSwapped => Layout is 1 or 3 or 4 or 9;
    internal static bool WithFourTables => Layout is 8 or 9;
    internal static bool LongTableMoved => Layout is 2 or 3 or 4 or 5;
    private static bool DiningMoved => LongTableMoved || WithFourTables;
    internal static bool WithPantry => Layout is 5 or 10;
    internal static readonly Quaternion HalfTurn = new(0, 1, 0, 0);
    internal static Vector3 Point(Vector3 p) => new(-12 - p.x, p.y, -20 - p.z);

    internal static bool WithDispatch => Layout == NativeDispatch.Layout;
    internal static bool WithEastLoop => Layout == NativeEastLoop.Layout;
    internal static bool WithOpenKitchen => Layout == NativeOpenKitchen.Layout || WithClosingTime;
    internal static bool WithGravityAnomaly => Layout == NativeGravityAnomaly.Layout;
    internal static bool WithClosingTime => Layout == NativeClosingTime.Layout;
    private static bool WithGravityTables => WithGravityAnomaly || WithClosingTime;
    internal static bool WithStormCycle => Layout == NativeStormCycle.Layout;
    internal static bool WithMirrorHall => Layout == NativeMirrorHall.Layout;
    internal static bool WithFloodedBistro => Layout == NativeFloodedBistro.Layout;
    internal static bool WithUnfinishedDiner => Layout == NativeUnfinishedDiner.Layout;
#if RATLAB_TRIALS
    private static bool WithLoft => Layout == NativeLoft.Layout;
#endif

    // 联机只开放带洗杯后廊的北廊组合。单北廊和西侧双廊仍只供隔离练习。
#if RATLAB_PRACTICE
    internal static bool WithNorth => Layout is 6 or 10 || WithEastLoop;
    internal static bool WithSouth => Layout == 7;
#else
    internal static bool WithNorth => WithEastLoop;
#endif

    internal static bool Supports(int layout) =>
#if RATLAB_TRIALS
        layout == NativeLoft.Layout ||
#endif
#if RATLAB_PRACTICE
        layout is 5 or 6 or 7 or 10 ||
#endif
        layout is 1 or 2 or 3 or 4 or 8 or 9 or NativeDispatch.Layout or NativeEastLoop.Layout or
            NativeOpenKitchen.Layout or NativeGravityAnomaly.Layout or NativeClosingTime.Layout or
            NativeStormCycle.Layout or NativeMirrorHall.Layout or NativeFloodedBistro.Layout or
            NativeUnfinishedDiner.Layout;

    internal static void Begin(int layout = 1)
    {
        var scene = SceneManager.GetActiveScene();
        if (!Supports(layout) || !scene.isLoaded || !GameManager.instance ||
            GameManager.instance.CurrentLevel.Id != LevelId.Restaurant ||
            GameManager.instance.CurrentLevel.SceneName != scene.name)
            throw new InvalidOperationException("A loaded restaurant and a valid layout are required.");
        if (Active)
        {
            if (_current.Scene == scene && layout == Layout)
                return;
            throw new InvalidOperationException("Another restaurant layout is already active.");
        }

        _current = new Plan(scene);
        Layout = layout;
        try
        {
            if (WithPantry)
                NativeAnnex.ReserveSupply();
            SwapSlots.Select(_current);
            if (WithNorth)
                NativeNorth.Select(_current);
#if RATLAB_PRACTICE
            if (WithSouth)
                NativeSouth.Select(_current);
#endif
            if (WithDispatch)
                NativeDispatch.Select(_current);
            if (WithEastLoop)
                NativeEastLoop.Select(_current);
            if (WithOpenKitchen)
                NativeOpenKitchen.Select(_current);
            // 打烊搬家沿用前厅原桌椅及刷物点的迁移，和厨房共用一次 Commit。
            if (WithGravityTables)
                NativeGravityAnomaly.Select(_current);
            else if (WithStormCycle)
                NativeStormCycle.Select(_current);
            else if (WithMirrorHall)
                NativeMirrorHall.Select(_current);
            else if (WithUnfinishedDiner)
                NativeUnfinishedDiner.Select(_current);
#if RATLAB_TRIALS
            else if (WithLoft)
                NativeLoft.Select(_current);
#endif
            if (DiningMoved)
                SwapDining.Select(_current);
            if (BackRoomsSwapped)
            {
                SwapContents.Select(_current);
                SwapWalls.Build(_current);
            }
            _current.Commit();
        }
        catch
        {
            Reset();
            throw;
        }
    }

    internal static void Place()
    {
        if (!Active || _current.Scene != SceneManager.GetActiveScene())
            throw new InvalidOperationException("The restaurant layout was not prepared for this scene.");
        if (_placed)
            return;
        try
        {
            Build();
        }
        catch
        {
            // 任一场景搭建失败都要收回已生效的移位、剔除和场景覆盖，再由外层处理返厅。
            Reset();
            throw;
        }
    }

    private static void Build()
    {
        // 原版此时才按主题启用节日组，并把笼子与任务引用绑定到本局。
        SwapSlots.Place();
        if (WithNorth)
            NativeNorth.Build(_current);
        if (WithDispatch || WithEastLoop)
            NativeAnnex.BuildReorderedRoom(_current);
        if (WithOpenKitchen)
            NativeOpenKitchen.Build(_current);
        if (WithClosingTime)
            NativeClosingTime.Build(_current);
        else if (WithGravityAnomaly)
            NativeGravityAnomaly.Build(_current);
        else if (WithStormCycle)
            NativeStormCycle.Build();
        else if (WithMirrorHall)
            NativeMirrorHall.Build(_current);
        else if (WithFloodedBistro)
            NativeFloodedBistro.Build(_current);
        else if (WithUnfinishedDiner)
            NativeUnfinishedDiner.Build(_current);
#if RATLAB_TRIALS
        else if (WithLoft)
            NativeLoft.Build(_current);
#endif
#if !RATLAB_PRACTICE
        if (WithEastLoop)
            NativeEastLoop.AlignOwnerSpawn(_current);
#endif
        Physics.SyncTransforms();
        if (WithPantry)
            NativeAnnex.BuildPassage(ShortcutRoute.Pantry, Draw);
        // 血月不动场地，平面图就用原版那张。
        else if (!WithStormCycle)
        {
            _map = NativeFloorPlan.Draw(Draw);
            if (_map == null && MinimapCamera.instance)
                MinimapCamera.instance.ScheduleMinimapUpdate();
        }
        _placed = true;
        Debug.Log($"[RatLab.Rooms] Native reorder {Layout} ready. Theme={GameManager.instance.LevelThemeVar.Value}.");
    }

    private static void Draw(NativeFloorPlan plan)
    {
        Transform Root(string name) => _current.Roots.Single(root => root && root.name == name).transform;

        if (WithGravityTables)
        {
            DrawSmallTables(includeThirdRound: true);
            // 高脚桌斜放，原网格的 XY 面是桌面。按实际朝向画，外接矩形会占用旁边的通道。
            var high = Root("GameObject (4)").Find("table_high (1)");
            var bounds = high.GetComponent<MeshFilter>().sharedMesh.bounds;
            plan.Furniture(high.TransformPoint(bounds.center),
                high.TransformVector(Vector3.right * bounds.extents.x),
                high.TransformVector(Vector3.up * bounds.extents.y));
        }
        if (WithOpenKitchen)
        {
            NativeOpenKitchen.Draw(plan);
            if (WithClosingTime)
                NativeClosingTime.Draw(plan);
            return;
        }
        switch (Layout)
        {
            case NativeGravityAnomaly.Layout:
                NativeGravityAnomaly.Draw(plan);
                return;
            case NativeMirrorHall.Layout:
                NativeMirrorHall.Draw(plan);
                return;
            case NativeFloodedBistro.Layout:
                NativeFloodedBistro.Draw(plan);
                return;
            case NativeUnfinishedDiner.Layout:
                NativeUnfinishedDiner.Draw(plan);
                return;
        }
        if (WithNorth)
        {
            NativeNorthMap.Draw(plan);
            if (WithEastLoop)
                NativeEastMap.Draw(plan);
            return;
        }
#if RATLAB_PRACTICE
        if (WithSouth)
        {
            NativeSouth.Draw(plan);
            return;
        }
#endif
        if (WithDispatch)
        {
            NativeDispatch.Draw(plan);
            return;
        }

        if (BackRoomsSwapped)
        {
            // 门牌和鼠窝由 SwapSlots 跟随原件。旧底图没有西管，沿移位后的管口和弯头画细线。
            var west = Root("wall_ventilation_hole (2)").Find("Plane.058/Plane.068").position;
            var south = Root("wall_ventilation_hole (3)").Find("Plane.058/Plane.068").position;
            var bend = Root("pipe_90_degrees (2)").position;
            var start = new Vector3(west.x, 0, bend.z);
            var end = new Vector3(bend.x, 0, south.z);
            plan.Line(west, start, .12f);
            plan.Line(start, bend, .12f);
            plan.Line(bend, end, .12f);
            plan.Line(end, south, .12f);
        }
        if (!DiningMoved)
            return;

        // 桌根偏在椅背，桌面才是俯视轮廓。两段宴会桌合并绘制，不采样其上的物品或任务点。
        Bounds Top(Transform parent) => parent.Find("table_rectangular (3)").GetComponent<MeshRenderer>().bounds;
        DrawSmallTables(includeThirdRound: WithFourTables);
        if (LongTableMoved)
        {
            var banquet = Root("BigTable");
            var longTable = Top(banquet.Find("ReadyTable (12)"));
            longTable.Encapsulate(Top(banquet.Find("ReadyTable (13)")));
            plan.Furniture(longTable.center, longTable.size.x, longTable.size.z);
            // 横摆后把壁炉的地名挪到桌下的空白处。
            plan.Move(plan.Map.Find("Text (TMP) (8)"), Vector3.back * 1.75f);
        }

        void DrawSmallTables(bool includeThirdRound)
        {
            var group = Top(Root("ReadyTable (6)"));
            plan.Furniture(group.center, group.size.x, group.size.z);
            Circle(Root("ReadyTable_2p (3)").Find("table_round"));
            Circle(Root("ReadyTable_2p (4)").Find("table_round"));
            if (includeThirdRound)
                Circle(Root("ReadyTable_2p (2)").Find("table_round"));
        }

        void Circle(Transform table)
        {
            var bounds = table.GetComponent<MeshFilter>().sharedMesh.bounds;
            var center = table.TransformPoint(bounds.center);
            float radius = table.TransformVector(Vector3.right * bounds.extents.x).magnitude;
            plan.Furniture(center, radius);
        }
    }

    internal static void Reset()
    {
        if (!Active)
            return;
        try
        {
            // 先收回任务增强在新房间里做的二次调整，再把房间还原到旧坐标。
            try
            {
                SwapSlots.Reset();
            }
            finally
            {
                try
                {
                    if (WithPantry || WithDispatch || WithEastLoop)
                        NativeAnnex.Clear();
                    if (WithClosingTime)
                        NativeClosingTime.Reset();
                }
                finally
                {
                    if (WithPantry)
                        NativeAnnex.RestoreSupply();
                    _current.Restore();
                }
            }
        }
        finally
        {
            bool back = BackRoomsSwapped;
            bool north = WithNorth;
            bool openKitchen = WithOpenKitchen;
            int layout = Layout;
            _current = null;
            Layout = 0;
            _placed = false;
            var map = _map;
            _map = null;
            try
            {
                if (openKitchen)
                    NativeOpenKitchen.Reset();
                if (north)
                    NativeNorth.Reset();
                switch (layout)
                {
                    case NativeGravityAnomaly.Layout:
                        NativeGravityAnomaly.Reset();
                        break;
                    case NativeStormCycle.Layout:
                        NativeStormCycle.Reset();
                        break;
                    case NativeMirrorHall.Layout:
                        NativeMirrorHall.Reset();
                        break;
                    case NativeFloodedBistro.Layout:
                        NativeFloodedBistro.Reset();
                        break;
                    case NativeUnfinishedDiner.Layout:
                        NativeUnfinishedDiner.Reset();
                        break;
#if RATLAB_TRIALS
                    case NativeLoft.Layout:
                        NativeLoft.Reset();
                        break;
#endif
                }
            }
            finally
            {
                map?.Clear();
                if (back)
                    SwapWalls.Reset();
                Physics.SyncTransforms();
            }
        }
    }

    internal sealed class Plan
    {
        private readonly Dictionary<Transform, Pose> _targets = new();
        private readonly List<(Transform Item, Pose Home)> _homes = new();
        private readonly Dictionary<RespawnIfBelowMap, Vector3> _respawns = new();
        private readonly List<(RemoveRoosterInteractable Item, Pose Initial)> _covers = new();
        private readonly List<(NewAlarmInteractable Item, Vector3 Initial)> _alarms = new();
        private readonly HashSet<Renderer> _meshes = new();
        private bool _revealed;

        internal Scene Scene { get; }
        internal IReadOnlyList<GameObject> Roots { get; }
        internal IReadOnlyList<Transform> All { get; }

        internal Plan(Scene scene)
        {
            Scene = scene;
            Roots = scene.GetRootGameObjects();
            All = Roots.SelectMany(root => root.GetComponentsInChildren<Transform>(true)).ToArray();
        }

        internal void Move(Transform item) => Move(item, Point(item.position), HalfTurn);

        // 同名的桌椅很多，连原坐标一起对，差 2.5 厘米以上就是拿错了。
        internal Transform Find(string path, float x, float z)
        {
            int split = path.IndexOf('/');
            string root = split < 0 ? path : path.Substring(0, split);
            var origin = Roots.SingleOrDefault(obj => obj && obj.name == root);
            var t = origin ? origin.transform : null;
            if (t && split >= 0)
                t = t.Find(path.Substring(split + 1));
            if (!t || Mathf.Abs(t.position.x - x) > .025f || Mathf.Abs(t.position.z - z) > .025f)
                throw new InvalidOperationException($"Missing dining furniture at ({x}, {z}) for {path}.");
            return t;
        }

        // 一桌连椅子、蜡烛和食物点整组搬到新位置，绕桌心转 turn 度。
        internal void Set(float fromX, float fromZ, float toX, float toZ, float turn, params (string Path, float X, float Z)[] pieces)
        {
            var delta = Quaternion.Euler(0f, turn, 0f);
            var offset = new Vector3(toX, 0f, toZ) - delta * new Vector3(fromX, 0f, fromZ);
            foreach (var piece in pieces)
            {
                var t = Find(piece.Path, piece.X, piece.Z);
                Move(t, offset + delta * t.position, delta);
            }
        }

        internal void Move(Transform item, Vector3 target, Quaternion delta)
        {
            if (!item || item.gameObject.scene != Scene || item.GetComponentInChildren<PlayerController>(true))
                throw new InvalidOperationException("Only original restaurant fixtures can move.");
            // 原版用 TransformVector(Vector3.one) 作 Bounds.size，半圈会得到负尺寸。
            if (item.GetComponent<CrumbSpawnArea>() || item.GetComponent<TrashSpawnArea>())
                delta = Quaternion.identity;
            var pose = new Pose(target, delta * item.rotation);
            if (_targets.TryGetValue(item, out var first) &&
                (first.position != pose.position || first.rotation != pose.rotation))
                throw new InvalidOperationException($"Conflicting restaurant moves for {item.name}.");
            _targets[item] = pose;
        }

        // 客机有时在收到布局前就拿到了权威端的物件位置，不能再转半圈。
        internal void RecordRespawn(Transform item)
        {
            _meshes.UnionWith(item.GetComponentsInChildren<Renderer>(true));
            SetRespawn(item, item.position);
        }

        private void SetRespawn(Transform item, Vector3 point)
        {
            if (!item.TryGetComponent<RespawnIfBelowMap>(out var respawn))
                return;
            ref var home = ref AccessTools.FieldRefAccess<RespawnIfBelowMap, Vector3>(respawn, "spawnPos");
            _respawns.TryAdd(respawn, home);
            home = point;
        }

        internal void Commit()
        {
            // 烛海、沉船和没画完的餐厅不经这份计划挪原件，允许保留全部原生坐标。其他布局仍需确认选中了原件。
            if (_targets.Count == 0 && (WithStormCycle || WithFloodedBistro || WithUnfinishedDiner))
                return;
            if (_targets.Count == 0)
                throw new InvalidOperationException("No restaurant fixtures were selected.");
            // 场景顺序先父后子。目标是原场景求出的绝对位置，父组已带到位的子项不重复写。
            foreach (var item in All)
            {
                if (!item || !_targets.TryGetValue(item, out var target))
                    continue;
                var home = new Pose(item.position, item.rotation);
                if (home.position == target.position && home.rotation == target.rotation)
                    continue;
                _meshes.UnionWith(item.GetComponentsInChildren<Renderer>(true));
                SetRespawn(item, target.position);
                if (Remote(item))
                    continue;

                _homes.Add((item, new Pose(item.localPosition, item.localRotation)));
                // 原生网罩和警报器使用世界空间的弹簧静止点，移动根节点后须同时更新。
                var turn = target.rotation * Quaternion.Inverse(home.rotation);
                Vector3 Point(Vector3 p) => target.position + turn * (p - home.position);
                foreach (var cover in item.GetComponentsInChildren<RemoveRoosterInteractable>(true))
                {
                    ref var start = ref AccessTools.FieldRefAccess<RemoveRoosterInteractable, Vector3>(cover, "startPos");
                    ref var angle = ref AccessTools.FieldRefAccess<RemoveRoosterInteractable, Quaternion>(cover, "startRot");
                    _covers.Add((cover, new Pose(start, angle)));
                    start = Point(start);
                    angle = turn * angle;
                }
                foreach (var alarm in item.GetComponentsInChildren<NewAlarmInteractable>(true))
                {
                    ref var start = ref AccessTools.FieldRefAccess<NewAlarmInteractable, Vector3>(alarm, "buttonStartPos");
                    _alarms.Add((alarm, start));
                    start = Point(start);
                }
                Apply(item, target, false);
            }
            // InitializeWorld 可能早于 PerfectCullingBakingBehaviour.Start。空组上 Pop 会失败，
            // Start 随后仍按旧房间遮住桌子、柜体和电脑外壳。Init 自带一次性保护。
            int groups = 0, early = 0;
            foreach (var area in UnityEngine.Object.FindObjectsByType<PerfectCullingBakingBehaviour>(FindObjectsSortMode.None))
                foreach (var group in area.bakeGroups)
                {
                    if (!Array.Exists(group.renderers, _meshes.Contains))
                        continue;
                    if (group.GetRuntimeRendererCount() == 0)
                        early++;
                    group.Init();
                    groups++;
                }
            _revealed = true;
            RoomStations.Reveal(_meshes);
            Physics.SyncTransforms();
            Debug.Log($"[RatLab.Rooms] Native reorder {Layout}: {_targets.Count} fixtures, {_meshes.Count} renderers, " +
                $"{early}/{groups} early culling groups.");
        }

        private static bool Remote(Transform target) =>
            target.TryGetComponent<NetworkTransform>(out var sync) && sync.IsSpawned && !sync.CanCommitToTransform;

        // 房主只在开局同步现有可拾取物。没有本地写权的客户端由原版 NetworkTransform 收到姿态。
        private static void Apply(Transform item, Pose pose, bool local)
        {
            // 预订牌初始挂在长桌下。房主会另抽落点，客机也可能已经同步了新位置。
            var sign = item.GetComponentInChildren<ReservedSign>(true);
            var signPose = sign ? new Pose(sign.transform.position, sign.transform.rotation) : default;
            if (local)
                item.SetLocalPositionAndRotation(pose.position, pose.rotation);
            else
                item.SetPositionAndRotation(pose.position, pose.rotation);
            if ((WithEastLoop || WithOpenKitchen) && item.TryGetComponent<SinkOverflow>(out var basin))
                NativeEastLoop.AlignWater(basin);
            if (sign)
                sign.transform.SetPositionAndRotation(signPose.position, signPose.rotation);
            if (item.TryGetComponent<Rigidbody>(out var body))
            {
                if (!body.isKinematic)
                    body.linearVelocity = body.angularVelocity = Vector3.zero;
                body.position = item.position;
                body.rotation = item.rotation;
            }
            if (item.TryGetComponent<NetworkTransform>(out var sync) && sync.isActiveAndEnabled &&
                sync.IsSpawned && sync.CanCommitToTransform && sync.NetworkManager &&
                sync.NetworkManager.IsListening && !sync.NetworkManager.ShutdownInProgress)
                sync.Teleport(item.position, item.rotation, item.localScale);
        }

        internal void Restore()
        {
            try
            {
                foreach (var (item, start) in _alarms)
                    if (item)
                        AccessTools.FieldRefAccess<NewAlarmInteractable, Vector3>(item, "buttonStartPos") = start;
                foreach (var (item, pose) in _covers)
                {
                    if (!item)
                        continue;
                    AccessTools.FieldRefAccess<RemoveRoosterInteractable, Vector3>(item, "startPos") = pose.position;
                    AccessTools.FieldRefAccess<RemoveRoosterInteractable, Quaternion>(item, "startRot") = pose.rotation;
                }
                foreach (var (item, point) in _respawns)
                    if (item)
                        AccessTools.FieldRefAccess<RespawnIfBelowMap, Vector3>(item, "spawnPos") = point;
                foreach (var (item, pose) in _homes)
                {
                    if (!item || Remote(item) ||
                        (item.TryGetComponent<PickUpInteractable>(out var pickup) && pickup.IsSpawned && pickup.HeldBy))
                        continue;
                    Apply(item, pose, true);
                }
            }
            finally
            {
                if (_revealed)
                    RoomStations.Restore();
            }
        }
    }
}
