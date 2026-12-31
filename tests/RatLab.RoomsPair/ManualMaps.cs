using System;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static readonly string[] RemovedMapTitles =
    {
        OpenKitchenArchZh, OpenKitchenArchEn,
        GravityLabelZh, GravityLabelEn,
        "血月烛海", "Blood Moon",
        "盗梦镜厅", "Mirror Hall",
        "洪灾跳板厅", "Flooded Bistro",
        "打烊搬家", "Closing Time"
    };

    private static bool IsRemovedMapTitle(string text) =>
        !string.IsNullOrEmpty(text) && Array.IndexOf(RemovedMapTitles, text) >= 0;

    // Keep these independent of the table in the installed Rooms assembly.
    private static readonly (int Layout, string Module, int TabVerts, bool HasSouthAlley)[] AddedMaps =
    {
        (17, "NativeStormCycle", 12, false),
        (22, "NativeMirrorHall", 256, false),
        (23, "NativeFloodedBistro", 284, false),
        (16, "NativeClosingTime", 124, true)
    };

    private static bool NewMapsClear() => AddedMaps.All(map =>
        !(bool)Rooms(map.Module, "Active") && !GameObject.Find((string)Rooms(map.Module, "RootName")));

    private static string CheckNewMap(GameObject[] roots, int layout)
    {
        var floor = roots.Single(root => root.name == "Minimap").transform;
        var quad = floor.Find("Quad");
        var paper = quad.GetComponent<MeshFilter>().sharedMesh;
        var layers = floor.GetComponentsInChildren<MeshFilter>(true).Where(m => m.name == "RatLab · Floor plan").ToArray();
        int titles = floor.GetComponentsInChildren<TextMeshPro>(true)
            .Count(t => t.isActiveAndEnabled && IsRemovedMapTitle(t.text));
        Require(titles == 0, "manual Tab floor plan omits the map title");
        int index = -1, pieces = 0, tab = 0;
        string roomClue = "-";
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
            var overlay = layer.sharedMesh;
            tab = overlay ? overlay.vertexCount : 0;
            var allLabels = layer.GetComponentsInChildren<TextMeshPro>(true);
            var activeLabels = allLabels.Where(t => t.isActiveAndEnabled).ToArray();
            roomClue = activeLabels.Length == 0
                ? "-"
                : string.Join(",", activeLabels.Select(t => t.text.Replace(' ', '_')));
            bool labelOk = map.HasSouthAlley
                ? allLabels.Length == 1 && activeLabels.Length == 1 &&
                  activeLabels[0].text == ExpectedSouthAlleyLabel() &&
                  FlatDistance(activeLabels[0].transform.position, new(4f, 0f, -14.0f)) < .02f
                : allLabels.Length == 0;
            Require(index == 10 + Array.IndexOf(AddedMaps, map) &&
                overlay != null && overlay.name == "RatLab · Floor plan" &&
                tab == map.TabVerts && layer.GetComponent<MeshRenderer>().enabled &&
                labelOk && CheckManualTab(roots, root.transform, quad, paper, overlay.vertices, layout),
                "manual index, Tab geometry and room clues match the selected map");
            pieces = CheckScenery(roots, root.transform, layout);
        }
        Require(Active ? pieces > 0 : layers.Length == 0 && paper && paper.name != "RatLab · Floor plan" &&
            !GameObject.Find(OpenKitchenRootName),
            "manual scenery and Tab clear on the original restaurant");
        return $" manual={index} titles={titles} room={roomClue} pieces={pieces} tab={tab}";
    }

    private static bool CheckManualTab(GameObject[] roots, Transform root, Transform quad, Mesh paper,
        Vector3[] marks, int layout)
    {
        Transform Root(string name) => roots.Single(o => o && o.name == name).transform;
        bool InkAt(float x, float z, float radius) =>
            marks.Any(v => FlatDistance(v, new(x, 0f, z)) < radius);
        int Around(Vector3 center, float radius) =>
            marks.Count(v => FlatDistance(v, center) < radius);

        if (layout == 17)
        {
            return paper && paper.name != "RatLab · Floor plan" && marks.Length == 12 &&
                marks.All(v => v.x is >= 12.0f and <= 13.0f && v.z is >= -15.1f and <= -13.1f) &&
                InkAt(12.75f, -13.25f, .08f) && InkAt(12.20f, -14.05f, .08f) &&
                InkAt(12.85f, -14.05f, .08f) && InkAt(12.30f, -14.95f, .08f);
        }
        if (layout == 22)
        {
            static Vector3 RoundCenter(Transform table)
            {
                var round = table.Find("table_round");
                var mf = round.GetComponent<MeshFilter>();
                return round.TransformPoint(mf.sharedMesh.bounds.center);
            }
            var rt6 = Root("ReadyTable (6)").Find("table_rectangular (3)").GetComponent<MeshRenderer>().bounds.center;
            return paper && paper.name != "RatLab · Floor plan" && marks.Length == 256 &&
                Around(rt6, 1.5f) == 16 &&
                Around(RoundCenter(Root("ReadyTable_2p (2)")), 1.2f) == 80 &&
                Around(RoundCenter(Root("ReadyTable_2p (3)")), 1.2f) == 80 &&
                Around(RoundCenter(Root("ReadyTable_2p (4)")), 1.2f) == 80;
        }
        if (layout == 23)
        {
            var stones = root.Find("RatLab · Stepping stones");
            var boxes = stones.GetComponentsInChildren<BoxCollider>().Where(c => c.enabled && !c.isTrigger).ToArray();
            var decks = Enumerable.Range(1, 6)
                .Select(i => boxes.Single(c => c.name == $"RatLab · Stone {i} deck").bounds).ToArray();
            var corners = new Vector3[]
            {
                new(15.20f, 0f, -10.35f), new(15.20f, 0f, 8.15f),
                new(-5.25f, 0f, -12.20f), new(-5.25f, 0f, 8.15f)
            };
            return paper && paper.name != "RatLab · Floor plan" && marks.Length == 284 &&
                decks.All(deck => Around(deck.center, .45f) >= 32) &&
                corners.All(corner => Around(corner, .75f) == 8);
        }
        if (layout != 16)
            return false;

        bool OutlinePresent(Bounds b) => b.size.x > 0f && b.size.z > 0f &&
            InkAt(b.min.x, b.min.z, .10f) && InkAt(b.max.x, b.max.z, .10f);
        var tableBounds = (Bounds)Rooms("NativeClosingTime", "TableBounds");
        var chairBounds = (Bounds)Rooms("NativeClosingTime", "ChairBounds");
        var rampBounds = (Bounds)Rooms("NativeClosingTime", "RampBounds");
        return paper && paper.name == "RatLab · Floor plan" &&
            CountOpenKitchenTabOpenings(quad, paper, out bool pierUncut) == 4 && pierUncut &&
            marks.Length == 124 && HasOpenKitchenTabInk(marks) &&
            OutlinePresent(tableBounds) && OutlinePresent(chairBounds) && OutlinePresent(rampBounds) &&
            InkAt(11.17f, .34f, .08f) && InkAt(11.17f, 3.08f, .08f) &&
            InkAt(10.79f, 2.60f, .08f) && InkAt(11.55f, 2.60f, .08f);
    }

    private static int CheckScenery(GameObject[] roots, Transform root, int layout)
    {
        Transform Root(string name) => roots.Single(o => o && o.name == name).transform;
        Transform Group(string name) => root.Find("RatLab · " + name);
        static bool Visible(Transform group) =>
            group && group.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && !r.forceRenderingOff);
        static bool Solid(Transform group) =>
            Visible(group) && group.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger);
        static BoxCollider[] Boxes(Transform group) =>
            group.GetComponentsInChildren<BoxCollider>().Where(c => c.enabled && !c.isTrigger).ToArray();
        static bool FlatNear(Transform t, Vector2 target, float tol = .035f) =>
            t && Mathf.Abs(t.position.x - target.x) < tol && Mathf.Abs(t.position.z - target.y) < tol;

        if (layout == 17)
        {
            var candles = Group("Floating candles");
            Require(Visible(candles) && candles.childCount == 62 && !root.GetComponentsInChildren<Collider>(true).Any() &&
                Group("Blood moon lights").GetComponentsInChildren<Light>(true).Length == 11,
                "blood moon floating candles and lights");
            return candles.childCount;
        }
        if (layout == 22)
        {
            var ceiling = Group("Mirrored ceiling");
            int count = Enumerable.Range(0, ceiling.childCount).Count(i => ceiling.GetChild(i).gameObject.activeSelf);
            Require(Visible(ceiling) && count >= 30 && !ceiling.GetComponentsInChildren<Collider>(true).Any() &&
                Group("Mirror lights").GetComponentsInChildren<Light>(true).Length == 7 &&
                FlatNear(Root("ReadyTable_2p (3)"), new(10.71f, 4.15f)) &&
                FlatNear(Root("ReadyTable_2p (4)"), new(8.03f, .65f)),
                "mirrored ceiling has no solid copies");
            return count;
        }
        if (layout == 23)
        {
            var water = Group("Flood water");
            var stones = Group("Stepping stones");
            var boxes = Boxes(stones);
            var decks = Enumerable.Range(1, 6)
                .Select(i => boxes.Single(c => c.name == $"RatLab · Stone {i} deck").bounds).ToArray();
            var altars = Enumerable.Range(1, 6).Select(i => (Vector3)Call("Restaurant", "Place", i)).ToArray();
            var hinge = new Vector3(2f, 0, -4.6f);
            // Measure edge clearance in the floor plane, irrespective of the selected altar and its height.
            static float Gap(Bounds deck, Vector3 point) => FlatDistance(deck.ClosestPoint(point), point);
            Require(Visible(water) && water.childCount == 4 && !water.GetComponentsInChildren<Collider>(true).Any() &&
                Visible(stones) && boxes.Length == 6 &&
                decks.All(deck => Vector3.Distance(deck.size, new Vector3(.54f, .36f, .54f)) < .005f &&
                    Mathf.Abs(deck.max.y - .36f) < .005f && Gap(deck, hinge) >= 1.25f &&
                    altars.All(site => Gap(deck, site) >= 1.10f)) &&
                FlatDistance(decks[2].center, new Vector3(5.80f, 0, -2.52f)) < .025f &&
                Enumerable.Range(1, 5).All(i => FlatDistance(decks[i - 1].center, decks[i].center) is > .54f and < 1.40f),
                "four water panels and six usable decks");
            return decks.Length;
        }
        string[] groups = { "Nested tables", "Chair stack", "Loading ramp" };
        static bool StaticBlocked(Vector3 start, Vector3 direction, float distance) =>
            Physics.RaycastAll(start, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>());
        static Bounds TopBounds(Transform t)
        {
            var rends = t.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            var b = rends[0].bounds;
            for (int i = 1; i < rends.Length; i++)
                b.Encapsulate(rends[i].bounds);
            return b;
        }
        var tableHigh1 = Root("GameObject (4)").Find("table_high (1)");
        var tHighCorners = ProjectedTableCorners(tableHigh1);
        var banquet = TopBounds(Root("BigTable").Find("ReadyTable (12)/table_rectangular (3)"));
        banquet.Encapsulate(TopBounds(Root("BigTable").Find("ReadyTable (13)/table_rectangular (3)")));
        var solids = new[]
        {
            BoundsFootprintXZ(TopBounds(Root("ReadyTable_2p (2)").Find("table_round"))),
            BoundsFootprintXZ(TopBounds(Root("ReadyTable_2p (3)").Find("table_round"))),
            BoundsFootprintXZ(TopBounds(Root("ReadyTable_2p (4)").Find("table_round"))),
            BoundsFootprintXZ(TopBounds(Root("ReadyTable (6)").Find("table_rectangular (3)"))),
            tHighCorners,
            BoundsFootprintXZ(banquet),
            BoundsFootprintXZ((Bounds)Rooms("NativeClosingTime", "TableBounds")),
            BoundsFootprintXZ((Bounds)Rooms("NativeClosingTime", "ChairBounds")),
            BoundsFootprintXZ((Bounds)Rooms("NativeClosingTime", "RampBounds"))
        };
        int overlaps = 0;
        for (int i = 0; i < solids.Length; i++)
            for (int j = i + 1; j < solids.Length; j++)
                if (PolygonsOverlapXZ(solids[i], solids[j]))
                    overlaps++;
        Require(layout == 16 && GameObject.Find(OpenKitchenRootName) && groups.All(name => Solid(Group(name))) &&
            !StaticBlocked(new(-2f, 1.0f, 2.4f), Vector3.forward, 1.2f) &&
            !StaticBlocked(new(1.4f, 1.0f, -3.275f), Vector3.right, 1.2f) &&
            StaticBlocked(new(1.5f, 1.4f, -1.275f), Vector3.right, 1.0f) &&
            FlatNear(Root("ReadyTable_2p (3)"), GravityTable2p3Target) &&
            FlatNear(Root("ReadyTable_2p (4)"), GravityTable2p4Target) &&
            FlatNear(tableHigh1, GravityTableHigh1Target) &&
            tHighCorners.Length == 4 &&
            Vector2.Distance(tHighCorners[0], tHighCorners[1]) > .4f &&
            Vector2.Distance(tHighCorners[1], tHighCorners[2]) > .4f &&
            overlaps == 0,
            "closing time uses the open kitchen and three solid furniture groups");
        return groups.Length;
    }
}
