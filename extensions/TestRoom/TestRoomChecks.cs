using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using RatLab.Rooms;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

// 只由显式自检启动。选项和重来均从菜单进入，不直接切换课程或写任务进度。
internal static class TestRoomChecks
{
    private const string Night = "rooms.furniture-layout";

    internal static void Require(bool ok, string step)
    {
        if (!ok)
            throw new InvalidOperationException(step);
        Debug.Log("TEST ROOM PASS " + step);
    }

    private static bool LocalOnlyRoom()
    {
        var net = GameManager.instance.NetworkManagerReal;
        return Isolation.LocalProfile && net.IsHost && net.ConnectedClientsIds.Count == 1 &&
            net.NetworkConfig.NetworkTransport is LocalOnly;
    }

    private static Dictionary<string, (int Group, int Index)> Catalog()
    {
        var entries = new Dictionary<string, (int, int)>();
        for (int group = 0; group < TestCatalog.GroupCount; group++)
        {
            Require(TestCatalog.Count(group) > 0 && !string.IsNullOrWhiteSpace(TestCatalog.GroupTitle(group)),
                $"category {group} has playable options");
            for (int i = 0; i < TestCatalog.Count(group); i++)
            {
                string id = TestCatalog.Id(group, i);
                if (string.IsNullOrWhiteSpace(TestCatalog.Title(group, i)) || string.IsNullOrWhiteSpace(TestCatalog.Hint(group, i)))
                    throw new InvalidOperationException($"Missing title or hint for {id}");
                entries.Add(id, (group, i));
            }
        }
        foreach (var map in ShortcutRoute.ManualMaps)
        {
            var (group, index) = TestCatalog.Map(map.Room);
            Require(TestCatalog.Title(group, index) == AnnexNames.Words[map.Title], $"map {map.Room} title");
        }
        var draw = TestCatalog.Map(ShortcutRoute.FirstReorder);
        Require(entries[Night] == draw && TestCatalog.Count(draw.Group) == ShortcutRoute.ManualMaps.Length + 8 &&
            entries["reorder-back"] != draw, "the furniture draw and eight individual layouts are separate");
        Require(entries["laser"] == (1, 0) && !entries.ContainsKey("duel"), "chef menu starts with the restaurant laser");
        return entries;
    }

    private static bool Staged(string id) => id switch
    {
        "sprint" => Exercises.Mice[0].IsControlled && Exercises.CurrentJob == Job.Trickster && !NativeReorder.Active,
        "escape" => Exercises.Mice[0].IsControlled && Exercises.CurrentJob == Job.Fighter,
        "laser" => RoomChecks.TestLaserReady(),
        "hunter" => Exercises.Chef.IsControlled && Jobs.State(Exercises.Chef).Style == ChefStyle.Hunter,
        "computer" => Exercises.PracticeComputer && Exercises.PracticeComputer.IsSpawned &&
            Exercises.PracticeComputer.Puzzles.Count == GameDifficultySettings.Current.ComputerPuzzleCount,
        "pool.paper" => Exercises.Mice[0].IsControlled && PaperTask.Open && PaperTask.Status == 0 &&
            ServiceTask.Status(ServiceTask.Paper) == 0,
        "pool.flour" => FlourTask.Status == 0 && FlourTask.Last is null,
        "pool.napkins" => NapkinTask.Status == 0 && NapkinTask.Last is null,
        "reorder-storm" => NativeReorder.WithStormCycle && GameObject.Find(NativeStormCycle.RootName),
        Night => NativeReorder.Active && NativeReorder.Layout == ReorderLab.ActiveLayout,
        "reorder-back" => NativeReorder.Active && NativeReorder.Layout == ShortcutRoute.ReorderLayout(ShortcutRoute.Encode(ShortcutRoute.FirstReorder)),
        _ => false
    };

    private static bool VisibleButton(string path, string title)
    {
        var sheet = GameCanvas.instance.GetScreen<PauseScreen>().transform.Find("Test Room/Sheet");
        var button = sheet ? sheet.Find(path)?.GetComponent<CustomButton>() : null;
        var label = button ? button.transform.Find("Title")?.GetComponent<TextMeshProUGUI>() : null;
        return button && button.isActiveAndEnabled && button.ButtonEnabled && label && label.isActiveAndEnabled &&
            !label.isTextTruncated && !label.isTextOverflowing && label.text == title;
    }

    private static bool PaperPrompt(RatController rat, PaperDispenser rack) =>
        rat.CanControlCharacter() && LayoutDrills.Selected(rat, rack) &&
        GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Any(row => row && row.isActiveAndEnabled &&
            row.Enable && row.InteractText.isActiveAndEnabled && row.InteractText.text == rack.GetText(rat) &&
            row.ControlText.text == InputController.instance.GetActionDisplayString(rack.InteractionKey));

    private static IEnumerator Steps()
    {
        yield return null;
        var entries = Catalog();
        Require(LocalOnlyRoom() && Room.Silent && Chainloader.PluginInfos.Keys.Where(key =>
            key.StartsWith("ratlab.", StringComparison.OrdinalIgnoreCase)).SequenceEqual(new[] { "ratlab.testroom" }),
            "one isolated local Test Room plugin and no Steam session");
        var pause = GameCanvas.instance.GetScreen<PauseScreen>();
        var menu = pause.transform.Find("Test Room");
        Require(Room.Ready && PracticeHub.Open && Time.timeScale == 0 && menu && menu.gameObject.activeInHierarchy &&
            GameCanvas.instance.CurrentScreen == pause && TestHub.Group == 0 && TestHub.Index == 0 &&
            entries["sprint"] == (0, 0) && TestCatalog.IsCurrent(0, 0) && Staged("sprint"),
            "the new menu opens directly on the first rat");

        // 连续选同一项时按 R。换图沿用 PracticeMapChecks 的 45 秒上限。
        string previous = null;
        int lastDraw = 0;
        Component previousStation = null;
        Vector3 laserStart = default;
        foreach (string id in new[] { "escape", "laser", "laser", "hunter", "hunter", "computer", "pool.paper", "pool.paper",
            "pool.flour", "pool.flour", "pool.napkins", "pool.napkins",
            Night, Night, "reorder-storm", "reorder-storm", Night, "reorder-back", "sprint" })
        {
            int round = Round.Id;
            var (group, index) = entries[id];
            bool retry = previous == id;
            var oldStorm = GameObject.Find(NativeStormCycle.RootName);
            if (retry)
                PracticeHub.KeyDown(Key.R);
            else
            {
                if (!PracticeHub.Open)
                    PracticeHub.KeyDown(Key.H);
                yield return null;
                Require(PracticeHub.Open && Time.timeScale == 0 && Round.Id == round, $"menu before {id}");
                if (previous == Night)
                    Require(TestHub.Playing == entries[Night], "the menu keeps the furniture draw selected");
                string title = TestCatalog.Title(group, index);
                if (id == "reorder-storm")
                {
                    Require(VisibleButton("Map18", title), "third map shortcut");
                    PracticeHub.KeyDown(Key.Digit3);
                }
                else
                {
                    TestHub.ChooseGroup(group);
                    int count = TestCatalog.Count(group);
                    int moves = (index - TestHub.Index + count) % count;
                    for (int i = 0; i < moves; i++)
                        PracticeHub.KeyDown(Key.RightArrow);
                    yield return null;
                    Require(TestHub.Group == group && TestHub.Index == index && VisibleButton("Items/Item" + index, title),
                        $"visible selection {id}");
                    PracticeHub.KeyDown(Key.Enter);
                }
            }
            float end = Time.realtimeSinceStartup + 45f;
            while ((!Room.Ready || Round.Id == round) && Time.realtimeSinceStartup < end)
                yield return null;
            yield return null;
            Require(Room.Ready && Round.Id == round + 1 && LocalOnlyRoom() && !PracticeHub.Open &&
                !PracticeFocus.Blocked && Time.timeScale == 1 && GameCanvas.instance.CurrentScreen is GameScreen &&
                !oldStorm && !previousStation && TestCatalog.IsCurrent(group, index) && Staged(id),
                $"{(retry ? "retry" : "enter")} {id} round={round}->{Round.Id}");
            if (id == "laser" && !retry)
            {
                laserStart = Exercises.Chef.CharacterController.transform.position;
                foreach (var wait in RoomChecks.TestLaserChallenge())
                    yield return wait;
                Require(TestCatalog.IsCurrent(group, index), "laser stays selected during the duel");
            }
            if (id == "laser" && retry)
                Require(LayoutDrills.Flat(Exercises.Chef.CharacterController.transform.position - laserStart).magnitude < .1f,
                    "R returns the armed chef to the restaurant start");
            if (id is "pool.flour" or "pool.napkins")
            {
                // 从本局已揭晓的任务找实物。重来或换场时，上个场景的目标必须已销毁。
                var goal = id == "pool.flour" ? ServiceTask.Flour : ServiceTask.Napkins;
                var rat = Exercises.Mice[0];
                var station = ServiceTask.FindNearest(goal, rat.CharacterController.bounds.center);
                bool found = goal == ServiceTask.Flour
                    ? station is Collider sack && sack.enabled && sack.name.StartsWith("flour_sack", StringComparison.Ordinal)
                    : station is CandleInteractable candle && candle.IsOnVar.Value ||
                      station is PickUpInteractable lighter && lighter.ItemId == "lighter";
                string progress = $"0/{GameDifficultySettings.Current.ToiletClogAmount}";
                Require(rat.IsControlled && !rat.HeldObject && !ServiceTask.Experimental && ServiceTask.Revealed(goal) &&
                    ServiceTask.Status(goal) == 0 && TestTasks.Hint.Contains(progress) && found,
                    $"{id} fresh task {progress} and live target");
                previousStation = station;
            }
            if (id == Night)
            {
                int layout = NativeReorder.Layout;
                Require(TestCatalog.CurrentTitle == AnnexNames.Words[Night] && PracticeCatalog.Current is { } lesson &&
                    entries.TryGetValue(lesson.Id, out var fixedMap) && fixedMap != entries[Night] &&
                    (retry ? layout == lastDraw : layout != lastDraw), $"furniture layout {layout}, previous {lastDraw}, retry={retry}");
                lastDraw = layout;
            }
            if (id == "pool.paper" && !retry)
            {
                var rat = Exercises.Mice[0];
                var rack = GameObject.Find("paper dispenser").GetComponent<PaperDispenser>();
                end = Time.realtimeSinceStartup + 5f;
                while (!PaperPrompt(rat, rack) && Time.realtimeSinceStartup < end)
                    yield return null;
                Require(PaperPrompt(rat, rack) && ServiceTask.Status(ServiceTask.Paper) == 0, "paper prompt at the starting position");
                rack.CompleteInstantInteraction(rat);
                yield return new WaitForSecondsRealtime(.55f);
                Require(PaperTask.Last == rat && PaperTask.Status == 1 && ServiceTask.Status(ServiceTask.Paper) == 1,
                    "one pull advances the active paper task exactly once");
            }
            previous = id;
        }
    }

    internal static IEnumerator Run()
    {
        var steps = Steps();
        string failure = null;
        void Observe(string text, string stack, LogType type)
        {
            if (type is LogType.Exception or LogType.Error or LogType.Assert)
                failure ??= text;
        }
        Application.logMessageReceived += Observe;
        try
        {
            while (failure == null)
            {
                try
                {
                    if (!steps.MoveNext())
                        break;
                }
                catch (Exception error)
                {
                    failure = error.ToString();
                    break;
                }
                yield return steps.Current;
            }
        }
        finally { Application.logMessageReceived -= Observe; }
        if (failure != null)
            Debug.LogError("TEST ROOM FAIL " + failure);
        int failures = failure == null ? 0 : 1;
        Debug.Log($"TEST ROOM CHECKS COMPLETE failures={failures}");
        Application.Quit(failures);
    }
}

internal static partial class RoomChecks
{
    // 旧练习房的 DrillInput 只在 -ratlab-verify 下安装。测试房只借用一次冲刺键输入。
    [HarmonyPatch]
    private static class TestLaserInput
    {
        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-test-room-check");

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetSprintStarted))]
        private static void Sprint(ref bool __result) => __result |= DrillInput.PressSprint;
    }

    internal static bool TestLaserReady()
    {
        var chef = Exercises.Chef;
        return GameManager.instance.CurrentLevel.Id == LevelId.Restaurant && LaserDrill.Aiming && LaserDrill.Target &&
            !DuelLab.Running && !DuelStage.Root && !DuelBeam.Lit && chef.IsControlled &&
            Jobs.State(chef) is { Style: ChefStyle.Gunslinger, Wait: 0, GunRecallUntil: 0 } &&
            DuelLab.Gun && RatLab.Advanced.DuelGun.Held(chef) == DuelLab.Gun && DuelLab.Gun.BulletCountVar.Value == 3;
    }

    internal static IEnumerable<object> TestLaserChallenge()
    {
        var chef = Exercises.Chef;
        var rat = LaserDrill.Target;
        var gun = DuelLab.Gun;
        var body = chef.CharacterController.bounds;
        var floor = body.center - Vector3.up * body.extents.y;
        var center = DuelHitbox(rat).bounds.center;
        // 保留菜单摆好的枪和陪练。第一发平视越过鼠头，第二发瞄准原来那只鼠。
        var miss = new LaserShot();
        yield return LaserStand(floor, new Vector3(center.x, chef.CameraPositionTransform.position.y, center.z));
        yield return LaserPress(miss);
        TestRoomChecks.Require(miss.Fired && !miss.Hit && !miss.Target && TestLaserReady() && DuelLab.Gun == gun &&
            LaserDrill.Target == rat, "laser miss keeps the same gun, ammunition and ready skill");

        var hit = new LaserShot();
        yield return LaserStand(floor, DuelHitbox(rat).bounds.center);
        yield return LaserPress(hit);
        TestRoomChecks.Require(hit.Fired && hit.Hit && hit.Target == rat && DuelLab.Running && DuelLab.Target == rat &&
            DuelStage.Contains(chef.CharacterController.transform.position) && DuelStage.Contains(rat.CharacterController.transform.position) &&
            DuelLab.Gun == gun && RatLab.Advanced.DuelGun.Held(chef) == gun && gun.BulletCountVar.Value == 3,
            "laser hit brings both players and the three-round gun into the duel");
    }
}
