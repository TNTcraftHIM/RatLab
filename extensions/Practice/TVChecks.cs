using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只在隔离的布局验收最后执行。最后一次走原版消耗物品与完成目标，不复制造带。
    private static IEnumerator CheckTVStations()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var play = Object.FindAnyObjectByType<PlayTapeInteractable>();
        var haunted = Object.FindAnyObjectByType<HauntedTape>();
        if (!Room.HasArg("-ratlab-verify") || !Room.Silent || !Round.Active ||
            !play || play.IsCompleted || !haunted || !haunted.TryGetComponent<PickUpInteractable>(out var tape) ||
            !tape.IsSpawned || tape.HeldBy || rat.HeldObject || game.CurrentLevel.Id != LevelId.Restaurant)
        {
            Check("TV check needs a fresh original restaurant and unused tape", false);
            yield break;
        }
        Restaurant.Apply(0);
        var saved = LayoutGoals();
        bool test = game.InTestModeVar.Value;
        var holiday = play.gameObject.scene.GetRootGameObjects().FirstOrDefault(o => o.name == "ActiveForHolidays");
        var gift = holiday ? holiday.transform.Find("gift2 (7)") : null;
        if (!gift || !gift.GetComponent<BoxCollider>())
        {
            Check("original TV gift and its collider are present before theme activation", false);
            yield break;
        }
        bool visible = holiday.activeSelf;
        var parts = new[] { play.transform, play.HauntedTapePlane.transform.root, play.LightObject.transform,
            play.TapeStart, play.TapeTarget, play.SoundEmitter.transform, GameObject.Find("table_small").transform,
            GameObject.Find("Outlet (2)").transform, GameObject.Find("PlugWithCord (1)").transform, gift };
        var before = parts.Select(t => new Pose(t.position, t.rotation)).ToArray();
        var respawn = tape.GetComponent<RespawnIfBelowMap>();
        Vector3 Anchor() => AccessTools.FieldRefAccess<RespawnIfBelowMap, Vector3>(respawn, "spawnPos");
        var home = Anchor();
        var plans = Enumerable.Range(1, Seating.Plans).Select(n => Seating.Compose(2, n)).ToArray();
        bool AllAt(int site)
        {
            var turn = Restaurant.Rotation(site);
            var origin = Restaurant.Place(site);
            for (int i = 0; i < parts.Length; i++)
                if (!Near(parts[i].position, origin + turn * (before[i].position - before[0].position)) ||
                    Quaternion.Angle(parts[i].rotation, turn * before[i].rotation) > .1f)
                    return false;
            return holiday.activeSelf == visible;
        }

        try
        {
            game.InTestModeVar.Value = true;
            LayoutGoals(new[] { (int)GameGoal.PlayTape });
            foreach (int site in new[] { 30, 29 })
            {
                int plan = plans.FirstOrDefault(p => Seating.Site(p, 9) == 26 && Seating.Site(p, 10) == site);
                if (plan == 0)
                {
                    Check($"TV layout with tape at {site} is reachable", false);
                    yield break;
                }
                Restaurant.Apply(plan);
                yield return Delay(.45f);
                Check($"TV {site} moves every linked component and updates the goal room",
                    Restaurant.Layout == plan && AllAt(26) &&
                    GameGoal.PlayTape.GetGoalLocation() == Restaurant.Room(26) &&
                    Near(Anchor(), Restaurant.Place(site)) &&
                    Vector3.Distance(tape.transform.position, Restaurant.Place(site)) < .035f);
                TVStations.Focus(rat, site);
                yield return Delay(.35f);
                foreach (var frame in LayoutDrills.Aim(rat, tape, Vector3.forward))
                    yield return frame;
                bool selected = LayoutDrills.Selected(rat, tape) && rat.CharacterController.isGrounded;
                Room.Trace($"Tape {site} position={tape.transform.position:F4} " +
                    $"eye={rat.FirstPersonCameraPosition.position:F4} selected={selected}");
                Check($"original tape can be selected on surface {site}", selected);
                if (!selected)
                    yield break;
                if (site == 30)
                {
                    Restaurant.Apply(0);
                    Check("unused tape spawn and TV return to their original places",
                        AllAt(25) && Near(Anchor(), home) &&
                        Vector3.Distance(tape.transform.position, Restaurant.Place(28)) < .25f);
                }
            }

            tape.StartInteract(rat);
            yield return Delay(.25f);
            Check("original pickup gives the rat the tape", rat.HeldObject == tape && tape.HeldBy == rat);
            if (rat.HeldObject != tape)
                yield break;
            TVStations.Focus(rat, 26);
            yield return Delay(.4f);
            var screen = GameCanvas.instance.GetScreen<GameScreen>();
            Check("holding the tape at the TV keeps its starting room on Tab only",
                screen.TodoText.text == screen.GetGoalsText() &&
                screen.TodoText.text.Contains(PlanElement.GetGoalText(GameGoal.PlayTape, true, true)) &&
                screen.PlanParent.GetComponentsInChildren<PlanElement>(true)
                    .Any(p => p.MyGoal == GameGoal.PlayTape && StationHint(p, p.MyGoal, Restaurant.Layout)));
            // 原鼠的查询会跳过手里正拿着的道具，直接读取游戏的可交互列表。
            var eye = rat.FirstPersonCameraPosition;
            foreach (float radius in new[] { .63f, .55f, .70f })
            {
                eye.rotation = Quaternion.LookRotation(play.transform.position + play.transform.right * radius -
                    Vector3.up * .235f - eye.position);
                yield return null;
                yield return null;
                if (rat.PossibleInteractables.Contains(play))
                    break;
            }
            bool ready = rat.CharacterController.isGrounded && play.CanBeInteractedBy(rat) &&
                rat.PossibleInteractables.Contains(play) && rat.HeldObject == tape;
            Room.Trace($"TV eye={eye.position:F4} target={play.TapeStart.position:F4} selected={ready}");
            Check("moved original VCR accepts the carried tape from the floor", ready);
            if (!ready)
                yield break;
            play.StartInteract(rat);
            yield return Delay(.3f);
            Check("native insertion timer advances", play.IsTimingVar.Value && play.InteractingPlayer == rat &&
                play.FillAmountVar.Value is > 0 and < 1 && !play.IsCompleted);
            float deadline = Time.unscaledTime + 8;
            bool open = false, moving = false;
            while (Time.unscaledTime < deadline && play.CurrentAnimState != PlayTapeInteractable.TapeAnimState.Inserted)
            {
                open |= play.DoorOpen;
                moving |= play.ShowTape && play.Tape.gameObject.activeInHierarchy;
                yield return null;
            }
            yield return Delay(.2f);
            Check("one native tape consumed, original PlayTape goal and animation complete",
                open && moving && !rat.HeldObject && (!tape || !tape.IsSpawned) && play.CompletedBy == rat &&
                game.GoalIsCompleteNow(GameGoal.PlayTape) && play.HauntedTapePlane.gameObject.activeInHierarchy &&
                play.HauntedTapePlane.sharedMaterial && play.LightObject.gameObject.activeInHierarchy &&
                play.SoundEmitter.gameObject.activeInHierarchy && Restaurant.Layout != 0 && AllAt(26));
            Restaurant.Apply(0);
            Check("consumed tape stays gone and TV restores without erasing completion",
                AllAt(25) && play.IsCompleted && play.CompletedBy == rat && (!tape || !tape.IsSpawned));
        }
        finally
        {
            Restaurant.Apply(0);
            game.InTestModeVar.Value = test;
            LayoutGoals(saved);
        }
    }
}
