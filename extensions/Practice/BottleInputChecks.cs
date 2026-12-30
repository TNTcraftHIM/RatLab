using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 本机房主发送警报时会同步回调同一个 RPC。只数外层发送，保留原版对听众的筛选。
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.ShowAlertClientRpc))]
    private static class BottleAlerts
    {
        private static int _depth;
        internal static int Count;
        internal static Vector3 Point;

        [HarmonyPrepare]
        private static bool Prepare() => Room.Hub && Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-bottle-check");

        [HarmonyPrefix]
        private static void Begin(Vector3 worldPos)
        {
            if (_depth++ == 0)
            {
                Count++;
                Point = worldPos;
            }
        }

        [HarmonyPostfix]
        private static void End() => _depth--;
    }

    private static IEnumerator CheckBottleInput()
    {
        // 在普通课从吧台推一小段，确保重练不会清掉巡览前已有的原版进度。
        yield return HubSelect("sprint");
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var bottle = Object.FindAnyObjectByType<PushableBottle>();
        if (!bottle || !bottle.IsSpawned || !bottle.TryGetComponent<FallAnimation>(out var fall))
        {
            Check("the restaurant has its native bottle and fall animation", false);
            yield break;
        }
        var cards = LayoutGoals();
        int rating = game.RestaurantRatingVar.Value;
        WineStations.Focus(rat, 36);
        GameCamera.instance.HardsetPosition();
        yield return Delay();
        yield return HubKey(Key.E, .35f);
        float saved = bottle.FillAmountVar.Value;
        Check($"ordinary E leaves partial progress ({saved:F3})", saved is > 0 and < .4f && !bottle.IsTimingVar.Value);
        if (_failed != 0)
            yield break;

        var screen = GameCanvas.instance.GetScreen<GameScreen>().transform;
        string Label(string path)
        {
            var item = screen.Find("RatLab Bottle Check/" + path);
            return item && item.gameObject.activeInHierarchy ? item.GetComponent<TextMeshProUGUI>().text : "";
        }
        bool Pushing() => Keyboard.current.eKey.isPressed && rat.GetCurrentInteractable() == bottle &&
            rat.LastInteractedInteractables.Contains(bottle);
        bool Restored() => !bottle.IsTimingVar.Value && !bottle.IsCompleted && !bottle.CompletedBy &&
            !fall.Fall && !fall.BrokenBottle && fall.HidingThings.gameObject.activeSelf && fall.KurkRigidbody.isKinematic &&
            bottle.FillAmountVar.Value == saved && !rat.LastInteractedInteractables.Contains(bottle) &&
            Label("Prompt/Action") == "" && Label("Result") == "" &&
            game.RestaurantRatingVar.Value == rating && cards.SequenceEqual(LayoutGoals());
        void Keys(params Key[] keys) => InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));

        yield return HubSelect("layout");
        try
        {
            foreach (string trial in new[] { "hit", "early", "timeout" })
            {
                yield return HubKey(Key.Y);
                yield return Delay();
                Check($"Y aims at the native bottle for {trial}", LayoutDrills.Selected(rat, bottle) && Restored());
                if (_failed != 0)
                    yield break;
                int alerts = BottleAlerts.Count;
                float deadline = Time.unscaledTime + bottle.InteractionTime + 5f;
                // 从推瓶前一直按住 C 不能代替提示后的新按下。
                bool hit = trial == "hit";
                if (trial == "timeout")
                    Keys(Key.E, Key.C);
                else
                    Keys(Key.E);
                yield return Delay(.25f);
                Check("holding E resumes the same native timer without an early prompt", Pushing() &&
                    bottle.FillAmountVar.Value > saved && Label("Prompt/Action") == "");
                while (Pushing() && Label("Prompt/Action") == "" && Time.unscaledTime < deadline)
                    yield return null;
                float start = bottle.FillAmountVar.Value;
                Check($"bottle {trial} shows C at {start:P1}", Pushing() && start is >= .4f and < .45f &&
                    Label("Prompt/Keycap/Key") == "C" && Label("Prompt/Action") == Room.Lessons["bottle.wait"]);
                if (_failed != 0)
                    yield break;
                if (hit)
                {
                    yield return Delay(.4f);
                    Keys();
                    yield return Delay(.1f);
                    float paused = bottle.FillAmountVar.Value;
                    yield return Delay(1.25f);
                    Check("release hides the cue and pauses both timers", !bottle.IsTimingVar.Value &&
                        paused > start && paused == bottle.FillAmountVar.Value && Label("Prompt/Action") == "" &&
                        Label("Result") == "" && BottleAlerts.Count == alerts);
                    Keys(Key.E);
                    while (Label("Prompt/Action") != Room.Lessons["bottle.tap"] && Time.unscaledTime < deadline)
                        yield return null;
                    float elapsed = (bottle.FillAmountVar.Value - start) * bottle.InteractionTime;
                    Check($"green after {elapsed:F3}s of pushing across release", Pushing() && elapsed is >= .7f and < 1.2f);
                }
                if (trial != "timeout")
                {
                    Keys(Key.E, Key.C);
                    yield return null;
                    if (hit)
                        HubSnapshot("bottle-green");
                }
                while (Label("Result") == "" && Pushing() && Time.unscaledTime < deadline)
                    yield return null;
                Keys(Key.E);
                yield return null;
                float progress = bottle.FillAmountVar.Value;
                Check($"bottle {trial} keeps E and reports the correct result", Pushing() && progress > start &&
                    Label("Result") == Room.Lessons[hit ? "bottle.hit" : "bottle.miss"] &&
                    (trial != "timeout" || (progress - start) * bottle.InteractionTime >= 1.1f));
                HubSnapshot("bottle-" + trial);
                Keys(Key.E, Key.C);
                yield return null;
                Keys(Key.E);
                yield return Delay(1.7f);
                Check($"bottle {trial} cannot be retried by tapping again", Pushing() && bottle.FillAmountVar.Value > progress &&
                    Label("Prompt/Action") == "" && Label("Result") == "" &&
                    BottleAlerts.Count == alerts + (hit ? 0 : 1) && (hit || Near(BottleAlerts.Point, bottle.transform.position)));
                if (hit)
                {
                    while (!fall.BrokenBottle && Time.unscaledTime < deadline)
                        yield return null;
                    Check("only finishing the native push breaks the bottle and credits the rat",
                        fall.BrokenBottle && game.GoalIsCompleteNow(GameGoal.PushBottle) && bottle.CompletedBy == rat);
                }
                Keys();
                yield return null;
                int round = Round.Id;
                yield return HubKey(Key.R);
                yield return Delay(.3f);
                Check($"R restores the bottle after {trial}", Round.Id == round + 1 && Restored());
            }
        }
        finally
        {
            Keys();
        }
        yield return HubSelect("sprint");
        Check("leaving the tour preserves the original push, cards and stars", Restored());
    }
}
