using System;
using System.Collections.Generic;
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
        "打烊搬家", "Closing Time",
        "没画完的餐厅", "Unfinished Diner"
    };

    private static bool IsRemovedMapTitle(string text) =>
        !string.IsNullOrEmpty(text) && Array.IndexOf(RemovedMapTitles, text) >= 0;

    // Style-resilient view of the Tab floor-plan layer: works for both line-quad outlines and
    // borderless filled blocks/disks, across one or multiple child MeshRenderer layers.
    private sealed class TabGeometry
    {
        internal readonly Vector2[] Verts;
        internal readonly (Vector2 A, Vector2 B, Vector2 C)[] Tris;
        internal readonly int TotalVerts;
        internal readonly bool StyleOk;

        private TabGeometry(Vector2[] verts, (Vector2 A, Vector2 B, Vector2 C)[] tris, int totalVerts, bool styleOk)
        {
            Verts = verts;
            Tris = tris;
            TotalVerts = totalVerts;
            StyleOk = styleOk;
        }

        internal static TabGeometry Capture(Transform ink, int expectedLayer)
        {
            if (!ink)
                return new(Array.Empty<Vector2>(), Array.Empty<(Vector2, Vector2, Vector2)>(), 0, true);
            var filters = ink.GetComponentsInChildren<MeshFilter>(true)
                .Where(mf => mf && mf.sharedMesh && mf.gameObject.activeInHierarchy)
                .ToArray();
            if (filters.Length == 0)
                return new(Array.Empty<Vector2>(), Array.Empty<(Vector2, Vector2, Vector2)>(), 0, true);

            var verts = new List<Vector2>();
            var tris = new List<(Vector2, Vector2, Vector2)>();
            int totalVerts = 0;
            bool styleOk = true;
            var block = new MaterialPropertyBlock();
            foreach (var mf in filters)
            {
                var mesh = mf.sharedMesh;
                totalVerts += mesh.vertexCount;
                if (!mf.TryGetComponent<MeshRenderer>(out var mr) || !mr.enabled || mr.forceRenderingOff ||
                    !mr.sharedMaterial || mf.gameObject.layer != expectedLayer)
                    styleOk = false;
                else
                {
                    if (mr.HasPropertyBlock())
                    {
                        mr.GetPropertyBlock(block);
                        foreach (string prop in new[] { "_UnlitColor", "_BaseColor", "_Color" })
                        {
                            var col = block.GetColor(prop);
                            if (col.r + col.g + col.b + col.a > 0f &&
                                (col.a < .2f || Mathf.Max(col.r, Mathf.Max(col.g, col.b)) < .2f))
                                styleOk = false;
                        }
                    }
                    var colors = mesh.colors;
                    if (colors is { Length: > 0 } &&
                        colors.Any(c => c.a < .2f || Mathf.Max(c.r, Mathf.Max(c.g, c.b)) < .2f))
                        styleOk = false;
                }
                var rawVerts = mesh.vertices;
                var world2 = new Vector2[rawVerts.Length];
                for (int i = 0; i < rawVerts.Length; i++)
                {
                    var w = mf.transform.TransformPoint(rawVerts[i]);
                    world2[i] = new Vector2(w.x, w.z);
                    verts.Add(world2[i]);
                }
                var indices = mesh.triangles;
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    var a = world2[indices[i]];
                    var b = world2[indices[i + 1]];
                    var c = world2[indices[i + 2]];
                    float area2 = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
                    if (area2 > 1e-6f)
                        tris.Add((a, b, c));
                }
            }
            return new(verts.ToArray(), tris.ToArray(), totalVerts, styleOk && tris.Count > 0);
        }

        private static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        private static float TriDistance(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a);
            float d2 = Cross(c - b, p - b);
            float d3 = Cross(a - c, p - c);
            bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
            bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
            if (!(hasNeg && hasPos))
                return 0f;
            return Mathf.Min(SegmentDistance(p, a, b),
                Mathf.Min(SegmentDistance(p, b, c), SegmentDistance(p, c, a)));
        }

        internal bool HitPoint(Vector2 p, float tol)
        {
            for (int i = 0; i < Tris.Length; i++)
                if (TriDistance(p, Tris[i].A, Tris[i].B, Tris[i].C) <= tol)
                    return true;
            return false;
        }

        internal bool PassageClear(Vector2 p, float clearRadius) => !HitPoint(p, clearRadius);

        internal bool MatchesQuadShape(Vector2[] corners, float tol = .18f)
        {
            if (corners.Length != 4)
                return false;
            for (int i = 0; i < 4; i++)
            {
                if (!HitPoint(corners[i], tol))
                    return false;
                var mid = (corners[i] + corners[(i + 1) % 4]) * .5f;
                if (!HitPoint(mid, tol))
                    return false;
            }
            return true;
        }

        internal bool MatchesOrientedQuadShape(Vector2[] corners, float searchRadius, float tol = .16f)
        {
            if (!MatchesQuadShape(corners, tol))
                return false;
            var center = (corners[0] + corners[2]) * .5f;
            var localVerts = Verts.Where(v => Vector2.Distance(v, center) < searchRadius).ToArray();
            if (localVerts.Length < 4)
                return false;
            float sign = Cross(corners[1] - corners[0], corners[2] - corners[0]) >= 0f ? 1f : -1f;
            foreach (var v in localVerts)
            {
                for (int i = 0; i < 4; i++)
                {
                    var edge = corners[(i + 1) % 4] - corners[i];
                    float len = edge.magnitude;
                    if (len < 1e-6f)
                        continue;
                    var inward = new Vector2(-edge.y, edge.x) * (sign / len);
                    if (Vector2.Dot(v - corners[i], inward) < -tol)
                        return false;
                }
            }
            return true;
        }

        internal bool MatchesCircleShape(Vector2 center, float radius, float tol = .16f)
        {
            for (int k = 0; k < 8; k++)
            {
                float rad = k * (Mathf.PI * .25f);
                var rim = center + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * radius;
                if (!HitPoint(rim, tol))
                    return false;
            }
            var localVerts = Verts.Where(v => Vector2.Distance(v, center) < radius + .35f).ToArray();
            return localVerts.Length >= 12 && localVerts.All(v => Vector2.Distance(v, center) <= radius + tol);
        }
    }

    // Keep these independent of the table in the installed Rooms assembly.
    private static readonly (int Layout, string Module, bool RequiresInk, bool HasSouthAlley)[] AddedMaps =
    {
        (17, "NativeStormCycle", false, false),
        (22, "NativeMirrorHall", true, false),
        (23, "NativeFloodedBistro", true, false),
        (16, "NativeClosingTime", true, true)
    };

    private static bool NewMapsClear() => AddedMaps.All(map =>
        !(bool)Rooms(map.Module, "Active") && !GameObject.Find((string)Rooms(map.Module, "RootName")));

    private static string CheckNewMap(GameObject[] roots, int layout)
    {
        var floor = roots.Single(root => root.name == "Minimap").transform;
        var quad = floor.Find("Quad");
        var paper = quad.GetComponent<MeshFilter>().sharedMesh;
        var layers = floor.GetComponentsInChildren<Transform>(true).Where(t => t.name == "RatLab · Floor plan").ToArray();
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
            var ink = layers.Length == 1 ? layers[0] : null;
            var geom = TabGeometry.Capture(ink, quad.gameObject.layer);
            tab = geom.TotalVerts;
            var allLabels = ink ? ink.GetComponentsInChildren<TextMeshPro>(true) : Array.Empty<TextMeshPro>();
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
                layers.Length <= 1 && (!map.RequiresInk || layers.Length == 1) &&
                geom.StyleOk && (!map.RequiresInk || (tab > 0 && geom.Tris.Length > 0)) &&
                labelOk && CheckManualTab(roots, root.transform, quad, paper, geom, layout),
                "manual index, Tab geometry and room clues match the selected map");
            pieces = CheckScenery(roots, root.transform, layout);
        }
        Require(Active ? pieces > 0 : layers.Length == 0 && paper && paper.name != "RatLab · Floor plan" &&
            !GameObject.Find(OpenKitchenRootName),
            "manual scenery and Tab clear on the original restaurant");
        return $" manual={index} titles={titles} room={roomClue} pieces={pieces} tab={tab}";
    }

    private static bool CheckManualTab(GameObject[] roots, Transform root, Transform quad, Mesh paper,
        TabGeometry tab, int layout)
    {
        Transform Root(string name) => roots.Single(o => o && o.name == name).transform;

        if (layout == 17)
        {
            // Blood Moon keeps the stock restaurant walls uncut; after #15570 removes the SE corner bolt,
            // zero ink is valid, and any legacy SE corner icon must stay inside the empty SE margin.
            return paper && paper.name != "RatLab · Floor plan" &&
                (tab.TotalVerts == 0 ||
                 (tab.Tris.Length > 0 &&
                  tab.Verts.All(v => v.x is >= 12.0f and <= 13.0f && v.y is >= -15.1f and <= -13.1f)));
        }
        if (layout == 22)
        {
            static (Vector2 Center, float Radius) RoundDisk(Transform table)
            {
                var round = table.Find("table_round");
                var b = round.GetComponent<MeshFilter>().sharedMesh.bounds;
                var c = round.TransformPoint(b.center);
                float r = round.TransformVector(Vector3.right * b.extents.x).magnitude;
                return (new Vector2(c.x, c.z), r);
            }
            var rt6 = Root("ReadyTable (6)").Find("table_rectangular (3)").GetComponent<MeshRenderer>().bounds;
            var d2 = RoundDisk(Root("ReadyTable_2p (2)"));
            var d3 = RoundDisk(Root("ReadyTable_2p (3)"));
            var d4 = RoundDisk(Root("ReadyTable_2p (4)"));
            return paper && paper.name != "RatLab · Floor plan" && tab.Tris.Length > 0 &&
                tab.MatchesQuadShape(BoundsFootprintXZ(rt6), .16f) &&
                tab.MatchesCircleShape(d2.Center, d2.Radius, .16f) &&
                tab.MatchesCircleShape(d3.Center, d3.Radius, .16f) &&
                tab.MatchesCircleShape(d4.Center, d4.Radius, .16f) &&
                tab.PassageClear(new Vector2(8.03f, 4.15f), 1.20f);
        }
        if (layout == 23)
        {
            var stones = root.Find("RatLab · Stepping stones");
            var boxes = stones.GetComponentsInChildren<BoxCollider>().Where(c => c.enabled && !c.isTrigger).ToArray();
            var decks = Enumerable.Range(1, 6)
                .Select(i => boxes.Single(c => c.name == $"RatLab · Stone {i} deck").bounds).ToArray();
            var corners = new Vector2[]
            {
                new(15.20f, -10.35f), new(15.20f, 8.15f),
                new(-5.25f, -12.20f), new(-5.25f, 8.15f)
            };
            return paper && paper.name != "RatLab · Floor plan" && tab.Tris.Length > 0 &&
                decks.All(deck => tab.MatchesQuadShape(BoundsFootprintXZ(deck), .14f)) &&
                corners.All(corner => tab.HitPoint(corner, .20f)) &&
                tab.PassageClear(new Vector2(5.0f, -4.2f), .45f);
        }
        if (layout != 16)
            return false;

        var tableBounds = (Bounds)Rooms("NativeClosingTime", "TableBounds");
        var chairBounds = (Bounds)Rooms("NativeClosingTime", "ChairBounds");
        var rampBounds = (Bounds)Rooms("NativeClosingTime", "RampBounds");
        return paper && paper.name == "RatLab · Floor plan" &&
            CountOpenKitchenTabOpenings(quad, paper, out bool pierUncut) == 4 && pierUncut &&
            HasOpenKitchenTabInk(tab) &&
            HasRelocatedGravityTablesTabInk(roots, tab) &&
            tab.MatchesQuadShape(BoundsFootprintXZ(tableBounds), .18f) &&
            tab.MatchesQuadShape(BoundsFootprintXZ(chairBounds), .18f) &&
            tab.MatchesQuadShape(BoundsFootprintXZ(rampBounds), .18f) &&
            tab.HitPoint(new Vector2(11.17f, .34f), .18f) &&
            tab.HitPoint(new Vector2(11.17f, 3.08f), .18f);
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
