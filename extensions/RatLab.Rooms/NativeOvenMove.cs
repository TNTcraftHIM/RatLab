using System;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Rooms;

/// <summary>将储藏室的真机移到原箱堆的副本上。原炉门有自己的网络对象，仍随炉体根一起转。</summary>
internal static class NativeOvenMove
{
    internal static Transform Place(Transform storage, Action<Transform, Vector3, Quaternion> move)
    {
        // 每侧两只倒扣的箱子。四只炉脚分别落在 9 和 12 上，保留原来两侧的高度差。
        if (!Crate("kratje (8)", new Vector3(-5.3629f, .377f, -18.7156f)) ||
            !Crate("kratje (9)", new Vector3(-5.3596f, .862f, -18.708f)) ||
            !Crate("kratje (11)", new Vector3(-5.36f, .365f, -17.627f)) ||
            !Crate("kratje (12)", new Vector3(-5.36f, .85f, -17.747f)))
            return null;

        var root = StorageOven(storage);
        if (!root)
            return null;
        var plug = GameObject.Find("/PlugWithCord (3)");
        var outlet = GameObject.Find("/Outlet (13)");
        var cord = plug ? plug.GetComponentInChildren<CordMaker>() : null;
        var socket = outlet ? outlet.GetComponent<Electrocuter>() : null;
        if (!cord || cord.transform.childCount == 0 || !Ready(socket) || !socket.TriggerCollider ||
            !socket.TriggerCollider.transform.IsChildOf(socket.transform) ||
            plug.scene != root.gameObject.scene || outlet.scene != plug.scene ||
            Vector3.Distance(outlet.transform.position, plug.transform.position) > .10f ||
            Vector3.Distance(cord.transform.GetChild(cord.transform.childCount - 1).position, root.position) > .4f)
            return null;

        // Structure 的局部坐标就是原房的世界坐标。沿用整间房的变换，保留原件的偏角和插头镜像。
        move(root, storage.TransformPoint(root.position), storage.rotation);
        move(plug.transform, storage.TransformPoint(plug.transform.position), storage.rotation);
        move(outlet.transform, storage.TransformPoint(outlet.transform.position), storage.rotation);
        return root;

        bool Crate(string name, Vector3 point)
        {
            var copy = storage.Find("RatLab · " + name);
            return copy && copy.gameObject.activeInHierarchy && (copy.localPosition - point).sqrMagnitude < .0001f &&
                copy.TryGetComponent<MeshRenderer>(out var mesh) && mesh.enabled && Solid(copy);
        }
    }

    private static Transform StorageOven(Transform storage)
    {
        var timers = Object.FindObjectsByType<MicrowaveTimerInteractable>(FindObjectsSortMode.None);
        if (timers.Length != 2)
            return null;
        Transform found = null;
        foreach (var timer in timers)
        {
            var root = timer.transform.root;
            if (root.gameObject.scene != storage.gameObject.scene || !Ready(timer) || !Ready(timer.MicrowaveDoor) ||
                !timer.MicrowaveDoor.transform.IsChildOf(root))
                return null;
            if (root.name == "Microwave")
                continue;
            if (found || root.name != "Microwave (1)" ||
                (root.position - new Vector3(-5.27f, 1.133f, -18.315f)).sqrMagnitude > .0001f ||
                timer.DialTransform != timer.transform || !Solid(timer) || !Solid(timer.MicrowaveDoor) ||
                !Solid(root.Find("microwave")) || root.GetComponentInChildren<NetworkTransform>(true))
                return null;
            found = root;
        }
        return found;
    }

    private static bool Solid(Component part) =>
        part && part.TryGetComponent<MeshCollider>(out var solid) && solid.enabled && !solid.isTrigger && solid.sharedMesh;

    private static bool Ready(NetworkBehaviour part) =>
        part && part.IsSpawned && part.NetworkManager == NetworkManager.Singleton;
}
