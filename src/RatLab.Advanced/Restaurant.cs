using System.Collections.Generic;
using HarmonyLib;
using Koenigz.PerfectCulling;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>房主只发送落点编号，所有人移动相同的原版任务根对象，按钮、文字和声音随之移动。</summary>
[HarmonyPatch(typeof(GoalExtensions), nameof(GoalExtensions.GetGoalLocation))]
internal static class Restaurant
{
    // 办公室原茶几和五处实测空地。长边朝通道方向，给厨师留下绕行空间。
    private static readonly (Location Room, float X, float Z, float Turn)[] Sites =
    {
        (Location.BackOffice, -11.729f, .345f, 0),
        (Location.Kitchen, -2.2f, -10.6f, 0),
        (Location.StorageRoom, -3.8f, -19.2f, 90),
        (Location.Bar, 9.6f, -7.65f, 90),
        (Location.MainRestaurant, 12.4f, 2.4f, 90),
        (Location.Hearth, 6.65f, -3.65f, 0)
    };
    internal static readonly GameGoal[] Goals =
        { GameGoal.RingBell, GameGoal.PrankCall, GameGoal.StealRing, GameGoal.HackComputer };
    private static readonly List<(Transform Item, Pose Home)> Originals = new();
    private static readonly List<(PerfectCullingBakeGroup Group, Renderer Mesh)> Detached = new();
    private static GameObject _tables;
    private static int _last, _layout;
    // 切场景会销毁桌组。下一局不启用进阶时，房主不会收到清空布局的帧。
    internal static int Layout => _tables ? _layout : 0;

    public static int Draw(bool goals, bool ritual)
    {
        var cage = Object.FindAnyObjectByType<TrapRatInteractable>();
        int plan = Seating.Draw(goals, ritual, _last, max => Random.Range(0, max),
            cage && cage.LocationVar.Value == Location.StorageRoom);
        if (ritual)
            _last = plan;
        return plan;
    }

    internal static Vector3 Place(int site)
    {
        var p = Sites[site - 1];
        return new Vector3(p.X, .454f, p.Z);
    }

    internal static Quaternion Rotation(int site) => Quaternion.Euler(0, Sites[site - 1].Turn, 0);
    internal static Location Room(int site) => Sites[site - 1].Room;

    [HarmonyPostfix]
    private static void RoomHint(GameGoal goal, ref Location __result)
    {
        if (Layout == 0)
            return;
        int index = System.Array.IndexOf(Goals, goal);
        int site = index < 0 ? 0 : Seating.Site(Layout, index + 1);
        if (site > 0)
            __result = Room(site);
    }

    public static void Apply(int layout)
    {
        if (layout == Layout)
            return;

        foreach (var entry in Originals)
            if (entry.Item)
                entry.Item.SetPositionAndRotation(entry.Home.position, entry.Home.rotation);
        Originals.Clear();
        // 中途停用时盒子已经归位。只把尚未被玩家带走的戒指送回盒中。
        if (Seating.ReturnRing(Layout, layout) && GameManager.instance.IsHost)
            PlaceRing();
        foreach (var entry in Detached)
            if (entry.Mesh)
                entry.Group.PushRuntimeRenderer(entry.Mesh);
        Detached.Clear();
        if (_tables)
        {
            _tables.SetActive(false);
            Object.Destroy(_tables);
        }
        _layout = 0;
        if (layout != 0)
        {
            var table = GameObject.Find("salontafel");
            if (!table)
                return;
            _tables = new GameObject("RatLab · 餐厅换场");
            _layout = layout;
            for (int i = 0; i < Seating.Objects; i++)
            {
                int site = Seating.Site(layout, i);
                if (site == 0)
                    continue;
                var top = Place(site);
                var turn = Rotation(site);
                if (site != 1)
                    Object.Instantiate(table, top - Vector3.up * .023f, turn * table.transform.rotation, _tables.transform);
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
                    case 4:
                        var computer = Object.FindAnyObjectByType<Computer>().transform;
                        Move(computer, top - turn * Vector3.forward * .21f, turn * Quaternion.Inverse(computer.rotation));
                        break;
                }
            }
            UpdateVisibility();
        }
        Physics.SyncTransforms();
        if (GameCanvas.instance && GameManager.instance && GameManager.instance.CurrentGameState.Value == GameState.InGame)
        {
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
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
        moved.UnionWith(_tables.GetComponentsInChildren<Renderer>(true));
        foreach (var mesh in moved)
            mesh.forceRenderingOff = false;
    }

    private static void Move(Transform target, Vector3 point, Quaternion turn)
    {
        Originals.Add((target, new Pose(target.position, target.rotation)));
        target.SetPositionAndRotation(point, turn * target.rotation);
    }

    // 戒指是可拾取联网刚体。只有房主移动它，其他人接收游戏自带的坐标同步。
    internal static void PlaceRing()
    {
        if (Seating.Site(Layout, 3) == 0)
            return;
        var ring = GameObject.Find("RingInteractable");
        if (!ring)
            return;
        var pickup = ring.GetComponent<PickUpInteractable>();
        if (pickup.HeldBy || pickup.LastHeldBy is not null)
            return;
        var box = GameObject.Find("ring_box");
        var point = box.transform.position + Vector3.up * .04f;
        ring.GetComponent<Rigidbody>().position = point;
        ring.GetComponent<NetworkTransform>().Teleport(point, ring.transform.rotation, ring.transform.localScale);
    }
}
