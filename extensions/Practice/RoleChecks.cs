using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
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
        rat.TauntServerRpc();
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
        rat.TauntServerRpc();
        yield return Delay(.2f);
        var used = Jobs.State(rat);
        Check("wildcard F spends the drawn ability without delaying rotation",
            used.BoostUntil > rat.NetworkManager.ServerTime.Time && used.Wait > 44 && used.RotationAt == first.RotationAt);
        Snapshot("wildcard");
        yield return Delay(Mathf.Max(.01f, (float)(first.RotationAt - rat.NetworkManager.ServerTime.Time - .6)));
        Check("wildcard still holds its first draw before the deadline", Jobs.State(rat).Job == Job.Fighter);
        yield return Delay(.95f);
        var rest = Jobs.State(rat);
        Check("wildcard automatically reaches an empty turn", rest.Job == Job.None &&
            System.Math.Abs(rest.RotationAt - first.RotationAt - 30) < .15 && !Jobs.Use(rat));
        Snapshot("wildcard-rest");
        Room.Select(Course.Wildcard, job => job == Job.Magician);
        yield return Delay(.5f);
        Check("wildcard can draw swap with practice teammates", Jobs.State(rat).Job == Job.Magician);
    }

    private static IEnumerator CheckVessel(RatController body)
    {
        var game = GameManager.instance;
        Room.Select(Course.Spirit);
        yield return Delay(.6f);
        body.TauntServerRpc();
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
            Snapshot("vessel");
            yield return Delay(3.1f);
            Check("uncontrolled corpse cannot produce a second ghost", game.AllPlayerControllers.Count(
                p => p && p.IsSpawned && p is GhostController) == 1 && Projection.VesselFor(ghost) == vessel);
            var destination = vessel.CharacterController.transform.position;
            Check("F inhabits the prepared corpse", Room.ReturnSpirit(body.OwnerClientId));
            yield return Delay(.4f);
            var live = Exercises.Mice[0];
            Check("new mouse belongs to the medium, original body stays dead", live && live != body &&
                live.IsControlled && live.OwnerClientId == body.OwnerClientId && !body.IsControlled &&
                body.RatStateVar.Value == RatController.RatState.Dead && !Projection.Active &&
                (!vessel || !vessel.IsSpawned) && Vector3.Distance(destination, live.CharacterController.transform.position) < .4f);
            Check("new body retains medium cooldown", Jobs.State(live).Job == Job.Medium &&
                Jobs.State(live).Wait is > 8 and <= 10 && !Jobs.Use(live));
            Snapshot("vessel-return");
        }
        Room.Select(Course.Sprint);
        yield return Delay(.45f);
        Check("reset restores four practice rats and no ghost", game.RatControllers.Count(r => r && r.IsSpawned) == 4 &&
            Exercises.Mice[0].IsControlled && !game.AllPlayerControllers.Any(p => p && p.IsSpawned && p is GhostController));
    }
}
