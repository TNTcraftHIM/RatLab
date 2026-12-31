using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    // Keep these independent of the table in the installed Rooms assembly.
    private static readonly (int Layout, string Module, string Label)[] AddedMaps =
    {
        (17, "NativeStormCycle", "血月烛海"),
        (21, "NativeColossalBanquet", "巨人宴厅"),
        (22, "NativeMirrorHall", "盗梦镜厅"),
        (23, "NativeFloodedBistro", "洪灾跳板厅"),
        (16, "NativeClosingTime", "打烊搬家")
    };

    private static bool NewMapsClear() => AddedMaps.All(map =>
        !(bool)Rooms(map.Module, "Active") && !GameObject.Find((string)Rooms(map.Module, "RootName")));

    private static string CheckNewMap(GameObject[] roots, int layout)
    {
        var floor = roots.Single(root => root.name == "Minimap").transform;
        var layers = floor.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name == "RatLab · Floor plan").ToArray();
        int index = -1, pieces = 0, tab = 0;
        string label = "-";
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
            var layer = layers.Single();
            tab = layer.sharedMesh.vertexCount;
            label = layer.GetComponentsInChildren<TextMeshPro>().Single(t => t.isActiveAndEnabled && t.text == map.Label).text;
            Require(index == ReorderRoom - 8 && tab > 0 && tab % 4 == 0 && layer.GetComponent<MeshRenderer>().enabled,
                "manual index and labelled Tab overlay");
            pieces = CheckScenery(root.transform, layout);
        }
        Require(Active ? pieces > 0 : layers.Length == 0 && !GameObject.Find(OpenKitchenRootName),
            "manual scenery and Tab clear on the original restaurant");
        return $" manual={index} label={label} pieces={pieces} tab={tab}";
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
            var candles = Group("Floating candles");
            Require(Visible(candles) && candles.childCount == 52 && !root.GetComponentsInChildren<Collider>(true).Any() &&
                Group("Blood moon lights").GetComponentsInChildren<Light>(true).Length == 8,
                "blood moon floating candles and lights");
            return candles.childCount;
        }
        if (layout == 21)
        {
            var tables = Group("Colossal tables");
            bool Table(string side, float x, float z)
            {
                string name = "RatLab · Colossal table " + side;
                var frame = tables.Find(name + "/" + name + " collider");
                var body = frame.Find("Table body").GetComponent<BoxCollider>();
                var cap = frame.Find("Anti-climb cap").GetComponent<BoxCollider>();
                return body.enabled && !body.isTrigger && cap.enabled && !cap.isTrigger &&
                    Vector3.Distance(body.bounds.center, new Vector3(x, 1.02f, z)) < .025f &&
                    Vector3.Distance(body.bounds.size, new Vector3(1.40f, 2.04f, 2f)) < .025f &&
                    Mathf.Abs(cap.bounds.max.y - 4.02f) < .025f;
            }
            Require(tables && tables.childCount == 2 && Solid(tables.GetChild(0)) && Solid(tables.GetChild(1)) &&
                Table("West", 6.12f, 1.66f) && Table("East", 9.85f, 1.94f) &&
                Solid(Group("Giant catwalk")), "two giant tables and a solid catwalk");
            return tables.childCount;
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
            var water = Group("Flood water");
            var stones = Group("Stepping stones");
            var decks = stones.GetComponentsInChildren<BoxCollider>().Where(c => c.enabled && !c.isTrigger).ToArray();
            // The third deck was moved west to clear the sixth altar. Check the actual collider.
            var third = decks.Single(c => c.name == "RatLab · Stone 3 deck").bounds;
            Require(Visible(water) && water.childCount == 4 && !water.GetComponentsInChildren<Collider>(true).Any() &&
                Visible(stones) && decks.Length == 6 &&
                decks.All(c => Vector3.Distance(c.bounds.size, new Vector3(.54f, .36f, .54f)) < .005f &&
                    Mathf.Abs(c.bounds.max.y - .36f) < .005f) &&
                Vector3.Distance(third.center, new Vector3(5.80f, .18f, -2.85f)) < .005f,
                "four water panels and six usable decks");
            return decks.Length;
        }
        string[] groups = { "Nested tables", "Chair stack", "Loading ramp" };
        Require(layout == 16 && GameObject.Find(OpenKitchenRootName) && groups.All(name => Solid(Group(name))),
            "closing time uses the open kitchen and three solid furniture groups");
        return groups.Length;
    }
}
