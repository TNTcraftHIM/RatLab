using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator DrunkRunChecks()
    {
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var bar = Object.FindAnyObjectByType<BeerTapGoal>();
        var taps = bar.GetComponentsInChildren<BeerTapInteractable>().OrderBy(t => t.transform.position.z).ToArray();
        var tap = taps[1];
        var stream = tap.GetComponentInChildren<AlcoholInteractable>();
        var copy = PracticeHud.Copy;
        var oldMove = DrillInput.Move;
        int stars = game.RestaurantRatingVar.Value;
        float poured = bar.TimeOpenAmount;

        IEnumerator Aim(Interactable target, Vector3 point)
        {
            var eye = rat.FirstPersonCameraPosition;
            eye.rotation = Quaternion.LookRotation(point - eye.position);
            Exercises.SnapView();
            yield return Delay(.2f);
            if (!LayoutDrills.Selected(rat, target))
                foreach (var step in LayoutDrills.Aim(rat, target, Vector3.right))
                    yield return step;
            bool ready = LayoutDrills.Selected(rat, target);
            if (!ready)
                Room.Trace($"DRUNK aim={target.GetType().Name} eye={eye.position:F3} at={point:F3} " +
                    $"choices={string.Join(",", rat.PossibleInteractables.Select(i => i.GetType().Name))}");
            Check($"drunk run can aim at {target.GetType().Name} from the tray", ready);
        }

        IEnumerator Fill()
        {
            if (!tap.IsOpenVar.Value)
            {
                yield return Aim(tap, stream.transform.position + Vector3.up * .184f);
                if (_failed != 0)
                    yield break;
                tap.StartInteract(rat);
                yield return Delay(.35f);
            }
            yield return Aim(stream, stream.transform.position);
            if (_failed != 0)
                yield break;
            for (int i = 1; i <= 5; i++)
            {
                if (LayoutDrills.Selected(rat, stream))
                    stream.StartInteract(rat);
                yield return null;
                Check($"drunk run native sip {i}/5", tap.IsOpenVar.Value &&
                    Mathf.Abs(rat.DrunkAmountVar.Value - .2f * i) < .001f &&
                    DrunkRun.Returning == (i == 5) && !DrunkRun.Completed);
                if (_failed != 0)
                    yield break;
            }
            yield return Delay(.2f);
            Check("drunk run points home only after the fifth sip",
                HubLabel("Goal") == copy["drunk.home"] && bar.TimeOpenAmount == poured && !bar.IsCompleted);
        }

        try
        {
            DrillInput.Move = Vector2.zero;
            yield return Delay();
            Check("drunk run starts sober at the real tap without draining the stock goal",
                HubPlaying && DrunkRun.Active && !DrunkRun.Completed && !rat.IsDrunk &&
                !bar.enabled && !tap.IsOpenVar.Value && rat.GetRatLocation() == RatLocation.InRestaurant &&
                HubLabel("Goal") == copy["drunk.fill"]);
            if (_failed != 0)
                yield break;
            yield return Fill();
            if (_failed != 0)
                yield break;

            // 原版吃完食物调用此 RPC。只复核清醉结果，不销毁餐厅的食物。
            rat.ChangeHungerAmountServerRpc(.1f);
            yield return Delay(.2f);
            Check("drunk run food clears the trip and leaves another try",
                !rat.IsDrunk && !DrunkRun.Returning && !DrunkRun.Completed && HubLabel("Goal") == copy["drunk.fail"]);
            yield return Fill();
            if (_failed != 0)
                yield break;

            // 原版暂停页的点击回调包括 Unstuck 和课程取消，不能只手动调用后者。
            var button = GameCanvas.instance.GetScreen<PauseScreen>().UnstuckButton;
            var click = AccessTools.Field(typeof(CustomButton), nameof(CustomButton.Clicked))?.GetValue(button) as System.Action;
            click?.Invoke();
            yield return Delay(.2f);
            Check("drunk run rejects the native unstuck return even while drunk",
                click != null && rat.IsDrunk && !DrunkRun.Returning && !DrunkRun.Completed);

            Room.Retry();
            yield return Delay();
            yield return Fill();
            if (_failed != 0)
                yield break;
            rat.TeleportTo(new Vector3(0, -8f, 0), Quaternion.identity);
            yield return new WaitForFixedUpdate();
            yield return Delay(.2f);
            Check("drunk run rejects a fall reset", !DrunkRun.Returning && !DrunkRun.Completed &&
                rat.CharacterController.transform.position.y > -7f);

            Room.Retry();
            yield return Delay();
            yield return Fill();
            if (_failed != 0)
                yield break;
            rat.TimeSinceLastDrink = 31f;
            rat.DrunkAmountVar.Value = .01f;
            yield return Delay(.35f);
            Check("drunk run expires at sobriety", !rat.IsDrunk && !DrunkRun.Returning && !DrunkRun.Completed);
            yield return Fill();
            if (_failed != 0)
                yield break;

            // 与戒指课相同，仅预摆到实际相连的外管口，最后一段完全交给原版移动。
            var tube = Object.FindObjectsByType<TeleportTube>(FindObjectsSortMode.None).First(t =>
                !t.IsNestTeleporter && t.IsSpawned && t.LinkedTeleporter && t.LinkedTeleporter.IsNestTeleporter);
            rat.TeleportTo(tube.StartPoint.position, Quaternion.LookRotation(tube.EndPoint.position - tube.StartPoint.position));
            Physics.SyncTransforms();
            yield return Delay(.2f);
            Check("drunk run stays open at the outer tube", DrunkRun.Returning && !DrunkRun.Completed);
            yield return WalkThroughTube(tube, "drunk run takes the native tube");
            DrillInput.Move = Vector2.up;
            for (int i = 0; i < 42 && !DrunkRun.Completed; i++)
                yield return new WaitForFixedUpdate();
            DrillInput.Move = Vector2.zero;
            yield return Delay();
            Check("drunk run reaches the nest without a stock star",
                rat.IsDrunk && rat.GetRatLocation() == RatLocation.InNest && DrunkRun.Completed &&
                HubLabel("Goal") == copy["drunk.done"] && game.RestaurantRatingVar.Value == stars);
            yield return HubSelect("sprint");
            Check("drunk run releases the bar and the runner when leaving",
                !DrunkRun.Active && !rat.IsDrunk && bar.enabled && !tap.IsOpenVar.Value);
        }
        finally
        {
            DrillInput.Move = oldMove;
        }
    }
}
