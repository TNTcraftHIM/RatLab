using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只给输入边沿。原版 PerformInteractions 会在鼠眼跟不上瓶身时自动取消长按。
    [HarmonyPatch]
    private static class WineInput
    {
        internal static PushableBottle Target;
        internal static PushableBottle Release;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-wine-check");

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionStartTriggered))]
        private static void Press(InteractionKey key, ref bool __result)
        {
            if (!Target || Room.Current != Course.Layout || key != Target.InteractionKey ||
                !Exercises.Mice[0].PossibleInteractables.Contains(Target))
                return;
            Target = null;
            __result = true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionEndTriggered))]
        private static void LetGo(InteractionKey key, ref bool __result)
        {
            if (Release && Room.Current == Course.Layout && key == Release.InteractionKey &&
                Exercises.Mice[0].PossibleInteractables.Contains(Release))
            {
                Release = null;
                __result = true;
            }
        }
    }

    private static IEnumerator CheckWineStations()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var bottle = Object.FindAnyObjectByType<PushableBottle>();
        var fall = bottle ? bottle.GetComponent<FallAnimation>() : null;
        if (!game.InTestModeVar.Value || !fall || fall.Fall || fall.BrokenBottle || bottle.IsCompleted ||
            bottle.IsTimingVar.Value || bottle.FillAmountVar.Value != 0)
        {
            Check("wine needs an untouched bottle in practice", false);
            yield break;
        }
        Restaurant.Apply(0);
        yield return Delay(.2f);
        var home = bottle.transform.position;
        var start = fall.StartPoint.position;
        var end = fall.EndPoint.position;
        var cork = fall.KurkRigidbody.transform;
        var rest = new Pose(cork.localPosition, cork.localRotation);
        var owner = bottle.CompletedBy;
        var last = bottle.InteractingPlayerVar.Value;
        var drink = fall.PuddleTransform.GetComponentInChildren<AlcoholInteractable>(true);
        var puddle = drink.GetComponent<Collider>();
        bool Hit(Vector3 impact) => puddle.Raycast(
            new Ray(impact + new Vector3(.235f, .09f, .13f), Vector3.down), out _, rat.MaxInteractDistance);
        var movement = DrillInput.Move;
        bool weighted = Room.HasArg("-ratlab-bottle-weight");
        try
        {
            DrillInput.Move = Vector2.zero;
            if (weighted)
            {
                float original = GameDifficultySettings.Current.PushBottleTime;
                Check("wine plain duration before feature", Mathf.Abs(bottle.InteractionTime - original) < .001f);
                Plugin.Features = TaskFeatures.Bottle;
                int grade = (int)(Session.Epoch % 3);
                string label = Words.Events[new[] { "bottle.normal", "bottle.heavy", "bottle.full" }[grade]];
                Check($"wine grade {grade} time, native interaction and relay prompts",
                    Mathf.Abs(bottle.InteractionTime - original * (1 + grade * .25f)) < .001f &&
                    bottle.GetText(rat) == label && bottle.GetStatusBarText() == Words.Events.Format("bottle.relay", label));
            }
            int target = Room.HasArg("-ratlab-wine-dining") ? 38 : 37;
            foreach (int site in new[] { 36, target })
            {
                int plan = Enumerable.Range(1, Seating.Plans).Select(n => Seating.Compose(2, n))
                    .First(p => Seating.Site(p, 12) == site);
                Restaurant.Apply(plan);
                Exercises.FocusStation(12);
                yield return Delay(.45f);
                var feet = WineStations.Feet(site);
                bool aimed = LayoutDrills.Selected(rat, bottle);
                bool prompt = GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Any(e =>
                    e && e.isActiveAndEnabled && e.Enable && e.InteractText.text == bottle.GetText(rat));
                Room.Trace($"Wine {site} eye={rat.FirstPersonCameraPosition.position:F3} standing={LayoutDrills.Standing(rat, feet)} " +
                    $"bottle={fall.PushableBottle.position:F3} landing={fall.EndPoint.position:F3} aimed={aimed} hint={prompt}");
                Check($"wine {site} first-person use from furniture", Restaurant.Layout == plan && aimed && prompt &&
                    LayoutDrills.Standing(rat, feet) && LayoutDrills.Supported(rat, feet, bottle.transform) &&
                    Near(bottle.transform.position, Restaurant.Place(site)) && Near(bottle.PushSound.transform.position, bottle.transform.position) &&
                    Near(fall.PushableBottle.position, fall.InitialStartPoint.position) && !rat.PossibleInteractables.Contains(drink));
                if (site == 36)
                    continue;
                if (!aimed || Restaurant.Layout != plan)
                    yield break;

                Snapshot("layout-wine");
                WineInput.Target = bottle;
                yield return null;
                WineInput.Target = null;
                float deadline = Time.time + bottle.InteractionTime + 1;
                bool moving = false;
                bool resumed = false;
                bool reachable = true;
                var glass = fall.HidingThings.GetComponentInChildren<Collider>();
                var eye = rat.FirstPersonCameraPosition;
                float furthest = 0;
                while (!bottle.IsCompleted && Time.time < deadline)
                {
                    if (glass.Raycast(new Ray(eye.position, eye.forward), out var hit, 1))
                        furthest = Mathf.Max(furthest, hit.distance);
                    if (!LayoutDrills.Selected(rat, bottle) || !rat.LastInteractedInteractables.Contains(bottle))
                    {
                        Room.Trace($"Wine lost hold progress={bottle.FillAmountVar.Value:F3} eye={eye.position:F4} " +
                            $"bottle={fall.PushableBottle.position:F4} hit={hit.distance:F4} timing={bottle.IsTimingVar.Value}");
                        reachable = false;
                        break;
                    }
                    if (!moving && bottle.FillAmountVar.Value is > .15f and < .95f)
                    {
                        moving = bottle.IsTimingVar.Value && bottle.InteractingPlayer == rat;
                        Restaurant.Apply(plan);
                    }
                    if (site == 38 && !resumed && bottle.FillAmountVar.Value is > .28f and < .75f)
                    {
                        WineInput.Release = bottle;
                        yield return null;
                        yield return Delay(.15f);
                        float held = bottle.FillAmountVar.Value;
                        bool paused = !bottle.IsTimingVar.Value && !rat.LastInteractedInteractables.Contains(bottle);
                        int kitchen = Enumerable.Range(1, Seating.Plans).Select(n => Seating.Compose(2, n))
                            .First(p => Seating.Site(p, 12) == 37);
                        Restaurant.Apply(kitchen);
                        yield return Delay(.15f);
                        bool moved = Restaurant.Layout == kitchen && Near(bottle.transform.position, Restaurant.Place(37));
                        Restaurant.Apply(plan);
                        yield return Delay(.3f);
                        Check("wine 38 pause survives moving both ways", paused && moved && !bottle.IsTimingVar.Value &&
                            Restaurant.Layout == plan && Near(bottle.transform.position, Restaurant.Place(38)) &&
                            bottle.FillAmountVar.Value == held && held > .28f && LayoutDrills.Selected(rat, bottle));
                        WineInput.Target = bottle;
                        yield return null;
                        resumed = bottle.IsTimingVar.Value && bottle.FillAmountVar.Value >= held;
                        Check("wine 38 resumes without losing progress", resumed);
                        if (!resumed)
                            yield break;
                        deadline += 1f;
                    }
                    yield return null;
                }
                Room.Trace($"Wine hold moving={moving} reachable={reachable} completed={bottle.IsCompleted} " +
                    $"furthest={furthest:F4} max={rat.MaxInteractDistance:F4} credit={bottle.CompletedBy == rat}");
                Check("wine holds native aim until completion", moving && reachable && (site != 38 || resumed) &&
                    furthest > 0 && furthest <= rat.MaxInteractDistance &&
                    game.GoalIsCompleteNow(GameGoal.PushBottle) && bottle.CompletedBy == rat && !bottle.CanBeInteractedBy(rat));
                if (!bottle.IsCompleted)
                    yield break;
                yield return Delay(1f);
                var landing = site == 38 ? new Vector3(13.680f, .116f, -6.67f) : new Vector3(-.62f, .116f, -2.22f);
                Check($"wine {site} breaks once at the landing", fall.BrokenBottle && !fall.HidingThings.gameObject.activeSelf &&
                    Near(fall.EndPoint.position, landing) && Near(fall.BrokenBottle.transform.position, landing) &&
                    !fall.KurkRigidbody.isKinematic && !rat.PossibleInteractables.Contains(bottle));
                Check($"wine {site} expands the native drink trigger above the floor", puddle.enabled && puddle.isTrigger &&
                    puddle.bounds.size.x > .4f && puddle.bounds.size.z > .4f && puddle.bounds.max.y is > 0 and < .03f &&
                    Hit(landing) && !Hit(end) && drink.CanBeInteractedBy(rat));
                var broken = fall.BrokenBottle;
                Restaurant.Apply(0);
                yield return Delay(.2f);
                Check("wine restores the same broken bottle with its drink and credit", broken && fall.BrokenBottle == broken &&
                    Near(bottle.transform.position, home) && Near(fall.StartPoint.position, start) && Near(fall.EndPoint.position, end) &&
                    Near(broken.transform.position, end) && Hit(end) && !Hit(landing) &&
                    bottle.IsCompleted && bottle.CompletedBy == rat && fall.Fall);
            }
        }
        finally
        {
            Plugin.Features = TaskFeatures.None;
            WineInput.Target = null;
            WineInput.Release = null;
            Restaurant.Apply(0);
            DrillInput.Move = movement;
            if (bottle.IsTimingVar.Value)
                bottle.StopInteract(rat);
            bottle.CompletedBy = owner;
            bottle.InteractingPlayerVar.Value = last;
            bottle.WasPushedVar.Value = false;
            bottle.FillAmountVar.Value = 0;
            AccessTools.FieldRefAccess<Interactable, float>(bottle, "interactionTimer") = 0;
            fall.Fall = false;
            fall.Progress = 0;
            fall.KurkRigidbody.isKinematic = true;
            cork.localPosition = rest.position;
            cork.localRotation = rest.rotation;
        }
        yield return Delay(.25f);
        if (weighted)
            Check("wine leaves native timing after practice",
                Mathf.Abs(bottle.InteractionTime - GameDifficultySettings.Current.PushBottleTime) < .001f);
        Check("wine practice removes fragments and resets the original bottle", !fall.BrokenBottle && !bottle.IsCompleted &&
            Near(fall.PushableBottle.position, fall.InitialStartPoint.position) && Near(cork.localPosition, rest.position) &&
            Near(fall.PuddleTransform.localScale, Vector3.zero) && fall.HidingThings.gameObject.activeSelf);
    }
}
