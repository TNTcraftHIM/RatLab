using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>电视、录像机和承台按同一旋转搬移。可拾取的录像带由原版联网刚体同步。</summary>
internal static class TVStations
{
    private static readonly List<Transform> Parts = new();
    private static PlayTapeInteractable _player;
    private static PickUpInteractable _tape;
    private static Pose _home;
    private static Vector3 _respawn;
    private static int _tvSite, _tapeSite;
    private static bool _placed;

    internal static bool Prepare(int tv, int tape)
    {
        Parts.Clear();
        _player = null;
        _tape = null;
        _tvSite = tv;
        _tapeSite = tape;
        _placed = false;
        if (tv is not (0 or 25 or 26) || tape is not (0 or 28 or 29 or 30))
            return false;
        if (tv != 26 && tape is not (29 or 30))
            return true;
        var play = Object.FindAnyObjectByType<PlayTapeInteractable>();
        if (!play || !play.IsSpawned || play.NetworkManager != NetworkManager.Singleton)
            return false;
        _player = play;
        if (tv == 26 && !FindParts(play))
            return false;

        // 原版没抽到此目标时停用 VHSPickup。插带后它会被消耗，不能让一次 Despawn 使整套布局失效。
        if (tape is not (29 or 30) || play.TapeInsertedVar.Value)
            return true;
        var haunted = Object.FindAnyObjectByType<HauntedTape>();
        if (!haunted)
            return true;
        var item = haunted.GetComponent<PickUpInteractable>();
        if (!item || item.ItemId != "tape" || !item.IsSpawned || item.NetworkManager != NetworkManager.Singleton ||
            !item.GetComponent<Rigidbody>() || !item.GetComponent<NetworkTransform>() ||
            !item.GetComponent<RespawnIfBelowMap>())
            return false;
        _tape = item;
        return true;
    }

    private static bool FindParts(PlayTapeInteractable play)
    {
        if (!play.HauntedTapePlane || !play.LightObject || !play.SoundEmitter ||
            !Child(play.TapeDoor) || !Child(play.Tape) || !Child(play.TapeStart) || !Child(play.TapeTarget) ||
            !Child(play.SoundEmitter.transform))
            return false;
        var screen = play.HauntedTapePlane.transform.root;
        var table = GameObject.Find("table_small");
        var cord = GameObject.Find("PlugWithCord (1)");
        var outlet = GameObject.Find("Outlet (2)");
        if (screen.name != "Tv (1)" || !play.LightObject.transform.IsChildOf(screen) ||
            !table || !table.GetComponent<MeshCollider>() || !cord || !cord.transform.Find("stekker1/Cord") ||
            !outlet || !outlet.TryGetComponent<Electrocuter>(out var socket) || !socket.IsSpawned ||
            !socket.TriggerCollider || !socket.TriggerCollider.transform.IsChildOf(outlet.transform))
            return false;
        Parts.Add(play.transform);
        Parts.Add(screen);
        Parts.Add(table.transform);
        Parts.Add(cord.transform);
        Parts.Add(outlet.transform);
        // 房主在 InitializeWorld 结束时先搬电视，原版随后才在 InitLevel 启用节日物件。
        // 连同暂时隐藏的礼物和碰撞体一起搬，显隐仍由 UpdateTheme 控制。
        foreach (var group in Object.FindObjectsByType<SetActiveBasedOnTheme>(
            FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (group.name != "ActiveForHolidays" || group.gameObject.scene != play.gameObject.scene)
                continue;
            var present = group.transform.Find("gift2 (7)");
            if (present)
                Parts.Add(present);
            break;
        }
        // 不移动静态名字相同、却不在原办公室电视旁的对象。
        foreach (var part in Parts)
            if (part.gameObject.scene != play.gameObject.scene ||
                (part.position - play.transform.position).sqrMagnitude > 1.6f)
                return false;
        return true;

        bool Child(Transform t) => t && t.IsChildOf(play.transform);
    }

    internal static void Move(Action<Transform, Vector3, Quaternion> move)
    {
        if (_tvSite == 26)
        {
            var pivot = _player.transform.position;
            var destination = Restaurant.Place(_tvSite);
            var turn = Restaurant.Delta(25, _tvSite);
            foreach (var part in Parts)
                move(part, destination + turn * (part.position - pivot), turn);
            FollowSound();
        }
        if (!_tape)
            return;
        _home = new Pose(_tape.transform.position, _tape.transform.rotation);
        _respawn = SpawnPoint(_tape);
        _placed = true;
        // 新点保持标签朝上，站点角是绝对偏航。原鼠窝的卡带靠墙竖放，恢复要保留原始倾角。
        var point = Restaurant.Place(_tapeSite);
        SpawnPoint(_tape) = point;
        Restaurant.MoveUnused(_tape, new Pose(point, Restaurant.Rotation(_tapeSite)));
    }

    // Restaurant 先还原静态物件，再调用这里处理音源和独立消耗品。不抢回已由玩家拿走的卡带。
    internal static void Restore(bool host)
    {
        if (_tvSite == 26)
            FollowSound();
        if (_placed && _tape && _tape.GetComponent<RespawnIfBelowMap>())
        {
            SpawnPoint(_tape) = _respawn;
            if (host)
                Restaurant.MoveUnused(_tape, _home);
        }
        _player = null;
        _tape = null;
        _tvSite = _tapeSite = 0;
        _placed = false;
        Parts.Clear();
    }

    private static void FollowSound()
    {
        if (_player && _player.SoundEmitter && _player.SoundEmitter.IsPlaying())
            _player.SoundEmitter.EventInstance.set3DAttributes(
                FMODUnity.RuntimeUtils.To3DAttributes(_player.SoundEmitter.transform));
    }

    private static ref Vector3 SpawnPoint(PickUpInteractable item) =>
        ref AccessTools.FieldRefAccess<RespawnIfBelowMap, Vector3>(
            item.GetComponent<RespawnIfBelowMap>(), "spawnPos");

    // 巡览使用原生触发箱，站在录像机前方地面；录像带旁留出可以实际拾取的位置。
    internal static bool Focus(RatController rat, int site)
    {
        if (site is 25 or 26)
        {
            var play = Object.FindAnyObjectByType<PlayTapeInteractable>();
            if (!play)
                return false;
            var feet = play.transform.position + play.transform.right * .83f;
            feet.y = .125f;
            rat.TeleportTo(feet, Quaternion.LookRotation(Vector3.up - play.transform.right));
            return true;
        }
        if (site is not (28 or 29 or 30))
            return false;
        var face = site == 28 ? Vector3.back : RestaurantMap.Turn(site) * Vector3.forward;
        var floor = site switch { 29 => .3827f, 30 => .7635f, _ => 0f };
        var point = Restaurant.Place(site) - face * .235f;
        point.y = floor + .125f;
        rat.TeleportTo(point, Quaternion.LookRotation(face - Vector3.up * .5f));
        return true;
    }
}
