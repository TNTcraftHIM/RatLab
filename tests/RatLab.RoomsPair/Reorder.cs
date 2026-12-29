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
    private static bool ReorderTasks => _scenario == "reorder-tasks";
    private static bool ReorderCase => ReorderTasks || _scenario is "reorder" or "reorder-all";
    private static int ReorderRoom => _round == ComboRounds ? 0 : ReorderTasks ? 6 + _round :
        _round == 1 || _scenario == "reorder" ? 7 : _round == 2 ? 9 : 8;
    private static bool BackMoved => ActualRoom is 17 or 19 or 20;
    private static bool FrontMoved => ActualRoom is 18 or 19 or 20;
    // Preserve natural map, task and placement draws throughout ReorderTasks.
    private static GameGoal? ReorderGoal => ReorderTasks ? null :
        _round switch { 1 => GameGoal.HackComputer, 2 => null, _ => GameGoal.RingBell };
    private static readonly Vector3 WestHinge = new(-5.983f, 1.45f, -4.6f);
    private static T Only<T>() where T : Component => Object.FindObjectsByType<T>(FindObjectsSortMode.None).Single();

    private static void ConfigureReorder()
    {
        CheckReorderReset();
        var supports = AccessTools.Method(_rooms.GetType("RatLab.Rooms.NativeReorder", true), "Supports");
        Require(Enumerable.Range(1, 8).All(i => (bool)supports.Invoke(null, new object[] { i }) == (i <= 4)),
            "only layouts 1 to 4 are available in the multiplayer plugin");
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
            !GameObject.Find("RatLab · West pipe") && !GameObject.Find(DividerName),
            "reorder state and extra geometry released in lobby");
    }

    private static string CheckReorderWorld()
    {
        int code = ReorderRoom == 11 ? ActualRoom : ComboCode;
        int layout = code == 0 ? 0 : code - 16;
        var sync = Rooms("RoomsPlugin", "_sync");
        Require((ReorderRoom == 0 ? code == 0 : code is >= 17 and <= 20) &&
            Active == (layout != 0) && ActualRoom == code && (int)Rooms("NativeReorder", "Layout") == layout &&
            (bool)Rooms("NativeReorder", "Active") == Active && !(bool)Rooms("BranchRound", "Passage") &&
            !(bool)Rooms("BranchRound", "OwnsStations") && !GameObject.Find(DividerName) &&
            (bool)GameObject.Find("RatLab · West pipe") == BackMoved && Rooms("RoomStations", "Bell") == null &&
            Rooms("RoomStations", "Sink") == null && Rooms("RoomsGeometry", "Root") == null && Rooms("NativeAnnex", "_root") == null,
            "selected restaurant layout with no challenge stations or annex");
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
            Driver.IsOwner && Free && (TasksOn ? AdvancedEpoch != 0 && Placement > 7 : AdvancedEpoch == 0 && Placement == 0) &&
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
        var longTable = roots.Single(o => o.name == "BigTable").transform;
        var table = roots.Single(o => o.name == "ReadyTable (6)").transform;
        void At(Transform t, Vector3 target)
        {
            if (Vector3.Distance(t.position, target) > .025f)
                throw new InvalidOperationException($"{t.name} at {t.position:F3}, expected {target:F3}.");
        }
        At(longTable, layout == 4 ? new(10.411f, .629f, .714f) :
            FrontMoved ? new(14.811f, .629f, -7.866f) : new(13.264f, .629f, -5.970f));
        At(table, layout == 4 ? new(12.60f, 1.13f, -6.205f) :
            FrontMoved ? new(10.52f, 1.13f, 5.625f) : new(7.805f, 1.13f, 7.4f));
        // Online Room 8 is still layout 2. The practice-only condiment table move never applies here.
        At(roots.Single(o => o.name == "ReadyTable_2p (2)").transform, new(4.45f, 1.051f, 4.137f));
        At(pc.transform, BackMoved ? new(-5.215f, 1.104f, -20.85f) : new(-6.785f, 1.104f, .85f));
        if (!TasksOn)
        {
            At(box.transform, BackMoved ? new(-7.051f, 1.747f, -5.901f) : new(-4.949f, 1.747f, -14.099f));
            At(tape.transform, BackMoved ? new(.651f, .611f, -21.906f) : new(-12.651f, .611f, 1.906f));
            At(_bell.transform, NativeBell);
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
        Log($"REORDER_CONTROL actor={(IsChef ? "chef" : "mouse")} owner={Net.LocalClientId} bot=False built={built}");
        return $"code={ActualRoom} layout={layout} theme={(int)Game.LevelThemeVar.Value} seed={seed} " +
            $"goals=4 stars=4 points=0 draw={ReorderGoal?.ToString() ?? "natural"} cards={NativeDeck()} " +
            $"owners={Chef.OwnerClientId},{Rat.OwnerClientId} ids={string.Join(",", objects.Select(o => o.NetworkObjectId))} " +
            $"cage={Position(Game.RatCage.transform.position)} pc={Position(pc.transform.position)} box={Position(box.transform.position)} " +
            $"tape={Position(tape.transform.position)} bell={Position(_bell.transform.position)} sink={Position(sink.transform.position)} " +
            $"tables={Position(longTable.position)}/{Position(table.position)}" +
            (TasksOn ? ReorderTaskPositions(roots) : "");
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
        Require(!RolesOn && (Placement >> 3) is >= 1 and <= 384 && (Placement & 7) is >= 1 and <= 6 &&
            !(storage && (Placement & 7) == 3) && (!FrontMoved || ComboSite(12) != 38),
            "task draw avoids the storage cage and the moved long table");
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
        if (BackMoved && !ReorderTasks)
            foreach (var step in WalkReorder())
                yield return step;
        Require(LocalControl() && Points() == 0 && Game.RestaurantRatingVar.Value == 4 && NativeDeck() == original,
            ReorderTasks ? "task placement leaves native goals and score intact" : "movement leaves native goals and score intact");
        if (!ReorderGoal.HasValue)
        {
            Log("REORDER_NATURAL points=0 stars=4");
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
