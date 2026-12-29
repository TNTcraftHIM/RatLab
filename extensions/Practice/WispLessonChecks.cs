using System.Collections;
using System.Linq;
using RatLab.Advanced;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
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
        var copy = new API.TextTable(typeof(Room), "hud");
        bool Meter(int percent)
        {
            var root = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill/Ability");
            var value = root ? root.Find("Time")?.GetComponent<TextMeshProUGUI>() : null;
            var gauge = root ? root.Find("Reserve")?.GetComponent<SlicedFilledImage>() : null;
            Room.Trace($"Wisp meter expected={percent}% actual={value?.text} fill={gauge?.fillAmount:F3} " +
                $"velocity={rat.SyncedVelocity.Value.magnitude:F3} timing={Wisp.Reading(rat)}");
            return value && value.isActiveAndEnabled && gauge && gauge.isActiveAndEnabled &&
                value.text == copy.Format("wisp.visibility", percent) &&
                Mathf.Abs(gauge.fillAmount - percent / 100f) < .01f;
        }

        try
        {
            DrillInput.Move = Vector2.zero;
            yield return new WaitForSecondsRealtime(.75f);
            Check("Wisp at rest has a 10% meter and the original cage interaction",
                Jobs.State(rat).Job == Job.Wisp && rat.IsControlled && rat.InFirstPerson() &&
                rat.PossibleInteractables.Contains(door) && !Wisp.Reading(rat) && Meter(10));
            HubSnapshot("wisp-start");
            door.StartInteract(rat);
            yield return new WaitForSecondsRealtime(.22f);
            Check("Wisp opening the cage is fully visible", door.IsTimingVar.Value &&
                Wisp.Reading(rat) && Wisp.Opacity(rat) == 1f && Meter(100));
            HubSnapshot("wisp");
            door.StopInteract(rat);
            yield return new WaitForSecondsRealtime(.6f);
            Check("Wisp fades on release without opening the cage", !door.IsTimingVar.Value &&
                !door.IsOpenVar.Value && !Wisp.Reading(rat) && Meter(10));

            yield return HubTool(PracticeTools.Count - 2);
            yield return new WaitForSecondsRealtime(.9f);
            var meshes = rat.AllVisuals.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            bool Faded(SkinnedMeshRenderer part) => part && part.sharedMaterial &&
                part.sharedMaterial.HasProperty(FadedLit.Tint) && part.sharedMaterial.GetColor(FadedLit.Tint).a < .2f;
            Check("Wisp preview fades the controlled rat in third person",
                WispLesson.Preview && !rat.InFirstPerson() && rat.CanControlCharacter() && meshes.Any(Faded) &&
                Meter(10) && HubLabel("Goal").Contains("10%"));
            HubSnapshot("wisp-preview");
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
                yield return new WaitForSecondsRealtime(.24f);
                Check("Wisp becomes fully visible during revival", help.IsTimingVar.Value &&
                    Wisp.Reading(rat) && Meter(100));
                yield return new WaitForSecondsRealtime(help.InteractionTime + .55f);
                Check("Wisp fades again after a completed revival", !partner.IsStunnedOrDead() &&
                    !help.IsTimingVar.Value && !Wisp.Reading(rat) && Meter(10));
            }
        }
        finally
        {
            DrillInput.Move = previous;
            if (Room.Current == Course.Wisp)
                Room.Assist(Key.T);
        }
    }
}
