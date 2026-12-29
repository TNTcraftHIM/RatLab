using System;
using RatLab.Rooms;
using UnityEngine;
using static RatLab.Rooms.NativeRoomComposer;

namespace RatLab.Practice;

/// <summary>两项单人试验共用的封闭房间。中心是地板表面，X 宽 8 米，Z 深 10 米。</summary>
internal static class TrialRoom
{
    internal static Transform BuildShell(Transform root, Vector3 center, string prop)
    {
        var originals = root.gameObject.scene.GetRootGameObjects();
        Transform Find(string name)
        {
            var donor = Array.Find(originals, go => go.name == name);
            return donor ? donor.transform : throw new InvalidOperationException($"Missing trial room part: {name}.");
        }

        var shell = new GameObject("RatLab · Kitchen tiles").transform;
        shell.SetParent(root, false);
        shell.gameObject.AddComponent<SurfaceData>().MySurfaceType = SurfaceType.Tile;
        // 原楼板上下各厚 .10，内侧净高 4.30。水平面延伸到墙背，墙角不留缝。
        Panel(shell, Find("floor (10)"), Quaternion.LookRotation(Vector3.up, Vector3.back),
            center + Vector3.up * 2.15f, new Vector3(8.4f, 4.5f, 10.4f));
        var wall = Find("wall (39)").Find("Plane.021");
        var tiles = wall.Find("Plane.042");
        var skirting = wall.Find("Cube.332");
        foreach (var normal in new[] { Vector3.left, Vector3.right, Vector3.back, Vector3.forward })
        {
            bool side = normal.x != 0;
            var face = center + normal * (side ? 4f : 5f);
            var along = Vector3.Cross(Vector3.up, normal);
            var upright = Quaternion.LookRotation(Vector3.up, along);
            Panel(shell, wall, upright, face + Vector3.up * 2.15f + normal * .10f,
                side ? new Vector3(.20f, 4.4f, 10.4f) : new Vector3(8, 4.4f, .20f));
            Panel(shell, tiles, Quaternion.LookRotation(-normal, along), face + Vector3.up * .86f - normal * .005f,
                side ? new Vector3(.01f, 1.56f, 10) : new Vector3(7.98f, 1.56f, .01f));
            Panel(shell, skirting, upright, face + Vector3.up * .045f - normal * .02f,
                side ? new Vector3(.04f, .09f, 10) : new Vector3(7.92f, .09f, .04f));
        }

        // 保留仓库灯的原生光照与灯泡，不复制开关、声音或脚本。
        var store = new Vector3(-2, 0, -18);
        NativeRoomLights.Build(shell, new Bounds(store + Vector3.up * 2.4f, new Vector3(8, 5.2f, 10)), store, center, 0);
        foreach (string lamp in new[] { "Lamp (6)", "Lamp (13)" })
            foreach (var mesh in Find(lamp).GetComponentsInChildren<MeshRenderer>())
            {
                if (!mesh.enabled || mesh.isPartOfStaticBatch || !mesh.TryGetComponent<MeshFilter>(out var part))
                    continue;
                var bulb = new GameObject(mesh.name);
                bulb.transform.SetParent(shell, false);
                bulb.transform.SetPositionAndRotation(center + (mesh.transform.position - store), mesh.transform.rotation);
                bulb.transform.localScale = mesh.transform.lossyScale;
                bulb.AddComponent<MeshFilter>().sharedMesh = part.sharedMesh;
                var renderer = bulb.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = NativeRoomLights.Materials(mesh);
                renderer.allowOcclusionWhenDynamic = false;
            }
        return Find(prop);
    }
}
