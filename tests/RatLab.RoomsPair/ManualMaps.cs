using System;
using System.Linq;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Keep these independent of the table in the installed Rooms assembly.
    private static readonly (int Layout, string Module)[] AddedMaps =
    {
        (17, "NativeStormCycle"),
        (22, "NativeMirrorHall"),
        (23, "NativeFloodedBistro"),
        (16, "NativeClosingTime")
    };

    private static bool NewMapsClear() => AddedMaps.All(map =>
        !(bool)Rooms(map.Module, "Active") && !GameObject.Find((string)Rooms(map.Module, "RootName")));

    private static string CheckNewMap(GameObject[] roots, int layout)
    {
        var floor = roots.Single(root => root.name == "Minimap").transform;
        var layers = floor.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name == "RatLab · Floor plan").ToArray();
        int index = -1, pieces = 0, tab = 0;
        Require(!Host || (int)Rooms("RoomsPlugin", "ExpansionChoice") == (Active ? ReorderRoom + 1 : 0),
            "host selection matches the requested restaurant");
        foreach (var map in AddedMaps)
        {
            var selected = map.Layout == layout;
            string name = (string)Rooms(map.Module, "RootName");
            var matches = roots.Where(r => r && r.name == name).ToArray();
            Require((bool)Rooms(map.Module, "Active") == selected && matches.Length == (selected ? 1 : 0),
                map.Module + " root follows the selected map");
            if (!selected)
                continue;

            var root = matches.Single();
            Require(root.activeInHierarchy && !root.GetComponentsInChildren<NetworkObject>(true).Any() &&
                !root.GetComponentsInChildren<Rigidbody>(true).Any(), "manual map uses only local scenery");
            var route = _rooms.GetType("RatLab.Rooms.ShortcutRoute", true);
            index = (int)AccessTools.Method(route, "ManualIndex").Invoke(null, new object[] { ReorderRoom });
            // The Blood Moon keeps every wall and table in place, so its Tab map stays the stock one.
            var layer = layers.SingleOrDefault();
            tab = layer ? layer.sharedMesh.vertexCount : 0;
            Require(index == 10 + Array.IndexOf(AddedMaps, map) && tab % 4 == 0 && (layout == 17 ? !layer :
                tab > 0 && layer.GetComponent<MeshRenderer>().enabled), "manual index and Tab overlay");
            pieces = CheckScenery(root.transform, layout);
        }
        Require(Active ? pieces > 0 : layers.Length == 0 && !GameObject.Find(OpenKitchenRootName),
            "manual scenery and Tab clear on the original restaurant");
        return $" manual={index} pieces={pieces} tab={tab}";
    }

    private static int CheckScenery(Transform root, int layout)
    {
        Transform Group(string name) => root.Find("RatLab · " + name);
        static bool Visible(Transform group) =>
            group && group.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && !r.forceRenderingOff);
        static bool Solid(Transform group) =>
            Visible(group) && group.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger);

        if (layout == 17)
        {
            var dark = Group("Only in the dark");
            var candles = dark.Find("RatLab · Floating candles");
            Require(dark.gameObject.activeSelf == (bool)Rooms("NativeStormCycle", "_blackout") &&
                candles.childCount == 62 && !root.GetComponentsInChildren<Collider>(true).Any() &&
                dark.Find("RatLab · Blood moon lights").GetComponentsInChildren<Light>(true).Length == 12,
                "blood moon floating candles and lights");
            return candles.childCount;
        }
        if (layout == 22)
        {
            var ceiling = Group("Mirrored ceiling");
            int count = Enumerable.Range(0, ceiling.childCount).Count(i => ceiling.GetChild(i).gameObject.activeSelf);
            Require(Visible(ceiling) && count >= 30 && !ceiling.GetComponentsInChildren<Collider>(true).Any(),
                "mirrored ceiling has no solid copies");
            return count;
        }
        if (layout == 23)
        {
            var sheets = new[] { Group("Flood water"), Group("Flood foam") };
            var deck = Group("Flood deck");
            Require(sheets.All(sheet => Visible(sheet) && !sheet.GetComponentsInChildren<Collider>(true).Any()) &&
                !Visible(deck) && deck.GetComponentsInChildren<MeshCollider>().Single().enabled,
                "two water sheets over one hidden rat deck");
            return sheets.Length;
        }
        string[] groups = { "Nested tables", "Chair stack", "Loading ramp" };
        Require(layout == 16 && GameObject.Find(OpenKitchenRootName) && groups.All(name => Solid(Group(name))),
            "closing time uses the open kitchen and three solid furniture groups");
        return groups.Length;
    }
}
