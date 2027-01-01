using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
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
        "沉船餐厅", "Sinking Bistro",
        "打烊搬家", "Closing Time",
        "没画完的餐厅", "Unfinished Diner"
    };

    private static bool IsRemovedMapTitle(string text) =>
        !string.IsNullOrEmpty(text) && Array.IndexOf(RemovedMapTitles, text) >= 0;

    private enum TabPaint { Stock, Furniture, Ramp }

    // Room labels have their own text meshes. Only count the map geometry, and keep the
    // material slot of each triangle so a wall cannot pass a furniture or ramp check.
    private sealed class TabGeometry
    {
        internal readonly Vector2[] Verts;
        internal readonly (Vector2 A, Vector2 B, Vector2 C, TabPaint Paint)[] Tris;
        internal int TotalVerts => Verts.Length;
        internal readonly bool StyleOk;

        private TabGeometry(Vector2[] verts, (Vector2 A, Vector2 B, Vector2 C, TabPaint Paint)[] tris, bool styleOk)
        {
            Verts = verts;
            Tris = tris;
            StyleOk = styleOk;
        }

        internal static TabGeometry Capture(Transform ink, Transform quad)
        {
            if (!ink)
                return new(Array.Empty<Vector2>(), Array.Empty<(Vector2, Vector2, Vector2, TabPaint)>(), true);
            var source = quad.GetComponent<MeshRenderer>().sharedMaterial;
            var verts = new List<Vector2>();
            var tris = new List<(Vector2, Vector2, Vector2, TabPaint)>();
            bool styleOk = ink.gameObject.activeInHierarchy;
            static bool VisibleTint(MaterialPropertyBlock block)
            {
                foreach (var name in new[] { "_UnlitColor", "_BaseColor", "_Color" })
                {
                    if (!block.HasColor(name))
                        continue;
                    var c = block.GetColor(name);
                    if (c.a < .2f || Mathf.Max(c.r, Mathf.Max(c.g, c.b)) < .15f)
                        return false;
                }
                return true;
            }
            var block = new MaterialPropertyBlock();
            foreach (var mf in ink.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.GetComponentInParent<TextMeshPro>())
                    continue;
                var mesh = mf.sharedMesh;
                if (!mesh || !mf.TryGetComponent<MeshRenderer>(out var mr) || !mr.enabled || mr.forceRenderingOff ||
                    !source || mf.gameObject.layer != quad.gameObject.layer ||
                    mr.sharedMaterials.Length != mesh.subMeshCount || mr.sharedMaterials.Any(m => m != source))
                {
                    styleOk = false;
                    continue;
                }
                var uv = mesh.uv;
                block.Clear();
                mr.GetPropertyBlock(block);
                styleOk &= VisibleTint(block) && !block.GetTexture("_UnlitColorMap") && !block.HasColor("_UnlitColor") &&
                    uv.Length == mesh.vertexCount &&
                    !mesh.colors.Any(c => c.a < .2f || Mathf.Max(c.r, Mathf.Max(c.g, c.b)) < .2f);
                var rawVerts = mesh.vertices;
                var world2 = new Vector2[rawVerts.Length];
                for (int i = 0; i < rawVerts.Length; i++)
                {
                    var w = mf.transform.TransformPoint(rawVerts[i]);
                    world2[i] = new Vector2(w.x, w.z);
                    verts.Add(world2[i]);
                }
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    block.Clear();
                    mr.GetPropertyBlock(block, s);
                    styleOk &= VisibleTint(block) && !block.GetTexture("_UnlitColorMap");
                    var paint = TabPaint.Stock;
                    if (block.HasColor("_UnlitColor"))
                    {
                        var tint = block.GetColor("_UnlitColor");
                        // Stock minimap furniture is .554717 grey. Ramp markings use a lighter .70 grey.
                        bool furniture = Mathf.Abs(tint.r - .554717f) < .01f;
                        styleOk &= tint.a == 1 && tint.r == tint.g && tint.g == tint.b &&
                            (furniture || Mathf.Abs(tint.r - .70f) < .01f);
                        paint = furniture ? TabPaint.Furniture : TabPaint.Ramp;
                    }
                    var indices = mesh.GetTriangles(s);
                    if (paint != TabPaint.Stock && uv.Length == mesh.vertexCount)
                        styleOk &= indices.Select(i => uv[i]).Distinct().Count() == 1;
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        var a = world2[indices[i]];
                        var b = world2[indices[i + 1]];
                        var c = world2[indices[i + 2]];
                        // Upward-facing triangles wind clockwise in XZ.
                        if (Cross(b - a, c - a) < -1e-6f)
                            tris.Add((a, b, c, paint));
                    }
                }
            }
            return new(verts.ToArray(), tris.ToArray(), styleOk && (verts.Count == 0 || tris.Count > 0));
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

        internal bool HitPoint(Vector2 p, float tol, TabPaint? paint = null)
        {
            for (int i = 0; i < Tris.Length; i++)
                if ((!paint.HasValue || Tris[i].Paint == paint) && TriDistance(p, Tris[i].A, Tris[i].B, Tris[i].C) <= tol)
                    return true;
            return false;
        }

        internal bool PassageClear(Vector2 p, float clearRadius) => !HitPoint(p, clearRadius);

        internal bool MatchesQuadShape(Vector2[] corners, float tol = .18f, bool filled = false)
        {
            if (corners.Length != 4)
                return false;
            var center = (corners[0] + corners[2]) * .5f;
            if (filled && !HitPoint(center, .01f, TabPaint.Furniture))
                return false;
            for (int i = 0; i < 4; i++)
            {
                if (!HitPoint(corners[i], tol, TabPaint.Furniture) ||
                    (filled && !Verts.Any(v => Vector2.Distance(v, corners[i]) < tol)))
                    return false;
                var mid = (corners[i] + corners[(i + 1) % 4]) * .5f;
                if (!HitPoint(mid, tol, TabPaint.Furniture) ||
                    (filled && !HitPoint(Vector2.Lerp(center, corners[i], .8f), .01f, TabPaint.Furniture)))
                    return false;
            }
            return true;
        }

        internal bool MatchesOrientedQuadShape(Vector2[] corners, float searchRadius, float tol = .16f)
        {
            if (!MatchesQuadShape(corners, tol, filled: true))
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

        internal bool MatchesCircleShape(Transform table, float tol = .16f)
        {
            var round = table.Find("table_round");
            var bounds = round.GetComponent<MeshFilter>().sharedMesh.bounds;
            var c = round.TransformPoint(bounds.center);
            var center = new Vector2(c.x, c.z);
            float radius = round.TransformVector(Vector3.right * bounds.extents.x).magnitude;
            if (!HitPoint(center, .01f, TabPaint.Furniture))
                return false;
            for (int k = 0; k < 8; k++)
            {
                float rad = k * (Mathf.PI * .25f);
                var dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                if (!HitPoint(center + dir * radius, .01f, TabPaint.Furniture) ||
                    HitPoint(center + dir * (radius + tol), .01f, TabPaint.Furniture))
                    return false;
            }
            return true;
        }
    }

    // Keep these independent of the table in the installed Rooms assembly.
    private static readonly (int Layout, string Module, bool RequiresInk, bool HasSouthAlley)[] AddedMaps =
    {
        (17, "NativeStormCycle", false, false),
        (22, "NativeMirrorHall", true, false),
        (23, "NativeFloodedBistro", true, false),
        (16, "NativeClosingTime", true, true),
        (24, SplitModule, true, false)
    };

    private static bool NewMapsClear() => AddedMaps.All(map =>
        !(bool)Rooms(map.Module, "Active") && !GameObject.Find((string)Rooms(map.Module, "RootName"))) &&
        (_scenario is not ("reorder-20" or "reorder-new") || (int)Rooms("NativeMirrorFigures", "Count") == 0);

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
        string roomClue = "-", mirror = "";
        Require(!Host || (int)Rooms("RoomsPlugin", "ExpansionChoice") == (Active ? ReorderRequest + 1 : 0),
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
            index = (int)AccessTools.Method(route, "ManualIndex").Invoke(null, new object[] { ReorderRequest });
            var ink = layers.Length == 1 ? layers[0] : null;
            var geom = TabGeometry.Capture(ink, quad);
            tab = geom.TotalVerts;
            var allLabels = ink ? ink.GetComponentsInChildren<TextMeshPro>(true) : Array.Empty<TextMeshPro>();
            var activeLabels = allLabels.Where(t => t.isActiveAndEnabled).ToArray();
            roomClue = activeLabels.Length == 0
                ? "-"
                : string.Join(",", activeLabels.Select(t => t.text.Replace(' ', '_')));
            bool labelOk = map.HasSouthAlley
                ? allLabels.Length == 1 && activeLabels.Length == 1 &&
                  activeLabels[0].text == ExpectedSouthAlleyLabel() &&
                  FlatDistance(activeLabels[0].transform.position, new(4.15f, 0f, -14.35f)) < .02f
                : allLabels.Length == 0;
            // Blood Moon keeps the stock floor plan untouched (zero overlay layers), while
            // Mirror Hall, Sinking Bistro and Closing Time draw non-zero Tab geometry.
            bool layerOk = map.RequiresInk
                ? layers.Length == 1 && tab > 0 && geom.Tris.Length > 0
                : layers.Length == 0 && tab == 0;
            Require(index == Array.IndexOf(ManualRoomOrder, ReorderRequest) &&
                layerOk && geom.StyleOk &&
                labelOk && CheckManualTab(roots, root.transform, quad, paper, geom, layout),
                "manual index, Tab geometry and room clues match the selected map");
            pieces = CheckScenery(roots, root.transform, layout, out mirror);
        }
        Require(Active ? pieces > 0 : layers.Length == 0 && paper && paper.name != "RatLab · Floor plan" &&
            !GameObject.Find(OpenKitchenRootName),
            "manual scenery and Tab clear on the original restaurant");
        return $" manual={index} titles={titles} room={roomClue} pieces={pieces} tab={tab}{mirror}";
    }

    private static bool CheckManualTab(GameObject[] roots, Transform root, Transform quad, Mesh paper,
        TabGeometry tab, int layout)
    {
        Transform Root(string name) => roots.Single(o => o && o.name == name).transform;

        if (layout == 24)
        {
            var crack = (Vector2[])Rooms(SplitModule, "Crack");
            return paper && paper.name != "RatLab · Floor plan" && crack.Length == 22 &&
                crack.All(p => tab.HitPoint(p, .02f)) && Enumerable.Range(1, crack.Length - 1)
                    .All(i => tab.HitPoint((crack[i - 1] + crack[i]) * .5f, .02f));
        }
        if (layout == 17)
        {
            // Blood Moon keeps every wall and table in place, so its Tab map stays the stock one.
            return paper && paper.name != "RatLab · Floor plan" && tab.TotalVerts == 0;
        }
        if (layout == 22)
        {
            var rt6 = Root("ReadyTable (6)").Find("table_rectangular (3)").GetComponent<MeshRenderer>().bounds;
            return paper && paper.name != "RatLab · Floor plan" && tab.Tris.Length > 0 &&
                tab.MatchesQuadShape(BoundsFootprintXZ(rt6), .16f, filled: true) &&
                tab.MatchesCircleShape(Root("ReadyTable_2p (2)")) &&
                tab.MatchesCircleShape(Root("ReadyTable_2p (3)")) &&
                tab.MatchesCircleShape(Root("ReadyTable_2p (4)")) &&
                tab.PassageClear(new Vector2(8.03f, 4.15f), 1.20f);
        }
        if (layout == 23)
        {
            // Sinking Bistro draws the starting shoreline wave (z ≈ 2.0..2.3m) and the final shoreline
            // dashes (z = -2.8m) across office, kitchen and dining, leaving the south rooms dry.
            float[] startSamples = { -10f, -2f, 6f, 14f };
            float[] endSamples = { -10.2f, -2.2f, 5.8f, 13.8f };
            return paper && paper.name != "RatLab · Floor plan" && tab.Tris.Length > 0 &&
                startSamples.All(x => tab.HitPoint(new Vector2(x, 2.15f), .25f)) &&
                endSamples.All(x => tab.HitPoint(new Vector2(x, -2.8f), .30f)) &&
                tab.PassageClear(new Vector2(0f, -16f), .80f) &&
                tab.PassageClear(new Vector2(8f, -7f), .80f);
        }
        if (layout != 16)
            return false;

        var tableBounds = (Bounds)Rooms("NativeClosingTime", "TableBounds");
        var chairBounds = (Bounds)Rooms("NativeClosingTime", "ChairBounds");
        var rampBounds = (Bounds)Rooms("NativeClosingTime", "RampBounds");
        return paper && paper.name == "RatLab · Floor plan" &&
            CountOpenKitchenTabOpenings(quad, paper, out bool pierUncut) == 4 && pierUncut &&
            HasOpenKitchenTabInk(tab, quad, paper) &&
            HasRelocatedGravityTablesTabInk(roots, tab) &&
            tab.MatchesQuadShape(BoundsFootprintXZ(tableBounds), filled: true) &&
            tab.MatchesQuadShape(BoundsFootprintXZ(chairBounds), filled: true) &&
            tab.MatchesQuadShape(BoundsFootprintXZ(rampBounds), .18f) &&
            tab.HitPoint(new Vector2(11.17f, .34f), .01f, TabPaint.Ramp) &&
            tab.HitPoint(new Vector2(11.17f, 3.08f), .01f, TabPaint.Ramp) &&
            tab.HitPoint(new Vector2(10.79f, 2.60f), .01f, TabPaint.Ramp) &&
            tab.HitPoint(new Vector2(11.55f, 2.60f), .01f, TabPaint.Ramp);
    }

    private static int CheckScenery(GameObject[] roots, Transform root, int layout, out string mirror)
    {
        mirror = "";
        Transform Root(string name) => roots.Single(o => o && o.name == name).transform;
        Transform Group(string name) => root.Find("RatLab · " + name);
        static bool Visible(Transform group) =>
            group && group.GetComponentsInChildren<MeshRenderer>().Any(r => r.enabled && !r.forceRenderingOff);
        static bool Solid(Transform group) =>
            Visible(group) && group.GetComponentsInChildren<Collider>().Any(c => c.enabled && !c.isTrigger);
        static bool FlatNear(Transform t, Vector2 target, float tol = .035f) =>
            t && Mathf.Abs(t.position.x - target.x) < tol && Mathf.Abs(t.position.z - target.y) < tol;

        if (layout == 24)
        {
            var crack = root.Find("RatLab · Crack");
            var twins = SplitTwins();
            Require(crack && crack.GetComponent<MeshRenderer>().enabled && !crack.GetComponent<Collider>() &&
                twins.Length >= 150 && twins.All(c => c.gameObject.layer == 2 && !c.isTrigger && c.enabled),
                "split floor crack and solid furniture twins");
            return twins.Length;
        }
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
            // Practice/ManualMapChecks counts the full room and the street separately.
            var above = Group("Mirrored room");
            var street = Group("Folded street");
            var lights = Group("Mirror lights").GetComponentsInChildren<Light>(true);
            var moon = Group("Moonlight").GetComponentsInChildren<Light>().Single(l => l.type == LightType.Directional);
            float ceiling = (float)Rooms("NativeReorder", "CeilingY");
            Require(Visible(above) && above.childCount >= 400 &&
                above.GetComponentsInChildren<MeshRenderer>().Count(r => r.enabled && !r.forceRenderingOff) >= 30 &&
                Visible(street) && street.GetComponentsInChildren<MeshRenderer>().Length >= 40 &&
                !street.GetComponentInChildren<Light>(true) && !root.GetComponentInChildren<Collider>(true) &&
                lights.Length == 8 && lights.All(l => l.isActiveAndEnabled) &&
                lights.Count(l => l.transform.position.y > ceiling) == 5 &&
                lights.Count(l => l.transform.position.y < ceiling) == 3 &&
                moon.isActiveAndEnabled && moon.shadows != LightShadows.None &&
                FlatNear(Root("ReadyTable_2p (3)"), new(10.71f, 4.15f)) &&
                FlatNear(Root("ReadyTable_2p (4)"), new(8.03f, .65f)),
                "mirrored room and folded street have no solid copies");
            mirror = " mirror=" + MirrorIdentity(above, ceiling);
            // Check the pose of actual furniture, independently of the mirrored group's transform.
            foreach (var source in new[] { Root("ReadyTable_2p (2)").Find("table_round"), Root("stoel_thick (9)") })
            {
                var copy = above.Cast<Transform>().Where(t => t.name == "RatLab · " + source.name)
                    .OrderBy(t => FlatDistance(t.position, source.position)).First();
                Require(new[] { Vector3.zero, Vector3.up, Vector3.forward }.All(point =>
                {
                    var expected = source.TransformPoint(point);
                    expected.y = 2f * ceiling - expected.y;
                    return Vector3.Distance(copy.TransformPoint(point), expected) < .02f;
                }), "full-size mirrored furniture " + source.name);
            }
            return above.childCount;
        }
        if (layout == 23)
        {
            var sheets = new[] { Group("Flood water"), Group("Flood foam") };
            Require(sheets.All(Visible) && !root.GetComponentsInChildren<Collider>(true).Any(),
                "two water sheets with nothing solid");
            return sheets.Length;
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

    // The two peers can agree on the same stale copy. Compare the moved fixtures to the actual
    // scene first, then send the sorted geometry digest through the existing COMBO_WORLD gate.
    private static string MirrorIdentity(Transform above, float ceiling)
    {
        var copies = above.GetComponentsInChildren<MeshRenderer>(true);
        var altar = Only<Pentagram>();
        var note = GameObject.Find("/postit (1)").GetComponent<MeshRenderer>();
        var bell = _bell.GetComponentsInChildren<MeshRenderer>(true);
        var stations = new[]
        {
            bell.Single(r => r.name == "bell"), bell.Single(r => r.name == "Cylinder.138"),
            altar.GetComponentsInChildren<MeshRenderer>(true).Single(r => r.name == "Pentagram"), note
        };
        var shows = AccessTools.Method(_rooms.GetType("RatLab.Rooms.NativeMirrorRoom", true), "Shows");
        bool InHall(MeshRenderer r) => (bool)shows.Invoke(null, new object[] { r.bounds.center });
        static Mesh MeshOf(MeshRenderer r) => r.GetComponent<MeshFilter>().sharedMesh;
        Vector3 Below(MeshRenderer r)
        {
            var point = r.transform.position;
            return new Vector3(point.x, 2f * ceiling - point.y, point.z);
        }
        bool correct = true;
        foreach (var source in stations)
        {
            bool inside = InHall(source);
            var copy = copies.SingleOrDefault(r => r.name == "RatLab · " + source.name);
            Log($"MIRROR_ITEM name={source.name} inside={inside} source={Position(source.transform.position)} " +
                $"copy={(copy ? Position(Below(copy)) : "-")} mesh={(copy ? MeshOf(copy).name : "-")}");
            if (inside)
                correct &= copy && MeshOf(copy) == MeshOf(source) && Vector3.Distance(Below(copy), source.transform.position) < .02f;
        }
        Require(correct, "mirror matches current bell, altar and phone note");

        // An idle copy outside the hall may still be parked at its pre-shuffle position. Only
        // compare Live positions for fixed stations inside, never per-camera renderer switches.
        var fixedSources = stations.Concat(Only<PhoneInteractable>().GetComponentsInChildren<MeshRenderer>(true))
            .Where(InHall).ToHashSet();
        var live = (IEnumerable<(MeshRenderer Source, MeshRenderer Copy)>)Rooms("NativeMirrorRoom", "Live");
        var skipPosition = live.Where(pair => !fixedSources.Contains(pair.Source)).Select(pair => pair.Copy).ToHashSet();
        string Row(MeshRenderer copy)
        {
            var t = copy.transform;
            string group = t.parent == above ? "main" : t.parent.name;
            string at = skipPosition.Contains(copy) ? "-" : Position(Below(copy));
            return $"{group}|{copy.name}|{MeshOf(copy).name}|{at}";
        }
        var rows = copies.Select(Row).OrderBy(row => row, StringComparer.Ordinal);
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", rows)));
        return BitConverter.ToString(bytes).Replace("-", "");
    }

    // Sample after MirrorDriver (20000), before the native animation resets the pose.
    [DefaultExecutionOrder(20001)]
    private sealed class MirrorSample : MonoBehaviour
    {
        internal Action Sample;
        private void LateUpdate()
        {
            var read = Sample;
            Sample = null;
            read?.Invoke();
        }
    }

    private static IEnumerable<Func<bool>> CheckMirrorFigures()
    {
        // Same positions and tolerances as Practice/MirrorFigureChecks. Only move the local owner.
        var chefAt = new Vector3(8.03f, 0f, 2.4f);
        var ratAt = new Vector3(6.6f, 0f, 2.6f);
        var body = Driver.CharacterController;
        float height = IsChef ? body.height * .5f - body.center.y + .04f : .125f;
        Driver.TeleportTo((IsChef ? chefAt : ratAt) + Vector3.up * height,
            Quaternion.LookRotation(IsChef ? Vector3.back : Vector3.forward));
        GameCamera.instance.HardsetPosition();
        yield return Until("both players in the mirror hall", () => body.isGrounded &&
            FlatDistance(Chef.CharacterController.transform.position, chefAt) < .15f &&
            FlatDistance(Rat.CharacterController.transform.position, ratAt) < .15f, 10);
        yield return Gate("mirror-ready");

        var root = GameObject.Find("RatLab · Mirror hall");
        const string prefix = "RatLab · Figure ";
        var figures = root.transform.Cast<Transform>().Where(t => t.name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        Require(figures.Length == 2 && (int)Rooms("NativeMirrorFigures", "Count") == 2 &&
            !root.GetComponentInChildren<Collider>(true), "one non-solid reflection per player");
        float ceiling = (float)Rooms("NativeReorder", "CeilingY");
        bool Matches(PlayerController player, Transform source)
        {
            var figure = figures.Single(t => t.name == prefix + player.name);
            static Transform Bone(Transform model, string name) =>
                model.GetComponentsInChildren<Transform>(true).First(t => t.name == name);
            var head = Bone(source, "head.x");
            var copy = Bone(figure, "head.x");
            var expected = head.position;
            expected.y = 2f * ceiling - expected.y;
            // The animation deliberately swaps left and right. Compare height and depth.
            float off = Vector3.ProjectOnPlane(copy.position - expected, source.right).magnitude;
            float scale = figure.lossyScale.y / source.lossyScale.y;
            float Span(Transform model, Transform skull) =>
                Vector3.Distance(skull.position, player is ChefController ? Bone(model, "foot.l").position : model.position);
            float size = Span(source, head), reflected = Span(figure, copy);
            int drawn = figure.GetComponentsInChildren<Renderer>().Count(r => r.enabled && !r.forceRenderingOff);
            Log($"MIRROR actor={player.name} scale={scale:F3} size={size:F3} reflected={reflected:F3} off={off:F3} drawn={drawn}");
            return drawn > 0 && figure.up.y < -.9f && FlatDistance(figure.position, source.position) < .05f &&
                off < .05f && Mathf.Abs(scale - 1f) < .01f && size > 0 && Mathf.Abs(reflected - size) < .01f;
        }
        var probe = root.AddComponent<MirrorSample>();
        bool chef = false, mouse = false;
        probe.Sample = () =>
        {
            chef = Matches(Chef, Chef.Visuals);
            mouse = Matches(Rat, Rat.AllVisuals);
        };
        yield return Until("mirror pose after animation", () => probe.Sample == null);
        UnityEngine.Object.Destroy(probe);
        Require(chef && mouse, "full-size chef and mouse reflected across the ceiling");
    }
}
