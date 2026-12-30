using System.Collections.Generic;
using HarmonyLib;
using Koenigz.PerfectCulling;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>房主只发送落点编号，所有人移动相同的原版任务根对象，按钮、文字和声音随之移动。</summary>
internal static partial class Restaurant
{
    private static readonly List<(Transform Item, Pose Home)> Originals = new();
    private static readonly List<(PerfectCullingBakeGroup Group, Renderer Mesh)> Detached = new();
    private static (GameObject Item, Transform Box) _ring;
    private static (NewAlarmInteractable Device, Vector3 ButtonHome) _alarm;
    private static int _last, _layout;
    // 切换场景后，已销毁的机关不能继续提供上一局地点。
    internal static int Layout
    {
        get
        {
            foreach (var entry in Originals)
                if (!entry.Item)
                    return 0;
            return _layout;
        }
    }

    public static int Draw(bool goals, bool ritual, FixedSites keep = FixedSites.None)
    {
        if (GameManager.instance.CurrentLevel.Id != LevelId.Restaurant)
            return 0;
        var cage = Object.FindAnyObjectByType<TrapRatInteractable>();
        int plan = Seating.Draw(goals, ritual, _last, max => Random.Range(0, max),
            cage && cage.LocationVar.Value == Location.StorageRoom, keep, RestaurantMap.LongTableMoved,
            goals && RestaurantMap.SupportsAnnexOven, RestaurantMap.IslandMoved, RestaurantMap.BlockedAltar);
        _last = plan;
        return plan;
    }

    internal static Vector3 Place(int site)
    {
        var p = Sites[site - 1];
        return RestaurantMap.Point(site, new Vector3(p.X, p.Y, p.Z));
    }

    internal static Quaternion Rotation(int site) =>
        RestaurantMap.Turn(site) * Quaternion.Euler(0, Sites[site - 1].Turn, 0);

    // Move 叠加的是相对角度。原来随房间转过的机关先扣除那半圈，盒盖和插座才不会朝墙。
    internal static Quaternion Delta(int source, int target) =>
        Rotation(target) * Quaternion.Inverse(RestaurantMap.Turn(source));

    public static void Apply(int layout)
    {
        if (!Seating.Valid(layout))
            return;
        int previous = _layout;
        int current = Layout;
        if (layout == previous && layout == current)
        {
            // 等箱堆时对外仍是基础方案。若最新帧只要原炉，撤销尚未落地的搬动。
            if (RestaurantMap.WaitingForOven)
                RestaurantMap.Bind(waitForOven: false);
            return;
        }
        var game = GameManager.instance;
        var net = game ? game.NetworkManager : null;
        bool playing = net && ReferenceEquals(net, NetworkManager.Singleton) && net.IsConnectedClient &&
            !net.ShutdownInProgress && game.IsSpawned && game.CurrentGameState?.Value == GameState.InGame;
        bool restaurant = layout != 0 && playing && game.CurrentLevel.Id == LevelId.Restaurant;
        if (Seating.AnnexOven(layout) && Seating.SetOven(layout, false) == current)
        {
            // 房主建成扩建、客机补收确认时，只追加这一次位移，其他机关和已被拾取的物品保持原状。
            if (!restaurant)
                return;
            int first = Originals.Count;
            bool moved = MoveAnnexOven();
            RestaurantMap.Bind(waitForOven: !moved);
            if (!moved)
                return;
            UpdateVisibility(first);
        }
        else
        {
            Replace(layout, previous, restaurant, playing && net.IsHost);
            if (previous == 0 && _layout == 0)
                return;
        }
        Physics.SyncTransforms();
        if (playing && GameCanvas.instance && game.ChosenGoals != null)
        {
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            if (!screen)
                return;
            var bellAlert = screen.GetAlertWithId("bell");
            if (bellAlert)
            {
                var bell = Object.FindAnyObjectByType<BellInteractable>();
                if (bell && bell.AlertTransform)
                    bellAlert.WorldPos = bell.AlertTransform.position;
            }
            if (MinimapCamera.instance)
                MinimapCamera.instance.ScheduleMinimapUpdate();
            // 任务卡和简短清单分别缓存文字。布局切换和关闭换场时同时失效。
            screen.InitializePlanElements();
            screen.UpdateTodo();
        }
    }

    private static bool MoveAnnexOven()
    {
        if (!RestaurantMap.MoveAnnexOven(Move))
            return false;
        _layout = Seating.SetOven(_layout, true);
        return true;
    }

    private static void Replace(int layout, int previous, bool restaurant, bool host)
    {
        // 清场时只复位本次移动的原件。同名物件此时可能已属于下一局。
        var previousRing = _ring;
        _ring = default;
        foreach (var entry in Originals)
            if (entry.Item)
                entry.Item.SetPositionAndRotation(entry.Home.position, entry.Home.rotation);
        Originals.Clear();
        if (_alarm.Device && _alarm.Device.Button)
            SetButtonRest(_alarm.Device, _alarm.ButtonHome);
        _alarm = default;
        foreach (var entry in Detached)
            if (entry.Mesh)
                entry.Group.PushRuntimeRenderer(entry.Mesh);
        Detached.Clear();
        _layout = 0;
        RestaurantMap.Clear();
        TVStations.Restore(host);
        SafeStations.Restore(host);
        WineStations.Restore(host);
        PhoneClue.Restore();
        if (restaurant &&
            Seating.FitsMap(layout, RestaurantMap.LongTableMoved, RestaurantMap.IslandMoved, RestaurantMap.BlockedAltar) &&
            RestaurantMap.Prepare(Seating.Plan(layout) != 0) && TryPlace(layout))
        {
            // InitializeWorld 结束时已抽签，复制库可能要等 InitLevel 后才存在。只广播已放好的实物。
            _layout = Seating.SetOven(layout, false);
            RestaurantMap.Bind(waitForOven: Seating.AnnexOven(layout) && !MoveAnnexOven());
            UpdateVisibility();
        }
        else
            RestaurantMap.Clear();
        CoffeeStations.PlacePill(Seating.Site(_layout, 8), host);
        if (Seating.RingMoved(previous, _layout) || (_ring.Item && _ring.Item != previousRing.Item))
        {
            var ring = _ring.Box ? _ring : previousRing;
            PlaceRing(ring.Item, ring.Box, host);
        }
    }

    // 先找齐本方案需要的机关。场景尚未就绪时不提交半套布局，客机下次收到帧可再试。
    private static bool TryPlace(int layout)
    {
        int altarSite = Seating.Site(layout, 0);
        int bellSite = Seating.Site(layout, 1);
        int phoneSite = Seating.Site(layout, 2);
        int paperSite = phoneSite;
        AdjustPhonePaper(ref paperSite);
        int boxSite = GoalSite(layout, 3);
        int alarmSite = Seating.Site(layout, 5);
        int cableSite = Seating.Site(layout, 6);
        var altar = altarSite == 0 ? null : Object.FindAnyObjectByType<Pentagram>();
        var bell = bellSite == 0 ? null : Object.FindAnyObjectByType<BellInteractable>();
        var phone = phoneSite == 0 ? null : Object.FindAnyObjectByType<PhoneInteractable>();
        var box = boxSite == 0 ? null : GameObject.Find("ring_box");
        var alarm = alarmSite == Seating.DiningAlarm ? Object.FindAnyObjectByType<NewAlarmInteractable>() : null;
        bool moveCables = cableSite is Seating.EastBox or Seating.BarBox or Seating.DiningBox;
        var cables = moveCables ? Object.FindAnyObjectByType<ElectricalBox>() : null;
        if ((altarSite != 0 && !altar) || (bellSite != 0 && !bell) ||
            (phoneSite != 0 && !phone) || (boxSite != 0 && !box) ||
            (alarmSite == Seating.DiningAlarm && !CanMoveAlarm(alarm)) ||
            (moveCables && !CanMoveCables(cables)) ||
            !PhoneClue.Prepare(phone, paperSite) ||
            !SafeStations.Prepare(Seating.Site(layout, 11)) ||
            !WineStations.Prepare(Seating.Site(layout, 12)) ||
            !TVStations.Prepare(Seating.Site(layout, 9), Seating.Site(layout, 10)) ||
            !CoffeeStations.TryPlace(Seating.Site(layout, 7), Seating.Site(layout, 8), Move))
            return false;
        if (altar)
            Move(altar.transform, Place(altarSite), Delta(1, altarSite));
        if (bell)
        {
            if (RestaurantMap.AlternateStation(GameGoal.RingBell, Room(bellSite), out var point) == null)
                point = Place(bellSite);
            Move(bell.transform, point, Rotation(bellSite));
        }
        if (phone)
        {
            var turn = Rotation(phoneSite);
            Move(phone.transform, Place(phoneSite) + turn * new Vector3(.177f, .04f, .075f), turn);
        }
        if (box)
        {
            _ring = (GameObject.Find("RingInteractable"), box.transform);
            Move(box.transform, Place(boxSite) + Vector3.up * .045f, Delta(9, boxSite));
        }
        if (alarm)
        {
            _alarm = (alarm, ButtonRest(alarm));
            var offset = _alarm.ButtonHome - alarm.transform.position;
            var turn = Rotation(alarmSite);
            Move(alarm.transform, Place(alarmSite), turn);
            SetButtonRest(alarm, alarm.transform.position + turn * offset);
        }
        if (cables)
            Move(cables.transform, Place(cableSite), Delta(18, cableSite));
        PhoneClue.Move(Move);
        SafeStations.Move(Move);
        WineStations.Move(Seating.Site(layout, 12), Move);
        TVStations.Move(Move);
        return true;
    }

    private static bool CanMoveAlarm(NewAlarmInteractable alarm) =>
        alarm && alarm.IsSpawned && alarm.NetworkManager == NetworkManager.Singleton &&
        alarm.Button && alarm.Button.IsChildOf(alarm.transform) &&
        alarm.ButtonTarget && alarm.ButtonTarget.IsChildOf(alarm.transform);

    // 即使已咬断，原线和断线模型也要一同换位。开关门和谜题进度仍由原版控制。
    private static bool CanMoveCables(ElectricalBox box)
    {
        if (!box || !box.IsSpawned || box.NetworkManager != NetworkManager.Singleton ||
            !box.DoorHingeTransform || !box.DoorHingeTransform.IsChildOf(box.transform))
            return false;
        var cables = box.GetComponentsInChildren<CutCableInteractable>(true);
        foreach (var cable in cables)
            if (!cable.BrokenCable || !cable.BrokenCable.transform.IsChildOf(box.transform))
                return false;
        return cables.Length == 4;
    }

    // 原版 OnNetworkSpawn 缓存弹簧的世界坐标。以原静止点为准，不能把正在按下的位置当成新原点。
    private static ref Vector3 ButtonRest(NewAlarmInteractable alarm) =>
        ref AccessTools.FieldRefAccess<NewAlarmInteractable, Vector3>(alarm, "buttonStartPos");

    private static void SetButtonRest(NewAlarmInteractable alarm, Vector3 point)
    {
        alarm.Button.position = point;
        ButtonRest(alarm) = point;
        AccessTools.FieldRefAccess<NewAlarmInteractable, Vector3>(alarm, "buttonVelo") = Vector3.zero;
    }

    // 静态遮挡数据仍以旧房间为准。只移出已搬动的模型，保留全场其它物体的剔除。
    private static void UpdateVisibility(int first = 0)
    {
        var moved = new HashSet<Renderer>();
        for (int i = first; i < Originals.Count; i++)
            moved.UnionWith(Originals[i].Item.GetComponentsInChildren<Renderer>(true));
        foreach (var area in Object.FindObjectsByType<PerfectCullingBakingBehaviour>(FindObjectsSortMode.None))
            foreach (var group in area.bakeGroups)
                foreach (var mesh in group.renderers)
                {
                    if (!moved.Contains(mesh))
                        continue;
                    // 初始化可能早于遮挡组件的 Start。先填充该组的一次性运行时缓存再移出原件。
                    group.Init();
                    if (group.PopRuntimeRenderer(mesh))
                        Detached.Add((group, mesh));
                }
        foreach (var mesh in moved)
            mesh.forceRenderingOff = false;
    }

    private static void Move(Transform target, Vector3 point, Quaternion turn)
    {
        Originals.Add((target, new Pose(target.position, target.rotation)));
        target.SetPositionAndRotation(point, turn * target.rotation);
    }

    // 戒指是可拾取联网刚体。只有房主移动它，其他人接收游戏自带的坐标同步。
    private static void PlaceRing(GameObject ring, Transform box, bool host)
    {
        if (!ring || !box)
            return;
        var point = box.position + Vector3.up * .04f;
        var respawn = ring.GetComponent<RespawnIfBelowMap>();
        if (respawn)
            AccessTools.FieldRefAccess<RespawnIfBelowMap, Vector3>(respawn, "spawnPos") = point;
        if (host)
            MoveUnused(ring.GetComponent<PickUpInteractable>(), new Pose(point, ring.transform.rotation));
    }

    // 拾取和丢下会转移联网刚体归属。持有字段与归属可能分帧到达，任一条件不符就保留玩家的位置。
    internal static void MoveUnused(PickUpInteractable item, Pose pose)
    {
        if (!item || !item.isActiveAndEnabled || !item.IsSpawned || item.NetworkManager != NetworkManager.Singleton ||
            !item.IsHost || !item.IsOwner || item.HeldBy || item.LastHeldBy is not null ||
            !item.TryGetComponent<NetworkTransform>(out var sync) || !sync.CanCommitToTransform ||
            !item.TryGetComponent<Rigidbody>(out var body))
            return;
        if (!body.isKinematic)
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = pose.position;
        body.rotation = pose.rotation;
        sync.Teleport(pose.position, pose.rotation, item.transform.localScale);
    }
}
