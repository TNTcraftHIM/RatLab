using System.Collections;
using System.Linq;
using RatLab.Advanced;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static bool WispTracksRescue(RatController rat, Interactable action)
    {
        float progress = action.FillAmountVar.Value;
        // Both lessons sample a stationary Wisp after the reveal has overtaken its resting opacity.
        float expected = Mathf.Sqrt(progress);
        float visibility = Wisp.Opacity(rat);
        Room.Trace($"Wisp {action.GetType().Name} progress={progress:F3} visibility={visibility:F3} expected={expected:F3}");
        return action.IsTimingVar.Value && action.InteractingPlayer == rat && Wisp.Reading(rat) &&
            progress is > .1f and < 1f && Mathf.Abs(visibility - expected) < .001f;
    }

    private static IEnumerator CheckHubWisp()
    {
        if (Room.Current != Course.Wisp || PracticeHub.Open)
        {
            Check("Wisp lesson starts in play", false);
            yield break;
        }
        var rat = Exercises.Mice[0];
        var door = Exercises.Door;
        var view = GameCamera.instance.Cam.transform;
        var previous = DrillInput.Move;
        var sprint = (DrillInput.PressSprint, DrillInput.HoldSprint, DrillInput.ReleaseSprint);
        var copy = new API.TextTable(typeof(Room), "hud");
        var lesson = new API.TextTable(typeof(Room), "wisp-lesson");
        IEnumerator Sprint(bool held)
        {
            DrillInput.PressSprint = DrillInput.HoldSprint = held;
            DrillInput.ReleaseSprint = !held;
            yield return null;
            DrillInput.PressSprint = DrillInput.ReleaseSprint = false;
        }

        bool Meter(int percent)
        {
            var root = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill/Ability");
            var value = root ? root.Find("Time")?.GetComponent<TextMeshProUGUI>() : null;
            var gauge = root ? root.Find("Reserve")?.GetComponent<SlicedFilledImage>() : null;
            Room.Trace($"Wisp meter expected={percent}% actual={value?.text} fill={gauge?.fillAmount:F3} " +
                $"velocity={rat.SyncedVelocity.Value.magnitude:F3} timing={Wisp.Reading(rat)} " +
                $"sprinting={rat.IsSprinting} stamina={rat.SprintAmountVar.Value:F3}");
            return value && value.isActiveAndEnabled && gauge && gauge.isActiveAndEnabled &&
                value.text == copy.Format("wisp.visibility", percent) &&
                Mathf.Abs(gauge.fillAmount - percent / 100f) < (percent == 0 ? .0001f : .01f);
        }

        try
        {
            DrillInput.Move = Vector2.zero;
            yield return new WaitForSecondsRealtime(.75f);
            Check("Wisp at rest has a 10% meter and the original cage interaction",
                Jobs.State(rat).Job == Job.Wisp && rat.IsControlled && rat.InFirstPerson() &&
                rat.PossibleInteractables.Contains(door) && !Wisp.Reading(rat) && Meter(10));
            string key = HudArt.Binding("Sprint");
            Check("Wisp lesson follows the current Sprint binding", HubLabel("Goal").Contains(
                key == NativeHud.Unbound ? NativeHud.MissingBinding : key));
            HubSnapshot("wisp-start");

            // 只送原版冲刺按下沿和持续输入。用连续物理步检查原地冲刺没有免耗或双扣。
            var step = new WaitForFixedUpdate();
            var origin = rat.CharacterController.transform.position;
            yield return Sprint(true);
            yield return step;
            float stamina = rat.SprintAmountVar.Value;
            for (int i = 0; i < 5; i++)
                yield return step;
            float paid = stamina - rat.SprintAmountVar.Value;
            Check("stationary Wisp pays exactly one native sprint cost", rat.IsSprinting &&
                Mathf.Abs(paid - 5 * Time.fixedDeltaTime / rat.Movement.SprintDuration) < .0001f &&
                Vector3.ProjectOnPlane(rat.CharacterController.transform.position - origin, Vector3.up).magnitude < .01f);
            yield return Delay(.15f);
            Check("holding Sprint in place hides Wisp even with the chef light on",
                Exercises.Chef.FlashlightOnVar.Value && rat.IsSprinting && Wisp.Opacity(rat) == 0f && Meter(0));
            CheckSkillMeter("Wisp hidden at zero visibility", SkillRunning);
            HubSnapshot("wisp-hidden");
            door.StartInteract(rat);
            yield return Delay(door.InteractionTime * .2f);
            Check("a hidden Wisp appears with the square root of live cage progress", WispTracksRescue(rat, door));
            float early = door.FillAmountVar.Value;
            yield return Delay(door.InteractionTime * .2f);
            Check("Wisp keeps sprinting as visibility rises with the cage bar", rat.IsSprinting &&
                door.FillAmountVar.Value > early && WispTracksRescue(rat, door));
            CheckSkillMeter("Wisp fading back into view during rescue", SkillRunning);
            HubSnapshot("wisp");
            door.StopInteract(rat);
            yield return Delay(.35f);
            Check("cancelling while Sprint is held returns Wisp to zero without opening the cage",
                !door.IsTimingVar.Value && !door.IsOpenVar.Value && !Wisp.Reading(rat) && rat.IsSprinting && Meter(0));
            yield return Sprint(false);
            yield return Delay(.2f);
            Check("releasing Sprint at rest restores the passive 10%", !rat.IsSprinting && Meter(10));

            yield return HubTool(PracticeTools.Count - 2);
            yield return new WaitForSecondsRealtime(.9f);
            var meshes = rat.AllVisuals.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool Faded(SkinnedMeshRenderer part) => part && part.sharedMaterial &&
                part.sharedMaterial.HasProperty(FadedLit.Tint) && part.sharedMaterial.GetColor(FadedLit.Tint).a < .2f;
            var body = meshes.Where(part => Faded(part) && !part.forceRenderingOff).ToArray();
            Check("Wisp preview fades the controlled rat in third person",
                WispLesson.Preview && !rat.InFirstPerson() && rat.CanControlCharacter() && body.Length > 0 &&
                Meter(10) && HubLabel("Goal") == lesson.Format("preview", 10));
            HubSnapshot("wisp-preview");
            yield return Sprint(true);
            yield return Delay(.2f);
            Check("preview and visibility meter both reach zero", rat.IsSprinting && Meter(0) && body.Length > 0 &&
                body.All(part => part.forceRenderingOff && part.sharedMaterial.GetColor(FadedLit.Tint).a == 0f) &&
                HubLabel("Goal") == lesson.Format("preview", 0));
            float deadline = Time.unscaledTime + rat.Movement.SprintDuration + .5f;
            float lowest = rat.SprintAmountVar.Value;
            while (rat.IsSprinting && Time.unscaledTime < deadline)
            {
                yield return step;
                lowest = Mathf.Min(lowest, rat.SprintAmountVar.Value);
            }
            yield return Delay(.2f);
            Check("native exhaustion restores the visible body even with Sprint still held",
                DrillInput.HoldSprint && !rat.IsSprinting && lowest < .001f && Meter(10) && body.Length > 0 &&
                body.All(part => !part.forceRenderingOff && part.sharedMaterial.GetColor(FadedLit.Tint).a > .09f));
            yield return Sprint(false);
            var facing = Vector3.ProjectOnPlane(view.forward, Vector3.up);
            yield return HubKey(Key.V);
            yield return new WaitForSecondsRealtime(.4f);
            Check("Wisp returns to the same heading without faded materials", !WispLesson.Preview &&
                rat.InFirstPerson() && rat.CanControlCharacter() && !meshes.Any(Faded) &&
                Vector3.Angle(facing, Vector3.ProjectOnPlane(view.forward, Vector3.up)) < 2f);
            var start = rat.CharacterController.transform.position;
            DrillInput.Move = Vector2.down;
            yield return new WaitForSecondsRealtime(.3f);
            DrillInput.Move = Vector2.zero;
            var travel = Vector3.ProjectOnPlane(rat.CharacterController.transform.position - start, Vector3.up);
            Room.Trace($"Wisp camera={facing:F3} movement={travel:F3} opacity={Wisp.Opacity(rat):F3}");
            Check("Wisp moves back along the camera axis and becomes more visible",
                travel.magnitude > .03f && Vector3.Angle(travel, -facing) < 4f && Wisp.Opacity(rat) > .15f);

            var lamp = GameObject.Find("RatLab Wisp light");
            yield return HubTool(2);
            yield return HubKey(Key.R);
            yield return new WaitForSecondsRealtime(.75f);
            var partner = Exercises.Mice[3];
            var help = partner.GetComponentInChildren<RatReviveInteractable>();
            Check("Wisp retry keeps the native revive target and replaces the lesson lamp", WispLesson.Rescuing &&
                !lamp && GameObject.Find("RatLab Wisp light") &&
                partner.IsStunnedOrDead() && help && rat.PossibleInteractables.Contains(help) && Meter(10));
            if (help)
            {
                help.StartInteract(rat);
                yield return Delay(help.InteractionTime * .4f);
                Check("Wisp visibility follows the square root of live revive progress", WispTracksRescue(rat, help));
                yield return new WaitForSecondsRealtime(help.InteractionTime + .55f);
                Check("Wisp fades again after a completed revival", !partner.IsStunnedOrDead() &&
                    !help.IsTimingVar.Value && !Wisp.Reading(rat) && Meter(10));
            }
        }
        finally
        {
            DrillInput.Move = previous;
            (DrillInput.PressSprint, DrillInput.HoldSprint, DrillInput.ReleaseSprint) = sprint;
            if (Room.Current == Course.Wisp)
                Room.Assist(Key.T);
        }
    }
}
