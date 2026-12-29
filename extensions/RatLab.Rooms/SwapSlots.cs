using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Rooms;

/// <summary>门外的路标、地板下的鼠洞和小地图文字不在搬动的室内物件树上。</summary>
[HarmonyPatch]
internal static class SwapSlots
{
    private static readonly List<(Transform Marker, Quaternion Local)> Circles = new();
    private static DirectionPostit _west, _south;
    private static TeleportTube _basement;
    internal static event Action Restoring;
    internal static void RestoreTasks() => Restoring?.Invoke();

    internal static void Select(NativeReorder.Plan plan)
    {
        // 地图确认与任务帧使用不同的网络通道。首帧抢先时只让客机撤销静态摆位，
        // 后续任务帧会在已搬动的家具上重试。可拾取物的位置始终由房主同步。
        if (!GameManager.instance.IsHost)
            RestoreTasks();
        if (!NativeReorder.BackRoomsSwapped)
            return;
        Transform office = null, storage = null;
        DirectionPostit west = null, south = null;
        TeleportTube basement = null;
        foreach (var root in plan.Roots)
        {
            switch (root.name)
            {
                case "Minimap":
                    // 两个标签使用原版 LocSetter，交换锚点即可保留即时切换语言。
                    office = root.transform.Find("Text (TMP)");
                    storage = root.transform.Find("Text (TMP) (2)");
                    break;
                case "DirectionPostit (2)":
                    west = root.GetComponent<DirectionPostit>();
                    break;
                case "DirectionPostit (1)":
                    south = root.GetComponent<DirectionPostit>();
                    break;
                case "TeleportTube_Short (9)":
                    basement = root.GetComponent<TeleportTube>();
                    break;
                case "TeleportTube_Short (6)" or "TeleportTube_Short (8)" or "TeleportTube_Short (13)":
                    var marker = root.GetComponentInChildren<MapCircle>(true);
                    if (marker)
                        Circles.Add((marker.transform, marker.transform.localRotation));
                    break;
            }
        }
        if (!office || !storage || !west || !south || !basement || Circles.Count != 3 ||
            west.Location != Location.BackOffice || south.Location != Location.StorageRoom ||
            basement.MyLocation != Location.StorageRoom)
            throw new InvalidOperationException("Restaurant room signs or nest markers changed.");
        // 两处标签向北让出新仓库的笼位和新办公室固定的地下鼠窝。
        plan.Move(office, storage.position + Vector3.forward, Quaternion.identity);
        plan.Move(storage, office.position + Vector3.forward * 1.3f, Quaternion.identity);
        _west = west;
        _south = south;
        _basement = basement;
        _west.Location = Location.StorageRoom;
        _south.Location = Location.BackOffice;
        // LinkTeleporters 在 InitLevel 之前按 MyLocation 选不同房间，并将地名写在鼠窝的纸上。
        _basement.MyLocation = Location.BackOffice;
    }

    internal static void Place()
    {
        if (!_west)
            return;
        _west.UpdateText();
        _south.UpdateText();
        // 原版 MapCircle.Awake 只在创建时设一次朝向。父管换房后，图例仍须正向朝上。
        foreach (var (marker, _) in Circles)
            if (marker)
                marker.rotation = Quaternion.Euler(90f, 0f, 0f);
    }

    // 原版换语言只清地点缓存。固定路标开场一秒后不再自行刷新，鼠窝便签另由管口更新。
    [HarmonyPostfix, HarmonyPatch(typeof(DirectionPostit), "ResetText")]
    private static void TranslateSign(DirectionPostit __instance)
    {
        if (__instance && __instance.isActiveAndEnabled && (__instance == _west || __instance == _south))
            __instance.UpdateText();
    }

    internal static void Reset()
    {
        try
        {
            RestoreTasks();
        }
        finally
        {
            foreach (var (marker, local) in Circles)
                if (marker)
                    marker.localRotation = local;
            Circles.Clear();
            if (_basement)
                _basement.MyLocation = Location.StorageRoom;
            if (_west)
            {
                _west.Location = Location.BackOffice;
                if (_west.isActiveAndEnabled)
                    _west.UpdateText();
            }
            if (_south)
            {
                _south.Location = Location.StorageRoom;
                if (_south.isActiveAndEnabled)
                    _south.UpdateText();
            }
            _west = _south = null;
            _basement = null;
        }
    }
}
