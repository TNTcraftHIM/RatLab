using System.Collections.Generic;
using HarmonyLib;
using Koenigz.PerfectCulling;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>房主只发送落点编号，所有人移动相同的原版任务根对象，按钮、文字和声音随之移动。</summary>
[HarmonyPatch]
internal static class Restaurant
{
    // 1–6 为法阵的原茶几和五块地面。7–13 是实测家具表面，14 是保留原位的电脑。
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
        (Location.BackOffice, -6.785f, 1.104f, .850f, 246.69f)
    };
    internal static readonly GameGoal[] Goals =
        { GameGoal.RingBell, GameGoal.PrankCall, GameGoal.StealRing, GameGoal.HackComputer };
    private static readonly List<(Transform Item, Pose Home)> Originals = new();
    private static readonly List<(PerfectCullingBakeGroup Group, Renderer Mesh)> Detached = new();
    private static int _last, _layout;
    // 切换场景后，已销毁的机关不能继续提供上一局地点。
    internal static int Layout => Originals.Count > 0 && Originals[0].Item ? _layout : 0;

    public static int Draw(bool goals, bool ritual)
    {
        if (GameManager.instance.CurrentLevel.Id != LevelId.Restaurant)
            return 0;
        var cage = Object.FindAnyObjectByType<TrapRatInteractable>();
        int plan = Seating.Draw(goals, ritual, _last, max => Random.Range(0, max),
            cage && cage.LocationVar.Value == Location.StorageRoom);
        _last = plan;
        return plan;
    }

    internal static Vector3 Place(int site)
    {
        var p = Sites[site - 1];
        return new Vector3(p.X, p.Y, p.Z);
    }

    internal static Quaternion Rotation(int site) => Quaternion.Euler(0, Sites[site - 1].Turn, 0);
    internal static Location Room(int site) => Sites[site - 1].Room;

    internal static string SiteName(int site) => site is > 0 and <= 14 and not 11 and not 13
        ? Room(site).TranslateEnum() : string.Empty;

    private static int RevealedSite(GameGoal goal)
    {
        int layout = Layout;
        if (layout == 0 || goal == GameGoal.HackComputer)
            return 0;
        int index = System.Array.IndexOf(Goals, goal);
        int site = index < 0 ? 0 : Seating.Site(layout, index + 1);
        var game = GameManager.instance;
        if (site == 0 || !game || game.CurrentGameState.Value != GameState.InGame || game.GoalCompleted(goal))
            return 0;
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

    public static void Apply(int layout)
    {
        int previous = Layout;
        if (layout == previous && layout == _layout)
            return;

        foreach (var entry in Originals)
            if (entry.Item)
                entry.Item.SetPositionAndRotation(entry.Home.position, entry.Home.rotation);
        Originals.Clear();
        foreach (var entry in Detached)
            if (entry.Mesh)
                entry.Group.PushRuntimeRenderer(entry.Mesh);
        Detached.Clear();
        _layout = 0;
        if (layout != 0)
        {
            if (GameManager.instance.CurrentLevel.Id != LevelId.Restaurant)
                return;
            _layout = layout;
            for (int i = 0; i < Seating.Objects; i++)
            {
                int site = Seating.Site(layout, i);
                if (site == 0)
                    continue;
                var top = Place(site);
                var turn = Rotation(site);
                switch (i)
                {
                    case 0:
                        Move(Object.FindAnyObjectByType<Pentagram>().transform, top, turn);
                        break;
                    case 1:
                        Move(Object.FindAnyObjectByType<BellInteractable>().transform, top, turn);
                        break;
                    case 2:
                        Move(Object.FindAnyObjectByType<PhoneInteractable>().transform,
                            top + turn * new Vector3(.177f, .04f, .075f), turn);
                        break;
                    case 3:
                        Move(GameObject.Find("ring_box").transform, top + Vector3.up * .045f, turn);
                        break;

                }
            }
            UpdateVisibility();
        }
        if (Seating.RingMoved(previous, layout))
            PlaceRing();
        Physics.SyncTransforms();
        if (GameCanvas.instance && GameManager.instance && GameManager.instance.CurrentGameState.Value == GameState.InGame)
        {
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            var bellAlert = screen.GetAlertWithId("bell");
            if (bellAlert)
                bellAlert.WorldPos = Object.FindAnyObjectByType<BellInteractable>().AlertTransform.position;
            if (MinimapCamera.instance)
                MinimapCamera.instance.ScheduleMinimapUpdate();
            // 任务卡和简短清单分别缓存文字。布局切换和关闭换场时同时失效。
            screen.InitializePlanElements();
            screen.UpdateTodo();
        }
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
    private static void PlaceRing()
    {
        var ring = GameObject.Find("RingInteractable");
        if (!ring)
            return;
        var point = GameObject.Find("ring_box").transform.position + Vector3.up * .04f;
        var respawn = ring.GetComponent<RespawnIfBelowMap>();
        if (respawn)
            AccessTools.FieldRefAccess<RespawnIfBelowMap, Vector3>(respawn, "spawnPos") = point;
        var pickup = ring.GetComponent<PickUpInteractable>();
        if (!GameManager.instance.IsHost || pickup.HeldBy || pickup.LastHeldBy is not null)
            return;
        ring.GetComponent<Rigidbody>().position = point;
        ring.GetComponent<NetworkTransform>().Teleport(point, ring.transform.rotation, ring.transform.localScale);
    }
}
