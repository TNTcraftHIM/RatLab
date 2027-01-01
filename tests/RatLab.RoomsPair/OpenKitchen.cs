using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private const string OpenKitchenRootName = "RatLab · OpenKitchen";
    private const string OpenKitchenArchZh = "开放厨房";
    private const string OpenKitchenArchEn = "Open Kitchen";
    private const string OpenKitchenAlleyZh = "南巷";
    private const string OpenKitchenAlleyEn = "South Alley";

    private static readonly Vector3 OpenKitchenNorthArch = new(-2f, 0f, 3f);
    private static readonly Vector3 OpenKitchenEastArch = new(2f, 0f, -3.275f);
    private static readonly Vector3 OpenKitchenNorthPier = new(2f, 0f, -1.275f);
    private static readonly Vector3 OpenKitchenBellTarget = new(-2.52f, 1.143f, -2.42f);
    private static readonly Vector3 OpenKitchenSwitchTarget = new(1.796f, 1.554f, -1.30f);
    private static readonly Vector3 OpenKitchenSwitchHome = new(1.796f, 1.554f, -2.9004f);
    private static readonly Vector3 OpenKitchenEastGate = new(6f, 0f, -13.45f);
    private static readonly Vector3 OpenKitchenWestGate = new(2f, 0f, -18f);

    private static string ExpectedSouthAlleyLabel() =>
        SokLoc.instance.CurrentLanguage is "Chinese (Simplified)" or "Chinese (Traditional)"
            ? OpenKitchenAlleyZh
            : OpenKitchenAlleyEn;

    private static bool TabPaperCut(Transform quad, Mesh paper, Vector3 point)
    {
        var panels = paper.vertices;
        var local = quad.InverseTransformPoint(point);
        for (int i = 0; i < panels.Length; i += 4)
            if (local.x >= panels[i].x && local.x <= panels[i + 2].x &&
                local.y >= panels[i].y && local.y <= panels[i + 2].y)
                return false;
        return true;
    }

    private static int CountOpenKitchenTabOpenings(Transform quad, Mesh paper, out bool pierUncut)
    {
        pierUncut = !TabPaperCut(quad, paper, OpenKitchenNorthPier);
        return (TabPaperCut(quad, paper, OpenKitchenNorthArch) ? 1 : 0) +
            (TabPaperCut(quad, paper, OpenKitchenEastArch) ? 1 : 0) +
            (TabPaperCut(quad, paper, OpenKitchenWestGate) ? 1 : 0) +
            (TabPaperCut(quad, paper, OpenKitchenEastGate) ? 1 : 0);
    }

    // Both the south alley and the glasswash passage reuse the sides of the original drawing.
    private static bool HasEastPassageTabInk(TabGeometry tab, Transform quad, Mesh paper)
    {
        bool StockSide(float x, float z) => !TabPaperCut(quad, paper, new Vector3(x, 0, z)) &&
            tab.PassageClear(new Vector2(x, z), .20f);
        return StockSide(2f, -15f) && StockSide(6f, -16.5f) &&
            StockSide(2f, -16f) && StockSide(6f, -16f) &&
            tab.HitPoint(new Vector2(4f, -19f), .01f, TabPaint.Stock) &&
            tab.HitPoint(new Vector2(4f, -12.45f), .01f, TabPaint.Stock) &&
            tab.HitPoint(new Vector2(6f, -18.675f), .01f, TabPaint.Stock) &&
            tab.PassageClear(new Vector2(OpenKitchenWestGate.x, OpenKitchenWestGate.z), .40f) &&
            tab.PassageClear(new Vector2(OpenKitchenEastGate.x, OpenKitchenEastGate.z), .40f);
    }

    private static bool HasOpenKitchenTabInk(TabGeometry tab, Transform quad, Mesh paper)
    {
        var island = BoundsFootprintXZ(new Bounds(new(-2f, 0f, -2.5f), new(1.54f, 0f, 2.32f)));
        var shelf = BoundsFootprintXZ(new Bounds(new(4f, 0f, -16f), new(.78f, 0f, 1.80f)));
        // The alley has 1.20 m clear openings. The glasswash passage checks its wider jambs separately.
        foreach (var gate in new[] { OpenKitchenWestGate, OpenKitchenEastGate })
            foreach (var dir in new[] { Vector3.forward, Vector3.back })
                if (!TabPaperCut(quad, paper, gate + dir * .50f) || TabPaperCut(quad, paper, gate + dir * .75f))
                    return false;
        return tab.StyleOk && tab.MatchesQuadShape(island, filled: true) &&
            tab.HitPoint(new Vector2(-1.28f, -2.32f), .01f, TabPaint.Furniture) &&
            tab.HitPoint(new Vector2(-2.36f, -1.37f), .01f, TabPaint.Furniture) &&
            tab.MatchesQuadShape(shelf, filled: true) && HasEastPassageTabInk(tab, quad, paper) &&
            tab.PassageClear(new Vector2(OpenKitchenNorthArch.x, OpenKitchenNorthArch.z), .40f) &&
            tab.PassageClear(new Vector2(OpenKitchenEastArch.x, OpenKitchenEastArch.z), .40f);
    }

    private static bool _openKitchenDriving;
    private static Vector3 _openKitchenStart, _openKitchenEnd;

    private static bool TickOpenKitchenWalk()
    {
        if (!_openKitchenDriving)
            return false;
        try
        {
            var body = Rat.CharacterController;
            if (!Rat.IsOwner || !Rat.IsControlled || !Rat.CanControlCharacter() || Rat.IsStuck ||
                Rat.IsStunnedOrDead() || Rat.IsHeldByChef || !Active || !(bool)Rooms("RoomsPlugin", "Released"))
                throw new InvalidOperationException("Lost control during open-kitchen EastGate walk.");
            var point = body.bounds.center;
            _samples++;
            _distance += FlatDistance(point, _previous);
            _peak = Mathf.Max(_peak, Vector3.Distance(point, _previous));
            _low = Mathf.Min(_low, body.bounds.min.y);
            _high = Mathf.Max(_high, body.bounds.min.y);
            if (_peak > .16f || _low < -.06f || _high > .12f)
                throw new InvalidOperationException($"Lost floor contact at {point:F3} feet={_low:F3}..{_high:F3} peak={_peak:F4}");
            if (_previous.x < OpenKitchenEastGate.x && point.x >= OpenKitchenEastGate.x)
            {
                var hit = Vector3.Lerp(_previous, point, (OpenKitchenEastGate.x - _previous.x) / (point.x - _previous.x));
                Require(_crossings == 0 && Mathf.Abs(hit.z - OpenKitchenEastGate.z) < .22f,
                    "controlled mouse crossed the EastGate seam");
                _crossings++;
            }
            _previous = point;
            var delta = Flat(_openKitchenEnd - point);
            var speed = Flat(Rat.Velocity);
            if (delta.magnitude < .08f && speed.magnitude < .012f && body.isGrounded)
            {
                _walkInput = Vector2.zero;
                _arrived = true;
                _openKitchenDriving = false;
                return true;
            }
            float drag = Rat.Movement.Drag;
            var move = delta - speed * (drag / Mathf.Max(.01f, 1 - drag));
            var view = GameCamera.instance.transform;
            _walkInput = move.magnitude < .03f ? Vector2.zero :
                new Vector2(Vector3.Dot(move.normalized, Flat(view.right).normalized),
                    Vector3.Dot(move.normalized, Flat(view.forward).normalized));
        }
        catch (Exception error)
        {
            _openKitchenDriving = false;
            _walkInput = Vector2.zero;
            _walkError = error.ToString();
        }
        return true;
    }

    private static string CheckOpenKitchen(GameObject[] roots, NetworkBehaviour[] native)
    {
        bool active = ReorderRoom == 16;
        Transform Root(string name) => roots.Single(o => o.name == name).transform;
        var rootObj = roots.SingleOrDefault(o => o.name == OpenKitchenRootName);
        int menu = Host ? (int)Rooms("RoomsPlugin", "ExpansionChoice") : 0;

        Require((bool)Rooms("NativeOpenKitchen", "Active") == active &&
            (bool)Rooms("NativeReorder", "WithOpenKitchen") == active &&
            !(bool)Rooms("NativeReorder", "WithEastLoop") &&
            !(bool)Rooms("NativeReorder", "WithGravityAnomaly") &&
            (active ? rootObj && rootObj.activeInHierarchy : !rootObj) &&
            (!Host || menu == (active ? 17 : 0)),
            "open kitchen state, root and host menu index match the selected layout");

        int netObjs = rootObj ? rootObj.GetComponentsInChildren<NetworkObject>(true).Length : 0;
        Require(netObjs == 0, "open kitchen static root carries zero NetworkObjects");

        // Stock doors (5) and (6): colliders under doorframe/door_inside off when active, NetworkObject alive.
        bool DoorsOff()
        {
            foreach (string doorName in new[] { "WorkingDoor (5)", "WorkingDoor (6)" })
            {
                var door = Root(doorName);
                var leaf = door.Find("door_inside/Cube.320")?.GetComponent<BigRotatingDoorInteractable>();
                if (!leaf || !leaf.IsSpawned)
                    return false;
                var frameCols = door.Find("doorframe").GetComponentsInChildren<Collider>(true);
                var leafCols = door.Find("door_inside").GetComponentsInChildren<Collider>(true);
                if (frameCols.Concat(leafCols).Any(c => c.enabled) == active)
                    return false;
                if (door.TryGetComponent<DoorOccluder>(out var occluder) && occluder.enabled == active)
                    return false;
            }
            return true;
        }
        bool doorsOff = DoorsOff();
        Require(doorsOff, "stock WorkingDoor (5/6) colliders toggle with open kitchen while NetworkObjects stay spawned");

        bool Pipe(bool right) => roots.Single(o => o.name == "InPipeRegion" &&
            (o.transform.position.x > 0) == right).GetComponent<BoxCollider>().enabled;
        bool GrilleActive(string name)
        {
            var cover = Root(name).GetComponent<RemoveRoosterInteractable>();
            return cover && cover.IsSpawned && cover.GetComponentsInChildren<Collider>(true).Any(c => c.enabled);
        }
        bool westOk = Pipe(false) && GrilleActive("RoosterInteractable (2)") && GrilleActive("RoosterInteractable (3)") &&
            Root("pipe_90_degrees (2)").gameObject.activeInHierarchy &&
            Root("pipe_straight (2)").gameObject.activeInHierarchy;
        bool grillesOff = GrilleActive("RoosterInteractable") != active && GrilleActive("RoosterInteractable (1)") != active;
        bool eastPipeOff = Pipe(true) != active;
        Require(westOk && grillesOff && eastPipeOff,
            "only east duct, sound region and grilles toggle while west duct stays intact");

        var phone = Only<PhoneInteractable>();
        var kitchenSink = UnityEngine.Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None)
            .Single(s => s.GameGoal == GameGoal.OverflowSinkKitchen);
        var gas = Only<GasLeakGoal>();
        var lightSwitch = Root("LightSwitch").GetComponent<LightSwitchInteractable>();
        Require(phone && phone.IsSpawned && kitchenSink && kitchenSink.IsSpawned &&
            gas && gas.IsSpawned && lightSwitch && lightSwitch.IsSpawned,
            "phone, kitchen sink, gas leak and light switch remain spawned");
        var expectedSwitch = active ? OpenKitchenSwitchTarget : OpenKitchenSwitchHome;
        Require(Vector3.Distance(lightSwitch.transform.position, expectedSwitch) < .03f,
            "light switch matches active north pier or stock home position");

        var basin = Root("bathroom_sink_2").GetComponent<SinkOverflow>();
        var tap = basin.GetComponentInChildren<OpenFaucetInteractable>();
        var water = (Vector3)Read(basin, "waterPlaneStart");
        WatchBasin(basin, active);
        bool waterAligned = WaterAligned(basin);
        Require(basin && basin.IsSpawned && tap && tap.IsSpawned &&
            !native.Any(o => o.NetworkObjectId == basin.NetworkObjectId || o.NetworkObjectId == tap.NetworkObjectId) &&
            waterAligned, "bathroom_sink_2 shifted +0.65m in Z with aligned water anchors");

        Require(_bell && _bell.IsSpawned && (TasksOn || !active ||
            Vector3.Distance(_bell.transform.position, OpenKitchenBellTarget) < .015f &&
            Vector3.Distance(_bell.AlertTransform.position, OpenKitchenBellTarget) < .5f),
            "service bell stays spawned and moves to island west when tasks are off");

        Physics.SyncTransforms();
        static RaycastHit[] StaticHits(Vector3 start, Vector3 direction, float distance) =>
            Physics.RaycastAll(start, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>())
                .OrderBy(h => h.distance).ToArray();

        bool Blocked(Vector3 start, Vector3 direction, float distance) => StaticHits(start, direction, distance).Length > 0;
        bool northArchClear = !Blocked(new(-2f, 1.0f, 2.4f), Vector3.forward, 1.2f) &&
            !Blocked(new(-2f, 1.705f, 2.4f), Vector3.forward, 1.2f);
        bool eastArchClear = !Blocked(new(1.4f, 1.0f, -3.275f), Vector3.right, 1.2f) &&
            !Blocked(new(1.4f, 1.705f, -3.275f), Vector3.right, 1.2f);
        bool pierBlocked = Blocked(new(1.5f, 1.4f, -1.275f), Vector3.right, 1.0f);
        bool archClear = northArchClear == active && eastArchClear == active && pierBlocked;
        Require(archClear, "north and east arches open cleanly while north pier stays solid");

        bool screenBarBlocked = false, screenNorthBlocked = false, screenWestClear = false;
        bool islandClear = false, shelfClear = false;
        if (active)
        {
            static RaycastHit[] SightHits(Vector3 from, Vector3 to)
            {
                var delta = to - from;
                return Physics.RaycastAll(from, delta.normalized, delta.magnitude, Physics.DefaultRaycastLayers,
                        QueryTriggerInteraction.Ignore)
                    .Where(h => !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>() &&
                        !h.collider.GetComponentInParent<BellInteractable>() &&
                        !h.collider.GetComponentInParent<PickUpInteractable>())
                    .OrderBy(h => h.distance).ToArray();
            }

            var bellAim = OpenKitchenBellTarget + Vector3.up * .14f;
            var barHits = SightHits(new(2.40f, 1.60f, -2.42f), bellAim);
            var northHits = SightHits(new(-2.36f, 1.60f, 2.80f), bellAim);
            var westHits = SightHits(new(-3.80f, 1.60f, -2.42f), bellAim);
            screenBarBlocked = barHits.Length > 0 && barHits[0].collider.transform.IsChildOf(rootObj.transform) &&
                Mathf.Abs(barHits[0].point.x + 1.28f) < .08f;
            screenNorthBlocked = northHits.Length > 0 && northHits[0].collider.transform.IsChildOf(rootObj.transform) &&
                Mathf.Abs(northHits[0].point.z + 1.37f) < .08f;
            screenWestClear = westHits.Length == 0;
            Require(screenBarBlocked && screenNorthBlocked && screenWestClear,
                "L-screen blocks bar and north arch sightlines while keeping the west lane clear");

            bool SolidCapsule(Vector3 a, Vector3 b, float radius, Transform owner) =>
                Physics.OverlapCapsule(a, b, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(c => !c.isTrigger && !c.attachedRigidbody && !c.GetComponentInParent<PlayerController>() &&
                        c.transform.IsChildOf(owner));
            var island = Root("preptable (2)");
            var shelf = Root("stellingkast (8)");
            islandClear = !SolidCapsule(new(-2.90f, .115f, -2.50f), new(-1.10f, .115f, -2.50f), .10f, island);
            shelfClear = !SolidCapsule(new(3.10f, .115f, -16.00f), new(4.90f, .115f, -16.00f), .10f, shelf);
            Require(islandClear && shelfClear &&
                Physics.RaycastAll(new(4.00f, .10f, -16.00f), Vector3.up, .35f, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore).Any(h => h.collider.transform.IsChildOf(shelf)),
                "rat capsule clears under the rotated island and relocated shelf");
        }

        bool seamTrim = CheckOpenKitchenSeam(Root, rootObj);

        // Optional ActiveForHolidays gifts: active+moved on Holidays, inactive on Regular and reset.
        bool holidays = Game.LevelThemeVar.Value == LevelTheme.Holidays;
        var holidayRoot = Root("ActiveForHolidays");
        var specs = new (string Name, Vector3 Home, Vector3 Moved)[]
        {
            ("gift3", new(-2.951f, 0f, -2.1344f), new(-1.7424f, 0f, -1.558f)),
            ("gift3 (1)", new(-0.736f, 0f, 3.0386f), new(-3.20f, 0f, -5.85f)),
            ("gift1_open (1)", new(1.256f, 0f, -18.2794f), new(3.946f, 0f, -16.2994f))
        };
        int presentGifts = 0, activeGifts = 0;
        var giftEntries = new List<string>(specs.Length);
        foreach (var (name, home, moved) in specs)
        {
            var expected = active ? moved : home;
            var match = holidayRoot.GetComponentsInChildren<Transform>(true)
                .SingleOrDefault(t => t.name == name && (FlatDistance(t.position, home) < .05f || FlatDistance(t.position, moved) < .05f));
            if (!match)
            {
                giftEntries.Add($"{name}@missing");
                continue;
            }
            presentGifts++;
            bool shown = match.gameObject.activeInHierarchy;
            if (shown)
                activeGifts++;
            Require(shown == holidays && FlatDistance(match.position, expected) < .04f,
                $"holiday gift {name} follows theme and active layout");
            giftEntries.Add($"{name}@{(shown ? 1 : 0)}:{Position(match.position)}");
        }
        Log($"KITCHEN_GIFTS active={active} theme={(int)Game.LevelThemeVar.Value} count={presentGifts}/{activeGifts} items={string.Join(",", giftEntries)}");

        // Minimap floor plan overlay: 4 cut openings, style-resilient island/screen/alley/shelf geometry,
        // clear doorway passages, real room clue South Alley, and zero map titles anywhere on Minimap.
        var map = Root("Minimap");
        var quad = map.Find("Quad");
        var paper = quad.GetComponent<MeshFilter>().sharedMesh;
        var ink = map.Find("RatLab · Floor plan");
        Require(map.GetComponentsInChildren<Transform>(true).Count(t => t.name == "RatLab · Floor plan") == (active ? 1 : 0) &&
            (paper.name == "RatLab · Floor plan") == active && (bool)ink == active,
            "open kitchen Tab floor plan matches selected layout");
        int tabTitles = map.GetComponentsInChildren<TextMeshPro>(true)
            .Count(t => t.isActiveAndEnabled && IsRemovedMapTitle(t.text));
        Require(tabTitles == 0, "open kitchen Tab floor plan omits the map title");
        var tabGeom = TabGeometry.Capture(ink, quad);
        int tabVerts = tabGeom.TotalVerts;
        int tabOpenings = 0;
        string roomLabel = "-";
        string alleyLabel = ExpectedSouthAlleyLabel();
        if (active)
        {
            tabOpenings = CountOpenKitchenTabOpenings(quad, paper, out bool pierUncut);
            var allLabels = ink.GetComponentsInChildren<TextMeshPro>(true);
            var activeLabels = allLabels.Where(t => t.isActiveAndEnabled).ToArray();
            roomLabel = activeLabels.Length == 0
                ? "-"
                : string.Join("/", activeLabels.Select(t => t.text));
            Require(tabVerts > 0 && tabOpenings == 4 && pierUncut && HasOpenKitchenTabInk(tabGeom, quad, paper) &&
                allLabels.Length == 1 && activeLabels.Length == 1 &&
                activeLabels[0].text == alleyLabel &&
                !activeLabels.Any(t => t.text is OpenKitchenArchZh or OpenKitchenArchEn) &&
                FlatDistance(activeLabels[0].transform.position, new(4.15f, 0f, -14.35f)) < .02f,
                "open kitchen Tab cuts four openings, outlines island and south alley, and names only South Alley");
        }
        Log($"KITCHEN_SHAPE active={active} root={(bool)rootObj} menu={menu} netObjs={netObjs} doorsOff={doorsOff} " +
            $"grillesOff={grillesOff} eastPipeOff={eastPipeOff} westOk={westOk} phone={phone.IsSpawned} " +
            $"kitchenSink={kitchenSink.IsSpawned} gas={gas.IsSpawned} switch={Position(lightSwitch.transform.position)} " +
            $"basin={Position(basin.transform.position)} water={Position(water)} waterAligned={waterAligned} " +
            $"bell={Position(_bell.transform.position)} screenBarBlocked={screenBarBlocked} " +
            $"screenNorthBlocked={screenNorthBlocked} screenWestClear={screenWestClear} islandClear={islandClear} " +
            $"shelfClear={shelfClear} archClear={archClear} seamTrim={seamTrim} tab={tabVerts} " +
            $"tabOpenings={tabOpenings} tabTitles={tabTitles} roomLabel={roomLabel}");

        return $" switch={Position(lightSwitch.transform.position)} basin={Position(basin.transform.position)}" +
            $" water={Position(water)} gifts={presentGifts}/{activeGifts} tab={tabVerts}";
    }

    private static bool CheckOpenKitchenSeam(Func<string, Transform> root, GameObject openKitchen)
    {
        Physics.SyncTransforms();
        var stall = root("doorway (11)");
        var tile = stall.Find("Plane.036/Plane.050");
        var skirt = stall.Find("Cube.102");
        var nativeDoor = root("WorkingDoor (2)");
        var leaf = nativeDoor.Find("door_inside/Cube.320").GetComponent<BigRotatingDoorInteractable>();
        Require(leaf && leaf.IsSpawned && leaf.GetComponent<MeshCollider>().enabled &&
            nativeDoor.Find("doorframe").GetComponent<MeshCollider>().enabled &&
            tile.gameObject.activeInHierarchy == !openKitchen && skirt.gameObject.activeInHierarchy == !openKitchen &&
            tile.GetComponent<MeshCollider>().enabled && skirt.GetComponent<MeshCollider>().enabled,
            "doorway (11) hides tile/skirt while active and restores both on reset");
        if (!openKitchen)
            return true;

        static RaycastHit[] Trace(Vector3 start, Vector3 direction, float distance) =>
            Physics.RaycastAll(start, direction, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(hit => !hit.rigidbody && !hit.collider.GetComponentInParent<PlayerController>())
                .OrderBy(hit => hit.distance).ToArray();

        static bool Surface(RaycastHit hit, GameObject owner, Transform donor) =>
            hit.collider is MeshCollider solid && solid.transform.IsChildOf(owner.transform) &&
            solid.TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh && solid.sharedMesh == mesh.sharedMesh &&
            solid.TryGetComponent<MeshRenderer>(out var renderer) && renderer.enabled && !renderer.forceRenderingOff &&
            renderer.sharedMaterial && renderer.sharedMaterial == donor.GetComponent<MeshRenderer>().sharedMaterial;

        var jamb = root("doorframe (1)");
        var restroomWall = root("wall (66)");
        var tileDonor = restroomWall.Find("Plane.021/Plane.042");
        var baseDonor = restroomWall.Find("Plane.021/Cube.332");
        foreach (float y in new[] { .046f, 1.43f })
        {
            foreach (float z in new[] { -14.20f, -12.70f })
            {
                var hits = Trace(new Vector3(6.6f, y, z), Vector3.left, .7f);
                Require(hits.Length > 0 && Surface(hits[0], openKitchen, jamb) &&
                    hits[0].collider.GetComponent<MeshFilter>().sharedMesh == jamb.GetComponent<MeshFilter>().sharedMesh &&
                    hits[0].point.x > 6.2499f, $"EastGate 0.56f jamb covers trim y={y:F3} z={z:F2}");
            }
            var mouth = Trace(new Vector3(y < .1f ? 6.49f : 6.45f, y, -14.45f), Vector3.back, .68f);
            var finish = Trace(new Vector3(7.90f, y, -14.45f), Vector3.back, .46f);
            var expectedDonor = y < .1f ? baseDonor : tileDonor;
            string expectedName = y < .1f ? "RatLab · Cube.332" : "RatLab · Plane.042";
            Require(mouth.All(hit => hit.collider.transform.IsChildOf(leaf.transform)) &&
                (leaf.IsOpenVar.Value || mouth.Any(hit => hit.collider.transform == leaf.transform)) &&
                finish.Length > 0 && finish[0].collider.name == expectedName &&
                Surface(finish[0], openKitchen, expectedDonor),
                $"doorway (11) opening is clear and east replacement {expectedName} matches y={y:F3}");
        }
        return true;
    }

    private static IEnumerable<Func<bool>> WalkOpenKitchenEastGate()
    {
        var start = new Vector3(4.95f, 0f, OpenKitchenEastGate.z);
        var end = new Vector3(6.90f, 0f, OpenKitchenEastGate.z);
        var body = Rat.CharacterController;
        if (!IsChef)
        {
            Rat.TeleportTo(start + Vector3.up * .125f, Quaternion.LookRotation(Vector3.right));
            GameCamera.instance.HardsetPosition();
        }
        yield return Until("both see mouse before EastGate seam", () => LocalControl() &&
            FlatDistance(body.transform.position, start) < .18f && (IsChef || body.isGrounded), 12);
        Log($"KITCHEN_WALK stage=start owner={!IsChef} at={Position(new Vector3(body.transform.position.x, body.bounds.min.y, body.transform.position.z))}");
        yield return Gate("kitchen-east-start");
        if (!IsChef)
        {
            _openKitchenStart = start;
            _openKitchenEnd = end;
            _arrived = false;
            _crossings = _samples = 0;
            _distance = _peak = 0;
            _previous = body.bounds.center;
            _low = _high = body.bounds.min.y;
            _walkError = null;
            _walkInput = Vector2.zero;
            _openKitchenDriving = true;
            yield return Until("mouse walks across EastGate seam", () =>
                _walkError == null ? !_openKitchenDriving : throw new InvalidOperationException(_walkError), 16);
            Require(_arrived && _crossings == 1 && _samples > 15 && _distance > 1.70f &&
                _peak < .16f && _high - _low < .12f && body.isGrounded && !Rat.IsStunnedOrDead(),
                "mouse walked smoothly across the EastGate seam");
            Log($"KITCHEN_CROSS owner=True steps={_samples} distance={Mm(_distance)} peak={Mm(_peak)} span={Mm(_high - _low)} crossings={_crossings}");
        }
        yield return Until("both see mouse east of EastGate seam", () => LocalControl() &&
            FlatDistance(body.transform.position, end) < .20f, 18);
        Log($"KITCHEN_WALK stage=end owner={!IsChef} at={Position(new Vector3(body.transform.position.x, body.bounds.min.y, body.transform.position.z))}");
        yield return Gate("kitchen-east-end");

        if (Game.GoalIsActive(GameGoal.OverflowSinkToilet))
            foreach (var step in UseEastSink())
                yield return step;
    }
}
