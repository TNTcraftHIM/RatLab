using System;
using HarmonyLib;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Advanced;

/// <summary>整组搬动滴滤机、插线和原插座。原版唯一的药片仍由持物系统管理。</summary>
internal static class CoffeeStations
{
    private static (PickUpInteractable Item, Pose Home, int Site) _pill;

    internal static bool TryPlace(int coffeeSite, int pillSite, Action<Transform, Vector3, Quaternion> move)
    {
        if (coffeeSite is not (0 or 19 or 20 or 21) || pillSite is not (0 or 22 or 23 or 24))
            return false;
        if (coffeeSite is 0 or 19)
            return true;
        var machine = Object.FindAnyObjectByType<CoffeeMachineInteractable>();
        if (!Ready(machine))
            return false;

        var root = machine.transform;
        while (root && root.name != "moccamaster")
            root = root.parent;
        var plug = GameObject.Find("PlugWithCord (2)");
        var outlet = GameObject.Find("Outlet (12)");
        var pot = coffeeSite == 21 ? GameObject.Find("soup_pan") : null;
        var cord = plug ? plug.GetComponentInChildren<CordMaker>() : null;
        var socket = outlet ? outlet.GetComponent<Electrocuter>() : null;
        if (!root || !machine.transform.Find("PillCollider") ||
            !cord || cord.transform.childCount == 0 || !Ready(socket) || !socket.TriggerCollider ||
            !socket.TriggerCollider.transform.IsChildOf(socket.transform) ||
            plug.scene != root.gameObject.scene || outlet.scene != plug.scene ||
            (coffeeSite == 21 && (!pot || pot.scene != plug.scene || !pot.GetComponent<MeshCollider>() ||
                pot.GetComponentInChildren<NetworkObject>(true) || pot.GetComponentInChildren<Rigidbody>(true))))
            return false;

        var anchor = root.position;
        var target = Restaurant.Place(coffeeSite);
        var turn = Restaurant.Rotation(coffeeSite);
        // 插头、电线节点和触发区保持与机身的相对位置，避免在原房间留下悬空电线。
        var wire = cord.transform;
        if (Vector3.Distance(outlet.transform.position, plug.transform.position) > .10f ||
            Vector3.Distance(wire.GetChild(wire.childCount - 1).position, anchor) > .4f)
            return false;
        move(plug.transform, target + turn * (plug.transform.position - anchor), turn);
        move(outlet.transform, target + turn * (outlet.transform.position - anchor), turn);
        if (pot)
            move(pot.transform, new Vector3(-5.355f, 1.807f, -5.54f), Quaternion.identity);
        move(root, target, turn);
        return true;
    }

    private static bool Ready(NetworkBehaviour item) =>
        item && item.IsSpawned && ReferenceEquals(item.NetworkManager, NetworkManager.Singleton);

    private static PickUpInteractable FindPill()
    {
        var marker = Object.FindAnyObjectByType<SleepingPill>();
        var pickup = marker ? marker.GetComponent<PickUpInteractable>() : null;
        return Ready(pickup) && pickup.ItemId == "pill" && pickup.GetComponent<RespawnIfBelowMap>() &&
            pickup.GetComponent<NetworkTransform>() && pickup.GetComponent<Rigidbody>() ? pickup : null;
    }

    // 仅在整套布局提交后执行一次。换桌但药片未换位时，保留它当前的物理状态。
    internal static void PlacePill(int site, bool host)
    {
        bool moving = site is 23 or 24;
        // 药片可能未生成或已在原生交付中销毁。缺药不撤销其它机关，也不补出新药。
        var item = moving ? FindPill() : _pill.Item;
        if (!item)
        {
            _pill = default;
            return;
        }
        if (_pill.Item == item && _pill.Site == site)
            return;
        var respawn = item.GetComponent<RespawnIfBelowMap>();
        if (!respawn)
        {
            _pill = default;
            return;
        }
        ref Vector3 spawn = ref AccessTools.FieldRefAccess<RespawnIfBelowMap, Vector3>(respawn, "spawnPos");
        var home = _pill.Item == item ? _pill.Home : new Pose(spawn, item.transform.rotation);
        var point = moving ? Restaurant.Place(site) : home.position;
        spawn = point;
        _pill = moving ? (item, home, site) : default;
        if (host)
            Restaurant.MoveUnused(item, new Pose(point, home.rotation));
    }
}
