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

        yield return HubSelect("cloak-chef");
        var phantom = Exercises.Chef;
        yield return HubKey(Key.LeftShift);
        yield return CheckCloakTransition(phantom, CloakPhase.Entering);
        Check("hidden Phantom gains 30 percent acceleration without spending cooldown",
            Jobs.State(phantom).Wait == 0 &&
            CloakRules.SpeedPercent(Jobs.State(phantom), phantom.NetworkManager.ServerTime.Time) == 30);
        yield return HubKey(Key.LeftShift);
        yield return CheckCloakTransition(phantom, CloakPhase.Leaving);
        Check("Phantom starts eight seconds of recovery after becoming visible",
            Jobs.State(phantom) is { Cloak: CloakPhase.None, Cooldown: 8, Wait: > 7.5f and <= 8 });
        yield return CheckCloakBurst(phantom);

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
        yield return Delay(door.InteractionTime * .3f);
        Check("Wisp visibility follows native cage progress", WispTracksRescue(rat, door));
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
        double scanEnd = Jobs.State(chef).CueUntil + RoleRuntime.Number(ChefStyle.Listen, EchoChef.Scan);
        Check("Echo warns for 0.5s, listens for 2.5s and roots for 1.2s",
            RoleRuntime.Number(ChefStyle.Listen, EchoChef.Warning) == .5f && RoleRuntime.Number(ChefStyle.Listen, EchoChef.Scan) == 2.5f && RoleRuntime.Number(ChefStyle.Listen, EchoChef.Root) == 1.2f &&
            Jobs.State(chef).Cue == Cue.Windup &&
            !ChefSkills.RestorePracticeSkill(chef, false));
        yield return Delay(RoleRuntime.Number(ChefStyle.Listen, EchoChef.Warning) + .4f);
        Check("the first footstep opens a second strike while other rats are still being scanned",
            Jobs.State(chef).Cue == Cue.Heard && Jobs.State(chef).CueUntil == scanEnd + EchoChef.FollowWindow &&
            Jobs.State(Exercises.Mice[1]).Cue == Cue.Listening &&
            Jobs.State(rat).Cue == Cue.Detected && !ChefSkills.RestorePracticeSkill(chef, false));
        HubSnapshot("echo-scan");
        yield return HubKey(Key.G);
        Check("a heard rat stays marked after stopping and cooldown cannot be cleared", !Exercises.Moving &&
            Jobs.State(chef).Cue == Cue.Heard && !ChefSkills.RestorePracticeSkill(chef, false));
        yield return HubKey(Key.LeftShift);
        var follow = Jobs.State(chef);
        Check("Left Shift starts the second warning before the first scan would have ended",
            follow.Cue == Cue.FollowWindup && follow.CueUntil - RoleRuntime.Number(ChefStyle.Listen, EchoChef.Cast) < scanEnd &&
            follow.Cooldown == 35 && Jobs.State(rat).Cue == Cue.FollowWindup);
        yield return Delay(RoleRuntime.Number(ChefStyle.Listen, EchoChef.Cast) + .1f);
        Check("a manual follow-up roots only the heard runner", Jobs.State(rat).Cue == Cue.Rooted &&
            Exercises.Mice.Skip(1).All(other => Jobs.State(other).Cue != Cue.Rooted));

        yield return HubSelect("hunter");
        yield return Delay(.85f);
        Check("Hunter starts with clean skills after Echo", Title() && chef.IsControlled &&
            Jobs.State(chef) is { Style: ChefStyle.Hunter, Cue: Cue.None, Wait: 0 });
        yield return CheckHunterAnalysis();
        yield return HubSelect("duel");
        var skills = screen.transform.Find("RatLab Skill");
        Check("switching to the solo range clears the hunt and its marker", Title() && DuelLab.Gun &&
            !Hunt.CanAnalyze && !Hunt.Analyzed && !TrackMesh() && !HubReport() && (!skills || !skills.gameObject.activeInHierarchy));
    }

    private static AlertMessageElement HubReport() =>
        GameCanvas.instance.GetScreen<GameScreen>().AlertMessageParent.GetComponentsInChildren<AlertMessageElement>()
            .FirstOrDefault(marker => marker.Id != null && marker.Id.StartsWith("ratlab-hunt-", System.StringComparison.Ordinal));

    private static IEnumerator CheckHunterAnalysis()
    {
        var chef = Exercises.Chef;
        var runner = Exercises.Mice[0];
        double Now() => chef.NetworkManager.ServerTime.Time;
        Vector3 Position() => runner.CharacterController.transform.position;
        yield return LeaveHunterTrail(runner);
        yield return HuntKey(Key.LeftShift);
        yield return Delay(.2f);
        double until = Jobs.State(chef).HuntUntil;
        var mesh = TrackMesh();
        Check("Shift starts a 20-second hunt with visible tracks", until - Now() is > 18 and < 20 &&
            !Hunt.Analyzed && mesh && mesh.vertexCount >= 4);
        if (!mesh || mesh.vertexCount < 4)
            yield break;
        // 取实际绘制的印，先从近印范围以外瞄准；不直接填候选或调用分析。
        var print = HunterPrint(chef, mesh);
        Exercises.WatchHunterPrint(print, 1.8f);
        yield return Delay(.2f);
        Room.Trace($"Hunter prompt print={print:F3} chef={chef.CharacterController.bounds.center:F3} " +
            $"target={TrailView.Aimed?.NetworkObjectId} offered={Hunt.CanAnalyze} " +
            $"native={string.Join(",", chef.PossibleInteractables.Select(i => i.GetType().Name))}");
        Check("aiming at a reachable print offers the current Use binding without reporting",
            TrailView.Aimed == runner && Hunt.CanAnalyze && HunterPrompt(true) && !Hunt.Analyzed && !HubReport());
        yield return HuntKey(Key.LeftShift);
        Check("a second Shift leaves the same prompt, hunt and analysis opportunity intact",
            Hunt.CanAnalyze && !Hunt.Analyzed && !HubReport() && Jobs.State(chef).HuntUntil == until);
        yield return CheckHunterLevel(chef, print);

        // 对准跑道旁的空地，同层近印仍可交互，走近和看见提示都不触发报点。
        Exercises.WatchHunterPrint(print, 1.1f, .65f);
        yield return Delay(.2f);
        var ray = GameCamera.instance.Cam.ViewportPointToRay(new Vector3(.5f, .5f, 0));
        bool offCenter = ray.direction.y < 0 &&
            Mathf.Abs(ray.GetPoint((print.y - ray.origin.y) / ray.direction.y).z - print.z) > .4f;
        Check("a visible nearby print can be confirmed without precise aim or an automatic report",
            offCenter && TrailView.Aimed == runner && Hunt.CanAnalyze && HunterPrompt(true) &&
            !Hunt.Analyzed && !HubReport() && !chef.IsHoldingItem);
        CaptureTrail("hunter-use");
        int alerts = SignalAlerts.Count;
        double start = Now();
        yield return HuntKey(Key.E);
        Check("Use analyzes the offered rat once and removes the prompt", Hunt.Analyzed && !Hunt.CanAnalyze && HunterPrompt(false) &&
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
            Check($"report {n + 1} uses one silent amber paw print without a native alarm",
                SignalPin(marker) && SignalAlerts.Count == alerts &&
                marker.transform.parent.GetComponentsInChildren<AlertMessageElement>().Count(pin =>
                    pin.Id != null && pin.Id.StartsWith("ratlab-hunt-", System.StringComparison.Ordinal)) == 1);
            if (n == 2)
                yield break;
            var point = marker.WorldPos;
            float initialAlpha = PawAlpha(marker);
            if (n == 0)
                yield return HuntKey(Key.E);
            Exercises.Assist(Course.Listening);
            float limit = Time.time + .7f;
            while (Vector3.Distance(point, Position()) < .3f && Time.time < limit)
                yield return null;
            Exercises.Assist(Course.Listening);
            yield return Delay(.12f);
            Check($"report {n + 1} stays fixed while its rat moves", marker && HubReport() == marker &&
                marker.WorldPos == point && Vector3.Distance(point, Position()) > .12f && !Hunt.CanAnalyze);
            float faded = PawAlpha(marker);
            Check($"report {n + 1} fades in place ({initialAlpha:F2} to {faded:F2})",
                faded > 0f && faded < initialAlpha && SignalAlerts.Count == alerts);
            if (n == 0)
                Snapshot("hunter-report");
            yield return Delay((float)(expected + 1.85 - Now()));
            Check($"report {n + 1} clears between samples", !HubReport() && Hunt.Analyzed);
            yield return Delay((float)(expected + 2.85 - Now()));
        }
    }

    private static IEnumerator CheckHunterLevel(ChefController chef, Vector3 print)
    {
        var platform = new GameObject("Practice raised hunter floor");
        try
        {
            platform.transform.position = print - Vector3.right * 1.1f + Vector3.up * .13f;
            var box = platform.AddComponent<BoxCollider>();
            box.size = new Vector3(.95f, .2f, 1);
            Physics.SyncTransforms();
            Exercises.WatchHunterPrint(print, 1.1f);
            yield return Delay(.2f);
            var body = chef.CharacterController;
            var feet = body.bounds.center;
            feet.y = body.bounds.min.y;
            Check("the hunter is grounded above the same print with an unobstructed view",
                body.isGrounded && Physics.Raycast(feet + Vector3.up * .08f, Vector3.down, out var floor, .18f,
                    LayerMask.GetMask("Default", "DontPush"), QueryTriggerInteraction.Ignore) && floor.collider == box &&
                floor.point.y - print.y > .12f && !Physics.Linecast(GameCamera.instance.Cam.transform.position, print,
                    out _, LayerMask.GetMask("Default", "DontPush", "Cage"), QueryTriggerInteraction.Ignore));
            yield return HuntKey(Key.E);
            Check("Use cannot reach a print on a different floor", !TrailView.Aimed &&
                !Hunt.CanAnalyze && !Hunt.Analyzed && !HubReport());
        }
        finally
        {
            platform.SetActive(false);
            Object.Destroy(platform);
            Physics.SyncTransforms();
        }
    }
}

internal static partial class Exercises
{
    internal static void AimAtPrint(Vector3 point) => AimChef(point);

    internal static void WatchHunterPrint(Vector3 print, float distance, float offset = 0)
    {
        FaceChef(Floor(print - Vector3.right * distance), print + Vector3.back * offset);
        Physics.SyncTransforms();
    }
}
