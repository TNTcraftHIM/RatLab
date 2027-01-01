using System.Collections;
using System.Linq;
using RatLab.API;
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
        // 两处都站着读条，速度为零，只剩读条在推高可见度。
        float expected = WispRules.Opacity(WispRules.Strength(0f, 1f, progress), RoleRuntime.Number(Job.Wisp, Wisp.Resting) / 100f);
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
        var lesson = new API.TextTable(typeof(Room), "wisp-lesson");
        bool StepPrompt() => GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Any(row =>
            row && row.Enable && row.isActiveAndEnabled && row.InteractText &&
            (row.InteractText.text == Wisp.Text["wisp.start"] || row.InteractText.text == Wisp.Text["wisp.stop"]));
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
                value.text == Wisp.Text.Format("wisp.visibility", percent) &&
                Mathf.Abs(gauge.fillAmount - percent / 100f) < .01f;
        }

        try
        {
            DrillInput.Move = Vector2.zero;
            yield return new WaitForSecondsRealtime(2.2f);
            Check("a settled Wisp has a 5% meter and the original cage interaction",
                Jobs.State(rat).Job == Job.Wisp && rat.IsControlled && rat.InFirstPerson() &&
                rat.PossibleInteractables.Contains(door) && !Wisp.Reading(rat) && Meter(5));
            string key = HudArt.Binding("Prone");
            Check("Wisp lesson follows the current Prone binding", HubLabel("Goal").Contains(
                key == NativeHud.Unbound ? NativeHud.MissingBinding : key));
            HubSnapshot("wisp-start");

            // 按真实的 C 键。这里只替玩家推方向，开关、速度和可见度都由正式补丁算。
            yield return HubKey(Key.C);
            DrillInput.Move = Vector2.down;
            yield return Delay(.6f);
            Check("the real C key starts a quiet step at half pace and 16% visibility", QuietStep.On(rat) &&
                Mathf.Abs(rat.SyncedVelocity.Value.magnitude - .6f) < .03f && Meter(16));
            HubSnapshot("wisp-quiet");
            yield return HubKey(Key.C);
            yield return Delay(.5f);
            Check("a second press returns to walking at 44% visibility", !QuietStep.On(rat) &&
                Mathf.Abs(rat.SyncedVelocity.Value.magnitude - 1.2f) < .03f && Meter(44));
            DrillInput.Move = Vector2.zero;
            yield return Delay(.5f);
            Check("stopping fades back to 10%", Meter(10));

            yield return HubKey(Key.R);
            yield return Delay(.75f);
            yield return new WaitForFixedUpdate();
            Check("Wisp can see quiet step before opening the cage", StepPrompt() && rat.PossibleInteractables.Contains(door));
            door.StartInteract(rat);
            yield return Delay(door.InteractionTime * .2f);
            yield return new WaitForFixedUpdate();
            Check("a Wisp opening the cage appears with its live progress", WispTracksRescue(rat, door));
            Check("the cage hold takes precedence over the quiet step prompt", !StepPrompt());
            float early = door.FillAmountVar.Value;
            yield return HubKey(Key.C);
            Check("the key cannot start a quiet step during a hold", !QuietStep.On(rat));
            yield return Delay(door.InteractionTime * .2f);
            Check("Wisp visibility rises with the cage bar",
                door.FillAmountVar.Value > early && WispTracksRescue(rat, door));
            CheckSkillMeter("Wisp fading back into view during rescue", SkillRunning);
            HubSnapshot("wisp");
            door.StopInteract(rat);
            yield return Delay(.5f);
            yield return new WaitForFixedUpdate();
            Check("cancelling fades Wisp again without opening the cage",
                !door.IsTimingVar.Value && !door.IsOpenVar.Value && !Wisp.Reading(rat) && Meter(10));
            Check("cancelling the cage hold restores the quiet step prompt", StepPrompt());

            yield return HubTool(PracticeTools.Count - 2);
            yield return new WaitForSecondsRealtime(2.2f);
            var meshes = rat.AllVisuals.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool Faded(SkinnedMeshRenderer part) => part && part.sharedMaterial &&
                part.sharedMaterial.HasProperty(FadedLit.Tint) && part.sharedMaterial.GetColor(FadedLit.Tint).a < .2f;
            var body = meshes.Where(part => Faded(part) && !part.forceRenderingOff).ToArray();
            Check("Wisp preview fades the controlled rat in third person",
                WispLesson.Preview && !rat.InFirstPerson() && rat.CanControlCharacter() && body.Length > 0 &&
                Meter(5) && HubLabel("Goal") == lesson.Format("preview", 5));
            HubSnapshot("wisp-preview");
            DrillInput.Move = Vector2.down;
            yield return Sprint(true);
            yield return Delay(.4f);
            Check("sprinting shows the original body at 100%", rat.IsSprinting && Meter(100) && !meshes.Any(Faded) &&
                HubLabel("Goal") == lesson.Format("preview", 100));
            HubSnapshot("wisp-sprint");
            DrillInput.Move = Vector2.zero;
            yield return Sprint(false);
            yield return Delay(.6f);
            Check("stopping fades the body again", Meter(10) && body.All(Faded));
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
                Check("Wisp visibility follows live revive progress", WispTracksRescue(rat, help));
                yield return Delay(help.InteractionTime * .6f + .6f);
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
