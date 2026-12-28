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
    private static bool Combo => _scenario is "combo" or "combo-missing";
    private static int ComboRounds => _missing ? 2 : 4;
    private static int ComboRoom => _round == ComboRounds ? 0 : _round == 1 ? 1 : 2;
    private static int ComboCode => Annex == 0 ? 0 : Annex + 3;
    private static int ComboPlan => _round switch { 2 => 68, 3 => 5, _ => 0 };
    private static Type AdvancedType(string type) => Chainloader.PluginInfos["ratlab.advanced"].Instance
        .GetType().Assembly.GetType("RatLab.Advanced." + type, true);
    private static object Advanced(string type, string name) => Read(AdvancedType(type), name);
    private static object Call(string type, string name, params object[] args) =>
        AccessTools.Method(AdvancedType(type), name).Invoke(null, args);
    private static int Placement => (int)Advanced("Restaurant", "Layout");
    private static int ComboSite(int index) => (int)Call("Seating", "Site", Placement, index);
    private static Vector3 ComboPoint(int index) => (Vector3)Call("Restaurant", "Place", ComboSite(index));

    private static void ConfigureCombo(bool enable)
    {
        if (_rooms != null)
            SetMap(Host ? enable ? 1 : 0 : 3, Host ? ComboRoom : 0, 0);
        var config = Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
        config.SaveOnConfigSet = false;
        void Flag(string section, string id, bool value)
        {
            if (!config.TryGetEntry<bool>(section, id, out var entry))
                throw new InvalidOperationException($"Missing option {section}/{id}");
            entry.Value = value;
        }
        Flag("Match", "Enabled", Host && enable);
        Flag("Match", "ExpandedGoals", false);
        foreach (string name in new[] { "ShuffleGoals", "ShuffleRitual", "ShuffleWalls", "ShuffleEquipment", "ShuffleSafe" })
            Flag("Match", name, true);
        foreach (var key in config.Keys.ToArray())
            if (key.Section is "Rats" or "Chef" && config.TryGetEntry<bool>(key, out var entry))
                entry.Value = key.Section == "Rats" ? key.Key == "Scout" : key.Key == "Listen";
        Log($"COMBO_CONFIG case={_scenario} advanced={Host && enable} mode={(Host ? enable ? 1 : 0 : 3)} request={ComboRoom}");
    }

    // 一局沿用进阶自然抽签。之后两局指定已有主表行，分别覆盖电视搬走且纸签移入、电视留在原地。
    // 保留原始法阵、角色、持有者和任务 RPC，不创建代用品。
    private static void ChooseComboRow(ref int __result)
    {
        if (!Combo || !Host || _missing || _round is not (2 or 3))
            return;
        if (__result <= 7 || (__result & 7) == 0)
            throw new InvalidOperationException("Advanced must perform its original draw.");
        int before = __result;
        __result = (ComboPlan << 3) | (before & 7);
        Log($"COMBO_ROW original={before} selected={__result} altar={before & 7}");
    }

    private static IEnumerable<Func<bool>> RunCombo()
    {
        if (Host)
            new Harmony("test.rooms17.offline").Patch(AccessTools.Method(AdvancedType("Restaurant"), "Draw"),
                postfix: new HarmonyMethod(AccessTools.Method(typeof(TrioProbe), nameof(ChooseComboRow))));
        _round = 1;
        foreach (var wait in ConnectPair())
            yield return wait;
        uint previousEpoch = 0;
        for (; _round <= ComboRounds; _round++)
        {
            bool enable = _round < ComboRounds;
            _draws = 0;
            yield return Until("combo lobby", Lobby, 70);
            ConfigureCombo(enable);
            var theme = _round == 2 && enable ? LevelTheme.Holidays : LevelTheme.Regular;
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
            if (Host && enable)
            {
                var api = Chainloader.PluginInfos["ratlab.api"].Instance.GetType();
                yield return Until("lobby Advanced reports", () => (bool)AccessTools.Method(api, "AllHave")
                    .Invoke(null, new object[] { "ratlab.advanced", ProbeBuild.Version }), 15);
            }
            yield return Delay(.6f);
            Require(!Active && ActualRoom == 0 && AdvancedEpoch == 0 && Placement == 0 &&
                Net.NetworkConfig.NetworkTransport is LoopbackTransport && Net.IsHost == Host, "clean combo lobby");
            yield return Gate("lobby");
            if (Host)
            {
                Game.StartGameServerRpc();
                var sync = Rooms("RoomsPlugin", "_sync");
                Require(enable ? sync != null && (bool)Read(sync, "Offered") &&
                    (byte)Read(sync, "_shortcut") == ComboRoom + 3 : sync == null, "expected combo proposal or no map");
                Log($"COMBO_OFFER code={(enable ? ComboRoom + 3 : 0)}");
            }
            yield return WaitForPlay(Annex != 0);
            if (enable)
                yield return Until("combo advanced frame", () => AdvancedEpoch != 0 && AdvancedEpoch != previousEpoch &&
                    Placement > 7 && (bool)Advanced("LocalView", "InMatch"), 16);
            yield return Delay(1.1f);
            Require(Game.CurrentLevel.Id == LevelId.Restaurant && !Game.InTestModeVar.Value &&
                Game.GameModeVar.Value == GameMode.Versus && Rat.IsOwner != IsChef && Chef.IsOwner == IsChef &&
                Game.LevelThemeVar.Value == theme && (AdvancedEpoch != 0) == enable, "combo native versus and ownership");
            _bell = Object.FindObjectsByType<BellInteractable>(FindObjectsSortMode.None).Single();
            previousEpoch = AdvancedEpoch;
            string world = CheckComboWorld(enable);
            Log("COMBO_WORLD " + world);
            yield return Gate("world", world);
            Require(PeerData("world") == world, "same geometry, task order, altar, bell, player IDs and epoch");
            if (enable)
                foreach (var wait in CheckComboActors())
                    yield return wait;
            if (Annex != 0)
            {
                foreach (var wait in WalkCombo())
                    yield return wait;
                if (_round == 2)
                    foreach (var wait in RingCombo())
                        yield return wait;
            }
            yield return Gate("done");
            if (Host)
                Game.ReturnToLobbyServerRpc();
            yield return Until("native combo lobby cleanup", () => Lobby() && AdvancedEpoch == 0 && Placement == 0 &&
                !Active && ActualRoom == 0 && Game.GoalCountVar.Value == 4, 70);
            Require(!GameObject.Find("RatLab · Annex") && !GameObject.Find("RatLab · Native doorways") &&
                (_rooms == null || (Rooms("RoomsPlugin", "_sync") == null && Rooms("RoomStations", "Bell") == null &&
                    Rooms("NativeAnnex", "_supply") == null && Rooms("NativeAnnex", "_root") == null &&
                    Rooms("RoomsGeometry", "Root") == null && Rooms("NativeRemix", "Root") == null)),
                "combo cleanup releases roots, item anchor, sync, bell, and session");
            Log("COMBO_RETURN active=False room=0 epoch=0 placement=0 goals=4");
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
        Require((int)Read(frame, "Layout") == Placement && (ulong)Read(frame, "Actor") ==
            (IsChef ? Chef.NetworkObjectId : Rat.NetworkObjectId) && (IsChef ? job == "Chef" && style == "Listen" : job == "Scout"),
            "local Advanced frame contains the assigned job, body, style and layout");
        Log("COMBO_ACTOR " + local);
        yield return Gate("actor", local);
        string remote = PeerData("actor");
        if (Host)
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
        Require((bool)room == open && (bool)trim == open && Active == open && ActualRoom == ComboCode &&
            (_rooms == null || Rooms("RoomStations", "Bell") == null && Rooms("RoomStations", "Sink") == null),
            "no map ownership of the native stations");
        Require(!open || ((bool)Rooms("BranchRound", "Passage") && (bool)Rooms("RoomsPlugin", "Released") &&
            (int)Rooms("NativeAnnex", "Spot") == -1 && (bool)Read(Rooms("RoomsPlugin", "_sync"), "Released")),
            "map released only after passage built");
        CheckGate(new Vector3(-9, 0, -7), Vector3.back, "wall_ventilation_hole (2)");
        CheckGate(new Vector3(-6, 0, -16), Vector3.right, "wall_ventilation_hole (3)");
        var supply = Object.FindObjectsByType<ItemSpawn>(FindObjectsSortMode.None)
            .Single(s => !s.transform.parent && s.name == "ItemSpawn (15)");
        Require(supply.MySpawnType == ItemSpawnType.Any && Vector3.Distance(supply.transform.position,
            open ? new Vector3(-.65f, .30f, -18.95f) : new Vector3(-5.34f, 1.074f, -15.34f)) < .004f, "native supply slot follows passage lifetime");
        int bell = enabled ? ComboSite(1) : 0;
        var expected = enabled ? ComboPoint(1) : NativeBell;
        var altar = Object.FindAnyObjectByType<Pentagram>();
        Require(_bell && _bell.IsSpawned && Vector3.Distance(_bell.transform.position, expected) < .012f &&
            Vector3.Distance(_bell.AlertTransform.position, expected) < .5f && _bell.RingTimesVar.Value == 0 &&
            Game.ChosenGoals.Count == 5 && Game.GoalCountVar.Value == 4 && Game.RestaurantRatingVar.Value == 4 &&
            Points() == 0 && (enabled || Placement == 0), "unmodified four-star five-card goal pool and expected native bell");
        int tv = enabled ? ComboSite(9) : 0, phone = enabled ? ComboSite(2) : 0;
        if (enabled)
        {
            Require(ComboSite(0) > 0 && Vector3.Distance(altar.transform.position, ComboPoint(0)) < .01f &&
                (bool)Call("Seating", "Valid", Placement) && Placement >> 3 is >= 1 and <= 384 &&
                Vector3.Distance(Object.FindAnyObjectByType<PlayTapeInteractable>().transform.position, ComboPoint(9)) < .012f,
                "Advanced native TV and ritual objects are at declared layout positions");
            if (!_missing && _round is 2 or 3)
                Require((Placement >> 3) == ComboPlan && tv == (_round == 2 ? 26 : 25) && (_round != 2 || phone == 9),
                    "opposite TV arrangements and moved office phone clue");
        }
        if (open)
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
        string cards = string.Join(",", Enumerable.Range(0, Game.ChosenGoals.Count).Select(i => Game.ChosenGoals[i]));
        string hash = open ? GeometryIdentity(room, trim) : "none";
        return $"mode={ActualRoom} era={AdvancedEpoch} layout={Placement} theme={(int)Game.LevelThemeVar.Value} " +
            $"roles={Chef.OwnerClientId}/{Chef.NetworkObjectId},{Rat.OwnerClientId}/{Rat.NetworkObjectId} cards={cards} " +
            $"bell={bell}/{_bell.NetworkObjectId}/{Position(_bell.transform.position)} altar={(enabled ? ComboSite(0) : 0)}/{Position(altar.transform.position)} " +
            $"tv={tv} phone={phone} any={Position(supply.transform.position)} geo={hash}";
    }

    private static bool IsPassagePoint(Vector3 p) => p.x is > -14 and < -6 && p.z is < -7 and > -17;

    private static string GeometryIdentity(GameObject room, GameObject trim)
    {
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
        Require(colliders >= 115 && meshes >= 150 && lights == (Annex == 1 ? 2 : 4), "complete passage furniture and lighting");
        if (Annex == 2)
            Require(room.GetComponentsInChildren<Transform>(true).All(t => t.name is not ("RatLab · table_small" or
                "RatLab · Tv (1)" or "RatLab · PlayTapeInteractable" or "RatLab · PlugWithCord (1)" or "RatLab · Outlet (2)")),
                "office stays independent of TV layout");
        rows.Sort(StringComparer.Ordinal);
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", rows)));
        return $"{meshes}/{colliders}/{lights}/" + BitConverter.ToString(bytes).Replace("-", "");
    }
}
