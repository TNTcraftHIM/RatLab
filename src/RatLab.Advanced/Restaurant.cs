using System.Collections.Generic;
using HarmonyLib;
using Koenigz.PerfectCulling;
using RatLab.API;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>房主只发送落点编号，所有人移动相同的原版任务根对象，按钮、文字和声音随之移动。</summary>
[HarmonyPatch]
internal static class Restaurant
{
    private static readonly TextTable Copy = new(typeof(Restaurant), "tasks");

    // 编号与 Seating 一致。27 号未通过复核，保留空位。
    private static readonly (Location Room, float X, float Y, float Z, float Turn)[] Sites =
    {
        (Location.BackOffice, -11.855f, .454f, .330f, 0),
        (Location.Kitchen, -1.50f, .003f, -10.50f, 0),
        (Location.StorageRoom, -3.50f, .003f, -19.40f, 90),
        (Location.Bar, 9.60f, .003f, -7.65f, 90),
        (Location.MainRestaurant, 11.80f, .003f, 2.40f, 90),
        (Location.Hearth, 6.85f, .003f, -3.65f, 0),
        (Location.Kitchen, 1.20f, 1.3985f, -7.71f, 270),     // 砧板间的厨柜
        (Location.Hearth, 2.887f, 1.7535f, -1.177f, 0),      // 壁炉台
        (Location.BackOffice, -10.84f, .8415f, -6.51f, 0),   // 台灯旁矮柜
        (Location.Bar, 2.80f, 1.395f, -6.63f, 90),           // 吧台背柜
        (Location.Kitchen, -2.45f, .359f, -2.27f, 0),        // 中岛下层
        (Location.MainRestaurant, 0, 1.146f, 7.225f, 180),   // 靠窗双人桌
        (Location.Bar, 5.63f, .345f, -5.20f, 270),           // 出酒台下层
        (Location.BackOffice, -6.785f, 1.104f, .850f, 246.69f),
        (Location.MainRestaurant, -3.80f, 2.360f, 8.799f, 0), // 西侧书柜旁
        (Location.StorageRoom, .949f, 2.311f, -14.350f, 180), // 东墙壁架
        (Location.Entrance, 13.593f, 1.533f, 8.789f, 0),
        (Location.StorageRoom, -4.949f, 1.747f, -14.099f, 0),
        (Location.Kitchen, -5.249f, 1.457f, -5.553f, 0),      // 咖啡机、安眠药
        (Location.Bar, 2.751f, 1.454f, -8.14f, 0),
        (Location.Kitchen, -5.249f, 1.201f, -2.32f, 0),
        (Location.None, 34.6015f, .0133f, -12.4396f, 0),
        (Location.BackOffice, -11.79f, .857f, -6.615f, 0),
        (Location.StorageRoom, -1.775f, .399f, -20.70f, 0),
        (Location.BackOffice, -12.651f, .611f, 1.906f, 0),    // 电视、录像带
        (Location.MainRestaurant, 10.43f, .611f, -9.896f, 180),
        default,
        (Location.None, 34.474f, .0954f, -12.5335f, 0),
        (Location.StorageRoom, -1.775f, .414f, -20.70f, 90),
        (Location.BackOffice, -7.835f, .795f, .55f, 90),
        (Location.Bar, 4.060f, 2.6172f, -9.949f, 270),        // 跨房接线盒
        (Location.MainRestaurant, -4.160f, 2.652f, 7.949f, 90),
        (Location.Bar, 5.666f, .500f, -8.419f, 0),           // 保险箱
        (Location.BackOffice, -12.39f, .164f, -6.355f, 90),
        (Location.StorageRoom, -.65f, .164f, -22.38f, 90),
        (Location.Bar, 2.798f, 2.223f, -7.952f, 0),         // 酒瓶
        (Location.Kitchen, -.777f, 1.145f, -2.22f, 0),
        (Location.MainRestaurant, 13.519f, 1.1335f, -6.67f, 0) // 长桌东缘，两把椅子之间
    };
    internal static readonly GameGoal[] Goals =
    {
        GameGoal.RingBell, GameGoal.PrankCall, GameGoal.StealRing, GameGoal.HackComputer,
        GameGoal.TriggerAlarm, GameGoal.ChewCables, GameGoal.SleepingPill, GameGoal.PlayTape,
        GameGoal.OpenSafe, GameGoal.PushBottle
    };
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
            cage && cage.LocationVar.Value == Location.StorageRoom, keep, RestaurantMap.LongTableMoved);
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
    internal static Location Room(int site) => Sites[site - 1].Room;

    internal static string SiteName(int site) => site switch
    {
        22 or 28 => Copy["layout.nest"],
        > 0 and not 11 and not 13 and not 27 when site <= Sites.Length => Room(site).TranslateEnum(),
        _ => string.Empty
    };

    // 药片和录像带各有巡览站，但对应的是咖啡机和电视的同一个任务。
    internal static int Station(GameGoal goal) => goal switch
    {
        GameGoal.PlayTape => 9,
        GameGoal.OpenSafe => 11,
        GameGoal.PushBottle => 12,
        _ => System.Array.IndexOf(Goals, goal) + 1
    };

    private static int RevealedSite(GameGoal goal, bool includeCompleted = false)
    {
        int layout = Layout;
        if (layout == 0 || goal == GameGoal.HackComputer)
            return 0;
        int index = Station(goal);
        int site = index == 0 ? 0 : Seating.Site(layout, index);
        var game = GameManager.instance;
        if (site == 0 || !game || game.CurrentGameState.Value != GameState.InGame)
            return 0;
        if (game.GoalCompleted(goal))
            return includeCompleted ? site : 0;
        if (game.InTestModeVar.Value)
            return site;

        // 短清单正在遍历 GetCurrentGoals 返回的共享列表。GoalIsActive 会清空并重建该列表。
        var chosen = game.ChosenGoals;
        for (int i = 0, shown = 0; chosen != null && i < chosen.Count && shown < 2; i++)
        {
            var next = (GameGoal)chosen[i];
            if (next == goal)
                return site;
            if (!game.GoalCompleted(next))
                shown++;
        }
        return 0;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GoalExtensions), nameof(GoalExtensions.GetGoalLocation))]
    private static void RoomHint(GameGoal goal, ref Location __result)
    {
        int site = RevealedSite(goal);
        if (site > 0)
            __result = Room(site);
    }

    // 只告诉玩家已揭晓任务的起始房间。拾取后不跟踪持有者，也不把线索追加到侦察标记上。
    [HarmonyPostfix, HarmonyPatch(typeof(PlanElement), nameof(PlanElement.GetGoalText))]
    private static void ClueHint(GameGoal goal, bool preferShort, bool addLocation, ref string __result)
    {
        // 这三条原版题名写死了厨房或吧台。跨房时只换题名，保留清单的地点格式和侦察标记。
        if (goal is GameGoal.RingBell or GameGoal.OpenSafe or GameGoal.PushBottle)
        {
            int site = RevealedSite(goal, includeCompleted: true);
            if (site > 0 && Room(site) != (goal == GameGoal.RingBell ? Location.Kitchen : Location.Bar))
            {
                string key = goal switch
                {
                    GameGoal.RingBell => "layout.bell",
                    GameGoal.OpenSafe => "layout.safe",
                    _ => "layout.bottle"
                };
                __result = __result.Replace(goal.TranslateEnum(), Copy[key]);
            }
        }
        if (preferShort && !addLocation)
            return;
        string clue = ClueText(goal);
        if (clue.Length != 0)
            __result += " <size=70%>· " + clue + "</size>";
        if (goal == GameGoal.OpenSafe && !preferShort)
            SafeSum.Append(ref __result);
    }

    internal static string ClueText(GameGoal goal)
    {
        if (goal is not (GameGoal.SleepingPill or GameGoal.PlayTape or GameGoal.OpenSafe))
            return string.Empty;
        int site = RevealedSite(goal);
        if (site == 0)
            return string.Empty;
        return goal switch
        {
            GameGoal.SleepingPill => Copy.Format("layout.pill", SiteName(Seating.Site(_layout, 8))),
            GameGoal.PlayTape => Copy.Format("layout.tape", SiteName(Seating.Site(_layout, 10))),
            _ => Copy.Format("layout.note", SafeStations.ClueRoom(site).TranslateEnum())
        };
    }

    public static void Apply(int layout)
    {
        if (!Seating.Valid(layout))
            return;
        int previous = _layout;
        if (layout == previous && layout == Layout)
            return;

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
        var game = GameManager.instance;
        var net = game ? game.NetworkManager : null;
        bool playing = net && ReferenceEquals(net, NetworkManager.Singleton) && net.IsConnectedClient &&
            !net.ShutdownInProgress && game.IsSpawned && game.CurrentGameState?.Value == GameState.InGame;
        TVStations.Restore(playing && net.IsHost);
        SafeStations.Restore(playing && net.IsHost);
        WineStations.Restore(playing && net.IsHost);
        PhoneClue.Restore();
        if (layout != 0 && playing && game.CurrentLevel.Id == LevelId.Restaurant &&
            !(RestaurantMap.LongTableMoved && Seating.Site(layout, 12) == 38) &&
            RestaurantMap.Prepare((layout >> 3) != 0) && TryPlace(layout))
        {
            _layout = layout;
            RestaurantMap.Bind();
            UpdateVisibility();
        }
        else
            RestaurantMap.Clear();
        CoffeeStations.PlacePill(Seating.Site(_layout, 8), playing && net.IsHost);
        if (previous == 0 && _layout == 0)
            return;
        if (Seating.RingMoved(previous, _layout) || (_ring.Item && _ring.Item != previousRing.Item))
        {
            var ring = _ring.Box ? _ring : previousRing;
            PlaceRing(ring.Item, ring.Box, playing && net.IsHost);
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

    // 先找齐本方案需要的机关。场景尚未就绪时不提交半套布局，客机下次收到帧可再试。
    private static bool TryPlace(int layout)
    {
        int altarSite = Seating.Site(layout, 0);
        int bellSite = Seating.Site(layout, 1);
        int phoneSite = Seating.Site(layout, 2);
        int boxSite = Seating.Site(layout, 3);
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
            !PhoneClue.Prepare(phone, phoneSite) ||
            !SafeStations.Prepare(Seating.Site(layout, 11)) ||
            !WineStations.Prepare(Seating.Site(layout, 12)) ||
            !TVStations.Prepare(Seating.Site(layout, 9), Seating.Site(layout, 10)) ||
            !CoffeeStations.TryPlace(Seating.Site(layout, 7), Seating.Site(layout, 8), Move))
            return false;
        if (altar)
            Move(altar.transform, Place(altarSite), Delta(1, altarSite));
        if (bell)
            Move(bell.transform, Place(bellSite), Rotation(bellSite));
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
    private static void UpdateVisibility()
    {
        var moved = new HashSet<Renderer>();
        foreach (var entry in Originals)
            moved.UnionWith(entry.Item.GetComponentsInChildren<Renderer>(true));
        foreach (var area in Object.FindObjectsByType<PerfectCullingBakingBehaviour>(FindObjectsSortMode.None))
            foreach (var group in area.bakeGroups)
                foreach (var mesh in group.renderers)
                    if (moved.Contains(mesh) && group.PopRuntimeRenderer(mesh))
                        Detached.Add((group, mesh));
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
