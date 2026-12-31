using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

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

        IEnumerator AimAtStream()
        {
            var eye = rat.FirstPersonCameraPosition;
            eye.rotation = Quaternion.LookRotation(stream.transform.position - eye.position);
            Exercises.SnapView();
            yield return Delay(.2f);
            if (!LayoutDrills.Selected(rat, stream))
                foreach (var step in LayoutDrills.Aim(rat, stream, Vector3.right))
                    yield return step;
            bool ready = LayoutDrills.Selected(rat, stream);
            if (!ready)
                Room.Trace($"DRUNK stream eye={eye.position:F3} at={stream.transform.position:F3} " +
                    $"choices={string.Join(",", rat.PossibleInteractables.Select(i => i.GetType().Name))}");
            Check("drunk run can aim down at the live stream", ready && tap.IsOpenVar.Value);
        }

        IEnumerator Fill(int count = 5)
        {
            if (!tap.IsOpenVar.Value)
            {
                // 开局及重练都先检查玩家实际看到的第一帧站位。开阀前不调镜头或搜射线。
                var eye = rat.FirstPersonCameraPosition;
                var camera = GameCamera.instance.transform;
                Room.Trace($"DRUNK entry eye={eye.position:F3} aim={eye.forward:F3} view={camera.forward:F3} " +
                    $"choices={string.Join(",", rat.PossibleInteractables.Select(i => i.GetType().Name))}");
                Check("drunk run initial first-person view already selects the middle tap",
                    rat.InFirstPersonVar.Value && rat.CanControlCharacter() && rat.CharacterController.isGrounded &&
                    Vector3.Dot(camera.forward, eye.forward) > .999f && LayoutDrills.Selected(rat, tap));
                if (_failed != 0)
                    yield break;
                yield return HubKey(Key.E);
                yield return Delay(.35f);
                Check("drunk run E opens only the middle tap",
                    tap.IsOpenVar.Value && taps.Count(t => t.IsOpenVar.Value) == 1);
                if (_failed != 0)
                    yield break;
            }
            yield return AimAtStream();
            if (_failed != 0)
                yield break;
            for (int i = 1; i <= count; i++)
            {
                Check($"drunk run still targets the stream before sip {i}", LayoutDrills.Selected(rat, stream));
                if (_failed != 0)
                    yield break;
                yield return HubKey(Key.E);
                Check($"drunk run E takes native sip {i}/5", tap.IsOpenVar.Value &&
                    Mathf.Abs(rat.DrunkAmountVar.Value - .2f * i) < .001f &&
                    DrunkRun.Returning == (i == 5) && !DrunkRun.Completed &&
                    (i == 5 || DrunkRun.Hint.EndsWith($"{i}/5", System.StringComparison.Ordinal)));
                if (_failed != 0)
                    yield break;
            }
            yield return Delay(.2f);
            Check($"drunk run goal after {count} sips",
                HubLabel("Goal") == copy[count == 5 ? "drunk.home" : "drunk.fill"] &&
                bar.TimeOpenAmount == poured && !bar.IsCompleted);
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
            DrillInput.Move = Vector2.up;
            yield return Delay(.1f);
            Check("drunk run reverses movement while returning", InputController.instance.GetMove().y < -.9f);
            DrillInput.Move = Vector2.zero;
            if (_failed != 0)
                yield break;

            // 原版吃完食物调用此 RPC。只复核清醉结果，不销毁餐厅的食物。
            rat.ChangeHungerAmountServerRpc(.1f);
            yield return Delay(.2f);
            Check("drunk run food clears the trip and leaves another try",
                !rat.IsDrunk && !DrunkRun.Returning && !DrunkRun.Completed && HubLabel("Goal") == copy["drunk.fill"]);
            // 从半醉和满醉两种状态分别脱困。前一次清醒后必须能直接喝满，不靠重练修状态。
            foreach (int count in new[] { 2, 5 })
            {
                yield return Fill(count);
                if (_failed != 0)
                    yield break;
                var tray = rat.CharacterController.transform.position;
                // 仅调用暂停页已注册的点击回调，不模拟鼠标或判定按钮是否可见。
                var button = GameCanvas.instance.GetScreen<PauseScreen>().UnstuckButton;
                var click = AccessTools.Field(typeof(CustomButton), nameof(CustomButton.Clicked))?.GetValue(button) as System.Action;
                click?.Invoke();
                yield return Delay(.2f);
                Check($"drunk run unstuck callback invalidates {count} sips but preserves native intoxication",
                    click != null && Mathf.Abs(rat.DrunkAmountVar.Value - .2f * count) < .001f &&
                    !DrunkRun.Returning && !DrunkRun.Completed && HubLabel("Goal") == copy["drunk.fail"] &&
                    HubLabel("Action") == DrunkRun.Hint && DrunkRun.Controls == null);
                if (_failed != 0)
                    yield break;

                // 先从 40% 补到 100%，再跨五次 1 → 1.2 → 1。原版每口重置醒酒计时，课程仍须等待清醒。
                rat.TeleportTo(tray, Quaternion.LookRotation(Vector3.right));
                Physics.SyncTransforms();
                yield return AimAtStream();
                if (_failed != 0)
                    yield break;
                for (int i = 1; i <= 10 - count; i++)
                {
                    rat.TimeSinceLastDrink = 5f;
                    yield return HubKey(Key.E);
                    int percent = Mathf.Min(100, (count + i) * 20);
                    Check($"drunk run failed trip stays at zero credit after sip {i} ({percent}%)",
                        rat.TimeSinceLastDrink < 5f && Mathf.Abs(rat.DrunkAmountVar.Value * 100f - percent) < .001f &&
                        DrunkRun.Hint == copy.Format("drunk.level", percent) + "  ·  0/5" &&
                        DrunkRun.Goal == copy["drunk.fail"] && DrunkRun.Controls == null &&
                        !DrunkRun.Returning && !DrunkRun.Completed);
                    if (_failed != 0)
                        yield break;
                }
                if (count == 2)
                {
                    rat.ChangeHungerAmountServerRpc(.1f);
                    yield return Delay(.2f);
                    Check("drunk run can start again after eating without a reset",
                        !rat.IsDrunk && HubLabel("Goal") == copy["drunk.fill"] && DrunkRun.Controls != null);
                }
            }

            yield return HubKey(Key.R);
            yield return Delay();
            yield return Fill();
            if (_failed != 0)
                yield break;
            rat.TeleportTo(new Vector3(0, -8f, 0), Quaternion.identity);
            yield return new WaitForFixedUpdate();
            yield return Delay(.2f);
            Check("drunk run rejects a fall reset", !DrunkRun.Returning && !DrunkRun.Completed &&
                rat.CharacterController.transform.position.y > -7f && HubLabel("Goal") == copy["drunk.fail"] &&
                DrunkRun.Controls == null);

            yield return HubKey(Key.R);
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
