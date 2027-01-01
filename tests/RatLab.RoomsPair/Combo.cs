using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Bootstrap;
using HarmonyLib;
using RatLab.LocalPair;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static bool MapsOnly => _scenario == "maps-only";
    private static bool Terrain => ReorderCase || ScreenCase || MapsOnly ||
        _scenario is "terrain-1" or "terrain-2" or "terrain-3" or "terrain-4" or "terrain-5" or "terrain-6";
    private static bool Mix => _scenario == "mix";
    private static bool Combo => PresetCase || _scenario is "combo" or "combo-missing";
    private static int ComboRounds => ShuffledFurniture || _scenario == "reorder-new" ? 5 :
        NewMapCase || OpenKitchenCase || GravityAnomalyCase || EastLoopCase ? 3 : DispatchCase ? 5 : FourTablesCase ? 2 :
        ReorderTasks ? 6 : ReorderCase ? (_scenario == "reorder" ? 3 : 4) :
        ScreenCase ? (_missing ? 3 : 4) : _missing ? 2 :
        Terrain || NativeBellCase ? 3 : Mix || AdvancedConflict ? 5 : 4;
    private static bool RolesOn => !Challenge && PresetRoles;
    private static bool TasksOn => !Challenge && PresetTasks;
    private static int ComboRoom => ReorderCase ? ReorderRoom : ScreenCase ? ScreenRoom : _round == ComboRounds || MissingChallenge ? 0 :
        AdvancedConflict ? (_round == 3 ? 2 : 0) : MapsOnly || NativeBellCase ? 3 : Terrain ? _scenario[^1] - '0' :
        Mix ? _round switch { 1 => 4, 2 => 5, _ => 0 } : _round == 1 ? 1 : 2;
    // 传菜间追加两个编号，不能挤占旧房型 9（仅隔断）或 15（传菜间单开）。
    private static int PassageCode(int room, bool screen) => room is >= 12 and <= 23 ? room + 9 :
        room is >= 7 and <= 10 ? room + 10 : room == 6 ? (screen ? 16 : 15) :
        screen ? 9 + room : room == 0 ? 0 : room + 3;
    private static int ComboCode => PassageCode(Annex, ScreenActive);
    private static int ComboPlan => _round switch { 2 => 68, 3 => 5, 4 when DispatchCase => 5, _ => 0 };
    private static Type AdvancedType(string type) => Chainloader.PluginInfos["ratlab.advanced"].Instance
        .GetType().Assembly.GetType("RatLab.Advanced." + type, true);
    private static object Advanced(string type, string name) => Read(AdvancedType(type), name);
    private static object Call(string type, string name, params object[] args) =>
        AccessTools.Method(AdvancedType(type), name).Invoke(null, args);
    private static int Placement => MapsOnly ? 0 : (int)Advanced("Restaurant", "Layout");
    private static int ComboSite(int index) => (int)Call("Seating", "Site", Placement, index);
    private static Vector3 ComboPoint(int index) => (Vector3)Call("Restaurant", "Place", ComboSite(index));

    // Installed on the guest before round one returns to the lobby. Leave the normal
    // state-change resend, original manifest and the host's receiver untouched.
    private static int _heldReports, _loadReports;
    private static bool DeferLobbyReport()
    {
        if (_round > 2)
            return true;
        var phase = Game.CurrentGameState.Value;
        if (phase == GameState.InLobby && _loadReports == 0)
        {
            _heldReports++;
            return false;
        }
        if (_round == 2 && phase is GameState.InitializingGame or GameState.InGame)
            _loadReports++;
        return true;
    }

    // Round three only: skip the guest's first registration. Let the real loading
    // callback reopen the same session, then observe the original network sends.
    private static object _retrySync;
    private static int _openAttempts, _retrySends, _retrySeed;
    private static bool _badRetry;

    private static bool DelayFirstOpen(object __instance)
    {
        if (_round != 3)
            return true;
        _retrySync ??= __instance;
        _badRetry |= !ReferenceEquals(_retrySync, __instance) || (bool)Read(__instance, "_opened");
        return ++_openAttempts > 1;
    }

    private static void ObserveMapSend(object __instance, byte kind, ulong recipient, byte[] drawing)
    {
        if (_round != 3 || kind != (Host ? 1 : 2))
            return;
        int seed = (int)Read(__instance, "Seed");
        if (++_retrySends == 1)
            _retrySeed = seed;
        _retrySync ??= __instance;
        _badRetry |= !ReferenceEquals(_retrySync, __instance) || seed != _retrySeed || drawing != null ||
            (byte)Read(__instance, "_shortcut") != 30 || (int)Read(__instance, "OfferBytes") != 6;
        if (Host)
        {
            var load = Game.WaitingForClientsEvent;
            _badRetry |= load == null || !ReferenceEquals(load, Read(__instance, "_load")) ||
                recipient == Net.LocalClientId || !Net.ConnectedClients.ContainsKey(recipient) ||
                (_retrySends == 1 ? !load.LoadingClients.Contains(recipient) : load.LoadingClients.Count != 0);
        }
        else
            _badRetry |= recipient != NetworkManager.ServerClientId || _openAttempts != 2 || !Canvas.ShowLoadingScreen;
    }

    private static void ConfigureCombo()
    {
        _remix = AdvancedConflict && _round == 2;
        _chosen = 0;
        int request = ReorderCase ? ReorderRequest : ComboRoom;
        int mode = !Host || _remix ? 3 : ComboRoom != 0 ? 1 : MixDrawing || InvalidDrawing || MissingDrawingOffer ? 2 : 0;
        if (_rooms != null)
            SetMap(mode, Host ? request : 0, Host && _remix ? 5 : 0);
        if (ScreenCase)
            ConfigureScreen();
        if (ReorderCase)
            ConfigureReorder();
        Log($"COMBO_CONFIG case={_scenario} roles={Host && PresetRoles} tasks={Host && PresetTasks} mode={mode} request={request}");
        if (MapsOnly || PresetCase && !SetPreset)
            return;
        var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        config.SaveOnConfigSet = false;
        void Flag(string section, string id, bool value)
        {
            if (!config.TryGetEntry<bool>(section, id, out var entry))
                throw new InvalidOperationException($"Missing option {section}/{id}");
            entry.Value = value;
        }
        Flag("Match", "Enabled", Host && PresetRoles);
        Flag("Match", "Tasks", Host && PresetTasks);
        Flag("Match", "RandomPhone", false);
        Flag("Match", "ExpandedGoals", false);
        Flag("Match", "FastPoison", false);
        Flag("Match", "PoisonTraps", false);
        Flag("Chef", "TaskKick", false);
        foreach (string name in new[] { "ShuffleGoals", "ShuffleRitual", "ShuffleWalls", "ShuffleEquipment", "ShuffleSafe" })
            Flag("Match", name, true);
        foreach (var key in config.Keys.ToArray())
            if (key.Section != "Match" && key.Key == "Enabled" && config.TryGetEntry<bool>(key, out var entry))
                entry.Value = key.Section is "scout" or "listen";
    }

    // 一局沿用进阶自然抽签。之后两局指定已有主表行，分别覆盖电视搬走且纸签移入、电视留在原地。
    // 保留原始法阵、角色、持有者和任务 RPC，不创建代用品。
    private static void ChooseComboRow(ref int __result)
    {
        // 配货间用两行同表分别将电话和铃落在 9 号点。原抽签中的法阵保持不动。
        if (!TasksOn || !Host || _missing || ComboRoom == 0 || ComboPlan == 0)
            return;
        if (__result <= 7 || (__result & 7) == 0)
            throw new InvalidOperationException("Advanced must perform its original draw.");
        int before = __result;
        __result = (ComboPlan << 3) | (before & 7);
        Log($"COMBO_ROW original={before} selected={__result} altar={before & 7}");
    }

    private static IEnumerable<Func<bool>> RunCombo()
    {
        if (AdvancedConflict)
            InstallSeedProbe();
        if (Host && (Combo || DispatchCase))
            new Harmony("test.rooms17.offline").Patch(AccessTools.Method(AdvancedType("Restaurant"), "Draw"),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(TrioProbe), nameof(ChooseComboRow))));
        _round = 1;
        foreach (var wait in ConnectPair())
            yield return wait;
        var api = Chainloader.PluginInfos["ratlab.api"].Instance.GetType();
        var issue = AccessTools.Method(api, "MatchVersionIssue");
        var module = new object[] { "ratlab.advanced", ProbeBuild.Version };
        bool Reported() => issue.Invoke(null, module) == null;
        uint previousEpoch = 0;
        for (; _round <= ComboRounds; _round++)
        {
            _draws = 0;
            _nativeDeck = null;
            yield return Until("combo lobby", Lobby, 70);
            ConfigureCombo();
            bool enable = RolesOn || TasksOn;
            if (PresetCase)
                CheckPreset("lobby");
            if (InvalidDrawing)
            {
                Require(NoGuestMaps, "isolated invalid drawing starts without a layout");
                if (Host)
                    WriteGuestFixture("RatLab.Rooms/1\nBAD\n");
            }
            var theme = ComboRoom != 0 && (_round == 2 || ComboRoom == 13) ? LevelTheme.Holidays : LevelTheme.Regular;
            if (Host)
            {
                Game.GameModeVar.Value = GameMode.Versus;
                Game.InTestModeVar.Value = false;
                Game.GameRulesVar.Value = GameRules.Custom;
                Game.GoalDifficultyVar.Value = GoalDifficulty.Easy;
                Game.GoalCountVar.Value = 4;
                Game.LevelThemeVar.Value = theme;
                Game.ChefClientIdVar.Value = IsChef ? Net.LocalClientId : Net.ConnectedClientsIds.Single(id => id != Net.LocalClientId);
            }
            yield return Until("combo rules", () => Game.LevelThemeVar.Value == theme &&
                (Game.ChefClientIdVar.Value == Net.LocalClientId) == IsChef &&
                Game.ChefClientIdVar.Value != GameManager.CHEF_RANDOM && Game.GoalCountVar.Value == 4);
            bool lateReport = _scenario == "reorder-new" && _round == 2;
            bool missedOffer = _scenario == "reorder-new" && _round == 3;
            if (missedOffer)
            {
                var sync = _rooms.GetType("RatLab.Rooms.RoomSync", true);
                var harmony = new Harmony("test.rooms17.offline");
                if (!Host)
                    harmony.Patch(AccessTools.Method(sync, "Open"),
                        prefix: new HarmonyMethod(typeof(TrioProbe), nameof(DelayFirstOpen)));
                harmony.Patch(AccessTools.Method(sync, "Send"),
                    postfix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveMapSend)));
            }
            if (Host && (PresetRoles || PresetTasks) && !lateReport)
                yield return Until("lobby API and Advanced reports", () =>
                    Net.ConnectedClientsIds.Count == 2 && Reported(), 15);
            yield return Delay(.6f);
            Require(!Active && ActualRoom == 0 && AdvancedEpoch == 0 && Placement == 0 &&
                Net.NetworkConfig.NetworkTransport is LoopbackTransport && Net.IsHost == Host, "clean combo lobby");
            yield return Gate("lobby");
            if (Host)
            {
                if (lateReport)
                    Require(Lobby() && TasksOn && !Reported(), "late report still missing before start");
                Game.StartGameServerRpc();
                CheckComboOffer(theme);
            }
            yield return WaitForPlay(Annex != 0 || Challenge || ScreenActive);
            if (lateReport && !Host)
                Require(_heldReports > 0 && _loadReports == 1, "late report sent once on leaving the lobby");
            if (missedOffer)
            {
                var sync = Rooms("RoomsPlugin", "_sync");
                Require(!_badRetry && sync != null && ReferenceEquals(sync, _retrySync) && _retrySeed == (int)Read(sync, "Seed") &&
                    _retrySends == (Host ? 2 : 1) && _openAttempts == (Host ? 0 : 2), "one retry after the native mask");
                Log($"MAP_RETRY code={ActualRoom} seed={_retrySeed} offers={(Host ? _retrySends : 0)} " +
                    $"ready={(Host ? 0 : _retrySends)} opens={_openAttempts}");
                _retrySync = null;
            }
            if (enable)
                yield return Until("combo advanced frame", () => AdvancedEpoch != 0 && AdvancedEpoch != previousEpoch &&
                    (TasksOn ? Placement > 7 : Placement == 0) && (bool)Advanced("LocalView", "InMatch"), 16);
            yield return Delay(1.1f);
            Require(Game.CurrentLevel.Id == LevelId.Restaurant && !Game.InTestModeVar.Value &&
                Game.GameModeVar.Value == GameMode.Versus && Rat.IsOwner != IsChef && Chef.IsOwner == IsChef &&
                Game.LevelThemeVar.Value == theme && (AdvancedEpoch != 0) == enable, "combo native versus and ownership");
            _bell = Object.FindObjectsByType<BellInteractable>(FindObjectsSortMode.None).Single();
            if (enable)
                previousEpoch = AdvancedEpoch;
            if (PresetCase)
            {
                yield return Until("local body actually controllable", LocalControl, 15);
                CheckPreset("live");
                Log($"CONTROL role={(IsChef ? "chef" : "rat")} owner={Net.LocalClientId} body={Game.GetControlledPlayerController().NetworkObjectId} control=True mask=False");
            }
            string world = ReorderCase ? CheckReorderWorld() : Challenge ? CheckChallenge() : CheckComboWorld(TasksOn);
            if (ScreenCase)
            {
                string screen = CheckScreen();
                ObserveDiningHud("start");
                yield return Gate("screen", screen);
                Require(PeerData("screen") == screen, "both peers agree on the dining screen, opening and seed");
            }
            Log("COMBO_WORLD " + world);
            yield return Gate("world", world);
            Require(PeerData("world") == world, "same geometry, task order, altar, bell, player IDs and epoch");
            if (enable)
                foreach (var wait in CheckComboActors())
                    yield return wait;
            if (Challenge)
                foreach (var wait in ScoreChallenge())
                    yield return wait;
            if (ReorderCase)
            {
                foreach (var wait in RunReorderActions())
                    yield return wait;
            }
            else if (Annex != 0)
            {
                foreach (var wait in WalkCombo())
                    yield return wait;
                if (_round == 2 && TasksOn)
                    foreach (var wait in RingCombo())
                        yield return wait;
                if (NativeBellCase)
                    foreach (var wait in RingAnnex())
                        yield return wait;
            }
            if (ScreenActive)
                foreach (var wait in WalkScreen())
                    yield return wait;
            if (PresetCase)
                CheckPreset("done");
            if (ScreenCase)
                ObserveDiningHud("end");
            if (_scenario == "reorder-new" && _round == 1 && !Host)
            {
                var sync = api.Assembly.GetType("RatLab.API.LobbySync", true);
                new Harmony("test.rooms17.offline").Patch(AccessTools.Method(sync, "SendReport"),
                    prefix: new HarmonyMethod(typeof(TrioProbe), nameof(DeferLobbyReport)));
            }
            yield return Gate("done");
            if (Host)
                Game.ReturnToLobbyServerRpc();
            yield return Until("native combo lobby cleanup", () => Lobby() && AdvancedEpoch == 0 && Placement == 0 &&
                !Active && ActualRoom == 0 && Game.GoalCountVar.Value == 4, 70);
            Require(!GameObject.Find("RatLab · Annex") && !GameObject.Find("RatLab · Native doorways") && !GameObject.Find(HatchName) &&
                (_rooms == null || (Rooms("RoomsPlugin", "_sync") == null && Rooms("RoomStations", "Bell") == null &&
                    Rooms("NativeAnnex", "_supply") == null && Rooms("NativeAnnex", "_root") == null &&
                    Rooms("NativeDoorways", "_trim") == null && new[] { "Hidden", "Colliders", "Meshes", "Edges" }
                        .All(name => ((System.Collections.ICollection)Rooms("NativeDoorways", name)).Count == 0) &&
                    Rooms("RoomsGeometry", "Root") == null && Rooms("NativeRemix", "Root") == null)),
                "combo cleanup releases roots, item anchor, sync, bell, and session");
            if (PresetCase)
                CheckPreset("returned");
            if (ScreenCase)
                Require(!GameObject.Find(DividerName) && (_rooms == null || Rooms("DiningScreen", "_root") == null),
                    "dining screen released after returning to lobby");
            if (ReorderCase)
                CheckReorderReset();
            Log("COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4");
            if (ScreenCase)
                ObserveDiningHud("lobby");
            yield return Gate("returned");
        }
        if (Host)
            Game.DisconnectAndRestart(false);
        yield return Until("combo disconnect", Menu, 55);
        Require(!Active && !System.IO.Directory.Exists(System.IO.Path.GetDirectoryName(TrioIsolation.Scratch("main.sav"))), "clean exit");
        yield return Gate("finished");
    }

    private static IEnumerable<Func<bool>> CheckComboActors()
    {
        string Identity(object frame) => $"{Read(frame, "Actor")}/{Read(frame, "Job")}/{Read(frame, "Style")}/{Read(frame, "Layout")}";
        object frame = Advanced("LocalView", "_state");
        string local = Identity(frame);
        string job = Read(frame, "Job").ToString();
        string style = Read(frame, "Style").ToString();
        bool assigned = IsChef ? job == "Chef" && style == "Listen" : job == "Scout";
        Require((int)Read(frame, "Layout") == Placement && (ulong)Read(frame, "Actor") ==
            (IsChef ? Chef.NetworkObjectId : Rat.NetworkObjectId) && (bool)Advanced("Session", "Roles") == RolesOn &&
            Read(frame, "Phase").ToString() == (RolesOn ? "Match" : "Tasks") &&
            Convert.ToUInt16(Read(frame, "Features")) == (RolesOn ? 16 : 0) &&
            Convert.ToUInt16(Advanced("Session", "Features")) == (RolesOn ? 16 : 0) &&
            (RolesOn ? assigned : job == "None" && style == "None"),
            "local Advanced frame contains the assigned job, body, style and layout");
        Log("COMBO_ACTOR " + local);
        yield return Gate("actor", local);
        string remote = PeerData("actor");
        if (Host && RolesOn)
        {
            string rat = Identity(Call("Jobs", "State", Rat)), chef = Identity(Call("Jobs", "State", Chef));
            Require(local == (IsChef ? chef : rat) && remote == (IsChef ? rat : chef),
                "both local role frames agree with authoritative assignments");
            Log($"COMBO_ROSTER rat={rat} chef={chef}");
        }
    }

    private static string CheckComboWorld(bool enabled)
    {
        var room = GameObject.Find("RatLab · Annex");
        var trim = GameObject.Find("RatLab · Native doorways");
        bool open = Annex != 0;
        Require((bool)room == open && (bool)trim == open && Active == (open || ScreenActive) && ActualRoom == ComboCode &&
            (bool)GameObject.Find(DividerName) == ScreenActive &&
            (_rooms == null || Rooms("RoomStations", "Bell") == null && Rooms("RoomStations", "Sink") == null),
            "no map ownership of the native stations");
        if (open)
            CheckPassage();
        CheckGate(new Vector3(-9, 0, -7), Vector3.back, "wall_ventilation_hole (2)");
        CheckGate(new Vector3(-6, 0, -16), Vector3.right, "wall_ventilation_hole (3)");
        CheckPantry(room);
        var supply = Object.FindObjectsByType<ItemSpawn>(FindObjectsSortMode.None)
            .Single(s => !s.transform.parent && s.name == "ItemSpawn (15)");
        Require(supply.MySpawnType == ItemSpawnType.Any && Vector3.Distance(supply.transform.position,
            open ? new Vector3(-.65f, .30f, -18.95f) : new Vector3(-5.34f, 1.074f, -15.34f)) < .004f, "native supply slot follows passage lifetime");
        int bell = enabled ? ComboSite(1) : 0;
        var expected = enabled ? ComboPoint(1) : NativeBell;
        var altar = Object.FindAnyObjectByType<Pentagram>();
        Require(_bell && _bell.IsSpawned && Vector3.Distance(_bell.transform.position, expected) < .012f &&
            Vector3.Distance(_bell.AlertTransform.position, expected) < .5f && _bell.RingTimesVar.Value == 0 &&
            Game.ChosenGoals.Count == 5 && !Enumerable.Range(1001, 7).Any(Game.ChosenGoals.Contains) &&
            Game.GoalCountVar.Value == 4 && Game.RestaurantRatingVar.Value == 4 &&
            Points() == 0 && (enabled || Placement == 0), "unmodified four-star five-card goal pool and expected native bell");
        int tv = enabled ? ComboSite(9) : 0, phone = enabled ? ComboSite(2) : 0;
        if (enabled)
        {
            Require(ComboSite(0) > 0 && Vector3.Distance(altar.transform.position, ComboPoint(0)) < .01f &&
                (bool)Call("Seating", "Valid", Placement) && Placement >> 3 is >= 1 and <= 384 &&
                Vector3.Distance(Object.FindAnyObjectByType<PlayTapeInteractable>().transform.position, ComboPoint(9)) < .012f,
                "Advanced native TV and ritual objects are at declared layout positions");
            if (open && _round is 2 or 3)
                Require((Placement >> 3) == ComboPlan && tv == (_round == 2 ? 26 : 25) && (_round != 2 || phone == 9),
                    "opposite TV arrangements and moved office phone clue");
        }
        if (open && enabled)
        {
            var hints = _rooms.GetType("RatLab.Rooms.RoomHints", true);
            var gameScreen = Canvas.GetScreen<GameScreen>();
            var plan = gameScreen.PlanParent.GetComponentsInChildren<PlanElement>(true);
            var longText = plan.Single(p => p.MyGoal == GameGoal.RingBell).GoalText.text;
            var shortText = PlanElement.GetGoalText(GameGoal.RingBell, preferShort: true, addLocation: true);
            var place = ((Location)Call("Restaurant", "Room", bell)).TranslateEnum();
            Require(_draws == (Host ? 1 : 0) && Game.GoalIsActive(GameGoal.RingBell) &&
                AccessTools.Method(hints, "LocationFor").Invoke(null, new object[] { GameGoal.RingBell }) == null &&
                GameGoal.RingBell.GetGoalLocation() == (Location)Call("Restaurant", "Room", bell) &&
                !Inside(_bell.transform.position) && !IsPassagePoint(_bell.transform.position),
                "Advanced owns the revealed bell location and Rooms supplies no alternate label");
            Log($"COMBO_HINT location={place} long={longText.Replace('\n', '|')} short={shortText}");
            Require(plan.Length == Game.ChosenGoals.Count && plan.Select(p => (int)p.MyGoal).SequenceEqual(
                    Enumerable.Range(0, Game.ChosenGoals.Count).Select(i => Game.ChosenGoals[i])) &&
                !string.IsNullOrEmpty(place) && longText.Contains(place) && shortText.Contains(place) &&
                gameScreen.TodoText.text.Contains(shortText), "native bell card and live short list use the Advanced location");
        }
        if (open && NativeBellCase)
        {
            Require(_draws == (Host ? 1 : 0) && (!Host || NativeDeck() == _nativeDeck) &&
                Game.GoalIsActive(GameGoal.RingBell) && GameGoal.RingBell.GetGoalLocation() == Location.Kitchen,
                "controlled draw reveals the original kitchen bell");
            CheckLabels(Canvas.GetScreen<GameScreen>().PlanParent.GetComponentsInChildren<PlanElement>(true));
            Log($"BELL_DRAW forced=True cards={NativeDeck()}");
        }
        else if ((open || ScreenCase) && !enabled)
        {
            Require(_draws == 0 && (!Host || NativeDeck() == _nativeDeck) &&
                GameGoal.RingBell.GetGoalLocation() == Location.Kitchen && !IsPassagePoint(_bell.transform.position),
                "natural task draw and native kitchen bell");
            Log($"NATIVE_DECK cards={NativeDeck()}");
        }
        string cards = NativeDeck();
        string hash = open ? GeometryIdentity(room, trim) : "none";
        return $"mode={ActualRoom} era={AdvancedEpoch} layout={Placement} theme={(int)Game.LevelThemeVar.Value} " +
            $"roles={Chef.OwnerClientId}/{Chef.NetworkObjectId},{Rat.OwnerClientId}/{Rat.NetworkObjectId} cards={cards} " +
            $"bell={bell}/{_bell.NetworkObjectId}/{Position(_bell.transform.position)} altar={(enabled ? ComboSite(0) : 0)}/{Position(altar.transform.position)} " +
            $"tv={tv} phone={phone} any={Position(supply.transform.position)} geo={hash}";
    }

    private static bool IsPassagePoint(Vector3 p) => p.x is > -14 and < -6 && p.z is < -7 and > -17;

    private static string GeometryIdentity(GameObject room, GameObject trim)
    {
        // 两端可能一致地选错房型。用供体房间的中心和正向独立核实位置及旋转。
        var structure = room.transform.Find("RatLab · Native room/RatLab · Structure");
        var source = Annex is 2 or 5 ? new Vector3(-10, 0, -2) : new Vector3(-2, 0, -18);
        int yaw = Annex is 4 or 5 ? 180 : 0;
        Require(structure && Vector3.Distance(structure.TransformPoint(source), new Vector3(-10, 0, -12)) < .01f &&
            Quaternion.Angle(structure.rotation, Quaternion.Euler(0, yaw, 0)) < .1f, "expected native room center and orientation");
        Log($"PASSAGE_POSE room={Annex} yaw={yaw} center={Position(structure.TransformPoint(source))}");
        var rows = new List<string>();
        string Signature(Transform t)
        {
            var mat = t.localToWorldMatrix;
            var entries = Enumerable.Range(0, 12).Select(i => Mathf.RoundToInt(mat[i / 4, i % 4] *
                (i % 4 == 3 ? 1000f : 100f)));
            return t.name + "/" + string.Join(",", entries);
        }
        int lights = 0, colliders = 0, meshes = 0;
        foreach (var root in new[] { room, trim })
        {
            Require(!root.GetComponentInChildren<NetworkObject>(true) && !root.GetComponentInChildren<Interactable>(true),
                "passage contains only static geometry and lighting");
            foreach (var c in root.GetComponentsInChildren<Collider>().Where(c => c.enabled))
            {
                string shape = c is MeshCollider m ? m.sharedMesh.name : c is BoxCollider box
                    ? Position(box.center) + "/" + Position(box.size) : c.GetType().Name;
                rows.Add($"C/{Signature(c.transform)}/{shape}/{c.isTrigger}");
                colliders++;
            }
            foreach (var m in root.GetComponentsInChildren<MeshRenderer>().Where(m => m.enabled))
            {
                var filter = m.GetComponent<MeshFilter>();
                rows.Add($"M/{Signature(m.transform)}/{filter.sharedMesh.name}/{filter.sharedMesh.vertexCount}");
                meshes++;
            }
            foreach (var light in root.GetComponentsInChildren<Light>().Where(l => l.enabled))
            {
                rows.Add($"L/{Signature(light.transform)}/{light.type}");
                lights++;
            }
        }
        Require(colliders >= 115 && meshes >= 150 && lights == (Annex is 2 or 5 ? 4 : 2), "complete passage furniture and lighting");
        if (Annex is 2 or 5)
            Require(room.GetComponentsInChildren<Transform>(true).All(t => t.name is not ("RatLab · table_small" or
                "RatLab · Tv (1)" or "RatLab · PlayTapeInteractable" or "RatLab · PlugWithCord (1)" or "RatLab · Outlet (2)")),
                "office stays independent of TV layout");
        rows.Sort(StringComparer.Ordinal);
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", rows)));
        return $"{meshes}/{colliders}/{lights}/" + BitConverter.ToString(bytes).Replace("-", "");
    }
}
