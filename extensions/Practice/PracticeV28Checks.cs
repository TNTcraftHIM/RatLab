using System.Collections;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckHubV28()
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var rat = Exercises.Mice[0];
        var door = Exercises.Door;
        bool Alert()
        {
            var glow = screen.GetComponentInChildren<ScoutAlert>();
            return glow && glow.isActiveAndEnabled && glow.canvasRenderer.GetAlpha() > .01f;
        }
        bool Title() => HubLabel("Course/Title") == PracticeCatalog.Current?.Title;

        yield return HubSelect("sprint");
        yield return Delay(.6f);
        yield return HubKey(Key.F);
        var group = Object.FindAnyObjectByType<FieldEffects>();
        var skill = Jobs.State(rat);
        Check("the six-decoy lesson starts the live three-second skill in first person", Title() &&
            skill.Job == Job.Trickster && skill.BoostUntil - rat.NetworkManager.ServerTime.Time is > 2.5 and <= 3 &&
            skill.Wait > 29 && group && DecoyRoutes(group).All(t => t) && rat.InFirstPerson() &&
            !TrickLesson.Experimental && !Jobs.RestorePracticeSkill(rat, false));
        HubSnapshot("six-decoys");
        yield return HubKey(Key.R);
        Check("retry clears all decoys and readies the same skill", !group && Title() &&
            Jobs.State(rat) is { Job: Job.Trickster, Wait: 0, BoostUntil: 0 });

        yield return HubSelect("rescue");
        yield return Delay(.65f);
        Check("the visible scout gets an alert without spending reserve", Title() && Alert() &&
            Jobs.State(rat) is { Job: Job.Scout, BoostUntil: 0 });
        HubSnapshot("scout-alert");
        yield return HubKey(Key.G);
        yield return Delay(.65f);
        Check("the bookcase blocks the passive scout alert", !Alert());
        yield return HubKey(Key.R);
        yield return Delay(.65f);
        Check("retry places the scout in sight again", Alert());

        yield return HubSelect("wisp");
        yield return Delay(.75f);
        Check("changing to Wisp clears the scout edge and restores the cage door", !Alert() && Title() &&
            Exercises.Trapped == 2 && rat.PossibleInteractables.Contains(door) && !door.IsOpenVar.Value);
        door.StartInteract(rat);
        yield return Delay(.25f);
        Check("Wisp reveals throughout the native cage timer", Wisp.Reading(rat) &&
            door.InteractingPlayer == rat && door.IsTimingVar.Value && Wisp.Opacity(rat) == 1);
        yield return Delay(door.InteractionTime);
        Check("Wisp finishes opening the native door and stops reading",
            door.IsOpenVar.Value && !door.IsTimingVar.Value && !Wisp.Reading(rat));
        yield return Delay(2.1f);
        Check("both partners escape and Wisp fades again", Exercises.Trapped == 0 && Wisp.Opacity(rat) < .15f);
        HubSnapshot("wisp-open");

        yield return HubSelect("listen");
        yield return Delay(.65f);
        var chef = Exercises.Chef;
        Check("Echo replaces the Wisp HUD and light", Title() && !GameObject.Find("RatLab Wisp light") &&
            !WispLesson.Preview && chef.IsControlled);
        yield return HubKey(Key.LeftShift);
        Check("Echo warns before it listens", Jobs.State(chef).Cue == Cue.Windup &&
            !ChefSkills.RestorePracticeSkill(chef, false));
        yield return Delay(Listen.Windup + .4f);
        Check("the scan hears the running rat before a second strike is allowed", Jobs.State(chef).Cue == Cue.Listening &&
            Jobs.State(rat).Cue == Cue.Detected && !ChefSkills.RestorePracticeSkill(chef, false));
        HubSnapshot("echo-scan");
        yield return HubKey(Key.G);
        yield return Delay(Listen.ScanSeconds);
        Check("a heard rat stays marked after stopping and cooldown cannot be cleared", !Exercises.Moving &&
            Jobs.State(chef).Cue == Cue.Heard && !ChefSkills.RestorePracticeSkill(chef, false));
        yield return HubKey(Key.LeftShift);
        yield return Delay(Listen.FollowWindup + .1f);
        Check("a manual follow-up roots only the heard runner", Jobs.State(rat).Cue == Cue.Rooted &&
            Exercises.Mice.Skip(1).All(other => Jobs.State(other).Cue != Cue.Rooted));

        yield return HubSelect("hunter");
        yield return Delay(.85f);
        Check("Hunter starts with clean skills after Echo", Title() && chef.IsControlled &&
            Jobs.State(chef) is { Style: ChefStyle.Hunter, Cue: Cue.None, Wait: 0 });
        yield return CheckHubAnalysis();
        yield return HubSelect("duel");
        var skills = screen.transform.Find("RatLab Skill");
        Check("switching to the solo range clears the hunt and its marker", Title() && DuelLab.Gun &&
            !Hunt.Analyzed && !TrackMesh() && !HubReport() && (!skills || !skills.gameObject.activeInHierarchy));
    }

    private static AlertMessageElement HubReport() =>
        GameCanvas.instance.GetScreen<GameScreen>().AlertMessageParent.GetComponentsInChildren<AlertMessageElement>()
            .FirstOrDefault(marker => marker.Id != null && marker.Id.StartsWith("ratlab-hunt-", System.StringComparison.Ordinal));

    private static IEnumerator CheckHubAnalysis()
    {
        var chef = Exercises.Chef;
        var runner = Exercises.Mice[0];
        double Now() => chef.NetworkManager.ServerTime.Time;
        Vector3 Position() => runner.CharacterController.transform.position;
        yield return HubKey(Key.LeftShift);
        yield return Delay(.2f);
        double until = Jobs.State(chef).HuntUntil;
        var mesh = TrackMesh();
        Check("Shift starts a 20-second hunt with visible tracks", until - Now() is > 18 and < 20 &&
            !Hunt.Analyzed && mesh && mesh.vertexCount >= 4);
        if (!mesh || mesh.vertexCount < 4)
            yield break;
        if (Exercises.Moving)
            Exercises.Assist(Course.Listening);
        yield return Delay(.25f);
        // 从实际渲染的印取中心。只调整练习相机，仍由准星和原版 Shift 判定归属。
        if (!mesh || mesh.vertexCount < 4)
        {
            Check("a visible print survives until aim", false);
            yield break;
        }
        var vertices = mesh.vertices;
        Exercises.AimAtPrint((vertices[0] + vertices[2]) * .5f);
        yield return null;
        yield return null;
        Check("the crosshair selects the running rat's own print", TrailView.Aimed == runner);
        double start = Now();
        yield return HubKey(Key.LeftShift);
        Check("a second Shift analyzes instead of starting a new hunt", Hunt.Analyzed &&
            Jobs.State(chef).HuntUntil == until && !ChefSkills.RestorePracticeSkill(chef, false));
        if (!Hunt.Analyzed)
            yield break;
        for (int n = 0; n < 3; n++)
        {
            double expected = start + n * 3;
            while (!HubReport() && Now() < expected + .5)
                yield return null;
            var marker = HubReport();
            Check($"report {n + 1} marks the runner at {3 * n}s", marker &&
                marker.Id.StartsWith($"ratlab-hunt-{runner.NetworkObjectId}-", System.StringComparison.Ordinal) &&
                marker.MaxTime is > 1.25f and <= 1.5f && System.Math.Abs(Now() - expected) < .35 &&
                Vector3.Distance(marker.WorldPos, Position()) < .08f);
            if (!marker)
                yield break;
            if (n == 2)
                yield break;
            var point = marker.WorldPos;
            Exercises.Assist(Course.Listening);
            yield return Delay(.48f);
            Exercises.Assist(Course.Listening);
            if (n == 0)
                yield return HubKey(Key.LeftShift);
            Check($"report {n + 1} stays fixed while its rat moves", marker && HubReport() == marker &&
                marker.WorldPos == point && Vector3.Distance(point, Position()) > .12f);
            yield return Delay((float)(expected + 1.85 - Now()));
            Check($"report {n + 1} clears between samples", !HubReport() && Hunt.Analyzed);
            yield return Delay((float)(expected + 2.85 - Now()));
        }
    }
}

internal static partial class Exercises
{
    internal static void AimAtPrint(Vector3 point) => AimChef(point);
}
