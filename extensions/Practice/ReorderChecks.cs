using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Koenigz.PerfectCulling;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using UnityEngine;

namespace RatLab.Practice;

internal static class ReorderChecks
{
    // Unity 不会把子协程异常传回父协程。保留首个异常，并给隔离运行器明确的失败退出码。
    internal static IEnumerator Run()
    {
        var stack = new Stack<IEnumerator>();
        stack.Push(RoomChecks.CheckReorder());
        while (stack.Count != 0)
        {
            var current = stack.Peek();
            try
            {
                if (!current.MoveNext())
                {
                    stack.Pop();
                    continue;
                }
            }
            catch (System.Exception e)
            {
                Room.Trace("CHECK FAIL reorder exception " + e);
                Room.Trace("REORDER CHECKS COMPLETE failures=1");
                Application.Quit(1);
                yield break;
            }
            if (current.Current is IEnumerator nested)
                stack.Push(nested);
            else
                yield return current.Current;
        }
    }
}

internal static partial class RoomChecks
{
    private static readonly GameGoal[] CrossGoals =
    {
        GameGoal.HackComputer, GameGoal.ChewCables, GameGoal.ExtinguishCandles, GameGoal.StealReservedSign
    };

    private static readonly GameGoal[] DeliveryGoals =
    {
        GameGoal.StealRing, GameGoal.ChewCables, GameGoal.ExtinguishCandles, GameGoal.StealReservedSign
    };

    private static bool ReorderBack(int layout) => layout is 1 or 3 or 4 or 9;

    // 绝对坐标来自原餐厅的实物锚点。检查不调用搬桌代码求目标位置。
    private static (Vector3 Long, Vector3 Four) ReorderTables(int layout) => layout switch
    {
        4 or 5 => (new Vector3(10.411f, .629f, .714f), new Vector3(12.60f, 1.13f, -6.205f)),
        2 or 3 => (new Vector3(14.811f, .629f, -7.866f), new Vector3(10.52f, 1.13f, 5.625f)),
        8 or 9 => (new Vector3(13.264f, .629f, -5.97f), new Vector3(11.65f, 1.13f, 4.8948f)),
        _ => (new Vector3(13.264f, .629f, -5.97f), new Vector3(7.805f, 1.13f, 7.4f))
    };

    // 只认标记下方的第一层固定支撑。预订牌可能抽在别桌，不要求本局实体恰好选中该点。
    private static bool ReorderSupported(string phase, Transform marker, Transform owner)
    {
        var hit = Physics.RaycastAll(marker.position, Vector3.down, .4f, Physics.DefaultRaycastLayers,
            QueryTriggerInteraction.Ignore).Where(h => !h.rigidbody).OrderBy(h => h.distance).FirstOrDefault();
        if (hit.collider && hit.collider.transform.IsChildOf(owner) && hit.point.y is > 1.11f and < 1.20f)
            return true;
        Room.Trace($"Dining {phase} {marker.name} at {marker.position:F3} expected {owner.name} " +
            $"below, hit={hit.collider?.name} at {hit.point:F3}");
        return false;
    }

    private static void ReorderFourTables(string phase, int layout, GameObject table)
    {
        bool moved = layout is 8 or 9;
        bool back = ReorderBack(layout);
        var roots = table.scene.GetRootGameObjects();
        Transform Root(string name) => roots.Single(o => o.name == name).transform;
        void Expect(string label, bool ok) => Check($"four tables {phase} {label}", ok);
        void Position(Transform item, Vector3 target, Vector3 home)
        {
            var expected = moved ? target : home;
            Expect($"{item.name} at {expected:F3}, got {item.position:F3}", Near(item.position, expected));
        }

        var four = Root("ReadyTable (6)");
        var entrance = Root("ReadyTable_2p (3)");
        var reserved = Root("ReadyTable_2p (4)");
        var spice = Root("ReadyTable_2p (2)");
        var sign = Root("ReservedSignSpawn (4)");
        Expect("original kitchen shelf and long table, requested back rooms", NativeReorder.WithFourTables == moved &&
            !NativeReorder.LongTableMoved && NativeReorder.BackRoomsSwapped == back && NativeAnnex.Room == 0 &&
            Near(Root("stellingkast (12)").position, new Vector3(-5.243f, .353f, -9.179f)) &&
            Near(table.transform.position, ReorderTables(0).Long));
        Position(four, ReorderTables(8).Four, ReorderTables(0).Four);
        Position(entrance, new(7.98f, 1.051f, 7.43f), new(10.735f, 1.051f, 4.94f));
        Position(reserved, new(4.15f, 1.051f, 5.75f), new(10.035f, 1.051f, 1.04f));
        Position(spice, new(10.40f, 1.051f, .90f), new(4.45f, 1.051f, 4.137f));
        Position(Root("stoel_thick (15)"), new(3.1824f, .698f, 5.6689f), new(9.136f, .698f, 1.407f));
        Position(Root("stoel_thick (16)"), new(5.1565f, .698f, 5.6579f), new(10.89f, .698f, .501f));
        Position(sign, new(4.0837f, 1.405f, 6.3009f), new(10.226f, 1.405f, 1.561f));
        Expect("reserved sign marker on its own table", sign.TryGetComponent<ItemSpawn>(out var marker) &&
            marker.MySpawnType == ItemSpawnType.ReservedSign && ReorderSupported(phase, sign, reserved));
        var bar = Root("Bar");
        Expect("independent food and bar markers follow the tables",
            ReorderSupported(phase, Root("FoodSpawn (24)"), four) &&
            ReorderSupported(phase, bar.Find("ItemSpawn (14)"), entrance) &&
            ReorderSupported(phase, bar.Find("ItemSpawn (13)"), spice));
        // 调味桌旧位是新过道。回收后反过来查北窗过道，排除残留的桌面碰撞。
        var aisle = moved ? new Vector3(4.45f, 1.4f, 4.137f) : new Vector3(4.15f, 1.4f, 5.75f);
        Expect($"vacated tabletop clear at {aisle:F3}", !Physics.RaycastAll(aisle, Vector3.down, .4f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Any(h =>
                !h.rigidbody && !h.collider.GetComponentInParent<PlayerController>()));

        var layers = Root("Minimap").GetComponentsInChildren<MeshFilter>()
            .Where(m => m.name == "RatLab · Floor plan").ToArray();
        Expect("one active map layer, none after reset", layers.Length == (moved || back ? 1 : 0));
        if (layers.Length == 1)
        {
            var vertices = layers[0].sharedMesh.vertices;
            int Around(Transform top, float radius = 2) =>
                vertices.Count(v => LayoutDrills.Flat(v - top.position).sqrMagnitude < radius * radius);
            // 一张四角桌和三张圆桌。后场另外四段管线必须在同一图层，接到实际管口。
            Expect("combined map vertex count", vertices.Length == (moved ? 64 : 0) + (back ? 16 : 0));
            if (moved)
                Expect("map adds the four moved tables and leaves the original long table alone",
                    Around(table.transform, 5) == 0 && Around(four) == 4 && Around(entrance) == 20 &&
                    Around(reserved) == 20 && Around(spice) == 20);
            if (back)
                Expect("map pipe reaches both vents and the bend", vertices.Count(v => v.x < 0) == 16 &&
                    Around(Root("wall_ventilation_hole (2)").Find("Plane.058/Plane.068"), .1f) >= 2 &&
                    Around(Root("wall_ventilation_hole (3)").Find("Plane.058/Plane.068"), .1f) >= 2 &&
                    Around(Root("pipe_90_degrees (2)"), .1f) >= 4);
        }
    }

    private static void ReorderCentralDining(string phase, GameObject table)
    {
        var roots = table.scene.GetRootGameObjects();
        Transform At(string path, Vector3 expected)
        {
            int split = path.IndexOf('/');
            string name = split < 0 ? path : path.Substring(0, split);
            var item = roots.SingleOrDefault(root => root.name == name)?.transform;
            if (item && split >= 0)
                item = item.Find(path.Substring(split + 1));
            Check($"central dining {phase} {path} at {expected:F3}, got {item?.position:F3}",
                item && Vector3.Distance(item.position, expected) < .01f);
            return item;
        }

        var four = At("ReadyTable (6)", ReorderTables(4).Four);
        var window = At("ReadyTable_2p (3)", new Vector3(7.98f, 1.051f, 7.43f));
        var south = At("ReadyTable_2p (4)", new Vector3(12.60f, 1.051f, -8.83f));
        At("BigTable/ReadyTable (12)/Candle", new Vector3(9.706f, 1.13f, 1.28f));
        At("BigTable/ReadyTable (13)/Candle", new Vector3(7.294f, 1.13f, 1.28f));
        At("ExtinguishCandlesGoal", new Vector3(10.574f, 1.248f, .154f));
        At("stoel_thick (13)", new Vector3(9.112f, .698f, 2.301f));
        At("stoel_thick (17)", new Vector3(8.079f, .700f, .487f));
        At("chair_v2 (67)", new Vector3(6.66f, .307f, -.65f));
        At("Lamp (19)", new Vector3(8.97f, 3.277f, 1.338f));
        var menu = At("menu (5)", new Vector3(7.309f, 1.149f, .893f));
        if (GameManager.instance.LevelThemeVar.Value == LevelTheme.Holidays)
        {
            At("ActiveForHolidays/Spot Light (1)", new Vector3(10.409f, 2.868f, 1.008f));
            At("ActiveForHolidays/gift1 (4)", new Vector3(13.516f, 1.226f, -6.408f));
        }

        // 桌面或盘子应当是落点下第一层固定支撑，忽略本局抽到的可拾取物。
        int markers = 0, supported = 0;
        void Support(Transform marker, Transform owner)
        {
            if (!marker || !owner)
                return;
            markers++;
            if (ReorderSupported(phase, marker, owner))
                supported++;
        }
        foreach (var top in new[] { table.transform, four, window, south })
            if (top)
                foreach (var food in top.GetComponentsInChildren<FoodSpawn>(true))
                    Support(food.transform, top);
        Support(At("FoodSpawn (24)", new Vector3(12.96f, 1.479f, -6.641f)), four);
        Support(At("Bar/ItemSpawn (14)", new Vector3(7.872f, 1.339f, 7.934f)), window);
        Support(At("ReservedSignSpawn", new Vector3(8.391f, 1.405f, 1.197f)), table.transform);
        Support(At("ReservedSignSpawn (4)", new Vector3(12.695f, 1.405f, -9.377f)), south);
        Check($"central dining {phase} supports 11 food and 3 item spawns ({supported}/{markers})",
            markers == 14 && supported == markers);

        // 长桌由两张原桌拼成。沿桌面中线取窄带，独立摆放的菜单可以贴桌，其余固定物不应穿过。
        var strip = Physics.OverlapBox(new Vector3(8.5f, 1.13f, 1.28f), new Vector3(2.4f, .015f, .4f),
            Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
            .Where(c => !c.attachedRigidbody && c.transform.root != menu).ToArray();
        var foreign = strip.Where(c => !c.transform.IsChildOf(table.transform)).Select(c => c.name).ToArray();
        Check($"central dining {phase} clear tabletop, intrusions [{string.Join(",", foreign)}]",
            strip.Length >= 2 && foreign.Length == 0);
    }

    internal static IEnumerator CheckReorder()
    {
        yield return new WaitForSecondsRealtime(.85f);
        var game = GameManager.instance;
        var net = game.NetworkManagerReal;
        FMODUnity.RuntimeManager.CoreSystem.getOutput(out var output);
        FMODUnity.RuntimeManager.GetBus("bus:/").getMute(out bool mute);
        var displays = new List<DisplayInfo>();
        Screen.GetDisplayLayout(displays);
        int display = displays.IndexOf(Screen.mainWindowDisplayInfo) + 1;
        Room.Trace($"Test display #{display}  FMOD={output} muted={mute}  Unity={AudioListener.volume} paused={AudioListener.pause}  master={GameSettings.Current.MasterVolume}");
        Check("reorder on secondary monitor or headless", Application.isBatchMode
            ? Room.HasArg("-batchmode") && Room.HasArg("-noaudio") : display > 1);
        Check("reorder isolated muted host", Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-reorder") &&
            Room.Silent && Isolation.LocalProfile && !Harmony.HasAnyPatches("ratlab.api") &&
            net.IsHost && net.NetworkConfig.NetworkTransport is LocalOnly && net.ConnectedClientsIds.Count == 1 &&
            mute && output == FMOD.OUTPUTTYPE.NOSOUND && GameSettings.Current.MasterVolume == 0 &&
            (Room.HasArg("-noaudio") || AudioListener.pause || AudioListener.volume == 0));
        bool circuit = ReorderLab.Choice == ReorderLab.Circuit;
        Check("reorder native Restaurant and five live bodies", Round.Active &&
            game.InTestModeVar.Value == !circuit && ReorderLab.CircuitActive == circuit &&
            game.CurrentLevel.Id == LevelId.Restaurant && NativeReorder.Active && !NativeRemix.Root &&
            !RoomsGeometry.Root && game.RatControllers.Count == 4 && game.ChefControllers.Count == 1 &&
            Exercises.Mice[0].IsControlled && Exercises.Chef.IsSpawned && game.RatCage.IsSpawned);
        var old = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            if (_failed == 0)
                yield return ReorderScene();
        }
        finally
        {
            DrillInput.Move = old;
        }
        Room.Trace($"REORDER CHECKS COMPLETE failures={_failed}");
        Application.Quit(_failed == 0 ? 0 : 1);
    }

    private static IEnumerator ReorderScene()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        int layout = NativeReorder.Layout;
        bool delivery = ReorderLab.Choice == ReorderLab.Delivery;
        bool circuit = ReorderLab.Choice == ReorderLab.Circuit;
        bool dispatch = ReorderLab.Choice == ReorderLab.Dispatch;
        bool east = ReorderLab.Choice == ReorderLab.East;
        bool north = layout is 6 or 10 or NativeEastLoop.Layout;
        bool back = ReorderBack(layout);
        var goals = LayoutGoals().Select(g => (GameGoal)g).ToArray();
        int count = game.GoalCountVar.Value;
        Room.Trace($"Reorder layout={layout} cage={game.RatCage.LocationVar.Value} " +
            $"at={game.RatCage.transform.position:F3} required={count} goals={string.Join(",", goals)} " +
            $"rat={rat.CharacterController.bounds.center:F3} chef={chef.CharacterController.bounds.center:F3}");
        Check("reorder requested theme", (!Room.HasArg("-ratlab-regular") || game.LevelThemeVar.Value == LevelTheme.Regular) &&
            (!Room.HasArg("-ratlab-holidays") || game.LevelThemeVar.Value == LevelTheme.Holidays));
        if (circuit)
        {
            Check("circuit uses both passages in layout ten", layout == 10 && layout == ReorderLab.ActiveLayout &&
                !NativeReorder.WithDispatch && NativeReorder.WithNorth && NativeReorder.WithPantry &&
                NativeNorth.Active && NativeAnnex.Room == 6 && Restaurant.Layout == 0);
            HubFixedBook(CircuitGoals, 0);
        }
        else
        {
            var available = game.GetPickableGoals();
            bool AtMostOne(params GameGoal[] group) => goals.Intersect(group).Count() <= 1;
            bool matches = ReorderLab.Choice switch
            {
                ReorderLab.Delivery => layout == 9,
                ReorderLab.Dispatch => layout == 11,
                ReorderLab.East => layout == 12,
                ReorderLab.OpenKitchen => layout == 13,
                ReorderLab.GravityAnomaly => layout == 15,
                ReorderLab.Storm => layout == 17,
                ReorderLab.Mirror => layout == 22,
                ReorderLab.Flooded => layout == 23,
                ReorderLab.ClosingTime => layout == 16,
                ReorderLab.Unfinished => layout == 24,
                ReorderLab.Loft => layout == NativeLoft.Layout,
                _ => layout is >= 1 and <= 9 && layout == ReorderLab.Choice
            };
            Check("reorder legal goals and first two reveals", matches && layout == ReorderLab.ActiveLayout &&
                count == game.RestaurantRatingVar.Value && goals.Length == count + 1 &&
                goals.Distinct().Count() == goals.Length && goals.All(available.Contains) &&
                game.GetCurrentGoals().SequenceEqual(goals.Take(2)) &&
                AtMostOne(GameGoal.ClogToiletMale, GameGoal.ClogToiletFemale, GameGoal.OverflowSinkToilet) &&
                AtMostOne(GameGoal.OverflowSinkToilet, GameGoal.OverflowSinkKitchen) &&
                AtMostOne(GameGoal.PlayTape, GameGoal.SleepingPill) &&
                (game.RatCage.LocationVar.Value != Location.MainRestaurant || AtMostOne(GameGoal.PrankCall, GameGoal.TriggerAlarm)) &&
                (game.RatCage.LocationVar.Value != Location.Kitchen ||
                    AtMostOne(GameGoal.SleepingPill, GameGoal.GasLeak, GameGoal.OverflowSinkKitchen)));
        }
        ManualMapTasks();
        yield return ManualMapNames();
        if (dispatch || east || ReorderLab.Choice is ReorderLab.OpenKitchen or ReorderLab.ClosingTime)
            yield return CheckPaperHints(layout);
        if (Room.HasArg("-ratlab-circuit-goals"))
        {
            Check("circuit goals require the circuit lesson", circuit);
            if (_failed == 0)
                yield return CheckCircuitGoals();
            yield break;
        }
        if (Room.HasArg("-ratlab-cull-check"))
        {
            yield return CheckCull();
            yield break;
        }
        // 灰模阶段只验走得通，任务和平面图还没接。
        if (ReorderLab.Choice == ReorderLab.Loft)
        {
            yield return CheckLoft();
            yield break;
        }
        if (ReorderLab.Choice is >= ReorderLab.OpenKitchen and <= ReorderLab.Unfinished)
        {
            if (_failed != 0)
                yield break;
            CheckReorderInk(layout);
            if (ReorderLab.Choice >= ReorderLab.Storm)
                ManualMapFixtures(layout);
            yield return ReorderLab.Choice switch
            {
                ReorderLab.OpenKitchen => CheckOpenKitchen(),
                ReorderLab.GravityAnomaly => CheckGravityAnomaly(),
                ReorderLab.ClosingTime => CheckClosingTime(),
                ReorderLab.Storm => CheckStormLight(),
                ReorderLab.Mirror => CheckMirrorFigures(),
                ReorderLab.Flooded => CheckFloodedBistro(),
                ReorderLab.Unfinished => CheckUnfinishedDiner(),
                _ => ReorderBookView(PracticeCatalog.Current?.Id ?? $"reorder-{ReorderLab.Choice}")
            };
            Check("reorder routes keep the original draw and score", count == game.RestaurantRatingVar.Value &&
                LayoutGoals().Select(g => (GameGoal)g).SequenceEqual(goals));
            NativeReorder.Reset();
            NativeReorder.Reset();
            yield return Delay(.3f);
            CheckReorderInk(0);
            var roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
            Check("reorder restores the dining room and removes the map overlay", !NativeReorder.Active &&
                !NativeOpenKitchen.Active && !NativeGravityAnomaly.Active &&
                !roots.Any(o => o && o.name is NativeOpenKitchen.RootName or NativeGravityAnomaly.RootName) &&
                !GameObject.Find("Minimap/RatLab · Floor plan"));
            if (ReorderLab.Choice >= ReorderLab.Storm)
                ManualMapFixtures(0);
            if (ReorderLab.Choice is ReorderLab.OpenKitchen or ReorderLab.ClosingTime)
                OpenKitchenRestored();
            if (ReorderLab.Choice is ReorderLab.GravityAnomaly or ReorderLab.ClosingTime)
                GravityRestored();
            if (ReorderLab.Choice == ReorderLab.ClosingTime)
                ClosingRestored();
            if (ReorderLab.Choice == ReorderLab.Flooded)
                yield return FloodRestored();
            if (ReorderLab.Choice == ReorderLab.Unfinished)
                UnfinishedRestored();
            yield break;
        }
        if (delivery)
            Check("delivery still uses the ninth layout", ReorderLab.Choice == 10 && layout == 9 &&
                !NativeReorder.WithNorth && !NativeReorder.WithPantry && Restaurant.Layout == 0);
        if (layout == 9)
            Check(delivery ? "delivery starts with the ring" : "cross starts with three stars and four original goals",
                count == 3 && goals.SequenceEqual(delivery ? DeliveryGoals : CrossGoals) &&
                game.GetGoalAmount(GameGoal.ExtinguishCandles) == GameDifficultySettings.Current.ExtinguishCandleCount);
        var computer = Object.FindAnyObjectByType<Computer>();
        var desk = GameObject.Find("computerTable");
        var shelf = GameObject.Find("stellingkast (2)");
        var table = GameObject.Find("BigTable");
        var small = GameObject.Find("ReadyTable (6)");
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        Check("reorder original office and store fixtures present", computer && computer.IsSpawned && desk &&
            shelf && table && small && box && box.IsSpawned && computer.GetComponentsInChildren<NumpadInteractable>().Length == 10 &&
            box.GetComponentsInChildren<CutCableInteractable>().Length == 4);
        if (!computer || !desk || !shelf || !box || !table || !small)
            yield break;
        ulong computerId = computer.NetworkObjectId, boxId = box.NetworkObjectId;
        var ring = delivery ? Ring() : null;
        var book = north ? Object.FindAnyObjectByType<BookInteractable>() : null;
        bool opened = false;
        var shell = computer.transform.Find("computer_new").GetComponent<MeshRenderer>();
        var furnishings = desk.GetComponentsInChildren<MeshRenderer>()
            .Concat(shelf.GetComponentsInChildren<MeshRenderer>()).Append(shell).ToArray();
        var baked = Object.FindObjectsByType<PerfectCullingBakingBehaviour>(FindObjectsSortMode.None)
            .SelectMany(area => area.bakeGroups)
            .SelectMany(g => g.renderers.Where(furnishings.Contains).Select(mesh => (Group: g, Mesh: mesh))).ToArray();
        void Fixtures(string phase, int variant)
        {
            CheckReorderInk(variant);
            bool moved = ReorderBack(variant);
            Vector3 Rear(float x, float y, float z) =>
                moved ? new Vector3(-12 - x, y, -20 - z) : new Vector3(x, y, z);
            void Position(Transform t, Vector3 expected)
            {
                Room.Trace($"Reorder {phase} {t.name} position={t.position:F3} expected={expected:F3}");
                Check($"reorder {phase} {t.name}", Vector3.Distance(t.position, expected) < .02f);
            }
            Position(computer.transform, Rear(-6.785f, 1.104f, .85f));
            Position(desk.transform, Rear(-6.964f, 1.086f, .668f));
            Position(shelf.transform, Rear(-1.77f, .353f, -20.224f));
            Position(box.transform, Rear(-4.949f, 1.747f, -14.099f));
            if (delivery)
                DeliveryFixtures(phase, moved, ring);
            if (north)
                NorthFixtures(phase, variant, book, opened);
            if (layout == 7)
                SouthFixtures(phase, variant);
            if (layout is 5 or 10)
                PantryFixtures(phase, variant);
            if (dispatch && variant is 0 or NativeDispatch.Layout)
                DispatchFixtures(phase, variant);
            if (east)
                EastFixtures(phase, variant);
            var tables = ReorderTables(variant);
            Position(table.transform, tables.Long);
            Position(small.transform, tables.Four);
            if (variant is 4 or 5)
                ReorderCentralDining(phase, table);
            if (layout is 8 or 9 && variant is 0 or 1 or 8 or 9)
                ReorderFourTables(phase, variant, table);
            Check($"reorder {phase} single west pipe", Object.FindObjectsByType<MeshCollider>(FindObjectsSortMode.None)
                .Count(c => c.name == "RatLab · West pipe") == (moved ? 1 : 0));
            // 后场互换会搬走两室家具，环廊餐厅从新开的门能望进这两室，都不再按旧墙剔除。
            bool detached = moved || variant == NativeEastLoop.Layout;
            int linked = baked.Count(entry => entry.Group.ContainsRuntimeRenderer(entry.Mesh));
            Room.Trace($"Reorder {phase} original culling={linked}/{baked.Length} " +
                $"forcedOff={furnishings.Count(m => m.forceRenderingOff)}");
            Check($"reorder {phase} office and shelves follow current room visibility", baked.Length > 0 &&
                baked.All(e => e.Group.ContainsRuntimeRenderer(e.Mesh) != detached) &&
                (!detached || furnishings.All(m => m.enabled && !m.forceRenderingOff)));
            Check($"reorder {phase} original network objects and goals", computer.IsSpawned && box.IsSpawned &&
                computer.NetworkObjectId == computerId && box.NetworkObjectId == boxId &&
                LayoutGoals().Select(g => (GameGoal)g).SequenceEqual(goals));
        }
        Fixtures("active", layout);
        if (layout == 2 && Room.HasArg("-ratlab-preview"))
            yield return ReorderBookView("sideways");
        if (east)
            Check("east chef actually spawned inside the kitchen east door",
                LayoutDrills.Flat(chef.CharacterController.bounds.center - new Vector3(.25f, 0, -3.75f)).magnitude < .1f);
        if (north)
        {
            // 同一场先验尚未拉书时的复原，后半场再验打开的书柜。
            NativeReorder.Reset();
            NativeReorder.Reset();
            yield return Delay(.30f);
            Fixtures("north-closed-home", 0);
            NativeReorder.Begin(layout);
            NativeReorder.Place();
            yield return Delay(.32f);
            Fixtures("north-closed-rebuild", layout);
        }
        foreach (var item in new[] { desk.transform, shell.transform, shelf.transform })
            foreach (var mesh in item.GetComponentsInChildren<MeshRenderer>(true))
                if (item != shell.transform || mesh == shell)
                    ReorderMesh("initial", item, mesh);
        yield return ReorderView("spawn-rat", rat);
        if (layout == 7)
            yield return CheckSouth();
        ReorderLab.SwitchSide();
        yield return ReorderView("spawn-chef", chef);
        if (layout == 7)
            yield return CheckSouthChef();
        Vector3 P(float x, float z) => new(x, 0, z);
        var west = new[] { P(-5.05f, -3.95f), P(-8.35f, -3.95f), P(-8.35f, .65f) };
        var south = new[] { P(-1, -11.65f), P(-1, -16.10f), P(-3.60f, -16.10f), P(-3.60f, -18.30f) };
        // 居中的长桌占用了原来从入口直走的通道。沿吧台走到桌前，朝两只蜡烛的中点取景。
        var dining = layout is 4 or 5
            ? new[] { P(8.17f, -8.9f), P(8.17f, -2.54f) }
            : new[] { P(12.37f, 7), P(12.37f, 3.46f), P(9.86f, 3.46f), P(9.86f, 2.35f), P(9.6f, 2.35f), P(9.6f, .04f),
                P(8.87f, .04f), P(8.87f, -.65f), P(8.17f, -.65f), P(8.17f, -8.9f), P(9, -8.9f), P(9, -10.1f) };
        var look = layout is 4 or 5 ? new Vector3(8.5f, 1.13f, 1.28f) : table.transform.position;
        if (back)
        {
            yield return ReorderWalk("west-chef", chef, west, shelf.transform, true);
            yield return ReorderWalk("south-chef", chef, south, desk.transform);
        }
        if (layout is 2 or 3 or 4 or 5)
            yield return ReorderWalk("dining-chef", chef, dining, table.transform, lookAt: look);
        if (layout is 8 or 9)
            yield return ReorderWalk("tables-chef", chef,
                new[] { P(6.30f, 4.15f), P(6.30f, 2.38f), P(9.75f, 2.38f), P(9.75f, 4.15f) }, null);
        if (north && book)
            yield return ReorderWalk("north-chef", chef, NorthWalk, book.BookCaseTransform);
        if (dispatch)
            yield return DispatchWalk(chef);
        if (east)
            yield return EastChef(chef);
        if (circuit)
            yield return CircuitPantryWalk(chef);
        else
            yield return ReorderGrab(east);
        ReorderLab.SwitchSide();
        yield return ReorderView("return-rat", rat);
        ReorderPosition(chef, P(-3, -8.5f), Vector3.forward);
        if (back)
        {
            yield return ReorderWalk("west-rat", rat, west, shelf.transform);
            yield return ReorderWalk("south-rat", rat, south, desk.transform);
        }
        if (layout is 2 or 3 or 4 or 5)
            yield return ReorderWalk("dining-rat", rat, dining, table.transform, lookAt: look);
        if (layout is 8 or 9)
            yield return ReorderWalk("tables-rat", rat, new[] { P(9.75f, 4.15f), P(9.75f, 6.65f), P(12.10f, 6.65f) },
                small.transform.Find("table_rectangular (3)"), lookAt: new Vector3(11.65f, 1.13f, 4.70f));
        if (north && book)
        {
            yield return ReorderWalk("north-rat", rat, NorthWalk, book.BookCaseTransform);
            yield return NorthOpen(book, rat);
            opened = true;
            Fixtures("north-open", layout);
            yield return ReorderWalk("north-open-rat", rat, NorthWalk, null);
        }
        if (layout == 2)
        {
            var gap = new[] { P(6.30f, 1.66f), P(7.26f, 1.66f), P(7.26f, -2.4f), P(8.17f, -2.4f) };
            yield return ReorderWalk("dining-gap", rat, gap, null);
        }
        if (dispatch)
        {
            yield return DispatchWalk(rat);
            yield return CheckDispatchBell();
        }
        if (east)
            yield return EastRat(rat);
        if (circuit)
        {
            yield return CircuitPantryWalk(rat);
            HubFixedBook(CircuitGoals, 0);
        }
        else
            yield return ReorderComputer(rat, computer);
        if (delivery)
            yield return ReorderDelivery(rat, ring);
        ReorderPosition(rat, layout == 7 ? P(-3, -11.95f) : south[0], Vector3.back);
        if (!circuit)
            yield return ReorderStations(back);
        NativeReorder.Reset();
        NativeReorder.Reset();
        yield return Delay(.35f);
        Check("reorder inactive after two resets", !NativeReorder.Active && Restaurant.Layout == 0);
        Fixtures("restored", 0);
        var variants = layout switch
        {
            5 => new[] { 5, 2, 5 },
            9 => new[] { 1, 8, 9 },
            10 => new[] { 6, 5, 10 },
            NativeDispatch.Layout => new[] { 1, NativeDispatch.Layout },
            NativeEastLoop.Layout => new[] { 6, NativeEastLoop.Layout },
            _ => new[] { layout % 4 + 1, layout }
        };
        for (int i = 0; i < variants.Length; i++)
        {
            int variant = variants[i];
            NativeReorder.Begin(variant);
            // 同一房型分别先收到普通布局和直接收到带炉布局。建好房间时就查，不等下一帧补发。
            var checkOven = layout == 5 && variant == 5 ? CheckOvenOrder(baseFirst: i == 0) : null;
            NativeReorder.Place();
            checkOven?.Invoke();
            NativeReorder.Place();
            yield return Delay(.32f);
            Check($"reorder activate {variant} twice", NativeReorder.Active && NativeReorder.Layout == variant);
            Fixtures("switch-" + variant, variant);
            NativeReorder.Reset();
            yield return Delay(.25f);
        }
        Fixtures("final", 0);
        if (circuit)
        {
            ReorderLab.Reset();
            Check("circuit releases scoring and restores practice mode", game.InTestModeVar.Value &&
                !ReorderLab.CircuitActive && !ReorderLab.Scoring && ServiceTask.Progress == 0);
        }
        Check("reorder remains in the same restaurant with rat control", Round.Active &&
            !NativeReorder.Active && game.GetControlledPlayerController() == rat && rat.CanControlCharacter() &&
            !chef.IsControlled && !chef.HeldRat && !rat.IsHeldByChef && game.GoalCountVar.Value == count);
    }

    private static IEnumerator ReorderStations(bool back)
    {
        var ritual = Object.FindAnyObjectByType<Pentagram>();
        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        var safe = Object.FindAnyObjectByType<SafeInteractable>();
        var tv = Object.FindAnyObjectByType<PlayTapeInteractable>();
        var box = Object.FindAnyObjectByType<ElectricalBox>();
        var home = new[] { ritual.transform, phone.transform, safe.transform, tv.transform, box.transform }
            .ToDictionary(t => t, t => new Pose(t.position, t.rotation));
        // 本局笼在仓库时，沿用现行抽签禁用三号法阵。保留原生目标列表。
        bool store = GameManager.instance.RatCage.LocationVar.Value == Location.StorageRoom;
        int plan = Seating.Compose(store ? 2 : 3, 4);
        Restaurant.Apply(plan);
        yield return Delay(.25f);
        var position = store ? new Vector3(-1.5f, .003f, -10.5f) :
            back ? new Vector3(-8.5f, .003f, -.6f) : new Vector3(-3.5f, .003f, -19.4f);
        var cabinet = back ? new Vector3(-3.96f, .8415f, -13.49f) : new Vector3(-10.84f, .8415f, -6.51f);
        Check("reorder legal ritual and phone on the actual cabinet", Restaurant.Layout == plan &&
            Near(ritual.transform.position, position) && phone.GetComponentsInChildren<PhoneButtonInteractable>()
                .Count(c => Vector3.Distance(c.transform.position, cabinet) < .52f) >= 10);
        if (NativeReorder.Layout is 2 or 3 or 4 or 5)
        {
            int blocked = Seating.Compose(2, 97);
            Restaurant.Apply(blocked);
            Check("reorder rejects the original east-end bottle on a rotated table",
                Seating.Site(blocked, 12) == 38 && Restaurant.Layout == 0);
        }
        if (NativeReorder.WithNorth || NativeReorder.WithFourTables)
        {
            int full = Seating.Compose(2, 97);
            Restaurant.Apply(full);
            var wine = Object.FindAnyObjectByType<PushableBottle>();
            Check("reorder keeps the east-end bottle on the original table",
                Seating.Site(full, 12) == 38 && Restaurant.Layout == full && wine &&
                Near(wine.transform.position, new Vector3(13.519f, 1.1335f, -6.67f)));
        }
        plan = Seating.Compose(2, 81);
        Restaurant.Apply(plan);
        Restaurant.Apply(plan);
        yield return Delay(.25f);
        var target = back ? new Vector3(-2.41f, .164f, -13.645f) : new Vector3(-12.39f, .164f, -6.355f);
        Room.Trace($"Reorder plan={Restaurant.Layout} safe={safe.transform.position:F3} tv={tv.transform.position:F3} " +
            $"box={box.transform.position:F3} altar={ritual.transform.position:F3}");
        Check("reorder relocated TV, safe and wiring coexist", Restaurant.Layout == plan &&
            Near(safe.transform.position, target) && Near(tv.transform.position, new Vector3(10.43f, .611f, -9.896f)) &&
            Near(box.transform.position, new Vector3(-4.16f, 2.652f, 7.949f)) &&
            Near(ritual.transform.position, new Vector3(-1.5f, .003f, -10.5f)));
        Restaurant.Apply(0);
        yield return Delay(.2f);
        Check("reorder task reset returns to this restaurant", Restaurant.Layout == 0 && home.All(pair =>
            Near(pair.Key.position, pair.Value.position) && Quaternion.Angle(pair.Key.rotation, pair.Value.rotation) < .1f));
        if (NativeReorder.WithPantry)
        {
            var oven = GameObject.Find("/Microwave (1)").transform;
            var original = oven.position;
            int shifted = Seating.SetOven(plan, true);
            Restaurant.Apply(shifted);
            yield return Delay(.2f);
            Check("pantry actual storage oven moved", Restaurant.Layout == shifted &&
                NativeAnnex.IsAnnexOven(ServiceTask.Ovens) &&
                Near(oven.position, new Vector3(-13.27f, 1.133f, -12.315f)));
            Restaurant.Apply(0);
            Check("pantry actual oven returned", !NativeAnnex.IsAnnexOven(ServiceTask.Ovens) &&
                Near(oven.position, original));
        }
        // 故意留一组增强点位给房型回收，下一步核对先还原机关再还原房间的次序。
        Restaurant.Apply(plan);
        Check("reorder station binding restored before room reset", Restaurant.Layout == plan);
    }

    // 只在独立检查中送一次按下和松开。准星、可交互清单、判定和 RPC 全部走原版。
    [HarmonyPatch]
    private static class ReorderInput
    {
        internal static InteractionKey? Down, Up;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") &&
            (Room.HasArg("-ratlab-reorder") || Room.HasArg("-ratlab-relight-check") || Room.HasArg("-ratlab-paper-check"));

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionStartTriggered))]
        private static void Press(InteractionKey key, ref bool __result) => __result |= Down == key;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionEndTriggered))]
        private static void Release(InteractionKey key, ref bool __result) => __result |= Up == key;
    }

    private static IEnumerator ReorderPress(PlayerController actor, Interactable control, string name, float settle = .55f)
    {
        bool offered = control && control.CanBeInteractedBy(actor) && actor.PossibleInteractables.Contains(control);
        bool hinted = offered && GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Any(row => row &&
            row.isActiveAndEnabled && row.Enable && row.InteractText.text == control.GetText(actor) &&
            row.ControlText.text == InputController.instance.GetActionDisplayString(control.InteractionKey));
        Room.Trace($"Reorder {name} eye={actor.GetCameraPosition():F3} selected={offered} hint={hinted} " +
            $"native={string.Join(",", actor.PossibleInteractables.Select(x => x.GetType().Name))}");
        Check($"reorder {name} native selection with prompt", actor.CanControlCharacter() && offered && hinted);
        if (!offered)
            yield break;
        yield return ReorderTap(control.InteractionKey);
        if (settle > 0)
            yield return Delay(settle);
    }

    private static IEnumerator ReorderTap(InteractionKey key)
    {
        try
        {
            ReorderInput.Down = key;
            yield return null;
            ReorderInput.Down = null;
            ReorderInput.Up = key;
            yield return null;
        }
        finally { ReorderInput.Down = ReorderInput.Up = null; }
    }

    private static void ReorderPosition(PlayerController actor, Vector3 start, Vector3 direction)
    {
        var body = actor.CharacterController;
        if (actor is RatController rat)
            rat.TeleportTo(start + Vector3.up * .125f, Quaternion.LookRotation(direction));
        else
            Exercises.PlaceChef(start + Vector3.up * (body.height * .5f - body.center.y + .04f), direction, 8f);
        Physics.SyncTransforms();
    }

    private static IEnumerator ReorderBookView(string name)
    {
        bool old = LayoutInput.Book;
        try
        {
            LayoutInput.Book = true;
            yield return Delay(.5f);
            var book = GameCanvas.instance.GetScreen<GameScreen>().TodoList;
            var map = book.Find("GameObject/Map");
            Check($"{name} task book map visible", InputController.instance.GetShowTodo() &&
                book.localScale.x > .5f && map && map.gameObject.activeInHierarchy);
            if (Room.HasArg("-ratlab-preview"))
                Snapshot(name + "-tab-map", width: 1600, height: 900);
        }
        finally { LayoutInput.Book = old; }
        yield return Delay(.4f);
    }

    // 每段只在起点定位，往返都只给移动输入和朝向。取实际碰撞体排除爬墙、掉落、传送穿门。
    private static IEnumerator ReorderWalk(string id, PlayerController actor, Vector3[] path, Transform focus,
        bool open = false, Vector3? lookAt = null, bool oneWay = false, System.Func<bool> carrying = null,
        bool ramp = false)
    {
        var chef = actor as ChefController;
        var rat = actor as RatController;
        var body = actor.CharacterController;
        bool Free() => actor.IsControlled && actor.CanControlCharacter() && !actor.IsStuck &&
            !actor.HeldObject && (chef ? (carrying?.Invoke() ?? !chef.HeldRat) :
                rat.InFirstPerson() && !rat.IsStunnedOrDead() && !rat.IsHeldByChef && !rat.GetCurrentTeleport());
        bool At(Vector3 p) => Free() && body.isGrounded && Mathf.Abs(body.bounds.min.y - (ramp ? p.y : 0)) < .12f &&
            LayoutDrills.Flat(body.bounds.center - p).magnitude < .15f;
        // 原版开局会随机放碗、碎瓶，正好落在终点就把老鼠垫高。走线只查固定地形，不与这些散件碰撞。
        foreach (var loose in Object.FindObjectsByType<Rigidbody>(FindObjectsSortMode.None))
            if (loose.GetComponent<PickUpInteractable>() || loose.name.StartsWith("Fracture Object"))
                foreach (var shape in loose.GetComponentsInChildren<Collider>())
                    Physics.IgnoreCollision(body, shape);
        // 折返后原地抓鼠。抱鼠时重新定位会掩盖过门失败。
        if (carrying == null)
            ReorderPosition(actor, path[0], path[1] - path[0]);
        yield return Delay(.42f);
        if (!At(path[0]))
        {
            Check($"reorder {id} grounded start at {path[0]:F3}, got {body.bounds.center:F3}", false);
            ExplainAnnexStop(id, actor, path[1]);
            yield break;
        }
        bool northPreview = id is "north-chef" or "north-rat" && Room.HasArg("-ratlab-preview");
        bool dispatchPreview = carrying == null && NativeReorder.WithDispatch && Room.HasArg("-ratlab-preview");
        if (northPreview)
            yield return NorthPreview(id, actor, 0);
        if (open)
        {
            var door = Object.FindObjectsByType<BigRotatingDoorInteractable>(FindObjectsSortMode.None)
                .FirstOrDefault(d => Vector3.Distance(d.transform.position, new Vector3(-5.983f, 1.45f, -4.6f)) < .12f);
            if (door && !door.IsFullyOpen)
                yield return ReorderPress(chef, door, id + "-door");
            Check("reorder west door swings fully open", door && door.IsFullyOpen);
        }
        var tick = new WaitForFixedUpdate();
        float min = body.bounds.min.y, max = min, peak = 0, distance = 0;
        int longestAir = 0, air = 0;
        var previous = body.bounds.center;
        int end = oneWay || carrying != null ? path.Length : 2 * path.Length - 1;
        for (int leg = 1; leg < end; leg++)
        {
            var target = path[leg < path.Length ? leg : 2 * (path.Length - 1) - leg];
            var delta = LayoutDrills.Flat(target - previous);
            if (chef)
                body.transform.rotation = Quaternion.LookRotation(delta);
            else
                rat.FirstPersonCameraPosition.rotation = Quaternion.LookRotation(delta + Vector3.up * (.08f * delta.magnitude));
            yield return null;
            float drag = chef ? chef.Drag : rat.Movement.Drag;
            int limit = Mathf.CeilToInt(delta.magnitude / (chef ? .035f : .016f)) + 80;
            int stalled = 0, steps = 0;
            float best = float.MaxValue;
            bool arrived = false;
            try
            {
                for (; steps < limit; steps++)
                {
                    var current = body.bounds.center;
                    distance += LayoutDrills.Flat(current - previous).magnitude;
                    peak = Mathf.Max(peak, Vector3.Distance(current, previous));
                    previous = current;
                    min = Mathf.Min(min, body.bounds.min.y);
                    max = Mathf.Max(max, body.bounds.min.y);
                    air = body.isGrounded ? 0 : air + 1;
                    longestAir = Mathf.Max(longestAir, air);
                    if (!Free() || min < -.06f || max > (ramp ? 1.25f : .18f) || peak > .17f || air > 9)
                        break;
                    delta = LayoutDrills.Flat(target - current);
                    var speed = LayoutDrills.Flat(chef ? chef.Velocity : rat.Velocity);
                    if (delta.magnitude < .075f && speed.magnitude < .009f)
                    {
                        arrived = true;
                        break;
                    }
                    if (delta.magnitude + .003f < best)
                    {
                        best = delta.magnitude;
                        stalled = 0;
                    }
                    else if (++stalled > 42)
                        break;
                    var basis = chef ? body.transform : GameCamera.instance.transform;
                    var move = delta - speed * (drag / Mathf.Max(.01f, 1 - drag));
                    var heading = move.normalized;
                    DrillInput.Move = move.magnitude < .03f ? Vector2.zero :
                        new Vector2(Vector3.Dot(heading, LayoutDrills.Flat(basis.right).normalized),
                            Vector3.Dot(heading, LayoutDrills.Flat(basis.forward).normalized));
                    yield return tick;
                }
            }
            finally { DrillInput.Move = Vector2.zero; }
            yield return Delay(.14f);
            bool ok = arrived && At(target);
            Room.Trace($"Reorder {id} leg={leg} steps={steps} target={target:F3} actual={body.bounds.center:F3} " +
                $"feet={min:F3}..{max:F3} peak={peak:F3} longestAir={longestAir} distance={distance:F2}");
            Check($"reorder {id} walk leg {leg}", ok);
            if (!ok)
            {
                ExplainAnnexStop(id, actor, target);
                yield break;
            }
            if (northPreview && leg is 1 or 4)
                yield return NorthPreview(id, actor, leg);
            if (dispatchPreview && leg < path.Length)
                yield return DispatchPreview(actor, leg);
            if (leg == 4 && id == "north-rat" && (northPreview || NativeReorder.Layout == 10 || NativeReorder.WithEastLoop))
                yield return NorthBook();
            if (NativeReorder.WithEastLoop && Room.HasArg("-ratlab-preview") &&
                (id == "east-chef" && leg == 1 || id == "east-rat" && leg == 2))
                yield return EastPreview(actor);
            if (leg == path.Length - 1 && focus)
            {
                if (chef)
                    Exercises.AimAtPrint(lookAt ?? focus.position);
                else
                    rat.FirstPersonCameraPosition.LookAt(lookAt ?? focus.position);
                yield return ReorderView(id, actor);
                ReorderVisible(id, focus);
            }
        }
    }

    private static void ReorderMesh(string id, Transform focus, MeshRenderer m)
    {
        var groups = Object.FindObjectsByType<PerfectCullingBakingBehaviour>(FindObjectsSortMode.None)
            .SelectMany(area => area.bakeGroups).Where(group => group.renderers.Contains(m)).ToArray();
        Room.Trace($"Render {id} {focus.name}/{m.name} active={m.gameObject.activeInHierarchy} " +
            $"enabled={m.enabled} hidden={m.forceRenderingOff} seen={m.isVisible} batch={m.isPartOfStaticBatch} " +
            $"static={m.gameObject.isStatic} staticShadow={m.staticShadowCaster} shadow={m.shadowCastingMode} " +
            $"mesh={m.GetComponent<MeshFilter>()?.sharedMesh?.name} layer={m.gameObject.layer} " +
            $"groups={groups.Count(g => g.ContainsRuntimeRenderer(m))}/{groups.Length} " +
            $"pos={m.transform.position:F2} center={m.bounds.center:F2} size={m.bounds.size:F2}");
    }

    // 键盘和桌面是不同的渲染器。单查坐标、碰撞或整帧亮度会漏报“按键浮在空中”。
    // 同帧取两次原图估算后处理噪点，再临时隐藏目标家具，测实际受影响的像素。
    private static void ReorderVisible(string id, Transform focus)
    {
        var planes = GeometryUtility.CalculateFrustumPlanes(GameCamera.instance.Cam);
        var meshes = focus.GetComponentsInChildren<MeshRenderer>(true);
        var drawn = meshes.Where(m => m.enabled && !m.forceRenderingOff && m.gameObject.activeInHierarchy &&
            GeometryUtility.TestPlanesAABB(planes, m.bounds)).ToArray();
        foreach (var m in meshes.Take(4))
            ReorderMesh(id, focus, m);
        Color32[] Frame() => Snapshot(null, true, 640, 360);
        var baseline = Frame();
        var normal = Frame();
        Color32[] hidden;
        try
        {
            foreach (var mesh in drawn)
                mesh.forceRenderingOff = true;
            hidden = Frame();
        }
        finally
        {
            foreach (var mesh in drawn)
                mesh.forceRenderingOff = false;
        }
        static int Difference(Color32 a, Color32 b) =>
            Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
        int pixels = 0, noise = 0;
        for (int i = 0; i < normal.Length; i++)
        {
            int shift = Difference(baseline[i], normal[i]);
            if (shift > 40)
                noise++;
            if (Difference(normal[i], hidden[i]) > 40 + 3 * shift)
                pixels++;
        }
        Room.Trace($"Render {id} {focus.name} meshes={drawn.Length}/{meshes.Length} pixels={pixels} noise={noise}");
        bool visible = drawn.Length > 0 && pixels > noise + 80;
        Check($"reorder {id} {focus.name} actually rendered", visible);
        if (visible || !Room.HasArg("-ratlab-preview"))
            return;
        // 额外图仅用于定位，不能抵消第一张的失败。
        var camera = GameCamera.instance.Cam;
        bool previous = camera.useOcclusionCulling;
        try
        {
            camera.useOcclusionCulling = false;
            Snapshot($"reorder-{NativeReorder.Layout}-{id}-no-occlusion");
        }
        finally { camera.useOcclusionCulling = previous; }
    }

    private static IEnumerator ReorderGrab(bool east)
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        var start = east ? EastPath[0] : new Vector3(NativeReorder.Layout == 7 ? -3 : -1, 0, -12.35f);
        var facing = east ? Vector3.right : Vector3.back;
        if (!east)
            ReorderPosition(chef, start, facing);
        ReorderPosition(rat, start + facing * .94f, -facing);
        yield return Delay(.35f);
        Exercises.AimAtPrint(rat.CharacterController.bounds.center);
        yield return Delay(.3f);
        yield return ReorderPress(chef, grip, "grab");
        bool held = chef.HeldRat == rat && rat.IsHeldByChef && !rat.IsInCage();
        Check("reorder chef holds the same live rat", held);
        if (!held)
            yield break;
        ReorderLab.SwitchSide();
        yield return Delay(.65f);
        var camera = GameCamera.instance;
        var offset = rat.AllVisuals.position - camera.Cam.transform.position;
        Check("reorder captive switches to native third person", rat.IsControlled && !chef.IsControlled &&
            chef.HeldRat == rat && !rat.InFirstPerson() && !rat.InFirstPersonVar.Value &&
            Mathf.Abs(camera.Cam.fieldOfView - camera.RatFov) < .1f && offset.magnitude > .08f &&
            Vector3.Angle(camera.Cam.transform.forward, offset) < 3f && camera.Cam.cullingMask != 0);
        Check("reorder captive lit frame", AnnexPicture($"reorder-{NativeReorder.Layout}-held"));
        ReorderLab.SwitchSide();
        yield return Delay(.4f);
        if (east)
            yield return EastCarry(chef, rat);
        yield return ReorderPress(chef, grip, "drop");
        Check("reorder native release clears both hands", !rat.IsHeldByChef && !chef.HeldRat);
    }

    private static IEnumerator ReorderComputer(RatController rat, Computer computer)
    {
        var key = computer.GetComponentInChildren<NumpadInteractable>();
        var point = computer.transform.position;
        var center = key.GetComponentInChildren<Collider>().bounds.center;
        var body = rat.CharacterController;
        var eye = rat.FirstPersonCameraPosition;
        bool stable = false;

        // 相邻键共用 E。落稳后锁定同一枚键，原生球形检测与准星射线须连续三帧一致。
        // 暂时关闭测试模式时保持瞄准，未揭晓只能让交互消失，不能靠移开镜头通过。
        IEnumerator WaitForKey(bool available, bool aim = false)
        {
            int frames = 0;
            float deadline = Time.unscaledTime + 1.5f;
            do
            {
                if (aim && frames == 0 && body.isGrounded)
                    eye.LookAt(center);
                yield return null;
                bool matches = body.isGrounded && (available ? LayoutDrills.Selected(rat, key) :
                    LayoutDrills.FirstHit(rat, eye.forward)?.GetComponentInParent<Interactable>() == key &&
                    !key.CanBeInteractedBy(rat) && !rat.PossibleInteractables.OfType<NumpadInteractable>().Any());
                frames = matches ? frames + 1 : 0;
            } while (frames < 3 && Time.unscaledTime < deadline);
            stable = frames >= 3;
            Room.Trace($"Reorder keyboard target={key.name} available={available} stable={stable} " +
                $"native={rat.PossibleInteractables.OfType<NumpadInteractable>().FirstOrDefault()?.name}");
        }

        foreach (var side in new[] { Vector3.left, Vector3.right, Vector3.forward, Vector3.back })
        {
            var feet = center + side * .17f;
            feet.y = point.y;
            ReorderPosition(rat, feet, -side);
            // 传送后眼位还要约四分之一秒才跟上身体，提前瞄准会让准星慢慢滑出按键。
            yield return Delay(.42f);
            yield return WaitForKey(true, aim: true);
            Room.Trace($"Reorder desk at={body.bounds.center:F3} target={center:F3} grounded={body.isGrounded} key={key.name}");
            if (!stable)
                continue;
            var game = GameManager.instance;
            bool revealed = game.GetCurrentGoals().Contains(GameGoal.HackComputer);
            TestingLayouts = true;
            try
            {
                // 沿用本局真实抽签，短暂关闭练习房全任务开放，核对未揭晓的电脑不能被准星选中。
                game.InTestModeVar.Value = false;
                yield return WaitForKey(revealed);
                Check($"reorder native keyboard available only when revealed ({revealed})",
                    stable && key.CanBeInteractedBy(rat) == revealed && rat.PossibleInteractables.Contains(key) == revealed &&
                    !computer.IsBeingHackedVar.Value);
            }
            finally
            {
                game.InTestModeVar.Value = true;
                TestingLayouts = false;
            }
            yield return WaitForKey(true);
            yield return ReorderView("desk", rat);
            bool ready = stable && body.isGrounded && LayoutDrills.Selected(rat, key) && !computer.IsBeingHackedVar.Value &&
                game.GoalIsActive(GameGoal.HackComputer) && rat.InFirstPerson() && Mathf.Abs(body.bounds.min.y - point.y) < .1f;
            Check("reorder keyboard selected from the desk", ready);
            if (!ready)
                yield break;
            yield return ReorderPress(rat, key, "computer");
            Check("reorder first native press wakes the computer", computer.IsBeingHackedVar.Value &&
                computer.CurrentInputVar.Value.Length == 0 && computer.CurrentPuzzleIndexVar.Value == 0);
            yield break;
        }
        Check("reorder keyboard within native first-person reach", false);
    }

    private static IEnumerator ReorderView(string label, PlayerController actor)
    {
        yield return Delay(.52f);
        var camera = GameCamera.instance;
        if (camera.HasThunderLight || camera.ThunderT > 0)
        {
            float until = Time.unscaledTime + Mathf.Max(1, camera.TotalThunderDuration + .25f);
            while ((camera.HasThunderLight || camera.ThunderT > 0) && Time.unscaledTime < until)
                yield return null;
            yield return Delay(.18f);
        }
        var rat = actor as RatController;
        var eye = rat ? rat.FirstPersonCameraPosition : Exercises.Chef.CameraPositionTransform;
        var view = camera.Cam.transform;
        float gap = Vector3.Distance(view.position, eye.position);
        float angle = Vector3.Angle(view.forward, eye.forward);
        string tag = $"reorder-{NativeReorder.Layout}-{label}";
        Room.Trace($"{tag} body={actor.CharacterController.bounds.center:F3} camera={view.position:F3} " +
            $"eyeGap={gap:F3} angle={angle:F2} fov={camera.Cam.fieldOfView:F2} mask={camera.Cam.cullingMask:X8}");
        Check(tag + " first person", actor.IsControlled && actor.CanControlCharacter() &&
            GameManager.instance.GetControlledPlayerController() == actor && !camera.InFreeModeOrEndOfGame &&
            (!rat || rat.InFirstPerson()) && gap < .15f && angle < 2 && camera.Cam.cullingMask != 0);
        Check(tag + " lit frame", AnnexPicture(tag));
    }
}
