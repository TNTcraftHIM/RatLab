using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.LocalTrio;

[BepInDependency("ratlab.maploader")]
[BepInDependency("ratlab.rooms")]
public sealed partial class TrioProbe
{
    private static string Scenario => "Rooms";
    private static bool ValidPermit(string mode) => mode == "room-cage";
    private static string Progress => $"map={Active} wire={_wireCount} seed={_wireSeed}";
    private static string Outcome => $"seed={_wireSeed} wire={_wireCount}";
    private static bool ReadyForRound => !Fresh;
    private static bool RoundDetached => !Active && !_badPacket && Rooms("RoomsPlugin", "_sync") == null;
    internal static bool Pressed(bool use) => use && !_stopped && _press == Time.frameCount;

    private static void TickScenario()
    {
        if (_inputFailure != null)
            throw new InvalidOperationException(_inputFailure);
    }

    private static IEnumerable<Func<bool>> ReleaseRound()
    {
        yield return Until("clean lobby", CleanLobby, 15);
        Require("lobby releases map and restores stars", CleanLobby());
        ConfigureRooms(false);
        Log("cleanup sync=False root=False anchors=False active=False mask=False stars=4");
    }

    private static int _wireSeed = -1, _wireCount;
    private static Assembly _rooms;
    private static readonly HashSet<(ulong Sender, int Kind)> Seen = new();
    private static string _inputFailure;
    private static TrapRatInteractable Cage => Game.RatCage;
    private static CageDoorInteractable Door => Cage.CageDoorInteractable;
    private static readonly Vector3 Center = new(45, 1, 56);
    private static object Rooms(string type, string member) => Read(_rooms.GetType("RatLab.Rooms." + type, true), member);
    private static bool Active => _rooms != null && (bool)Rooms("BranchRound", "Enabled");
    private static bool CleanLobby() => AtLobby() && !Active && Game.GoalCountVar.Value == 4 &&
        Rooms("RoomsPlugin", "_sync") == null && Rooms("BranchRound", "Remix") == null &&
        Rooms("RemixStage", "Anchors") == null && Rooms("NativeRemix", "Root") == null &&
        !GameObject.Find("RatLab · Remix") && !GameObject.Find("RatLab · Remix spawns") && !Canvas.ShowLoadingScreen;
    private static Vector3 Body(PlayerController player) => player.CharacterController.transform.position;
    private static Vector3 Flat(Vector3 value) => new(value.x, 0, value.z);
    private static float Gap(Vector3 a, Vector3 b) => Flat(a - b).magnitude;
    private static string Mm(Vector3 value) => $"{Mathf.RoundToInt(value.x * 1000)},{Mathf.RoundToInt(value.y * 1000)},{Mathf.RoundToInt(value.z * 1000)}";
    private static bool Owns(PlayerController player) => player && player.IsSpawned &&
        player.IsOwner == (player.OwnerClientId == Net.LocalClientId) && player.IsControlled == player.IsOwner &&
        player.OwnerClientId == player.ControllingClientIdVar.Value &&
        Game.GetControlledPlayerControllerForClient(player.OwnerClientId) == player;

    private static void InstallScenario(Harmony harmony, string[] args)
    {
        _rooms = Chainloader.PluginInfos["ratlab.rooms"].Instance.GetType().Assembly;
        var sync = _rooms.GetType("RatLab.Rooms.RoomSync", true);
        harmony.Patch(AccessTools.Method(sync, "Receive"), prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ReceiveRoom)));
    }

    private static void VerifyProtocol()
    {
        string channel = (string)Rooms("RoomSync", "Channel");
        Require("six-byte remix message", channel == "ratlab.rooms.7." + ProbeBuild.Version &&
            Convert.ToInt32(Rooms("RoomSync", "Size")) == 6);
        VerifyManualRooms();
        // The remix must not start an Advanced session. Check its assembly contract without sending frames.
        string advancedChannel = (string)Read(_session, "Channel");
        Require($"Advanced channel {advancedChannel} idle", advancedChannel == MatchChannel && !Fresh && Epoch == 0);
        Log(Packet.Layout());
        var advanced = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        Require("cage timing is inactive without roles",
            advanced.TryGetEntry<bool>("Match", "CageCheck", out var timing) && (bool)timing.DefaultValue && timing.Value &&
            !(bool)Read(Read(Chainloader.PluginInfos["ratlab.advanced"].Instance, "_settings"), "CageCheck") &&
            Convert.ToUInt16(Read(_session, "Features")) == 0);
        // A role with its own class has its own section.
        bool Switch(string section, string key, out BepInEx.Configuration.ConfigEntry<bool> entry) =>
            advanced.TryGetEntry(section, key, out entry) || advanced.TryGetEntry(key.ToLowerInvariant(), "Enabled", out entry);
        // Guests have their own cloak preset. Check the declared defaults on all three peers and the fresh host values.
        bool Standard(string section, string key) => Switch(section, key, out var entry) &&
            (bool)entry.DefaultValue && (!Host || entry.Value);
        string[] rats = { "Trickster", "Fighter", "Puppeteer", "Scout", "Glider", "Wildcard", "Wisp", "Medium", "Shaman", "Magician", "Tarot" };
        string[] chefs = { "Listen", "Scarecrow", "Cloak", "Shepherd", "Hunter", "Gunslinger", "Exile", "Gambler" };
        static bool Pool(string name, string[] defaults)
        {
            var entries = ((System.Collections.IEnumerable)Read(Advanced("JobDraw"), name)).Cast<object>()
                .Select(item => item.ToString()).ToArray();
            return entries.Length == defaults.Length && new HashSet<string>(entries).SetEquals(defaults);
        }
        Require("eleven rat roles and eight chef styles available", Pool("Roles", rats) && Pool("Styles", chefs));
        Require("eleven rat roles enabled by default", rats.Length == 11 && rats.All(key => Standard("Rats", key)));
        Require("eight chef styles enabled by default", chefs.Length == 8 && chefs.All(key => Standard("Chef", key)));
        Require("Wisp enabled by default", Switch("Rats", "Wisp", out var wisp) &&
            (bool)wisp.DefaultValue && wisp.Value);
        Require("Tarot and Gambler enabled by default", Switch("Rats", "Tarot", out var tarot) &&
            (bool)tarot.DefaultValue && tarot.Value && Switch("Chef", "Gambler", out var gambler) &&
            (bool)gambler.DefaultValue && gambler.Value);
        Log($"roomChannel={channel} bytes=6");
    }

    // Exercise the shipped route table without changing the live selection or consuming a random draw.
    private static void VerifyManualRooms()
    {
        var route = _rooms.GetType("RatLab.Rooms.ShortcutRoute", true);
        var choose = AccessTools.Method(route, "Choose");
        var layout = AccessTools.Method(route, "ReorderLayout");
        var decode = AccessTools.Method(route, "Room");
        var normalize = AccessTools.Method(route, "NormalizeRoom");
        var index = AccessTools.Method(route, "ManualIndex");
        var supports = AccessTools.Method(route, "Supports");
        var selected = AccessTools.Method(route, "Selected");
        int Choose(int room, Func<int, int, int> pick, byte previous = 0) =>
            (byte)choose.Invoke(null, new object[] { room, false, pick, previous });
        bool Accepts(int expansion, int code, int screen = 0) =>
            (bool)selected.Invoke(null, new object[] { expansion, screen, code, 0 });
        bool Manual(int room, int code, int plan) =>
            Choose(room, (_, _) => throw new InvalidOperationException("Unexpected random draw.")) == code &&
            (int)decode.Invoke(null, new object[] { code }) == room && (int)layout.Invoke(null, new object[] { code }) == plan &&
            Enumerable.Range(17, 16).All(other => Accepts(room + 1, other) == (other == code)) &&
            !Accepts(room + 1, code, 1) && !Accepts(1, code);
        int[] rooms = { 17, 7, 18, 20, 21, 23 };
        Require("all 6 manual maps keep their selection order",
            ((Array)Rooms("ShortcutRoute", "ManualMaps")).Length == rooms.Length &&
            rooms.Select((number, i) => (int)index.Invoke(null, new object[] { number }) == i).All(ok => ok));
        Require("fixed maps 17 18 20 21 23 use codes 26 27 29 30 32 and layouts 15 17 22 23 24",
            Manual(17, 26, 15) && Manual(18, 27, 17) && Manual(20, 29, 22) &&
            Manual(21, 30, 23) && Manual(23, 32, 24));
        Require("all manual layouts support 2 to 16 players",
            Enumerable.Range(17, 16).All(code => Enumerable.Range(1, 17).All(players =>
                (bool)supports.Invoke(null, new object[] { code, players }) == (code != 28 && players is >= 2 and <= 16))));

        // Exercise every draw index without advancing the game's random stream.
        bool Draws(int room, int[] pool, byte previous = 0) => pool.Select((expected, i) =>
        {
            int calls = 0;
            bool bounds = true;
            int code = Choose(room, (min, max) =>
            {
                calls++;
                bounds &= min == 0 && max == pool.Length;
                return i;
            }, previous);
            return calls == 1 && bounds && code == expected;
        }).All(ok => ok);
        (int Room, int Code, int Layout)[] variants =
        {
            (7, 17, 1), (8, 18, 2), (9, 19, 3), (10, 20, 4),
            (12, 21, 8), (13, 22, 9), (14, 23, 11), (15, 24, 12),
            (16, 25, 13), (22, 31, 16)
        };
        int[] furniture = variants.Select(v => v.Code).ToArray();
        Require("furniture codes 17 to 25 and 31 keep layouts 1 2 3 4 8 9 11 12 13 16 under room 7",
            variants.All(v =>
                (int)decode.Invoke(null, new object[] { v.Code }) == v.Room &&
                (int)normalize.Invoke(null, new object[] { v.Room }) == 7 &&
                (int)layout.Invoke(null, new object[] { v.Code }) == v.Layout &&
                (v.Room == 7 || !Accepts(v.Room + 1, v.Code)) &&
                !Accepts(8, v.Code, 1) && !Accepts(1, v.Code)) &&
            Enumerable.Range(0, 256).All(code => Accepts(8, code) == furniture.Contains(code)));
        Require("room 7 draws all ten layouts and skips the previous furniture code",
            Draws(7, furniture) && furniture.All(last =>
                Draws(7, furniture.Where(code => code != last).ToArray(), (byte)last)));
        // A previous furniture code excludes all of room 7 from the first draw.
        int[] overhauls = { 26, 17, 27, 29, 30, 32 };
        bool Overhauls(int last)
        {
            int skip = furniture.Contains(last) ? 17 : last;
            var maps = overhauls.Where(code => code != skip).ToArray();
            for (int i = 0; i < maps.Length; i++)
            {
                var variantsHere = maps[i] == 17 ? furniture : new[] { maps[i] };
                for (int j = 0; j < variantsHere.Length; j++)
                {
                    int calls = 0;
                    int Pick(int min, int max)
                    {
                        calls++;
                        int expected = calls == 1 ? maps.Length : furniture.Length;
                        if (min != 0 || max != expected || calls > 2)
                            throw new InvalidOperationException("Unexpected overhaul draw range.");
                        return calls == 1 ? i : j;
                    }
                    if (Choose(11, Pick, (byte)last) != variantsHere[j] || calls != (maps[i] == 17 ? 2 : 1))
                        return false;
                }
            }
            return true;
        }
        Require("random rooms stay in 1 to 5 and random overhaul draws six maps without repeating",
            Enumerable.Range(1, 5).All(i => Choose(0, (min, max) => min == 1 && max == 6 ? i : -1) == i + 3) &&
            Overhauls(0) && overhauls.Union(furniture).All(Overhauls) &&
            Enumerable.Range(0, 256).All(code => Accepts(12, code) == (code is >= 17 and <= 27 or >= 29 and <= 32)));
    }

    private static IEnumerable<Func<bool>> StartRound()
    {
        ConfigureRooms(Host);
        if (Host)
        {
            Game.GameModeVar.Value = GameMode.Versus;
            Game.InTestModeVar.Value = false;
            Game.GameRulesVar.Value = GameRules.Custom;
            Game.GoalDifficultyVar.Value = GoalDifficulty.Easy;
            Game.GoalCountVar.Value = 4;
            Game.LevelThemeVar.Value = LevelTheme.Regular;
            Game.ChefClientIdVar.Value = Net.LocalClientId;
        }
        yield return Until("lobby rules", () => Game.GoalCountVar.Value == 4 &&
            Game.LevelThemeVar.Value == LevelTheme.Regular && Game.GameModeVar.Value == GameMode.Versus &&
            Game.ChefClientIdVar.Value == 0 && !Game.InTestModeVar.Value);
        yield return Delay(.6f);
        yield return Gate("lobby");
        if (Host)
        {
            Game.StartGameServerRpc();
            var sync = Rooms("RoomsPlugin", "_sync");
            Require("offered original-room remix", sync != null && (bool)Read(sync, "Offered") &&
                Convert.ToInt32(Read(sync, "_shortcut")) == 3);
        }
    }

    private static void ConfigureRooms(bool enable)
    {
        var settings = Chainloader.PluginInfos["ratlab.rooms"].Instance.Config;
        var advanced = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        if (!advanced.TryGetEntry<bool>("Match", "Enabled", out var addOn) || !(bool)addOn.DefaultValue || addOn.Value ||
            !advanced.TryGetEntry<bool>("Match", "Tasks", out var tasks) || !(bool)tasks.DefaultValue || tasks.Value)
            throw new InvalidOperationException("Rooms must explicitly disable both default gameplay switches");
        settings.SaveOnConfigSet = false;
        void Set(string name, int value)
        {
            if (!settings.TryGetEntry<int>("Match", name, out var slider))
                throw new InvalidOperationException("Missing setting " + name);
            slider.Value = value;
            if (slider.Value != value)
                throw new InvalidOperationException("Rejected setting " + name);
        }
        Set("Mode", enable ? 3 : 0);
        Set("Room", 0);
        Set("Drawing", 0);
        Set("Layout", enable ? 4 : 0);
        Log($"config mode={(enable ? 3 : 0)} layout={(enable ? 4 : 0)} advanced=False");
    }

    // The production reader receives the original buffer. Only a copy is inspected.
    private static void ReceiveRoom(ulong sender, FastBufferReader reader)
    {
        int p = reader.Position, size = reader.Length - p;
        if (size != 6)
        {
            _badPacket = true;
            Log($"bad packet bytes={size}");
            return;
        }
        var bytes = reader.ToArray();
        int kind = bytes[p], shortcut = bytes[p + 1], seed = BitConverter.ToInt32(bytes, p + 2);
        if (_wireCount == 0)
            _wireSeed = seed;
        bool order = Host ? sender != 0 && (kind == 2 || (kind == 4 && Seen.Contains((sender, 2)))) :
            sender == 0 && (kind == 1 || (kind == 3 && Seen.Contains((sender, 1))));
        bool valid = order && seed == _wireSeed && seed is >= 0 and < 999984 && shortcut == 3 && Seen.Add((sender, kind));
        _badPacket |= !valid;
        Log($"wire index={++_wireCount} sender={sender} kind={kind} mode={shortcut} bytes={size} seed={seed} valid={valid}");
    }

    private static string Identity()
    {
        object sync = Rooms("RoomsPlugin", "_sync"), plan = Rooms("BranchRound", "Remix");
        Require("all clients built before release", Active && (bool)Rooms("BranchRound", "Live") && sync != null &&
            plan != null && (bool)Read(sync, "Released") && !_badPacket && _wireCount == (Host ? 4 : 2) &&
            (int)Read(sync, "BuiltCount") == (Host ? 3 : 1) && !Busy && Epoch == 0 &&
            (!Host || Game.NetworkManagerReal.ConnectedClientsIds.Count == 3 &&
             new[] { _actor, _shell }.All(r => Seen.Contains((r.OwnerClientId, 2)) && Seen.Contains((r.OwnerClientId, 4)))));
        int seed = (int)Read(sync, "Seed"), spot = (int)Read(plan, "Spot");
        Require("layout D matches the server seed", seed == _wireSeed && seed == (int)Read(plan, "Seed") &&
            seed % 6 == 3 && seed / 6 % 2 == spot && seed / 12 % 2 + 1 == (int)Game.LevelThemeVar.Value &&
            (int)Read(plan, "Layout") == 3 && Game.LevelThemeVar.Value == LevelTheme.Regular &&
            (int)Rooms("NativeRemix", "Layout") == 3 && spot == (int)Rooms("NativeRemix", "Spot") &&
            (int)Rooms("NativeRemix", "DoorCount") == 4 && (int)Rooms("NativeRemix", "PassageCount") == 4);
        var root = (GameObject)Rooms("NativeRemix", "Root");
        var bell = Object.FindObjectsByType<BellInteractable>(FindObjectsSortMode.None).Single();
        var alarm = Object.FindObjectsByType<NewAlarmInteractable>(FindObjectsSortMode.None).Single();
        var goals = Enumerable.Range(0, Game.ChosenGoals.Count).Select(i => (GameGoal)Game.ChosenGoals[i]).ToArray();
        var door = Door.GetComponent<Collider>();
        Require("real room geometry, bell, alarm and closed east cage", root && root.activeInHierarchy &&
            root.GetComponentsInChildren<Collider>().Length > 0 && root.GetComponentsInChildren<MeshRenderer>().Length > 0 &&
            root.transform.Find("RatLab · Door 3") && !root.transform.Find("RatLab · Door 4") &&
            Cage.IsSpawned && Door.IsSpawned && !Door.IsOpenVar.Value && door &&
            Vector3.Distance(Cage.transform.position, Center) < .06f &&
            Vector3.Distance(door.bounds.center, Center + new Vector3(.847f, .408f, 0)) < .06f &&
            bell.IsSpawned && alarm.IsSpawned && Vector3.Distance(bell.transform.position, (Vector3)Rooms("NativeRemix", "BellPoint")) < .015f &&
            Vector3.Distance(alarm.transform.position, new Vector3(43.4f, 1.248f, 41.229f)) < .015f);
        Require("original cards and untouched two-star draw", goals.Length == 2 && goals.Contains(GameGoal.RingBell) &&
            goals.Contains(GameGoal.TriggerAlarm) && Game.GetCurrentGoals().SequenceEqual(goals) &&
            Canvas.GetScreen<GameScreen>().PlanParent.GetComponentsInChildren<PlanElement>(true).Select(p => p.MyGoal).SequenceEqual(goals) &&
            Game.GoalCountVar.Value == 2 && Game.RestaurantRatingVar.Value == 2);
        Require("three native bodies at remix spawns", Game.GameModeVar.Value == GameMode.Versus &&
            !Game.InTestModeVar.Value && _chef.IsOwner == Host && !_chef.IsBotVar.Value &&
            Owns(_chef) && Owns(_actor) && Owns(_shell) && _chef.OwnerClientId == 0 &&
            Gap(Body(_chef), new Vector3(51, 1, 52.35f)) < .5f &&
            new[] { _actor, _shell }.All(r => Gap(Body(r), new Vector3(43, 1, 49.65f)) < .65f));
        Log($"live seed={seed} layout=3 slot={spot} theme={Game.LevelThemeVar.Value} built={Read(sync, "BuiltCount")} mask=False count={_wireCount}");
        return $"{seed}/{spot}|{_chef.NetworkObjectId}/0|{_actor.NetworkObjectId}/{_actor.OwnerClientId}|{_shell.NetworkObjectId}/{_shell.OwnerClientId}|" +
            $"{Cage.NetworkObjectId}/{Mm(Cage.transform.position)}|{bell.NetworkObjectId}/{Mm(bell.transform.position)}|" +
            $"{alarm.NetworkObjectId}/{Mm(alarm.transform.position)}|{string.Join(",", goals)}|{_modules}";
    }

    private static IEnumerable<Func<bool>> Exercise()
    {
        _chef = Game.ChefControllers.Single();
        var rats = Game.RatControllers.OrderBy(p => p.OwnerClientId).ToArray();
        _actor = rats[0];
        _shell = rats[1];
        var identity = Identity();
        var me = Game.GetControlledPlayerController();
        string seat = Host ? "chef" : me == _actor ? "prisoner" : "helper";
        Log($"identity local={Net.LocalClientId} seat={seat} actor={me.NetworkObjectId} value={identity}");
        yield return Gate("world", identity);
        Require("identical seed, bodies, stations, cards and modules", Roles.All(role => Data(role, "world") == identity));
        Voice("initial");
        foreach (var wait in CaptureAndFree())
            yield return wait;
        Voice("final");
        Require("no role, map or task change", InRound() && Active && !_badPacket && Epoch == 0 &&
            Owns(_chef) && Owns(_actor) && Owns(_shell) && !Door.IsOpenVar.Value && NoGoal &&
            !SharedGameSettings.Current.UnlockedHats.Any());
    }
}
