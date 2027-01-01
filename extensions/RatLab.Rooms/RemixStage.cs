using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

// 仅用于重组对抗试验。房间、门、灯、铃、笼和食物均复用 v22 现成实现。
internal static class RemixStage
{
    internal static Transform Anchors { get; private set; }
    internal static Vector3 RatSpawn => NativeRemix.Origin + new Vector3(3, 0, 14.65f);
    internal static Vector3 ChefSpawn { get; private set; }
    internal static Vector3 AlarmFront => Stations[NativeRemix.Layout].Front;
    internal static Vector3 CagePoint
    {
        get
        {
            var seat = Stations[NativeRemix.Layout];
            return NativeRemix.Origin + new Vector3(seat.X, 0, seat.Z);
        }
    }
    private static NewAlarmInteractable _alarm;
    private static Pose _home;
    private static Vector3 _button, _velocity, _rest;

    // 每行分别是笼中心 X/Z、笼门方向、警报器 X/Z、警报器正面。坐标相对 NativeRemix.Origin。
    private static readonly (float X, float Z, Vector3 Door, float Ax, float Az, Vector3 Front)[] Stations =
    {
        (11.65f, 23.35f, Vector3.right, 15.761f, 19f, Vector3.left),
        (12.10f, 6.45f, Vector3.back, 13f, .239f, Vector3.forward),
        (12.60f, 9.45f, Vector3.forward, 13f, .239f, Vector3.forward),
        (5f, 21f, Vector3.right, 3.4f, 6.229f, Vector3.forward),
        (11.20f, 23.20f, Vector3.right, 15.761f, 12.1f, Vector3.left),
        (11.20f, 23.20f, Vector3.right, 15.761f, 12.1f, Vector3.left)
    };

    internal static void Prepare(RemixPlan plan)
    {
        if (Stations.Length != RemixPlan.Layouts || plan.Layout >= NativeRemix.Layouts ||
            NativeRemix.Root || Anchors)
            throw new InvalidOperationException("Another remix or an unverified layout is present.");
        // 出生先于 InitLevel。只准备锚点，等原版切到相同主题并绑定网络机关后再取房间家具。
        Anchors = new GameObject("RatLab · Remix spawns").transform;
        ChefSpawn = NativeRemix.Origin + (plan.Layout switch
        {
            NativeRemix.DoubleLoop or NativeRemix.MousePassage => new Vector3(13, 0, 16.75f),
            0 => new Vector3(13, 0, 11.35f),
            _ => new Vector3(11, 0, 17.35f)
        });
    }

    internal static void Place(RemixPlan plan)
    {
        var game = GameManager.instance;
        if (game.LevelThemeVar.Value != plan.Theme)
            throw new InvalidOperationException("Restaurant theme changed while loading.");
        if (game.IsHost)
        {
            var chef = game.ChefControllers.SingleOrDefault(body => body && body.IsSpawned);
            if (!chef || chef.IsBotVar.Value || !game.NetworkManager.ConnectedClients.ContainsKey(chef.OwnerClientId) ||
                !game.RatControllers.Any(body => body && body.IsSpawned && body.OwnerClientId != chef.OwnerClientId))
                throw new InvalidOperationException("Remix requires one human chef and at least one rat.");
        }
        Build(plan);
    }

    // 联机先核对真人席位。本机测试房没有独立客机，复用同一套场景和原版机关。
    internal static NewAlarmInteractable Build(RemixPlan plan)
    {
        NativeRemix.Build(plan.Layout, plan.Spot);
        var seat = Stations[plan.Layout];
        var origin = NativeRemix.Origin;
        PlaceAlarm(origin + new Vector3(seat.Ax, .248f, seat.Az), AlarmFront);
        RoomProps.Place(CagePoint, seat.Door, Food);
        Physics.SyncTransforms();
        return _alarm;
    }

    private static Vector3 Food(int i)
    {
        // 原外环四道门各放一份，留出门中心。末门旁有柜脚，B 换侧，C 少退 20 cm。
        var face = NativeRemix.Direction(i);
        float side = (i, NativeRemix.Layout) switch { (3, 1) => -.75f, (3, 2) => .55f, _ => .75f };
        return NativeRemix.Door(i) - face * 1.28f - Vector3.Cross(Vector3.up, face) * side + Vector3.up * .28f;
    }

    internal static bool Contains(Vector3 world)
    {
        var p = world - NativeRemix.Origin;
        if (p.y is < -.35f or > 4.75f)
            return false;
        if (NativeRemix.Layout != 3)
            return p.x is >= 0 and <= 16 && p.z is >= 0 and <= 26;
        return (p.z is >= 6 and <= 16 && p.x is >= -2 and <= 14) ||
            (p.z is >= 16 and <= 26 && p.x is >= 0 and <= 16);
    }

    private static ref Vector3 Rest => ref AccessTools.FieldRefAccess<NewAlarmInteractable, Vector3>(_alarm, "buttonStartPos");
    private static ref Vector3 Velocity => ref AccessTools.FieldRefAccess<NewAlarmInteractable, Vector3>(_alarm, "buttonVelo");

    private static void PlaceAlarm(Vector3 point, Vector3 front)
    {
        var alarm = Object.FindObjectsByType<NewAlarmInteractable>(FindObjectsSortMode.None).SingleOrDefault();
        if (!alarm || !alarm.IsSpawned || alarm.NetworkManager != GameManager.instance.NetworkManager ||
            !alarm.Button || !alarm.Button.IsChildOf(alarm.transform) ||
            !alarm.ButtonTarget || !alarm.ButtonTarget.IsChildOf(alarm.transform) ||
            !alarm.TopText || !alarm.TopText.transform.IsChildOf(alarm.transform) ||
            !alarm.TimeText || !alarm.TimeText.transform.IsChildOf(alarm.transform) || alarm.IsCompletedVar.Value)
            throw new InvalidOperationException("Original alarm or labels unavailable.");
        _alarm = alarm;
        _home = new Pose(alarm.transform.position, alarm.transform.rotation);
        _button = alarm.Button.position;
        _rest = Rest;
        _velocity = Velocity;
        // 原版按钮使用世界坐标弹簧。以真实静止点为基准旋转，进度和网络变量交还原版。
        var turn = Quaternion.LookRotation(-front);
        alarm.transform.SetPositionAndRotation(point, turn * _home.rotation);
        Rest = point + turn * (_rest - _home.position);
        alarm.Button.position = Rest;
        Velocity = Vector3.zero;
        RoomStations.Reveal(new HashSet<Renderer>(alarm.GetComponentsInChildren<Renderer>(true)));
    }

    internal static void Clear()
    {
        if (Anchors is null)
            return;
        try
        {
            if (_alarm)
            {
                _alarm.transform.SetPositionAndRotation(_home.position, _home.rotation);
                if (_alarm.Button)
                    _alarm.Button.position = _button;
                Rest = _rest;
                Velocity = _velocity;
            }
        }
        finally
        {
            _alarm = null;
            if (Anchors)
                Object.Destroy(Anchors.gameObject);
            Anchors = null;
            NativeRemix.Clear();
        }
    }
}
