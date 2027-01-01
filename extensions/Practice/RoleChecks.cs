using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.UI;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckCloak(ChefController chef, RatController rat)
    {
        Room.Select(Course.Cloak);
        DrillInput.Move = Vector2.zero;
        yield return Delay(.85f);
        var camera = GameCamera.instance.Cam;
        var target = chef.CharacterController.bounds.center;
        var point = camera.WorldToViewportPoint(target);
        var body = chef.GetComponentsInChildren<SkinnedMeshRenderer>()
            .Where(r => r.enabled && !r.forceRenderingOff).ToArray();
        Check("observer faces an unobstructed chef", rat.IsControlled && !chef.IsControlled &&
            point.z > 0 && point.x is > .25f and < .75f && point.y is > .2f and < .8f && body.Length > 0 &&
            !Physics.Linecast(camera.transform.position, target, LayerMask.GetMask("Default", "DontPush", "Cage"),
                QueryTriggerInteraction.Ignore));
        Room.Trace($"Cloak camera={camera.transform.position} target={target} viewport={point} meshes={body.Length}");

        void Phase(string name, CloakPhase expected)
        {
            var state = Jobs.State(rat);
            double elapsed = state.Cloak == CloakPhase.None ? 0 : chef.NetworkManager.ServerTime.Time - state.CloakAt;
            bool lit = chef.FlashlightLight.enabled;
            Room.Trace($"Cloak {name}: phase={state.Cloak} elapsed={elapsed:F3} light={lit} hidden={body.Count(r => r.forceRenderingOff)}");
            Check($"cloak {name} keeps the flashlight setting and masks its beam", state.Cloak == expected &&
                chef.FlashlightOnVar.Value && lit == (expected == CloakPhase.None));
            if (expected is CloakPhase.Entering or CloakPhase.Leaving)
                Check($"cloak {name} shows a partially visible body", body.Any(r => !r.forceRenderingOff &&
                    r.sharedMaterial && r.sharedMaterial.HasProperty("_BaseColor") &&
                    r.sharedMaterial.GetColor("_BaseColor").a is > .05f and < .95f));
            if (expected != CloakPhase.None)
                Check($"active scout sees a separate silhouette during {name}", LocalView.Scouting(rat) &&
                    OutlineCovers(chef) && body.All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off));
            Snapshot("cloak-" + name);
        }

        Phase("before", CloakPhase.None);
        yield return null;
        CloakStepProbe.Start();
        Check("G begins the fade only once", Room.TryChefSkill() && !Room.TryChefSkill());
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        yield return Delay(.75f);
        CloakStepProbe.Walk(true);
        Phase("entering", CloakPhase.Entering);
        yield return Delay(.95f);
        Phase("hidden", CloakPhase.Hidden);
        CloakStepProbe.Verify(2);
        Check("cloak hides the body and torch without spending cooldown", body.All(r => r.forceRenderingOff) &&
            chef.FlashlightRenderer.forceRenderingOff && Jobs.State(chef).Wait == 0);
        // 同帧先后在鼠眼和厨师身前放实体挡板，避免下一次物理步推动角色。
        var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            wall.GetComponent<MeshRenderer>().sharedMaterial = chef.FlashlightLightOff;
            wall.transform.localScale = new Vector3(3, 3, .04f);
            var eye = camera.transform.position;
            foreach (float fraction in new[] { .2f, .8f })
            {
                wall.transform.SetPositionAndRotation(Vector3.Lerp(eye, target, fraction), Quaternion.LookRotation(target - eye));
                Physics.SyncTransforms();
                LocalView.Draw();
                Check($"scout outlines the hidden chef behind a wall at {fraction:F1} without revealing the body",
                    Physics.Linecast(eye, target, out var hit, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore) &&
                    hit.collider.gameObject == wall && OutlineCovers(chef) && body.All(r => r.forceRenderingOff &&
                        r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) && !chef.FlashlightLight.enabled);
                Snapshot(fraction < .5f ? "cloak-scout-near" : "cloak-scout-far");
            }
        }
        finally
        {
            wall.SetActive(false);
            Object.Destroy(wall);
        }
        CloakStepProbe.Walk(false);
        CloakStepProbe.Verify(2);
        Check("G starts the reveal only once", Room.TryChefSkill() && !Room.TryChefSkill());
        yield return Delay(.75f);
        CloakStepProbe.Walk(true);
        Phase("leaving", CloakPhase.Leaving);
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        yield return null;
        Check("stopping the scan clears just the silhouette", !ScoutVision.Image && LocalView.Cloaked(chef) &&
            body.All(r => r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off));
        yield return Delay(.95f);
        Phase("after", CloakPhase.None);
        CloakStepProbe.Verify(5);
        CloakStepProbe.Stop();
        Check("fully visible chef is back in the scene and cooling down", body.All(r => !r.forceRenderingOff) &&
            !chef.FlashlightRenderer.forceRenderingOff && Jobs.State(chef) is { Wait: > 0 and <= 8, Cooldown: 8 } &&
            !Room.TryChefSkill());

        bool Shift()
        {
            var before = Jobs.State(chef);
            DrillInput.PressSprint = true;
            LocalView.SendAimed();
            DrillInput.PressSprint = false;
            var after = Jobs.State(chef);
            return after.Cloak != before.Cloak || after.CloakAt != before.CloakAt;
        }

        bool UseKey()
        {
            var before = Jobs.State(chef);
            LocalView.SendAimed();
            var after = Jobs.State(chef);
            return after.Cloak != before.Cloak || after.CloakAt != before.CloakAt;
        }

        // 让同一次 Use 按下同时经过技能输入和原生交互，确保只显形，不会顺手抓鼠。
        Room.Select(Course.Listening);
        yield return Delay(.45f);
        chef.CameraPositionTransform.LookAt(rat.CharacterController.bounds.center);
        yield return Delay(.25f);
        DrillInput.PressUse = true;
        Check("6 faces a grabbable rat and Use cannot start cloak", chef.IsControlled &&
            chef.PossibleInteractables.Any(i => i is RatPickupInteractable) && !UseKey());
        DrillInput.PressUse = false;
        Check("Shift starts cloak once", Jobs.State(chef).Style == ChefStyle.Cloak && Shift() && !Shift());
        DrillInput.PressUse = true;
        Check("Use cannot interrupt the fade", !UseKey());
        DrillInput.PressUse = false;
        yield return CheckCloakTransition(chef, CloakPhase.Entering);
        DrillInput.PressUse = true;
        Check("native Use reveals a hidden chef", Jobs.State(chef).Cloak == CloakPhase.Hidden && UseKey());
        yield return null;
        Check("revealing blocks repeated Use and grabbing", Jobs.State(chef).Cloak == CloakPhase.Leaving &&
            !UseKey() && !chef.HeldRat);
        DrillInput.PressUse = false;
        yield return CheckCloakTransition(chef, CloakPhase.Leaving);
        Check("no queued grab or repeat cloak on the first visible frame", !chef.HeldRat && !rat.IsHeldByChef &&
            Jobs.State(chef) is { Cloak: CloakPhase.None, Wait: > 0 and <= 8, Cooldown: 8 } && !Shift());
        yield return CheckCloakBurst(chef);
        float timeout = Time.unscaledTime + 9f;
        while (Jobs.State(chef).Wait > 0 && Time.unscaledTime < timeout)
            yield return null;
        yield return Delay(.2f);
        Check("the chef can cloak after eight seconds of recovery", Jobs.State(chef).Wait == 0 && Shift());
        yield return Delay(.85f);
        Room.Select(Course.Cloak);
        yield return Delay(.35f);
        Check("switching courses mid-cloak restores the chef", Jobs.State(rat).Cloak == CloakPhase.None &&
            body.All(r => !r.forceRenderingOff) && chef.FlashlightLight.enabled && Jobs.State(chef).Wait == 0);
        Session.Style = ChefStyle.Listen;
        DrillInput.Move = null;
    }

    private static void CheckWildcardIcons(Job draw)
    {
        static bool Shows(Transform bar, Job job)
        {
            var icon = bar?.Find("Role")?.GetComponent<RawImage>();
            return icon && icon.isActiveAndEnabled && !icon.raycastTarget &&
                RoleIcons.Find(Words.JobKey(job)) is { } art && icon.texture == art.Texture && icon.uvRect == art.Area;
        }

        var root = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill");
        var primary = root?.GetChild(0);
        Check($"wildcard main bar follows the draw ({draw})", primary &&
            (draw == Job.None ? !primary.gameObject.activeSelf : Shows(primary, draw)));
        Check($"wildcard rotation keeps its own atlas icon ({draw})", Shows(root?.GetChild(1), Job.Wildcard));
    }

    private static IEnumerator CheckCageSkills(RatController rat)
    {
        var cell = GameManager.instance.RatCage.RatTargetTransform;
        Room.Select(Course.Wildcard, job => job == Job.Scout);
        yield return Delay(.4f);
        CheckWildcardIcons(Job.Scout);

        // 此课不开搬笼，只临时画一帧可搬笼的厨师，检查共用的副条。
        var chef = Jobs.State(Exercises.Chef);
        chef.MoveWait = 0;
        NativeHud.Draw(Exercises.Chef, chef, 0);
        var bar = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill")?.GetChild(1);
        var name = bar?.Find("Skill")?.GetComponent<TMPro.TextMeshProUGUI>();
        var icon = bar?.Find("Role")?.GetComponent<RawImage>();
        Check("the chef's move cage bar clears the wildcard icon", name && name.isActiveAndEnabled &&
            name.text == NativeHud.Text["cage.name"] && (!icon || !icon.isActiveAndEnabled));
        NativeHud.Draw(rat, Jobs.State(rat), 0);
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        yield return Delay(.25f);
        var scout = Jobs.State(rat);
        float hunger = rat.HungerAmountVar.Value;
        rat.TeleportTo(cell.position, cell.rotation);
        yield return Delay(.35f);
        var caged = Jobs.State(rat);
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        var rejected = Jobs.State(rat);
        Check("solo cage placement never enables multiplayer cage hunger",
            rat.IsInCage() && scout.CageMultiplier == 0 && caged.CageMultiplier == 0 &&
            Mathf.Abs(rat.HungerAmountVar.Value - hunger) < .001f);
        Check("caging a wildcard ends scouting without changing its draw", rat.IsInCage() && scout.BoostUntil > 0 &&
            caged.Job == Job.Scout && caged.BoostUntil == 0 && caged.Wait == 0 && caged.Energy == 2.5f && !ScoutVision.Image &&
            caged.RotationAt == scout.RotationAt && rejected.BoostUntil == 0 && rejected.Energy == caged.Energy);
        Snapshot("cage-wildcard");

        Room.Select(Course.Wildcard, job => job == Job.Magician);
        rat.TeleportTo(cell.position, cell.rotation);
        yield return Delay(.45f);
        bool inCell = rat.IsInCage() && Jobs.State(rat).Job == Job.Magician;
        RoleRuntime.Press(RoleRuntime.Of(Job.Magician));
        Check("wildcard magician can still exchange a cage seat", inCell && Jobs.State(rat).Wait > 0);
        yield return Delay(.35f);
        Check("the prisoner changed without opening the door", !rat.IsInCage() && Exercises.Trapped == 1 &&
            !Exercises.Door.IsOpenVar.Value);
    }

    private static IEnumerator CheckGlidePush(RatController rat)
    {
        var step = new WaitForFixedUpdate();
        var body = rat.CharacterController;
        float normalSpeed = 0;
        foreach (bool sprint in new[] { false, true })
        {
            Room.Select(Course.Flight);
            DrillInput.Move = Vector2.zero;
            yield return Delay(.35f);
            Exercises.Assist(Course.Flight);
            // 从同一空投点起步。原版 Update 读冲刺按下沿，展翼前仍是普通空中移动。
            DrillInput.Move = Vector2.up;
            DrillInput.HoldJump = false;
            DrillInput.PressSprint = DrillInput.HoldSprint = sprint;
            yield return null;
            DrillInput.PressSprint = false;
            yield return step;
            Check($"native airborne input sprint={sprint}", rat.IsSprinting == sprint && !Movement.Gliding &&
                !rat.IsGroundedOrClimbing && body.velocity.x > 0 && body.velocity.y < 0);
            DrillInput.HoldJump = true;
            for (int i = 0; i < 20 && !Movement.Gliding; i++)
                yield return step;
            float energy = rat.SprintAmountVar.Value;
            float start = body.transform.position.x;
            const int steps = 20;
            bool continuous = Movement.Gliding;
            for (int i = 0; i < steps; i++)
            {
                yield return step;
                continuous &= Movement.Gliding && Movement.FastGlide == sprint;
            }
            float speed = (body.transform.position.x - start) / (steps * Time.fixedDeltaTime);
            float cost = (energy - rat.SprintAmountVar.Value) / (steps * Time.fixedDeltaTime);
            Room.Trace($"Glide sprint={sprint} forward={speed:F3} cost={cost:F3}");
            Check($"sustained glide advances and pays both applicable costs sprint={sprint}",
                continuous && speed > 0 && Mathf.Abs(cost - .18f - (sprint ? 1f / rat.Movement.SprintDuration : 0)) < .001f);
            if (sprint)
                Check("sprinting covers more ground in the same flight time", normalSpeed > 0 && speed > normalSpeed);
            else
                normalSpeed = speed;
            Snapshot(sprint ? "glide-sprint" : "glide");
            DrillInput.HoldJump = DrillInput.HoldSprint = false;
            DrillInput.Move = null;
        }
    }

    private static IEnumerator CheckWallClimb(RatController rat, bool sprint)
    {
        var away = Exercises.ToWall();
        var step = new WaitForFixedUpdate();
        string mode = sprint ? "climb with sprint" : "climb only";
        if (away == Vector3.zero)
        {
            Check($"{mode} has a usable wall", false);
            yield break;
        }
        try
        {
            // 先在墙脚站稳。只按方向，第一步就必须升高。
            DrillInput.Move = Vector2.zero;
            DrillInput.HoldJump = false;
            yield return Delay(.3f);
            var bounds = rat.CharacterController.bounds;
            bool near = Physics.Raycast(bounds.center, -away, out var hit, bounds.extents.x + .04f,
                LayerMask.GetMask("Default", "DontPush", "Cage"), QueryTriggerInteraction.Ignore);
            Room.Trace($"{mode} center={bounds.center} world radius={bounds.extents.x:F3} distance={hit.distance:F3}");
            Check($"{mode} starts grounded within wall reach", near && rat.IsGroundedOrClimbing &&
                !Movement.Climbing && !Movement.Gliding);
            DrillInput.Move = Vector2.up;
            rat.IsSprinting = sprint;
            float y = rat.CharacterController.transform.position.y;
            float energy = rat.SprintAmountVar.Value;
            int climbed = 0;
            const int steps = 10;
            for (int i = 0; i < steps; i++)
            {
                yield return step;
                if (i == 0)
                    Check($"{mode} first direction step climbs without jump", Movement.Climbing &&
                        rat.CharacterController.transform.position.y > y);
                if (Movement.Climbing && !Movement.Gliding)
                    climbed++;
            }
            float duration = steps * Time.fixedDeltaTime;
            float height = rat.CharacterController.transform.position.y;
            float cost = energy - rat.SprintAmountVar.Value;
            Room.Trace($"{mode} steps={climbed} rise={height - y:F3} cost={cost:F4}");
            Check($"{mode} rises at 1.2 per second", climbed == steps &&
                Mathf.Abs(height - y - 1.2f * duration) < .015f);
            Check($"{mode} pays one native sprint cost", rat.IsSprinting == sprint &&
                Mathf.Abs(cost - duration / rat.Movement.SprintDuration) < .001f);
            if (!sprint)
                Snapshot("wall-climb");

            // 松开方向时停止爬升，仍从最后的攀爬高度计算落差。
            float fallFrom = AccessTools.FieldRefAccess<RatController, float>(rat, "startJumpY");
            DrillInput.Move = Vector2.zero;
            rat.IsSprinting = false;
            yield return step;
            Check($"{mode} releasing direction ends climb and preserves fall height", !Movement.Climbing && !Movement.Gliding &&
                Mathf.Abs(fallFrom - height) < .005f &&
                Mathf.Abs(AccessTools.FieldRefAccess<RatController, float>(rat, "startJumpY") - fallFrom) < .005f);
            DrillInput.Move = Vector2.up;
            yield return step;
            Check($"{mode} direction resumes climb", Movement.Climbing);
            energy = rat.SprintAmountVar.Value;
            AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = true;
            yield return step;
            Check($"{mode} jump while climbing kicks off", !Movement.Climbing && rat.Velocity.y > 0 &&
                Vector3.Dot(rat.Velocity, away) > 0 && Mathf.Abs(energy - rat.SprintAmountVar.Value - .25f) < .001f);
            DrillInput.Move = Vector2.zero;
            float left = rat.SprintAmountVar.Value;
            yield return step;
            Check("one press cannot charge twice", rat.SprintAmountVar.Value >= left);
            if (!sprint)
                Snapshot("wall-kick");
        }
        finally
        {
            DrillInput.Move = null;
            DrillInput.HoldJump = false;
            rat.IsSprinting = false;
        }
    }

    private static IEnumerator CheckCagedSpirit(RatController rat, ChefController chef)
    {
        Room.Select(Course.Spirit);
        yield return Delay(.45f);
        rat.GetComponentInChildren<RatPickupInteractable>().PickUpRatServerRpc(new(rat), new(chef));
        yield return Delay(.65f);
        if (chef.HeldRat == rat)
            GameManager.instance.RatCage.CompleteInstantInteraction(chef);
        yield return Delay(.5f);
        Check("native cage delivery traps the medium", rat.IsInCage() && Exercises.Trapped == 1 && !chef.HeldRat);
        RoleRuntime.Press(RoleRuntime.Of(Job.Medium));
        yield return Delay(.55f);
        var spirit = Projection.Spirit;
        Check("projection leaves the body counted as a prisoner", spirit && spirit.IsControlled &&
            Projection.Body == rat && rat.IsInCage() && Exercises.Trapped == 1 && !Exercises.Door.IsOpenVar.Value);
        if (spirit)
            MoveGhost(spirit, rat.CharacterController.transform.position);
        Check("returning to the original body does not open the cage", spirit && Room.ReturnSpirit(rat.OwnerClientId) &&
            rat.IsControlled && rat.IsInCage() && !Exercises.Door.IsOpenVar.Value && Exercises.Trapped == 1);
    }

    private static IEnumerator CheckWildcard(RatController rat)
    {
        // 只开放格斗者，第二轮必为空档。仍由正式抽签和服务器时钟驱动，不跳过 30 秒。
        Room.Select(Course.Wildcard, job => job == Job.Fighter);
        double start = rat.NetworkManager.ServerTime.Time;
        var first = Jobs.State(rat);
        Check("wildcard receives an actual ability for 30 seconds", first.Job == Job.Fighter &&
            System.Math.Abs(first.RotationAt - start - 30) < .1);
        yield return Delay(.5f);
        RoleRuntime.Press(RoleRuntime.Of(Job.Fighter));
        yield return Delay(.2f);
        var used = Jobs.State(rat);
        Check("wildcard F spends the drawn ability without delaying rotation",
            used.BoostUntil > rat.NetworkManager.ServerTime.Time && used.Wait > 44 && used.RotationAt == first.RotationAt);
        CheckWildcardIcons(Job.Fighter);
        Snapshot("wildcard");
        yield return Delay(Mathf.Max(.01f, (float)(first.RotationAt - rat.NetworkManager.ServerTime.Time - .6)));
        Check("wildcard still holds its first draw before the deadline", Jobs.State(rat).Job == Job.Fighter);
        yield return Delay(.95f);
        var rest = Jobs.State(rat);
        Check("wildcard automatically reaches an empty turn", rest.Job == Job.None &&
            System.Math.Abs(rest.RotationAt - first.RotationAt - 30) < .15 && !Jobs.Use(rat));
        CheckWildcardIcons(Job.None);
        Snapshot("wildcard-rest");
        Room.Select(Course.Wildcard, job => job == Job.Magician);
        yield return Delay(.5f);
        Check("wildcard can draw swap with practice teammates", Jobs.State(rat).Job == Job.Magician);
        Room.Select(Course.Wildcard, job => job == Job.Wisp);
        yield return Delay(.5f);
        string prone = HudArt.Binding("Prone");
        string hint = HubLabel("Action");
        Check("wildcard Wisp shows the quiet step key", Jobs.State(rat).Job == Job.Wisp &&
            hint == WispLesson.MoveHint && (prone == NativeHud.Unbound ? hint == NativeHud.MissingBinding : hint.Contains(prone)));
    }

    private static IEnumerator CheckVessel(RatController body)
    {
        var game = GameManager.instance;
        Room.Select(Course.Spirit);
        yield return Delay(.6f);
        RoleRuntime.Press(RoleRuntime.Of(Job.Medium));
        yield return Delay(.45f);
        var ghost = Projection.Spirit;
        Exercises.PrepareVessel();
        yield return Delay(.35f);
        var vessel = Exercises.Vessel;
        bool available = ghost && vessel && vessel != body && vessel.IsSpawned && !vessel.IsControlled &&
            vessel.ControllingClientIdVar.Value == Exercises.VesselSeat &&
            vessel.RatStateVar.Value == RatController.RatState.Dead && Projection.VesselFor(ghost) == vessel;
        Check("Y supplies a parked native corpse near the spirit", available);
        if (available)
        {
            Check("the projecting medium sees a green outline on the eligible corpse",
                Projection.CanSeeVessels(ghost, body) && Projection.CanInhabit(vessel, body) &&
                !Projection.CanInhabit(body, body) && OutlineCovers(vessel, vessel: true));
            Snapshot("vessel");
            yield return Delay(3.1f);
            Check("uncontrolled corpse cannot produce a second ghost", game.AllPlayerControllers.Count(
                p => p && p.IsSpawned && p is GhostController) == 1 && Projection.VesselFor(ghost) == vessel);
            var destination = vessel.CharacterController.transform.position;
            float remaining = Jobs.State(ghost).Energy;
            Check("F inhabits the prepared corpse", Room.ReturnSpirit(body.OwnerClientId));
            float returnedAt = Time.time;
            yield return Delay(.4f);
            var live = Exercises.Mice[0];
            Check("new mouse belongs to the medium, original body stays dead", live && live != body &&
                live.IsControlled && live.OwnerClientId == body.OwnerClientId && !body.IsControlled &&
                body.RatStateVar.Value == RatController.RatState.Dead && !Projection.Active && !ScoutVision.Image &&
                (!vessel || !vessel.IsSpawned) && Vector3.Distance(destination, live.CharacterController.transform.position) < .4f);
            var paid = Jobs.State(live);
            float refilled = remaining + (Time.time - returnedAt) / 3f;
            Check("the new body refills immediately from the previous reserve",
                paid.Job == Job.Medium && paid.Wait == 0 && paid.Cooldown == 0 && remaining >= 4 &&
                remaining < 13 && Mathf.Abs(paid.Energy - refilled) < .01f);
            Snapshot("vessel-return");
            RoleRuntime.Press(RoleRuntime.Of(Job.Medium));
            var again = Projection.Spirit;
            Check("the medium can project again with the new body's reserve", again && again.IsControlled &&
                Projection.Body == live && Mathf.Abs(Jobs.State(again).Energy - paid.Energy) < .01f);
        }
        Room.Select(Course.Sprint);
        yield return Delay(.45f);
        Check("reset restores four practice rats and no ghost", game.RatControllers.Count(r => r && r.IsSpawned) == 4 &&
            Exercises.Mice[0].IsControlled && !game.AllPlayerControllers.Any(p => p && p.IsSpawned && p is GhostController));
    }
}
