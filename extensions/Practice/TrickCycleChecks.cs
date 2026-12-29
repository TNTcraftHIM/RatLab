using System.Collections;
using System.Linq;
using RatLab.Advanced;
using TMPro;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static bool OriginalTrickView(RatController rat)
    {
        var view = GameCamera.instance;
        float fov = rat.IsSprinting ? view.FirstPersonSprintingRatFov : view.FirstPersonRatFov;
        return rat.InFirstPerson() && rat.InFirstPersonVar.Value && rat.IsControlled &&
            !view.ThirdPersonSpotlight.enabled && view.Cam.cullingMask == view.RatMask.value &&
            Mathf.Abs(view.Cam.fieldOfView - fov) < .2f &&
            Vector3.Distance(view.transform.position, rat.FirstPersonCameraPosition.position) < .1f;
    }

    private static IEnumerator CheckTrickCycle()
    {
        var rat = Exercises.Mice[0];
        var canvas = GameCanvas.instance;
        var prior = DrillInput.Move;
        var practice = canvas.GetScreen<GameScreen>().transform.Find("Room practice");
        bool Label(string path, string text)
        {
            var node = practice.Find(path)?.GetComponent<TextMeshProUGUI>();
            return node && node.isActiveAndEnabled && node.text.Contains(text);
        }
        bool Ready(TrickMode mode) => TrickLesson.Mode == mode && OriginalTrickView(rat) &&
            !DecoyBurst.Active && !MirrorSwapLesson.Active && Label("Course/Title", TrickLesson.Title) &&
            Label("Controls", TrickLesson.Controls) && Label("Goal", HudArt.Binding("Taunt"));
        try
        {
            DrillInput.Move = Vector2.zero;
            Room.Select(Course.Sprint);
            Exercises.PlaceDecoyTrial(rat);
            yield return Delay(.5f);
            Check("original lesson shows F and G with native skill", Ready(TrickMode.Original) &&
                Room.ShowSkills && Jobs.State(rat).Job == Job.Trickster);
            rat.TauntServerRpc();
            var original = Object.FindAnyObjectByType<FieldEffects>();
            Check("the live skill creates six decoys in first person", DecoyRoutes(original).All(t => t) &&
                rat.InFirstPerson() && Jobs.State(rat).Wait > 0);
            TrickLesson.Next();
            yield return Delay(.55f);
            Check("G switches original to A and clears previous cooldown", !original && Ready(TrickMode.MirrorSwap) &&
                !Room.ShowSkills && Jobs.State(rat) is { Job: Job.None, Wait: 0 });
            DrillInput.PressTaunt = true;
            yield return null;
            DrillInput.PressTaunt = false;
            yield return Delay(.18f);
            Check("A uses native taunt input and follows the rat", MirrorSwapLesson.Active && !rat.InFirstPerson());
            TrickLesson.Next();
            yield return Delay(.55f);
            Check("G switches live A to B in first person", Ready(TrickMode.DecoyBurst) && !Room.ShowSkills);
            DrillInput.PressTaunt = true;
            yield return null;
            DrillInput.PressTaunt = false;
            yield return Delay(.16f);
            Check("B has an unobstructed view of the running group", DecoyBurst.Active && !rat.InFirstPerson() &&
                GameCamera.instance.Cam.cullingMask != 0);
            Snapshot("decoy-burst-spread");
            canvas.SetScreen<PauseScreen>();
            yield return null;
            yield return null;
            Check("pause clears all B decoys and camera", !DecoyBurst.Active && !DecoyBurst.View && rat.InFirstPerson());
            canvas.SetScreen<GameScreen>();
            yield return Delay(.5f);
            rat.TauntServerRpc();
            Check("B remains usable after pause", DecoyBurst.Active);
            TrickLesson.Next();
            yield return Delay(.5f);
            Check("G returns to the ordinary first-person skill", Ready(TrickMode.Original) && Room.ShowSkills &&
                Jobs.State(rat) is { Job: Job.Trickster, Wait: 0 });
        }
        finally
        {
            if (canvas && canvas.CurrentScreen is PauseScreen)
                canvas.SetScreen<GameScreen>();
            DrillInput.Move = prior;
            DrillInput.PressTaunt = false;
            Room.Select(Course.Sprint);
        }
    }
}
