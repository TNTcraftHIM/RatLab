using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>保险箱整体换位。两张纸只改落点，密码、拆分、拾取和开门都沿用原版。</summary>
internal static class SafeStations
{
    private static SafeInteractable _safe;
    private static int _site;
    private static readonly List<(PickUpInteractable Item, Pose Home, Pose Target)> Notes = new(2);
    private static bool _placed;

    // 按网络编号固定两张纸的落点。先后半段由原版 SetTextClientRpc 决定，与这里的次序无关。
    internal static Pose Clue(int site, int index) => (site, index) switch
    {
        (34, 0) => IslandClue(),
        (34, 1) => new(new Vector3(.58f, 1.16f, 1.28f), Quaternion.identity),      // 微波炉前角
        (35, 0) => new(RestaurantMap.Point(1, new Vector3(-11.90f, .707f, -1.22f)),
            RestaurantMap.Turn(1) * Quaternion.Euler(0, 180, 0)), // 办公室沙发左垫
        (35, 1) => new(Restaurant.Place(34) + Vector3.down * .145f,
            RestaurantMap.Turn(34) * Quaternion.Euler(0, 180, 0)), // 矮柜旁地板
        _ => throw new ArgumentOutOfRangeException()
    };

    private static Pose IslandClue()
    {
        var point = new Vector3(-2.90f, 1.16f, -2.75f);
        if (!RestaurantMap.IslandMoved)
            return new(point, Quaternion.identity);

        // 与 NativeOpenKitchen 的餐盘同转，保留纸和读纸站位相对岛台的位置。
        var offset = point - new Vector3(-2.009f, 1.12f, -2.392f);
        var turn = Quaternion.Euler(0, 90, 0);
        return new(new Vector3(-2f, 1.12f, -2.5f) + turn * offset, turn);
    }

    internal static bool Prepare(int site)
    {
        Notes.Clear();
        _safe = null;
        _placed = false;
        _site = site;
        if (site is 0 or 33)
            return true;
        if (site is not (34 or 35))
            return false;

        var safe = Object.FindAnyObjectByType<SafeInteractable>();
        if (!Ready(safe) || !safe.DoorTransform || !safe.DoorTransform.IsChildOf(safe.transform) ||
            !safe.DoorCollider || !safe.DoorCollider.transform.IsChildOf(safe.transform) ||
            !safe.LightRenderer || !safe.LightRenderer.transform.IsChildOf(safe.transform))
            return false;
        var buttons = safe.GetComponentsInChildren<SafeButtonInteractable>(true);
        if (buttons.Length != 9)
            return false;
        foreach (var key in buttons)
            if (!key.NumberText || !key.NumberText.transform.IsChildOf(key.transform) ||
                !key.transform.IsChildOf(safe.DoorTransform) || !key.GetComponent<Collider>())
                return false;

        _safe = safe;
        if (!safe.IsHost)
            return true;
        // 未抽到这个任务时没有便签。客机只接收原版联网刚体，不等本机看见便签才搬箱子。
        var papers = Object.FindObjectsByType<PostIt>(FindObjectsSortMode.None);
        if (papers.Length == 0 && !GameManager.instance.ChosenGoalsContains(GameGoal.OpenSafe))
            return true;
        if (papers.Length != 2 || !Ready(papers[0]) || !Ready(papers[1]))
            return false;
        Array.Sort(papers, (a, b) => a.NetworkObjectId.CompareTo(b.NetworkObjectId));
        for (int i = 0; i < papers.Length; i++)
        {
            var paper = papers[i];
            var item = paper.GetComponent<PickUpInteractable>();
            if (!Ready(item) || !paper.TryGetComponent<Rigidbody>(out var body) ||
                !paper.GetComponent<NetworkTransform>() || paper.Texts == null || paper.Texts.Count != 4)
                return false;
            Notes.Add((item, new Pose(body.position, body.rotation), Clue(site, i)));
        }
        return true;
    }

    private static bool Ready(NetworkBehaviour item) =>
        item && item.IsSpawned && item.NetworkManager == NetworkManager.Singleton;

    internal static void Move(Action<Transform, Vector3, Quaternion> move)
    {
        if (!_safe)
            return;
        move(_safe.transform, Restaurant.Place(_site), Restaurant.Rotation(_site));
        _placed = true;
        foreach (var note in Notes)
            Restaurant.MoveUnused(note.Item, note.Target);
    }

    // Restaurant 恢复箱体和剔除组。已被拿过的纸即使放下，也留在玩家放置的位置。
    internal static void Restore(bool host)
    {
        if (host && _placed)
            foreach (var note in Notes)
                Restaurant.MoveUnused(note.Item, note.Home);
        Notes.Clear();
        _safe = null;
        _placed = false;
        _site = 0;
    }

    internal static Vector3 Feet(int site) => site == 33
        ? new Vector3(5.33f, .344f, -8.419f)
        : Restaurant.Place(site) + RestaurantMap.Turn(site) * new Vector3(0, -.164f, .40f);

    internal static bool Focus(RatController rat, int site)
    {
        if (site is not (33 or 34 or 35))
            return false;
        var face = Restaurant.Rotation(site) * new Vector3(1, .08f, .07f);
        rat.TeleportTo(Feet(site) + Vector3.up * .125f, Quaternion.LookRotation(face));
        return true;
    }
}
