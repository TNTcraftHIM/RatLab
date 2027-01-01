using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string GravityRootName = "RatLab · Gravity anomaly";
    private const string GravityCeilingName = "RatLab · Ceiling banquet";
    private const string GravityFloatName = "RatLab · Floating platforms";
    private const string GravityLightName = "RatLab · Anomaly lights";
    private const string GravityLabelZh = "失重厅";
    private const string GravityLabelEn = "Gravity Hall";

    private static readonly Vector2 GravityTable6Home = new(7.805f, 7.400f);
    private static readonly Vector2 GravityTable6Target = new(14.40f, 4.90f);
    private static readonly Vector2 GravityTableHigh1Target = new(6.85f, -2.85f);
    private static readonly Vector2 GravityTable2p2Target = new(6.05f, 7.90f);
    private static readonly Vector2 GravityTable2p3Target = new(8.10f, 7.70f);
    private static readonly Vector2 GravityTable2p4Target = new(1.20f, 4.85f);
    private static readonly Vector2 GravityCandleHome = new(14.356f, 4.992f);
    private static readonly Vector2 GravityCandleMoved = new(6.889f, -2.891f);
    private static readonly Vector2 GravityGiftHome = new(8.008f, 8.316f);
    private static readonly Vector2 GravityTable6Shift = GravityTable6Target - GravityTable6Home;
    private static readonly Vector2 GravityGiftMoved = GravityGiftHome + GravityTable6Shift;

    private static readonly Vector3 GravityRampToe = new(11.01f, 0f, 0.55f);
    // Independently specified feet and deck dimensions. Run is the distance to move before pressing Jump.
    private static readonly (string Name, Vector3 Target, string Deck, float Run, Vector2 Size)[] GravityRoute =
    {
        ("ramp", new(11.01f, 1.00f, 4.25f), null, 0, default),
        ("float1", new(10.90f, 1.48f, 5.46f), "RatLab · Floating table deck", .17f, new(.60f, .60f)),
        ("float2", new(9.62f, 1.35f, 5.80f), "RatLab · Floating crate deck", .16f, new(.64f, .64f)),
        ("sky1", new(8.62f, 1.73f, 6.92f), "RatLab · Sky deck 1", .18f, new(.62f, .62f)),
        ("sky2", new(7.36f, 1.90f, 7.74f), "RatLab · Sky deck 2", .17f, new(.62f, .62f)),
        ("sky3", new(6.06f, 1.83f, 7.78f), "RatLab · Sky deck 3", .17f, new(.62f, .62f)),
        ("floor", new(6.06f, 0f, 6.45f), null, 0, default)
    };

    private static Vector3 GravityFloat1Top => GravityRoute[1].Target;
    private static Vector3 GravityFloat2Top => GravityRoute[2].Target;

    private static Vector2[] BoundsFootprintXZ(Bounds b) => new[]
    {
        new Vector2(b.min.x, b.min.z),
        new Vector2(b.max.x, b.min.z),
        new Vector2(b.max.x, b.max.z),
        new Vector2(b.min.x, b.max.z)
    };

    // Project an angled table's tabletop mesh corners onto the floor plane (XZ) instead of inflating it
    // with a world-axis Bounds AABB.
    private static Vector2[] ProjectedTableCorners(Transform table)
    {
        var filters = table.GetComponentsInChildren<MeshFilter>(true)
            .Where(mf => mf && mf.sharedMesh && mf.TryGetComponent<MeshRenderer>(out var mr) && mr.enabled)
            .ToArray();
        if (filters.Length == 0)
            return Array.Empty<Vector2>();
        var frame = filters.Length == 1 ? filters[0].transform : table;
        Bounds localBounds = default;
        bool initialized = false;
        foreach (var mf in filters)
        {
            var b = mf.sharedMesh.bounds;
            for (int ix = -1; ix <= 1; ix += 2)
                for (int iy = -1; iy <= 1; iy += 2)
                    for (int iz = -1; iz <= 1; iz += 2)
                    {
                        var world = mf.transform.TransformPoint(b.center + Vector3.Scale(b.extents, new Vector3(ix, iy, iz)));
                        var local = frame.InverseTransformPoint(world);
                        if (!initialized)
                        {
                            localBounds = new Bounds(local, Vector3.zero);
                            initialized = true;
                        }
                        else
                            localBounds.Encapsulate(local);
                    }
        }
        var center = frame.TransformPoint(localBounds.center);
        var axes = new[]
        {
            frame.TransformVector(Vector3.right * localBounds.extents.x),
            frame.TransformVector(Vector3.up * localBounds.extents.y),
            frame.TransformVector(Vector3.forward * localBounds.extents.z)
        };
        int upAxis = 0;
        for (int i = 1; i < 3; i++)
            if (Mathf.Abs(axes[i].y) > Mathf.Abs(axes[upAxis].y))
                upAxis = i;
        Vector3 u = axes[upAxis == 0 ? 1 : 0];
        Vector3 v = axes[upAxis == 2 ? 1 : 2];
        var c = new Vector2(center.x, center.z);
        var hx = new Vector2(u.x, u.z);
        var hz = new Vector2(v.x, v.z);
        return new[] { c - hx - hz, c + hx - hz, c + hx + hz, c - hx + hz };
    }

    private static bool PolygonsOverlapXZ(Vector2[] a, Vector2[] b, float margin = .02f)
    {
        if (a.Length < 3 || b.Length < 3)
            return false;
        static bool Separated(Vector2[] poly, Vector2[] first, Vector2[] second, float pad)
        {
            for (int i = 0; i < poly.Length; i++)
            {
                var edge = poly[(i + 1) % poly.Length] - poly[i];
                if (edge.sqrMagnitude < 1e-8f)
                    continue;
                var axis = new Vector2(-edge.y, edge.x).normalized;
                float minA = float.MaxValue, maxA = float.MinValue;
                float minB = float.MaxValue, maxB = float.MinValue;
                foreach (var p in first)
                {
                    float proj = Vector2.Dot(p, axis);
                    if (proj < minA)
                        minA = proj;
                    if (proj > maxA)
                        maxA = proj;
                }
                foreach (var p in second)
                {
                    float proj = Vector2.Dot(p, axis);
                    if (proj < minB)
                        minB = proj;
                    if (proj > maxB)
                        maxB = proj;
                }
                if (minA + pad >= maxB || minB + pad >= maxA)
                    return true;
            }
            return false;
        }
        return !Separated(a, a, b, margin) && !Separated(b, a, b, margin);
    }

    // Both Gravity Hall and Closing Time move these five tables.
    private static bool HasRelocatedGravityTablesTabInk(GameObject[] roots, TabGeometry tab)
    {
        Transform Root(string name) => roots.Single(o => o && o.name == name).transform;
        var rt6 = Root("ReadyTable (6)").Find("table_rectangular (3)").GetComponent<MeshRenderer>().bounds;
        var tableHigh1 = Root("GameObject (4)").Find("table_high (1)");
        var highCorners = ProjectedTableCorners(tableHigh1);
        bool Circle(string name)
        {
            var table = Root(name);
            return tab.MatchesCircleShape(table);
        }
        bool window = tab.MatchesQuadShape(BoundsFootprintXZ(rt6), .16f, filled: true);
        bool a = Circle("ReadyTable_2p (2)"), b = Circle("ReadyTable_2p (3)"), c = Circle("ReadyTable_2p (4)");
        bool high = tab.MatchesOrientedQuadShape(highCorners, 1.4f, .16f);
        if (GravityAnomalyCase)
            Log($"gravity tables window={window} circles={a}/{b}/{c} high={high}");
        return tab.StyleOk && tab.Tris.Length > 0 && window && a && b && c && high;
    }

    private static bool _gravityDriving, _gravityJump, _gravityJumpSent, _gravityAirborne;
    private static int _gravityLeg, _gravityJumpCount;
    private static float _gravityPeak, _gravityDistance;
    private static Vector3 _gravityPrev, _gravityStart;
    private static string _gravityError;

    // Local jump edge helper scoped strictly to GravityAnomaly parkour so tests/RatLab.LocalPair stays untouched.
    [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetJumpStarted))]
    private static void GravityJump(ref bool __result)
    {
        if (_gravityJump && _gravityDriving && !_stopped)
        {
            __result = _gravityJumpSent = true;
            _gravityJumpCount++;
            _gravityJump = false;
        }
    }

    private static bool TickGravityParkour()
    {
        if (!_gravityDriving)
            return false;
        try
        {
            var rat = Rat;
            var cc = rat.CharacterController;
            if (!rat.IsOwner || !rat.IsControlled || !rat.CanControlCharacter() || rat.IsStuck ||
                rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.GetCurrentTeleport() || !Active || !(bool)Rooms("RoomsPlugin", "Released"))
                throw new InvalidOperationException("Lost control during gravity parkour chain.");
            var current = cc.bounds.center;
            float step = Vector3.Distance(current, _gravityPrev);
            _gravityPeak = Mathf.Max(_gravityPeak, step);
            _gravityDistance += FlatDistance(current, _gravityPrev);
            _gravityPrev = current;
            _samples++;
            // Reject any sudden jump/teleport mid-chain.
            if (step > .35f)
                throw new InvalidOperationException($"Discontinuous step {step:F3} at {current:F3} leg={_gravityLeg}");

            var (name, target, deck, run, _) = GravityRoute[_gravityLeg];
            var delta = Flat(target - current);
            var velocity = Flat(rat.Velocity);
            float feet = cc.bounds.min.y;
            if (deck != null)
            {
                var heading = Flat(target - _gravityStart).normalized;
                if (!_gravityJumpSent && cc.isGrounded && Vector3.Dot(current - _gravityStart, heading) >= run)
                    _gravityJump = true;
                if (_gravityJumpSent && !cc.isGrounded)
                    _gravityAirborne = true;
                if (cc.isGrounded && (_gravityAirborne && Mathf.Abs(feet - target.y) > .10f ||
                    feet < Mathf.Min(target.y, GravityRoute[_gravityLeg - 1].Target.y) - .18f))
                    throw new InvalidOperationException($"Missed {name} at {current:F3} feet={feet:F3} jump={_gravityJumpSent}.");
            }
            else if (name == "floor" && !cc.isGrounded)
                _gravityAirborne = true;

            if (delta.magnitude < .075f && velocity.magnitude < .012f && cc.isGrounded &&
                Mathf.Abs(feet - target.y) <= .08f && (_gravityLeg == 0 || _gravityAirborne))
            {
                _walkInput = Vector2.zero;
                _arrived = true;
                _gravityDriving = false;
                return true;
            }

            float drag = rat.Movement.Drag;
            var move = delta - velocity * (cc.isGrounded ? drag / Mathf.Max(.01f, 1 - drag) : 3f);
            var view = GameCamera.instance.transform;
            _walkInput = move.magnitude < .03f ? Vector2.zero :
                new Vector2(Vector3.Dot(move.normalized, Flat(view.right).normalized),
                    Vector3.Dot(move.normalized, Flat(view.forward).normalized));
        }
        catch (Exception error)
        {
            _gravityDriving = false;
            _gravityJump = false;
            _walkInput = Vector2.zero;
            _gravityError = error.ToString();
        }
        return true;
    }

    // Measure the horizontal gap between facing edges, including the rotated crate.
    private static void GravityGaps(Transform floatGroup)
    {
        static float ToEdge(BoxCollider a, BoxCollider b)
        {
            float gap = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                var side = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                var corner = a.transform.TransformPoint(a.center + Vector3.Scale(a.size, side) * .5f);
                corner.y = b.bounds.center.y;
                gap = Mathf.Min(gap, FlatDistance(corner, b.ClosestPoint(corner)));
            }
            return gap;
        }
        var previous = floatGroup.parent.Find("RatLab · Tilted ramp/RatLab · Ramp landing/Wood").GetComponent<BoxCollider>();
        var gaps = new List<int>();
        foreach (var s in GravityRoute.Where(s => s.Deck != null))
        {
            var box = floatGroup.Find(s.Deck).GetComponent<BoxCollider>();
            gaps.Add(Mm(Mathf.Min(ToEdge(previous, box), ToEdge(box, previous))));
            previous = box;
        }
        Log("GRAVITY_GAPS mm=" + string.Join(",", gaps));
        Require(gaps.All(mm => mm is >= 550 and <= 700), "measured deck gaps are between 55 and 70 cm");
    }

    private static string CheckGravityAnomaly(GameObject[] roots, NetworkBehaviour[] native)
    {
        bool active = ReorderRoom == 17;
        Transform Root(string name) => roots.Single(o => o.name == name).transform;
        var rootObj = roots.SingleOrDefault(o => o.name == GravityRootName);
        int menu = Host ? (int)Rooms("RoomsPlugin", "ExpansionChoice") : 0;

        Require((bool)Rooms("NativeGravityAnomaly", "Active") == active &&
            (bool)Rooms("NativeReorder", "WithGravityAnomaly") == active &&
            !(bool)Rooms("NativeReorder", "WithOpenKitchen") &&
            !(bool)Rooms("NativeReorder", "WithEastLoop") &&
            (active ? rootObj && rootObj.activeInHierarchy : !rootObj) &&
            (!Host || menu == (active ? 18 : 0)),
            "gravity anomaly state, root and host menu index match the selected layout");

        int netObjs = rootObj ? rootObj.GetComponentsInChildren<NetworkObject>(true).Length : 0;
        Require(netObjs == 0, "gravity anomaly static root carries zero NetworkObjects");

        var floorHole = Root("floor_hole (3)");
        bool floorHoleOk = floorHole && floorHole.gameObject.activeInHierarchy &&
            floorHole.GetComponentsInChildren<Renderer>(true).Any(r => r.enabled) &&
            floorHole.GetComponentsInChildren<Collider>(true).Any(c => c.enabled);
        Require(floorHoleOk, "floor_hole (3) remains intact");

        int ceilingProps = 0, ceilingCols = 0, headroomHits = 0, lights = 0, floatCols = 0;
        float ceilingY = 0f, minPropY = 0f;
        bool dualTone = true, unshadowed = true, stockMats = true, chefSightClear = true;
        if (active)
        {
            ceilingY = (float)Rooms("NativeGravityAnomaly", "CeilingY");
            var ceilingGroup = rootObj.transform.Find(GravityCeilingName);
            ceilingCols = ceilingGroup.GetComponentsInChildren<Collider>(true).Length;
            var ceilingRenderers = ceilingGroup.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            ceilingProps = ceilingGroup.childCount;
            minPropY = ceilingRenderers.Length > 0 ? ceilingRenderers.Min(r => r.bounds.min.y) : 0f;
            Require(ceilingProps == 44 && ceilingCols == 0 && ceilingY >= 3.80f && minPropY >= 2.85f,
                "ceiling banquet has zero colliders and clears 2.85m headroom");

            var floatGroup = rootObj.transform.Find(GravityFloatName);
            for (float x = 4.5f; x <= 13.0f; x += 0.85f)
                for (float z = -1.5f; z <= 6.5f; z += 0.85f)
                    foreach (var c in Physics.OverlapBox(new Vector3(x, 2.05f, z), new Vector3(.25f, .80f, .25f),
                                 Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        if (c.transform.IsChildOf(rootObj.transform) && !c.transform.IsChildOf(floatGroup))
                            headroomHits++;
            Require(headroomHits == 0, "dining headroom grid 1.25..2.85m is clear excluding floating steps");

            var lightGroup = rootObj.transform.Find(GravityLightName);
            var pointLights = lightGroup.GetComponentsInChildren<Light>(true).Where(l => l.enabled).ToArray();
            lights = pointLights.Length;
            unshadowed = lights >= 2 && pointLights.All(l => l.type == LightType.Point && l.shadows == LightShadows.None);
            bool hasCool = pointLights.Any(l => l.color.b > l.color.r + .2f);
            bool hasWarm = pointLights.Any(l => l.color.r > l.color.b + .2f);
            dualTone = hasCool && hasWarm;
            Require(unshadowed && dualTone, "gravity anomaly lights are dual-tone unshadowed point lights");

            var stockMaterialSet = new HashSet<Material>();
            foreach (var r in roots.Where(o => o != rootObj).SelectMany(o => o.GetComponentsInChildren<MeshRenderer>(true)))
                foreach (var m in r.sharedMaterials)
                    if (m)
                        stockMaterialSet.Add(m);
            stockMats = rootObj.GetComponentsInChildren<MeshRenderer>(true)
                .All(r => r.sharedMaterials.Length > 0 && r.sharedMaterials.All(m => m && stockMaterialSet.Contains(m)));
            Require(stockMats, "gravity anomaly reuses stock-only materials");

            var allFloatCols = floatGroup.GetComponentsInChildren<Collider>(true);
            floatCols = allFloatCols.Length;
            Require(floatCols == GravityRoute.Length - 2 && GravityRoute.Where(s => s.Deck != null).All(s =>
            {
                var box = floatGroup.Find(s.Deck)?.GetComponent<BoxCollider>();
                if (!box || !box.enabled || !box.gameObject.activeInHierarchy || box.isTrigger)
                    return false;
                var size = Vector3.Scale(box.size, box.transform.lossyScale);
                return FlatDistance(box.bounds.center, s.Target) < .02f && Mathf.Abs(box.bounds.max.y - s.Target.y) < .02f &&
                    Vector2.Distance(new Vector2(size.x, size.z), s.Size) < .02f &&
                    Mathf.Abs(size.y - (s.Name == "float2" ? .25f : .10f)) < .01f &&
                    Quaternion.Angle(box.transform.rotation, Quaternion.Euler(0, s.Name == "float2" ? 14 : 0, 0)) < .1f;
            }), "gravity route has solid decks at the measured landing points");
            GravityGaps(floatGroup);
            CheckGravityReach(floatGroup);

            var sightTarget = GravityFloat1Top + Vector3.up * .15f;
            foreach (var eye in new[] { new Vector3(8.20f, 1.90f, 4.50f), new Vector3(12.20f, 1.90f, 4.20f) })
            {
                var delta = sightTarget - eye;
                if (Physics.RaycastAll(eye, delta.normalized, delta.magnitude, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore)
                    .Any(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>()))
                    chefSightClear = false;
            }
            Require(chefSightClear, "chef retains a clear sightline to floating platform 1");
        }
        else
        {
            var colliders = Object.FindObjectsByType<Collider>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Require(Free && CatchScore(true) == 0 && CatchScore(false) == 0 &&
                !colliders.Any(c => GravityRoute.Any(s => s.Deck == c.name)) &&
                ((IReadOnlyList<Bounds>)Rooms("NativeGravityAnomaly", "SkyDecks")).Count == 0,
                "gravity platforms and grip cleared on the stock replay");
        }

        // Moved dining tables verified in both active and restored states.
        void FlatAt(Transform t, Vector2 target, float tol = .035f) =>
            Require(Mathf.Abs(t.position.x - target.x) < tol && Mathf.Abs(t.position.z - target.y) < tol,
                $"{t.name} matches expected dining position ({target.x:F2}, {target.y:F2})");
        var table2p2 = Root("ReadyTable_2p (2)");
        var table2p3 = Root("ReadyTable_2p (3)");
        var table2p4 = Root("ReadyTable_2p (4)");
        var table6 = Root("ReadyTable (6)");
        var tableHigh1 = Root("GameObject (4)").Find("table_high (1)");
        FlatAt(table2p2, active ? GravityTable2p2Target : new(4.45f, 4.137f));
        FlatAt(table2p3, active ? GravityTable2p3Target : new(10.735f, 4.940f));
        FlatAt(table2p4, active ? GravityTable2p4Target : new(10.035f, 1.040f));
        FlatAt(table6, active ? GravityTable6Target : GravityTable6Home);
        FlatAt(tableHigh1, active ? GravityTableHigh1Target : new(14.317f, 5.033f));

        // FoodSpawn (24) unburied & supported + dining FoodSpawn scan.
        var food24 = Root("FoodSpawn (24)");
        static bool CheckFoodMarker(Transform marker, out RaycastHit supportHit)
        {
            supportHit = Physics.RaycastAll(marker.position + Vector3.up * .12f, Vector3.down, .58f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>())
                .OrderBy(h => h.distance).FirstOrDefault();
            if (!supportHit.collider || supportHit.point.y > marker.position.y + .05f)
                return false;
            bool buried = Physics.OverlapSphere(marker.position + Vector3.up * .06f, .025f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(c => !c.isTrigger && !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>() &&
                    !c.GetComponentInParent<CandleInteractable>() &&
                    (c.transform.root.name.StartsWith("wall", StringComparison.Ordinal) ||
                     c.transform.root.name.StartsWith("zuil", StringComparison.Ordinal) ||
                     c.transform.root.name.StartsWith("ReadyTable", StringComparison.Ordinal)));
            return !buried;
        }
        bool food24Ok = CheckFoodMarker(food24, out var food24Hit) && food24Hit.collider.transform.IsChildOf(table6);
        Require(food24Ok, "FoodSpawn (24) is unburied and supported by ReadyTable (6)");

        var diningFoods = Object.FindObjectsByType<FoodSpawn>(FindObjectsSortMode.None)
            .Where(f => f.transform.position.x is >= 3.5f and <= 15.8f && f.transform.position.z is >= -5.0f and <= 9.0f)
            .ToArray();
        int diningBad = diningFoods.Count(f => !CheckFoodMarker(f.transform, out _));
        Require(diningBad == 0, "all dining FoodSpawn markers remain supported and unburied");

        // Moved spawns and tableware clear of pillars, walls and TeleportTube_Short (2).
        var bar = Root("Bar");
        var menuTable = Root("MenuTable");
        var clearedItems = new[]
        {
            bar.Find("ItemSpawn (13)"), bar.Find("ItemSpawn (14)"), bar.Find("ItemSpawn (15)"),
            Root("ReservedSignSpawn (4)"), Root("menu (7)"), Root("menu (9)"),
            menuTable.Find("Zoutmolen (4)"), menuTable.Find("Pepermolen (4)")
        };
        var pillar6 = new Vector3(6.00f, 0f, 8.50f);
        var northTube = new Vector3(9.32f, 0f, 8.56f);
        bool spawnsOk = true;
        foreach (var item in clearedItems)
        {
            if (!item || FlatDistance(item.position, pillar6) < .35f || FlatDistance(item.position, northTube) < .35f)
                spawnsOk = false;
            else if (Physics.OverlapSphere(item.position + Vector3.up * .12f, .14f, Physics.DefaultRaycastLayers,
                         QueryTriggerInteraction.Ignore)
                     .Any(c => !c.isTrigger && !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>() &&
                         (c.transform.root.name.StartsWith("zuil", StringComparison.Ordinal) ||
                          c.transform.root.name.StartsWith("wall", StringComparison.Ordinal) ||
                          c.transform.root.name.StartsWith("TeleportTube", StringComparison.Ordinal))))
                spawnsOk = false;
        }
        Require(spawnsOk, "moved spawns, menus and shakers clear pillars, walls and TeleportTube_Short (2)");

        bool vacatedClear = true;
        float windowChairsMaxX = 0f;
        int tableOverlaps = 0;
        var aislesCm = "0,0,0,0";
        var candle = Root("GameObject (4)").Find("Candle (1)").GetComponent<CandleInteractable>();
        var gift = Root("ActiveForHolidays").GetComponentsInChildren<Transform>(true)
            .SingleOrDefault(t => t.name == "gift1 (4)");
        Require(candle && candle.IsSpawned && !native.Any(o => o.NetworkObjectId == candle.NetworkObjectId),
            "GameObject (4)/Candle (1) stays spawned with its own identity");
        FlatAt(candle.transform, active ? GravityCandleMoved : GravityCandleHome, .035f);

        bool holidays = Game.LevelThemeVar.Value == LevelTheme.Holidays;
        bool giftPresent = gift != null;
        bool giftActive = giftPresent && gift.gameObject.activeInHierarchy;
        float giftMaxX = 0f;
        Require(giftPresent && giftActive == holidays, "ActiveForHolidays/gift1 (4) follows level theme");
        FlatAt(gift, active ? GravityGiftMoved : GravityGiftHome, .035f);
        giftMaxX = gift.GetComponentsInChildren<Renderer>(true).Select(r => r.bounds.max.x).DefaultIfEmpty(gift.position.x).Max();
        if (active)
            Require(giftMaxX <= 15.78f, "moved holiday gift1 (4) stays inside BigWindow (9) bounds");
        Log($"GRAVITY_GIFTS active={active} theme={(int)Game.LevelThemeVar.Value} giftPresent={giftPresent} giftActive={giftActive} " +
            $"at={Position(gift.position)} maxX={giftMaxX:F3}");

        if (active)
        {
            // The window table and a round table reuse the two other old sites.
            // FoodSpawn (24) lands 0.566 m from the original high table.
            FlatAt(food24, new Vector2(8.241f, 7.760f) + GravityTable6Shift);
            var vacatedSpots = new[]
            {
                new Vector3(4.45f, 0f, 4.137f), new Vector3(10.735f, 0f, 4.940f),
                new Vector3(10.035f, 0f, 1.040f)
            };
            var group4 = Root("GameObject (4)");
            var movedProps = clearedItems.Concat(new[]
            {
                food24, candle.transform, gift,
                group4.Find("bierglas (3)"), group4.Find("bierglas (4)"),
                group4.Find("viltje (2)"), group4.Find("viltje (3)"), group4.Find("viltje (4)")
            }).Where(t => t).ToArray();
            vacatedClear = !movedProps.Any(p => vacatedSpots.Any(s => FlatDistance(p.position, s) < .60f));
            Require(vacatedClear, "vacated dining tabletop spots remain clear of moved props");

            var windowChairs = new[] { "stoel_thick (2)", "stoel_thick (9)" }.Select(Root).ToArray();
            windowChairsMaxX = windowChairs.SelectMany(c => c.GetComponentsInChildren<Renderer>(true)).Max(r => r.bounds.max.x);
            Require(windowChairsMaxX <= 15.78f, "BigWindow (9) east chairs stay inside x <= 15.78m");

            static Bounds TopBounds(Transform t)
            {
                var rends = t.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
                var b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++)
                    b.Encapsulate(rends[i].bounds);
                return b;
            }

            var b1 = (Bounds)Rooms("NativeGravityAnomaly", "Bunker1Bounds");
            var b2 = (Bounds)Rooms("NativeGravityAnomaly", "Bunker2Bounds");
            var ramp = (Bounds)Rooms("NativeGravityAnomaly", "RampBounds");
            var t2p2 = TopBounds(table2p2.Find("table_round"));
            var t2p3 = TopBounds(table2p3.Find("table_round"));
            var t2p4 = TopBounds(table2p4.Find("table_round"));
            var t6 = TopBounds(table6.Find("table_rectangular (3)"));
            var tHighCorners = ProjectedTableCorners(tableHigh1);
            var banquet = TopBounds(Root("BigTable").Find("ReadyTable (12)/table_rectangular (3)"));
            banquet.Encapsulate(TopBounds(Root("BigTable").Find("ReadyTable (13)/table_rectangular (3)")));
            // Three round tables, one axis-aligned rectangular table, and one angled high table (projected via
            // its 4 tabletop mesh corners, not a world-axis Bounds AABB), plus banquet and anomaly structures.
            var solids = new[]
            {
                BoundsFootprintXZ(t2p2), BoundsFootprintXZ(t2p3), BoundsFootprintXZ(t2p4),
                BoundsFootprintXZ(t6), tHighCorners, BoundsFootprintXZ(banquet),
                BoundsFootprintXZ(b1), BoundsFootprintXZ(b2), BoundsFootprintXZ(ramp)
            };
            for (int i = 0; i < solids.Length; i++)
                for (int j = i + 1; j < solids.Length; j++)
                    if (PolygonsOverlapXZ(solids[i], solids[j]))
                        tableOverlaps++;
            Require(tHighCorners.Length == 4 &&
                Vector2.Distance(tHighCorners[0], tHighCorners[1]) > .4f &&
                Vector2.Distance(tHighCorners[1], tHighCorners[2]) > .4f &&
                tableOverlaps == 0, "moved dining tables, banquet and anomaly structures do not overlap");

            float g1 = b2.min.x - b1.max.x;
            float g2 = ramp.min.x - b2.max.x;
            float g3 = t2p2.min.z - b1.max.z;
            float g4 = t6.min.x - ramp.max.x;
            aislesCm = $"{Mm(g1) / 10},{Mm(g2) / 10},{Mm(g3) / 10},{Mm(g4) / 10}";
            Require(g1 >= 1.60f && g2 >= 1.60f && g3 >= 1.60f && g4 >= 1.60f,
                "four-way dining aisles around bunkers and ramp stay >= 1.60m");
        }

        // Only layouts that cut new openings replace Quad. This map draws on a separate layer without a map title.
        var map = Root("Minimap");
        var quad = map.Find("Quad");
        var paper = quad.GetComponent<MeshFilter>().sharedMesh;
        var ink = map.Find("RatLab · Floor plan");
        Require(map.GetComponentsInChildren<Transform>(true).Count(t => t.name == "RatLab · Floor plan") == (active ? 1 : 0) &&
            paper && paper.name != "RatLab · Floor plan" && (bool)ink == active,
            "gravity anomaly Tab floor plan matches selected layout");
        int tabTitles = map.GetComponentsInChildren<TextMeshPro>(true)
            .Count(t => t.isActiveAndEnabled && IsRemovedMapTitle(t.text));
        Require(tabTitles == 0, "gravity anomaly Tab floor plan omits the map title");
        var tabGeom = TabGeometry.Capture(ink, quad);
        int tabVerts = tabGeom.TotalVerts;
        int tabLabels = 0;
        if (active)
        {
            var b1 = (Bounds)Rooms("NativeGravityAnomaly", "Bunker1Bounds");
            var b2 = (Bounds)Rooms("NativeGravityAnomaly", "Bunker2Bounds");
            var ramp = (Bounds)Rooms("NativeGravityAnomaly", "RampBounds");
            var f1 = (Bounds)Rooms("NativeGravityAnomaly", "Float1Bounds");
            var f2Rot = Quaternion.Euler(0f, 14f, 0f);
            var f2Hx = f2Rot * (Vector3.right * GravityRoute[2].Size.x * .5f);
            var f2Hz = f2Rot * (Vector3.forward * GravityRoute[2].Size.y * .5f);
            var f2Center = new Vector2(GravityFloat2Top.x, GravityFloat2Top.z);
            var f2Corners = new[]
            {
                f2Center - new Vector2(f2Hx.x, f2Hx.z) - new Vector2(f2Hz.x, f2Hz.z),
                f2Center + new Vector2(f2Hx.x, f2Hx.z) - new Vector2(f2Hz.x, f2Hz.z),
                f2Center + new Vector2(f2Hx.x, f2Hx.z) + new Vector2(f2Hz.x, f2Hz.z),
                f2Center - new Vector2(f2Hx.x, f2Hx.z) + new Vector2(f2Hz.x, f2Hz.z)
            };
            var previous = (Bounds)Rooms("NativeGravityAnomaly", "Float2Bounds");
            for (int i = 3; i < GravityRoute.Length - 1; i++)
            {
                var s = GravityRoute[i];
                var deck = rootObj.transform.Find(GravityFloatName).Find(s.Deck).GetComponent<BoxCollider>().bounds;
                var from = previous.ClosestPoint(deck.center);
                var to = deck.ClosestPoint(previous.center);
                bool Link(float t)
                {
                    var p = Vector3.Lerp(from, to, t);
                    return tabGeom.HitPoint(new Vector2(p.x, p.z), .025f, TabPaint.Ramp);
                }
                // At the north window the filled stock table would also pass a furniture-colour test.
                // Check both wings and the tip of the lighter arrow towards the next landing.
                var center = new Vector2(s.Target.x, s.Target.z);
                var next = GravityRoute[i + 1].Target;
                var direction = (new Vector2(next.x, next.z) - center).normalized;
                var side = new Vector2(-direction.y, direction.x) * .06f;
                bool Arrow(Vector2 point) => tabGeom.HitPoint(point, .015f, TabPaint.Ramp);
                var outline = BoundsFootprintXZ(deck);
                bool Border(int j) => tabGeom.HitPoint(outline[j], .08f, TabPaint.Ramp) &&
                    tabGeom.HitPoint((outline[j] + outline[(j + 1) % 4]) * .5f, .02f, TabPaint.Ramp);
                Require(Enumerable.Range(0, 4).All(Border) && Link(.25f) && Link(.75f) &&
                    Arrow(center + direction * .10f) && Arrow(center - side) && Arrow(center + side),
                    $"Tab outline, jump link and direction arrow match {s.Name}");
                previous = deck;
            }
            bool left = tabGeom.MatchesQuadShape(BoundsFootprintXZ(b1), filled: true);
            bool right = tabGeom.MatchesQuadShape(BoundsFootprintXZ(b2), filled: true);
            bool slope = tabGeom.MatchesQuadShape(BoundsFootprintXZ(ramp), .18f) &&
                tabGeom.HitPoint(new Vector2(11.01f, 3.85f), .18f, TabPaint.Ramp);
            bool table = tabGeom.MatchesQuadShape(BoundsFootprintXZ(f1), .18f);
            bool crate = tabGeom.MatchesQuadShape(f2Corners, .18f);
            bool first = tabGeom.HitPoint(new Vector2(10.9825f, 4.76f), .025f, TabPaint.Furniture);
            bool second = tabGeom.HitPoint(new Vector2(10.412f, 5.636f), .025f, TabPaint.Furniture);
            bool moved = HasRelocatedGravityTablesTabInk(roots, tabGeom);
            Log($"gravity tab verts={tabVerts} style={tabGeom.StyleOk} cover={left}/{right} ramp={slope} decks={table}/{crate} jumps={first}/{second} moved={moved}");
            Require(tabVerts > 0 && tabGeom.StyleOk && tabGeom.Tris.Length > 0 &&
                left && right && slope && table && crate && first && second && moved,
                "gravity anomaly Tab covers, ramp, floating platforms, jump links and five relocated tables match the room");
            var allLabels = ink.GetComponentsInChildren<TextMeshPro>(true);
            tabLabels = allLabels.Length;
            Require(tabLabels == 0 && !allLabels.Any(t => t.text is GravityLabelZh or GravityLabelEn),
                "gravity anomaly Tab floor plan adds no labels");
        }

        Log($"GRAVITY_SHAPE active={active} root={(bool)rootObj} menu={menu} netObjs={netObjs} " +
            $"ceilingProps={ceilingProps} ceilingCols={ceilingCols} ceilingY={ceilingY:F3} minPropY={minPropY:F3} " +
            $"headroomHits={headroomHits} lights={lights} dualTone={dualTone} unshadowed={unshadowed} " +
            $"stockMats={stockMats} floorHole={floorHoleOk} food24Ok={food24Ok} " +
            $"diningFood={diningFoods.Length}/{diningBad} spawnsOk={spawnsOk} vacatedClear={vacatedClear} " +
            $"windowChairsMaxX={windowChairsMaxX:F3} tableOverlaps={tableOverlaps} aislesCm={aislesCm} " +
            $"floatCols={floatCols} chefSightClear={chefSightClear} tab={tabVerts} tabLabels={tabLabels} tabTitles={tabTitles}");

        return $" table6={Position(table6.position)} high1={Position(tableHigh1.position)}" +
            $" candle={Position(candle.transform.position)} gift={Position(gift.position)} giftOn={giftActive}" +
            $" float1={Position(GravityFloat1Top)} float2={Position(GravityFloat2Top)} tab={tabVerts}";
    }

    private static IEnumerable<Func<bool>> RunGravityParkour()
    {
        // Finish the first descent unassisted. A second full climb leaves the mouse on the last deck
        // for a capture without teleporting it up there or interrupting the landing measurement.
        foreach (var wait in ClimbGravityRoute(false))
            yield return wait;
        foreach (var wait in ClimbGravityRoute(true))
            yield return wait;
        foreach (var wait in GravityCatch())
            yield return wait;
    }

    private static IEnumerable<Func<bool>> ClimbGravityRoute(bool chase)
    {
        var body = Rat.CharacterController;
        var run = chase ? "chase-" : "parkour-";
        Vector3 Feet() => body.bounds.center - Vector3.up * body.bounds.extents.y;
        if (!IsChef)
        {
            Rat.TeleportTo(GravityRampToe + Vector3.up * .125f, Quaternion.LookRotation(Vector3.forward));
            GameCamera.instance.HardsetPosition();
        }
        yield return Until("both see mouse at ramp toe", () => LocalControl() && Free &&
            FlatDistance(Feet(), GravityRampToe) < .18f && Mathf.Abs(Feet().y) < .10f &&
            (IsChef || body.isGrounded && !Rat.GetCurrentTeleport()), 12);
        _gravityJumpCount = _samples = 0;
        _gravityPeak = _gravityDistance = 0f;
        _gravityPrev = body.bounds.center;
        yield return Gate("gravity-" + run + "start");
        int count = GravityRoute.Length - (chase ? 1 : 0);
        for (int leg = 0; leg < count; leg++)
        {
            var (name, target, deck, _, _) = GravityRoute[leg];
            float from = Feet().y;
            float apex = from;
            int samples = 0, steady = 0;
            if (!IsChef)
            {
                _gravityLeg = leg;
                _gravityJump = _gravityJumpSent = _gravityAirborne = false;
                _arrived = false;
                _gravityStart = body.bounds.center;
                _gravityError = null;
                _walkInput = Vector2.zero;
                _gravityDriving = true;
            }

            // The remote controller does not own isGrounded. Observe ascent, descent and the same
            // physical support under both copies instead of treating the spectator as always grounded.
            bool Landed()
            {
                if (_gravityError != null)
                    throw new InvalidOperationException(_gravityError);
                var p = Feet();
                samples++;
                apex = Mathf.Max(apex, p.y);
                if (!Free || !LocalControl())
                    throw new InvalidOperationException($"Lost gravity control at {name} feet={p:F3}.");
                if (samples % 48 == 0)
                    Log($"gravity={run}{name} feet={p:F3} apex={apex:F3} jump={_gravityJumpSent} airborne={_gravityAirborne}");
                bool near = FlatDistance(p, target) < (name == "floor" ? .30f : .20f) && Mathf.Abs(p.y - target.y) < .095f;
                if (!near || (!IsChef && (_gravityDriving || !body.isGrounded)))
                {
                    steady = 0;
                    return false;
                }
                bool supported = Physics.RaycastAll(p + Vector3.up * .12f, Vector3.down, .23f,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(h => !h.rigidbody && h.normal.y > .95f && Mathf.Abs(h.point.y - p.y) < .095f &&
                        (deck != null ? h.collider.name == deck && h.transform.root.name == GravityRootName :
                            name == "ramp" ? h.transform.parent && h.transform.parent.name == "RatLab · Ramp landing" :
                            h.transform.root.name != GravityRootName && !h.collider.GetComponentInParent<PlayerController>()));
                steady = supported ? steady + 1 : 0;
                return steady >= 3;
            }
            yield return Until($"gravity {run}{name}", Landed, 12);
            var feet = Feet();
            if (deck != null)
            {
                if (!chase)
                    Log($"GRAVITY_AIR stage={name} owner={!IsChef} from={Mm(from)} apex={Mm(apex)} end={Mm(feet.y)} samples={samples}");
                Require(Mathf.Abs(from - GravityRoute[leg - 1].Target.y) < .10f &&
                    apex > Mathf.Max(from, feet.y) + .05f && (IsChef || _gravityJumpSent && _gravityAirborne),
                    $"observed ascent and landing on {run}{name}");
            }
            Require(Free && (IsChef || _arrived && body.isGrounded), $"mouse landed on {run}{name} without stun");
            if (!chase)
                Log($"GRAVITY_PARKOUR stage={name} owner={!IsChef} at={Position(feet)} grounded={steady >= 3} stunned={Rat.IsStunnedOrDead()} peak={Mm(_gravityPeak)}");
            yield return Gate("gravity-" + run + name);
        }
        if (!IsChef)
            Require(_gravityJumpCount == GravityRoute.Length - 2 && _gravityPeak < .35f && body.isGrounded && Free,
                "continuous rat parkour chain used jumps with zero mid-chain teleport");
        if (chase)
            Log($"GRAVITY_CHASE stage={GravityRoute[^2].Name} owner={!IsChef} at={Position(Feet())} jumps={_gravityJumpCount}");
        else if (!IsChef)
            Log($"GRAVITY_CHAIN steps={_samples} distance={Mm(_gravityDistance)} peak={Mm(_gravityPeak)} jumps={_gravityJumpCount} grounded={body.isGrounded} stunned={Rat.IsStunnedOrDead()}");
    }

    private static IEnumerable<Func<bool>> GravityCatch()
    {
        var body = Chef.CharacterController;
        var path = new[]
        {
            new Vector3(9.69f, 0, 2.80f), new Vector3(9.69f, 0, 4.80f),
            new Vector3(9.69f, 0, 2.70f), new Vector3(6.75f, 0, 2.70f),
            new Vector3(6.75f, 0, 6.25f), new Vector3(6.06f, 0, 6.25f)
        };
        if (IsChef)
        {
            Chef.TeleportTo(path[0] + Vector3.up * (body.height * .5f - body.center.y + .04f),
                Quaternion.LookRotation(Vector3.forward));
            GameCamera.instance.HardsetPosition();
        }
        yield return Until("chef beside the ramp", () => LocalControl() && Free &&
            FlatDistance(body.bounds.center, path[0]) < .15f && (!IsChef || body.isGrounded), 8);
        yield return Gate("gravity-bypass-start");
        if (IsChef)
        {
            yield return DrivePassage(Lane.Doors, 18, path);
            Require(_arrived && _peak <= .16f && _samples > 30 && _distance > 6f && body.isGrounded,
                "chef walked continuously through the ground aisle");
        }
        yield return Until("both see chef beside the last deck", () => FlatDistance(body.bounds.center, path[^1]) < .15f, 20);
        var feet = body.bounds.center - Vector3.up * body.bounds.extents.y;
        var last = GravityRoute[^2].Target;
        Require(Free && Mathf.Abs(feet.y) < .13f && FlatDistance(Rat.CharacterController.bounds.center, last) < .20f &&
            Mathf.Abs(Rat.CharacterController.bounds.min.y - last.y) < .10f, "mouse remained on the last deck during the bypass");
        Log($"GRAVITY_BYPASS owner={IsChef} at={Position(feet)} steps={(IsChef ? _samples : 0)} distance={(IsChef ? Mm(_distance) : 0)} peak={(IsChef ? Mm(_peak) : 0)}");
        yield return Gate("gravity-bypass");
        var grip = Rat.GetComponentInChildren<RatPickupInteractable>();
        if (IsChef)
        {
            var hit = grip.GetComponentsInChildren<SphereCollider>().Single(c => c.name == "GrabSize");
            Require(Vector3.Distance(Eye.position, hit.bounds.center) < Chef.MaxGrabDistance,
                "chef is within native reach of mouse on the last deck");
            foreach (var wait in UseSelected("gravity-grab", grip, () => hit.bounds.center))
                yield return wait;
        }
        yield return Until("native pickup on deck", () => Gripped && grip.CanDropVar.Value &&
            Vector3.Distance(Rat.CharacterController.transform.position, Chef.RatHoldTransform.position) < .65f, 12);
        string Grab(string stage) => $"GRAVITY_GRAB stage={stage} chef={Chef.NetworkObjectId} mouse={Rat.NetworkObjectId} " +
            $"held={Gripped} caught={CatchScore(true)} trapped={CatchScore(false)}";
        Log(Grab("held"));
        yield return Gate("gravity-held");
        if (IsChef)
            foreach (var wait in UseSelected("gravity-release", grip, () => Eye.position + Vector3.right))
                yield return wait;
        yield return Until("native free drop after gravity catch", () => Free && LocalControl() && (IsChef ||
            Rat.CharacterController.isGrounded) && Rat.CharacterController.bounds.min.y < .15f, 12);
        Require(CatchScore(true) == 0 && CatchScore(false) == 0 && Points() == 0 &&
            Game.RestaurantRatingVar.Value == 4, "chef released the mouse without caging or scoring");
        Log(Grab("free"));
        yield return Gate("gravity-free");
    }

    // Vanilla CandleInteractable is extinguish-only here without a lighter and Relight.
    private static IEnumerable<Func<bool>> ExtinguishMovedCandle()
    {
        var group4 = GameObject.Find("/GameObject (4)").transform;
        var candle = group4.Find("Candle (1)").GetComponent<CandleInteractable>();
        var goal = Only<ExtinguishCandlesGoal>();
        int need = GameDifficultySettings.Current.ExtinguishCandleCount;
        Require(need >= 2 && Game.GetGoalAmount(GameGoal.ExtinguishCandles) >= 2 &&
            Game.GoalIsActive(GameGoal.ExtinguishCandles) && candle && candle.IsSpawned &&
            candle.IsOnVar.Value && goal.CandlesExtinguishedVar.Value == 0,
            "native ExtinguishCandles starts open with moved candle lit and target >= 2");
        Log($"GRAVITY_CANDLE stage=before id={candle.NetworkObjectId} on={candle.IsOnVar.Value} amount={goal.CandlesExtinguishedVar.Value} at={Position(candle.transform.position)}");
        yield return Gate("gravity-candle-before");

        if (!IsChef)
        {
            var tableHigh = group4.Find("table_high (1)");
            Vector3 stand = default;
            bool placed = false;
            foreach (float radius in new[] { .23f, .20f, .27f })
            {
                foreach (var side in new[] { Vector3.left, Vector3.back, Vector3.forward, Vector3.right })
                {
                    var probe = candle.transform.position + side * radius + Vector3.up * .18f;
                    var hit = Physics.RaycastAll(probe, Vector3.down, .38f, Physics.DefaultRaycastLayers,
                            QueryTriggerInteraction.Ignore)
                        .Where(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>())
                        .OrderBy(h => h.distance).FirstOrDefault();
                    if (hit.collider && hit.normal.y >= .85f && hit.collider.transform.IsChildOf(tableHigh))
                    {
                        stand = hit.point;
                        placed = true;
                        break;
                    }
                }
                if (placed)
                    break;
            }
            Require(placed, "found supported spot on moved table_high (1) beside Candle (1)");
            Rat.TeleportTo(stand + Vector3.up * .125f, Quaternion.LookRotation(Flat(candle.transform.position - stand)));
            GameCamera.instance.HardsetPosition();
            yield return Delay(.40f);
            Require(Rat.CharacterController.isGrounded && !Rat.IsStunnedOrDead(),
                "mouse standing grounded on moved table_high (1)");
            foreach (var step in UseSelected("moved-candle", candle, () => candle.transform.position + Vector3.up * .12f))
                yield return step;
        }
        yield return Until("replicated candle extinguished", () => !candle.IsOnVar.Value &&
            goal.CandlesExtinguishedVar.Value == 1, 10);
        Require(!Game.GoalCompleted(GameGoal.ExtinguishCandles) && Game.GoalIsActive(GameGoal.ExtinguishCandles) &&
            Points() == 0 && Game.RestaurantRatingVar.Value == 4,
            "single extinguished candle leaves task open with zero score");
        Log($"GRAVITY_CANDLE stage=after id={candle.NetworkObjectId} on={candle.IsOnVar.Value} amount={goal.CandlesExtinguishedVar.Value} at={Position(candle.transform.position)}");
        yield return Gate("gravity-candle-after");
    }
}
