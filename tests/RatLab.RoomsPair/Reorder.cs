using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool FourTablesCase => _scenario is "reorder-12" or "reorder-13";
    private static bool DispatchCase => _scenario == "reorder-14";
    private static bool EastLoopCase => _scenario == "reorder-15";
    private static bool OpenKitchenCase => _scenario == "reorder-16";
    private static bool GravityAnomalyCase => _scenario == "reorder-17";
    private static bool SplitCase => _scenario == "reorder-23";
    private static bool NewMapCase => SplitCase || _scenario is "reorder-18" or "reorder-20" or "reorder-21" or "reorder-22" or "reorder-new";
    private static bool ReorderTasks => FourTablesCase || _scenario == "reorder-tasks";
    private static bool ShuffledFurniture => _scenario == "shuffled-furniture";
    private static bool ReorderCase => ShuffledFurniture || NewMapCase || GravityAnomalyCase || OpenKitchenCase || EastLoopCase || DispatchCase || ReorderTasks || _scenario is "reorder" or "reorder-all";
    private static int ReorderRoom => _round == ComboRounds ? 0 :
        ShuffledFurniture ? (_round == 3 ? 17 : 7) :
        NewMapCase ? (_scenario == "reorder-new" ? new[] { 18, 20, 21, 22 }[_round - 1] : int.Parse(_scenario.Substring(8))) :
        GravityAnomalyCase ? 17 : OpenKitchenCase ? 16 : EastLoopCase ? 15 :
        DispatchCase ? 14 : FourTablesCase ? (_scenario == "reorder-12" ? 12 : 13) :
        ReorderTasks ? 6 + _round :
        _round == 1 ? 7 : _round == 2 ? 9 : 8;
    private static readonly int[] ManualRoomOrder = { 17, 7, 18, 20, 21, 23 };
    private static readonly int[] FurnitureCodes = { 17, 18, 19, 20, 21, 22, 23, 24, 25, 31 };
    private static bool FixedFurniture => ReorderCase && !ShuffledFurniture && ReorderRoom is >= 7 and <= 10 or >= 12 and <= 16 or 22;
    private static int ReorderRequest => FixedFurniture ? 7 : ReorderRoom;
    // ReorderTasks switches from the fourth furniture fixture to a natural draw, excluding all of room 7.
    private static bool ExpectedDraw(int code) => ReorderRoom == 7 ? FurnitureCodes.Contains(code) : code is 26 or 27 or 29 or 30 or 32;
    private static int _previousFurniture = -1;
    private static bool BackMoved => ActualRoom is 17 or 19 or 20 or 22;
    private static bool LongTableMoved => ActualRoom is 18 or 19 or 20;
    // Never control the map or task draw in the five-round furniture replay.
    private static GameGoal? ReorderGoal => GravityAnomalyCase ? (ReorderRoom == 17 ? GameGoal.ExtinguishCandles : null) :
        ShuffledFurniture || NewMapCase || OpenKitchenCase ? null :
        EastLoopCase ? (ReorderRoom == 15 ? GameGoal.OverflowSinkToilet : null) :
        DispatchCase ? (_round == 4 ? GameGoal.RingBell : null) : ReorderTasks ? null :
        _round switch { 1 => GameGoal.HackComputer, 2 => null, _ => GameGoal.RingBell };
    private static readonly Vector3 WestHinge = new(-5.983f, 1.45f, -4.6f);
    private static T Only<T>() where T : Component => Object.FindObjectsByType<T>(FindObjectsSortMode.None).Single();

    // The former fixed-map scenarios still exercise specific furniture, movement and task anchors.
    // Only supply the draw input. The real selector, offer, build and checks run unchanged.
    private static void SupplyFurnitureDraw(int room, ref Func<int, int, int> range, ref byte previous)
    {
        if (!FixedFurniture || room != 7)
            return;
        int code = ComboCode;
        // These fixtures intentionally repeat one layout with different rules.
        // Clear only this invocation's exclusion input. Do not write the host's round history.
        if ((DispatchCase || EastLoopCase || OpenKitchenCase || _scenario == "reorder-22") && previous == code)
        {
            Log($"FURNITURE_FIXTURE previous={previous} input=0");
            previous = 0;
        }
        int excluded = previous;
        range = (min, max) =>
        {
            var choices = FurnitureCodes.Where(c => c != excluded).ToArray();
            int index = Array.IndexOf(choices, code);
            Require(min == 0 && max == choices.Length && index >= 0, "requested furniture is eligible in the live draw");
            Log($"FURNITURE_CONTROLLED code={code}");
            return index;
        };
    }

    private static void ConfigureReorder()
    {
        CheckReorderReset();
        if (Host && (FixedFurniture || _scenario == "reorder-new") && _round == 1)
            new Harmony("test.rooms17.offline").Patch(AccessTools.Method(_rooms.GetType("RatLab.Rooms.ShortcutRoute", true), "Choose"),
                prefix: new HarmonyMethod(typeof(TrioProbe), nameof(SupplyFurnitureDraw)));
        if (Host && (FixedFurniture || ShuffledFurniture))
            Require((int)Rooms("RoomsPlugin", "ExpansionChoice") == (ReorderRequest == 0 ? 0 : ReorderRequest + 1),
                "lobby accepted the requested map");
        var supports = AccessTools.Method(_rooms.GetType("RatLab.Rooms.NativeReorder", true), "Supports");
        var maps = ((int Room, byte Code, int Layout, string Title)[])Rooms("ShortcutRoute", "ManualMaps");
        Require(maps.Select(m => m.Room).SequenceEqual(ManualRoomOrder) &&
            Enumerable.Range(0, 25).All(i => (bool)supports.Invoke(null, new object[] { i }) ==
            (i is 1 or 2 or 3 or 4 or 8 or 9 or 11 or 12 or 13 or 15 or 16 or 17 or 22 or 23 or 24)),
            "only the 15 multiplayer layouts are available");
        if (EastLoopCase && Host)
            Require((int)Rooms("RoomsPlugin", "ExpansionChoice") == (ReorderRoom == 15 ? 8 : 0),
                "manual east layout uses the correct menu index");
        if (OpenKitchenCase && Host)
            Require((int)Rooms("RoomsPlugin", "ExpansionChoice") == (ReorderRoom == 16 ? 8 : 0),
                "open kitchen fixture uses the furniture menu");
        if (GravityAnomalyCase && Host)
            Require((int)Rooms("RoomsPlugin", "ExpansionChoice") == (ReorderRoom == 17 ? 18 : 0),
                "manual gravity anomaly layout uses the correct menu index");
        var config = Chainloader.PluginInfos["ratlab.rooms"].Instance.Config;
        if (!config.TryGetEntry<int>("Match", "Screen", out var screen))
            throw new InvalidOperationException("Missing screen preference.");
        screen.Value = Host ? (ReorderRoom == 0 ? 0 : 2) : 3;
        Require(!Host || (int)Rooms("RoomsPlugin", "ScreenChoice") == 0,
            "host screen preference does not add a divider");
    }

    private static void CheckReorderReset()
    {
        Require(!Active && ActualRoom == 0 && !(bool)Rooms("NativeReorder", "Active") &&
            (int)Rooms("NativeReorder", "Layout") == 0 && Rooms("RoomsPlugin", "_sync") == null &&
            Rooms("NativeReorder", "_map") == null && !GameObject.Find("RatLab · Floor plan") &&
            !GameObject.Find("RatLab · West pipe") && !GameObject.Find(DividerName) &&
            !GameObject.Find("RatLab · Dispatch") && Rooms("NativeAnnex", "_root") == null &&
            Rooms("NativeDoorways", "_trim") == null && !(bool)Rooms("NativeReorder", "WithDispatch") &&
            !(bool)Rooms("NativeReorder", "WithEastLoop") && !(bool)Rooms("NativeNorth", "Active") &&
            !(bool)Rooms("NativeReorder", "WithOpenKitchen") && !(bool)Rooms("NativeReorder", "WithGravityAnomaly") &&
            !(bool)Rooms("NativeOpenKitchen", "Active") && !(bool)Rooms("NativeGravityAnomaly", "Active") &&
            !GameObject.Find("RatLab · East loop") && !GameObject.Find("RatLab · North passage") &&
            !GameObject.Find(OpenKitchenRootName) && !GameObject.Find(GravityRootName) && NewMapsClear(),
            "reorder state and extra geometry released in lobby");
        CheckRetiredMap();
    }

    private static string CheckReorderWorld()
    {
        bool drawn = ReorderRoom == 11 || ShuffledFurniture && ReorderRoom == 7;
        int code = drawn ? ActualRoom : ComboCode;
        int layout = code switch
        {
            0 => 0,
            >= 17 and <= 20 => code - 16,
            21 => 8,
            22 => 9,
            23 => 11,
            24 => 12,
            25 => 13,
            26 => 15,
            27 => 17,
            29 => 22,
            30 => 23,
            31 => 16,
            32 => 24,
            _ => -1
        };
        bool kitchen = layout is 13 or 16;
        var sync = Rooms("RoomsPlugin", "_sync");
        Require((ReorderRoom == 0 ? code == 0 : drawn ? ExpectedDraw(code) : layout > 0) &&
            Active == (layout != 0) && ActualRoom == code && (int)Rooms("NativeReorder", "Layout") == layout &&
            (bool)Rooms("NativeReorder", "LongTableMoved") == LongTableMoved &&
            (bool)Advanced("RestaurantMap", "LongTableMoved") == LongTableMoved &&
            (bool)Advanced("RestaurantMap", "IslandMoved") == kitchen &&
            (bool)Advanced("RestaurantMap", "EastRamp") == (layout is 15 or 16) &&
            (bool)Rooms("NativeReorder", "Active") == Active && !(bool)Rooms("BranchRound", "Passage") &&
            !(bool)Rooms("BranchRound", "OwnsStations") && !GameObject.Find(DividerName) &&
            (bool)GameObject.Find("RatLab · West pipe") == BackMoved && Rooms("RoomStations", "Bell") == null &&
            Rooms("RoomStations", "Sink") == null && Rooms("RoomsGeometry", "Root") == null &&
            (bool)Rooms("NativeReorder", "WithDispatch") == (layout == 11) &&
            (bool)Rooms("NativeReorder", "WithEastLoop") == (layout == 12) &&
            (bool)Rooms("NativeReorder", "WithOpenKitchen") == kitchen &&
            (bool)Rooms("NativeReorder", "WithGravityAnomaly") == (layout == 15) &&
            (bool)Rooms("NativeOpenKitchen", "Active") == kitchen &&
            (bool)Rooms("NativeClosingTime", "Active") == (layout == 16) &&
            (bool)Rooms("NativeGravityAnomaly", "Active") == (layout == 15) &&
            (Rooms("NativeAnnex", "_root") != null) == (layout is 11 or 12),
            "selected restaurant layout with no challenge stations and only the expected room shell");
        int seed = -1, built = 0;
        if (Active)
        {
            seed = (int)Read(sync, "Seed");
            built = (int)Read(sync, "BuiltCount");
            Require((bool)Rooms("BranchRound", "Live") && (bool)Read(sync, "Released") &&
                (int)Read(sync, "OfferBytes") == 6 && (byte)Read(sync, "_shortcut") == code &&
                seed is >= 0 and < 999984 && (seed & 1) == (int)Game.LevelThemeVar.Value - 1 &&
                built == (Host ? 2 : 1), "both restaurant builders released before control");
        }
        else
            Require(sync == null, "vanilla replay has no map negotiation");
        Require(LocalControl() && !Chef.IsBotVar.Value && Game.ChefClientIdVar.Value == Chef.OwnerClientId &&
            Driver.IsOwner && Free && (AdvancedEpoch != 0) == (TasksOn || RolesOn) && (TasksOn ? Placement > 7 : Placement == 0) &&
            Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None).Any(s =>
                Vector3.Distance(Game.RatCage.transform.position, s.transform.position) < .04f) &&
            Object.FindObjectsByType<RatSpawn>(FindObjectsSortMode.None).Any(s => !s.InLevel &&
                FlatDistance(s.transform.position, Rat.CharacterController.transform.position) < .5f) &&
            Object.FindObjectsByType<ChefSpawn>(FindObjectsSortMode.None).Any(s =>
                FlatDistance(s.transform.position, Chef.CharacterController.transform.position) < .5f),
            "human chef and mouse at native spawns with native cage and owner control");
        var goals = Enumerable.Range(0, Game.ChosenGoals.Count).Select(i => (GameGoal)Game.ChosenGoals[i]).ToArray();
        var plans = Canvas.GetScreen<GameScreen>().PlanParent.GetComponentsInChildren<PlanElement>(true);
        Require(_draws == (Host && ReorderGoal.HasValue ? 1 : 0) && (!Host || NativeDeck() == _nativeDeck) &&
            Game.GoalCountVar.Value == 4 && Game.RestaurantRatingVar.Value == 4 && Points() == 0 &&
            goals.Length == 5 && goals.Distinct().Count() == 5 && goals.All(g => Enum.IsDefined(typeof(GameGoal), g)) &&
            Game.GetCurrentGoals().SequenceEqual(goals.Take(2)) && plans.Select(p => p.MyGoal).SequenceEqual(goals) &&
            (!ReorderGoal.HasValue || Game.GoalIsActive(ReorderGoal.Value)),
            "original four-star draw, five cards, two live goals and no free credit");
        var pc = Only<Computer>();
        var box = Only<ElectricalBox>();
        var tape = Only<PlayTapeInteractable>();
        var sink = Object.FindObjectsByType<SinkOverflow>(FindObjectsSortMode.None)
            .Single(s => s.GameGoal == GameGoal.OverflowSinkKitchen);
        var roots = SceneManager.GetActiveScene().GetRootGameObjects();
        if (_scenario == "reorder-22")
            WatchBasin(roots.Single(o => o.name == "bathroom_sink_2").GetComponent<SinkOverflow>(), Active);
        var longTable = roots.Single(o => o.name == "BigTable").transform;
        var table = roots.Single(o => o.name == "ReadyTable (6)").transform;
        void At(Transform t, Vector3 target)
        {
            if (Vector3.Distance(t.position, target) > .025f)
                throw new InvalidOperationException($"{t.name} at {t.position:F3}, expected {target:F3}.");
        }
        At(longTable, layout == 4 ? new(10.411f, .629f, .714f) :
            LongTableMoved ? new(14.811f, .629f, -7.866f) : new(13.264f, .629f, -5.970f));
        At(table, layout == 4 ? new(12.60f, 1.13f, -6.205f) :
            layout is 15 or 16 ? new(14.40f, 1.13f, 4.90f) :
            layout == 22 ? new(8.03f, 1.13f, 7.25f) :
            layout is 8 or 9 ? new(11.65f, 1.13f, 4.895f) :
            LongTableMoved ? new(10.52f, 1.13f, 5.625f) : new(7.805f, 1.13f, 7.4f));
        At(roots.Single(o => o.name == "ReadyTable_2p (2)").transform,
            layout is 8 or 9 ? new(10.40f, 1.051f, .90f) :
            layout is 15 or 16 ? new(6.05f, 1.051f, 7.90f) :
            layout == 22 ? new(5.35f, 1.051f, 4.15f) : new(4.45f, 1.051f, 4.137f));
        At(pc.transform, BackMoved ? new(-5.215f, 1.104f, -20.85f) : new(-6.785f, 1.104f, .85f));
        if (!TasksOn)
        {
            At(box.transform, BackMoved ? new(-7.051f, 1.747f, -5.901f) : new(-4.949f, 1.747f, -14.099f));
            At(tape.transform, BackMoved ? new(.651f, .611f, -21.906f) : new(-12.651f, .611f, 1.906f));
            At(_bell.transform, kitchen ? OpenKitchenBellTarget : NativeBell);
        }
        At(sink.transform, NativeSink);
        var west = roots.Single(o => o.name == "DirectionPostit (2)").GetComponent<DirectionPostit>();
        var south = roots.Single(o => o.name == "DirectionPostit (1)").GetComponent<DirectionPostit>();
        var tube = roots.Single(o => o.name == "TeleportTube_Short (9)").GetComponent<TeleportTube>();
        Require(west.Location == (BackMoved ? Location.StorageRoom : Location.BackOffice) &&
            south.Location == (BackMoved ? Location.BackOffice : Location.StorageRoom) &&
            tube.MyLocation == south.Location, "native kitchen directions and nest destination follow the rooms");
        Require(GameGoal.HackComputer.GetGoalLocation() == Location.BackOffice &&
            (TasksOn || GameGoal.ChewCables.GetGoalLocation() == Location.StorageRoom &&
                GameGoal.RingBell.GetGoalLocation() == Location.Kitchen) && _bell.RingTimesVar.Value == 0 &&
            pc.GetComponentsInChildren<NumpadInteractable>().Length == 10 &&
            box.GetComponentsInChildren<CutCableInteractable>(true).Length == 4,
            "office keyboard, wiring and bell retain their original controls");
        var objects = new NetworkBehaviour[] { Chef, Rat, Game.RatCage, pc, box, tape, _bell, sink };
        Require(objects.All(o => o.IsSpawned) && objects.Select(o => o.NetworkObjectId).Distinct().Count() == objects.Length,
            "all native network identities are live and distinct");
        if (ShuffledFurniture)
        {
            bool furniture = ReorderRoom == 7;
            int previous = furniture ? _previousFurniture : -1;
            if (furniture)
            {
                var name = AccessTools.Method(_rooms.GetType("RatLab.Rooms.RoomsPlugin", true), "ShortcutName");
                Require((string)name.Invoke(null, new object[] { code }) == "每晚都不一样" && code != previous &&
                    (bool)Rooms("NativeReorder", "WithFourTables") == (layout is 8 or 9) &&
                    (bool)Rooms("NativeReorder", "BackRoomsSwapped") == BackMoved,
                    "furniture title and actual layout agree without consecutive repeats");
                // These two layouts leave the dining tables and computer in their stock positions.
                if (code is 23 or 24)
                {
                    var root = code == 23 ? "RatLab · Dispatch" : "RatLab · East loop";
                    var marker = roots.Single(o => o.name == (code == 23 ? "stellingkast (12)" : "ChefSpawn")).transform;
                    var target = code == 23 ? new Vector3(-9f, .35f, -11.60f) : new Vector3(.25f, 1.416f, -3.75f);
                    Require(GameObject.Find(root) && Vector3.Distance(marker.position, target) < .025f,
                        "shuffled corridor root and physical anchor match the draw");
                }
            }
            _previousFurniture = furniture ? code : -1;
            Log($"SHUFFLED_FURNITURE request={ReorderRoom} code={code} layout={layout} previous={previous} " +
                $"tables={Position(longTable.position)}/{Position(table.position)} pc={Position(pc.transform.position)} box={Position(box.transform.position)}");
        }
        Log($"REORDER_CONTROL actor={(IsChef ? "chef" : "mouse")} owner={Net.LocalClientId} bot=False built={built}");
        return $"code={ActualRoom} layout={layout} theme={(int)Game.LevelThemeVar.Value} seed={seed} " +
            $"goals=4 stars=4 points=0 draw={ReorderGoal?.ToString() ?? "natural"} cards={NativeDeck()} " +
            $"owners={Chef.OwnerClientId},{Rat.OwnerClientId} ids={string.Join(",", objects.Select(o => o.NetworkObjectId))} " +
            $"cage={Position(Game.RatCage.transform.position)} pc={Position(pc.transform.position)} box={Position(box.transform.position)} " +
            $"tape={Position(tape.transform.position)} bell={Position(_bell.transform.position)} sink={Position(sink.transform.position)} " +
            $"tables={Position(longTable.position)}/{Position(table.position)}" +
            (TasksOn ? ReorderTaskPositions(roots) : "") +
            (FourTablesCase ? CheckFourTables(roots, longTable, table) : "") +
            (DispatchCase ? CheckDispatch(roots, plans) : "") +
            (EastLoopCase ? CheckEastLoop(roots, objects) : "") +
            (OpenKitchenCase ? CheckOpenKitchen(roots, objects) : "") +
            (GravityAnomalyCase ? CheckGravityAnomaly(roots, objects) : "") +
            (NewMapCase ? CheckNewMap(roots, layout) : "");
    }

    // Check the original markers against the first solid surface below each. Pickups can spawn elsewhere.
    private static string CheckFourTables(GameObject[] roots, Transform banquet, Transform four)
    {
        CheckPantry(null);
        Transform Root(string name) => roots.Single(o => o.name == name).transform;
        var entrance = Root("ReadyTable_2p (3)");
        var reserved = Root("ReadyTable_2p (4)");
        var spice = Root("ReadyTable_2p (2)");
        var bar = Root("Bar");
        var sign = Root("ReservedSignSpawn (4)");
        Require(sign.GetComponent<ItemSpawn>().MySpawnType == ItemSpawnType.ReservedSign &&
            (bool)Rooms("NativeReorder", "WithFourTables") == Active && !(bool)Rooms("NativeReorder", "WithPantry"),
            "original sign marker and no pantry extension");
        string MarkerOn(Transform marker, Transform table)
        {
            var hit = Physics.RaycastAll(marker.position, Vector3.down, .4f, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore).Where(h => !h.rigidbody).OrderBy(h => h.distance).FirstOrDefault();
            Require(hit.collider && hit.collider.transform.IsChildOf(table) && hit.point.y is > 1.11f and < 1.20f,
                $"{marker.name} supported by {table.name}");
            return Position(Flat(marker.position));
        }
        string markers = string.Join("/", MarkerOn(Root("FoodSpawn (24)"), four), MarkerOn(bar.Find("ItemSpawn (14)"), entrance),
            MarkerOn(sign, reserved), MarkerOn(bar.Find("ItemSpawn (13)"), spice));
        var map = Root("Minimap");
        var quad = map.Find("Quad");
        var layers = map.GetComponentsInChildren<Transform>(true).Where(t => t.name == "RatLab · Floor plan").ToArray();
        Require(layers.Length == (Active ? 1 : 0) && quad.GetComponent<MeshFilter>().sharedMesh.name != "RatLab · Floor plan",
            "single Tab overlay on reorder, none after reset");
        var tab = TabGeometry.Capture(layers.SingleOrDefault(), quad);
        if (Active)
        {
            static Vector2 XZ(Transform t) => new(t.position.x, t.position.z);
            bool Pipe(Vector2 a, Vector2 b) => Enumerable.Range(0, 5).All(i =>
                tab.HitPoint(Vector2.Lerp(a, b, i * .25f), .02f, TabPaint.Stock));
            var top = four.Find("table_rectangular (3)").GetComponent<MeshRenderer>().bounds;
            bool vents = !tab.Verts.Any(v => v.x < 0);
            if (BackMoved)
            {
                var west = XZ(Root("wall_ventilation_hole (2)").Find("Plane.058/Plane.068"));
                var south = XZ(Root("wall_ventilation_hole (3)").Find("Plane.058/Plane.068"));
                var bend = XZ(Root("pipe_90_degrees (2)"));
                var start = new Vector2(west.x, bend.y);
                var end = new Vector2(bend.x, south.y);
                vents = Pipe(west, start) && Pipe(start, bend) && Pipe(bend, end) && Pipe(end, south);
            }
            Require(tab.StyleOk && vents && tab.PassageClear(XZ(banquet), 5f) &&
                tab.MatchesQuadShape(BoundsFootprintXZ(top), filled: true) &&
                tab.MatchesCircleShape(entrance) && tab.MatchesCircleShape(reserved) && tab.MatchesCircleShape(spice),
                "Tab fills the four moved tables and follows the vents");

            // Check the two-metre crossing plus a mouse radius. Depth also covers the five candle approaches.
            var site = (Vector3)Call("Restaurant", "Place", 5);
            var center = site + Vector3.up * .15f;
            Require(Vector3.Distance(site, new Vector3(11.8f, .003f, 2.4f)) < .01f &&
                Physics.RaycastAll(center, Vector3.down, .20f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(h => !h.rigidbody && Mathf.Abs(h.point.y) < .01f) &&
                !Physics.OverlapBox(center, new Vector3(1.11f, .11f, .85f), Quaternion.identity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(c => !c.attachedRigidbody && !c.GetComponentInParent<Pentagram>() &&
                    !c.GetComponentInParent<PlayerController>()), "east altar site 5 has floor and two metres of mouse clearance");
        }
        return $" roundTables={Position(entrance.position)}/{Position(reserved.position)}/{Position(spice.position)}" +
            $" markers={markers} tab={tab.TotalVerts}";
    }

    // Record real scene coordinates. The offline checker decodes the frame independently of Restaurant.Place.
    private static string ReorderTaskPositions(GameObject[] roots)
    {
        var altar = Only<Pentagram>();
        var bottle = Only<PushableBottle>();
        // In NewKitchenScenev3, RingInteractable is the object name. Both theft targets use StealInteractable.
        var ring = Object.FindObjectsByType<StealInteractable>(FindObjectsSortMode.None)
            .Single(item => item.GameGoal == GameGoal.StealRing);
        var box = roots.Single(o => o.name == "ring_box").transform;
        var first = roots.Single(o => o.name == "ReservedSignSpawn").transform;
        var second = roots.Single(o => o.name == "ReservedSignSpawn (4)").transform;
        bool storage = Game.RatCage.LocationVar.Value == Location.StorageRoom;
        Require(RolesOn == (DispatchCase && _round == 4) && (Placement >> 3) is >= 1 and <= 384 && (Placement & 7) is >= 1 and <= 6 &&
            !(storage && (Placement & 7) == 3) && (!LongTableMoved || ComboSite(12) != 38) &&
            (ActualRoom is not (25 or 31) || ComboSite(12) != 37) &&
            (ActualRoom is not (26 or 31) || (Placement & 7) is not (5 or 6)),
            "task draw avoids the storage cage, east ramp, moved long table and turned kitchen island");
        Require(ring.name == "RingInteractable" && ring.isActiveAndEnabled && ring.HoldableByRat &&
            ring.IsSpawned && bottle.IsSpawned && !ring.HeldBy && ring.IsOwner == Host &&
            Vector3.Distance(ring.transform.position, box.position) <= .12f,
            "unclaimed network ring rests in the moved box on this endpoint");
        foreach (var goal in Game.GetCurrentGoals().ToArray())
        {
            int station = (int)Call("Restaurant", "Station", goal);
            if (station > 0)
                Require(goal.GetGoalLocation() == (Location)Call("Restaurant", "Room", ComboSite(station)),
                    $"revealed {goal} follows the assigned station");
        }
        Log($"REORDER_PICKUP id={ring.NetworkObjectId} at={Position(ring.transform.position)}");
        return $" epoch={AdvancedEpoch} placement={Placement} storage={storage} altar={Position(altar.transform.position)}" +
            $" wine={Position(bottle.transform.position)} ring={Position(box.position)} items={ring.NetworkObjectId},{bottle.NetworkObjectId}" +
            $" signs={Position(Flat(first.position))}/{Position(Flat(second.position))}";
    }

    private static IEnumerable<Func<bool>> RunReorderActions()
    {
        string original = NativeDeck();
        if (_round == 1 && Has("inspect"))
            foreach (var step in InspectFixtures())
                yield return step;
        if (BackMoved && !ReorderTasks && !ShuffledFurniture)
            foreach (var step in WalkReorder())
                yield return step;
        if (EastLoopCase && ReorderRoom == 15)
            foreach (var step in UseEastSink())
                yield return step;
        if (OpenKitchenCase && ReorderRoom == 16)
            foreach (var step in WalkOpenKitchenEastGate())
                yield return step;
        if (SplitCase)
            foreach (var step in RunSplitDiner())
                yield return step;
        if (GravityAnomalyCase && ReorderRoom == 17)
        {
            foreach (var step in RunGravityParkour())
                yield return step;
            foreach (var step in ExtinguishMovedCandle())
                yield return step;
        }
        Require(LocalControl() && Points() == 0 && Game.RestaurantRatingVar.Value == 4 && NativeDeck() == original,
            ShuffledFurniture ? "furniture inspection leaves native goals and score intact" :
            NewMapCase ? "manual map inspection leaves native goals and score intact" :
            GravityAnomalyCase ? "gravity inspection leaves native goals and score intact" :
            OpenKitchenCase ? "open kitchen inspection leaves native goals and score intact" :
            EastLoopCase ? "east inspection leaves native goals and score intact" :
            DispatchCase ? "dispatch inspection leaves native goals and score intact" :
            ReorderTasks ? "task placement leaves native goals and score intact" : "movement leaves native goals and score intact");
        if ((DispatchCase || EastLoopCase || GravityAnomalyCase) && ReorderGoal.HasValue)
        {
            Log($"REORDER_REVEALED goal={ReorderGoal.Value} points=0 stars=4");
            yield break;
        }
        if (!ReorderGoal.HasValue)
        {
            Log("REORDER_NATURAL points=0 stars=4");
            if (_scenario == "reorder-18" && _round == 1)
                foreach (var wait in CheckStormScore())
                    yield return wait;
            yield break;
        }
        var goal = ReorderGoal.Value;
        if (goal == GameGoal.HackComputer)
        {
            foreach (var step in SolveOfficeComputer())
                yield return step;
        }
        else
        {
            if (!IsChef)
                Log("REORDER_SETUP at=bell method=Unstuck+TeleportTo input=StartInteract");
            foreach (var step in RingAnnex())
                yield return step;
        }
        var next = Enumerable.Range(0, 5).Select(i => (GameGoal)Game.ChosenGoals[i]).Where(g => g != goal).Take(2);
        Require(LocalControl() && Game.CurrentGameResult.Value == GameResult.None && Game.CurrentGameState.Value == GameState.InGame &&
            Points() == 1 && Game.RestaurantRatingVar.Value == 3 && Game.GoalCountVar.Value == 4 && NativeDeck() == original &&
            Game.GetCurrentGoals().SequenceEqual(next), "one native credit advances the live pair without ending the game");
        Log($"REORDER_POINT goal={goal} points=1 stars=3 active={string.Join(",", next)} result=None");
    }

    private static IEnumerable<Func<bool>> SolveOfficeComputer()
    {
        var pc = Only<Computer>();
        var keys = pc.GetComponentsInChildren<NumpadInteractable>().ToDictionary(k => k.GetComponentInChildren<TextMeshPro>().text);
        var submit = pc.GetComponentsInChildren<ComputerSpecialKeyInteractable>().Single(k => k.SpecialKey == ComputerSpecialKey.Submit);
        int count = GameDifficultySettings.Current.ComputerPuzzleCount;
        Require(count > 0 && !pc.IsBeingHackedVar.Value && !pc.IsCompleted && pc.CurrentPuzzleIndexVar.Value == 0 &&
            keys.Values.All(k => k.CanBeInteractedBy(Rat)) && submit.CanBeInteractedBy(Rat), "native office keypad available");
        if (!IsChef)
        {
            // Same approach as the training keyboard, rotated with the desk. Each key uses the native action.
            var stand = new Vector3(-4.567f, pc.transform.position.y + .125f, -20.455f);
            Rat.TeleportTo(stand, Quaternion.LookRotation(pc.transform.position - stand));
            GameCamera.instance.HardsetPosition();
            yield return Delay(.5f);
            Require(Rat.CharacterController.isGrounded && FlatDistance(Rat.CharacterController.transform.position, stand) < .18f,
                "mouse placed on relocated desktop beside original keypad");
            Log($"REORDER_SETUP at=keyboard method=TeleportTo input=StartInteract position={Position(Rat.CharacterController.transform.position)}");
            keys["0"].StartInteract(Rat);
        }
        yield return Until("wake moved keyboard", () => pc.IsBeingHackedVar.Value && pc.CurrentInputVar.Value.Length == 0, 8);
        for (int i = 0; i < count; i++)
        {
            yield return Delay(.2f);
            yield return Until("visible addition question", () => pc.PuzzleText.text == pc.PuzzleTextVar.Value.ToString() &&
                pc.PuzzleText.text.EndsWith(" = ?", StringComparison.Ordinal), 8);
            string question = pc.PuzzleText.text;
            var terms = question.Substring(0, question.Length - 4).Split('+');
            Require(terms.Length == 2 && pc.CurrentPuzzleIndexVar.Value == i && pc.CurrentInputVar.Value.Length == 0,
                "fresh native question on moved keyboard");
            string answer = (int.Parse(terms[0]) + int.Parse(terms[1])).ToString();
            yield return Gate("question-" + i, question);
            Require(PeerData("question-" + i) == question, "same computer puzzle displayed to both players");
            if (!IsChef)
                foreach (char digit in answer)
                    keys[digit.ToString()].StartInteract(Rat);
            yield return Until("replicated computer entry", () => pc.CurrentInputVar.Value.ToString() == answer, 8);
            yield return Gate("entry-" + i);
            if (!IsChef)
                submit.StartInteract(Rat);
            yield return Until("submitted native answer", () => pc.CurrentPuzzleIndexVar.Value == i + 1 &&
                pc.CurrentInputVar.Value.Length == 0, 8);
            Log($"REORDER_ANSWER index={i + 1} count={count} question={question} answer={answer}");
        }
        yield return Until("native PC completion", () => Game.GoalCompleted(GameGoal.HackComputer) &&
            Points() == 1 && Game.RestaurantRatingVar.Value == 3, 10);
        Require(pc.IsCompleted && (!Host || pc.CompletedBy == Rat) && !submit.CanBeInteractedBy(Rat) &&
            !keys["0"].CanBeInteractedBy(Rat), "computer credited to mouse and locked after completion");
        CheckNotice(GameGoal.HackComputer);
    }
}
