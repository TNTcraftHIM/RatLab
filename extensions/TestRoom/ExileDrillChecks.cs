using System.Collections.Generic;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static IEnumerable<object> CheckExiler(bool retry)
    {
        var chef = Exercises.Chef;
        var rat = ExileDrill.Target;
        var ring = AccessTools.Field(typeof(Exile), "_ring");
        ExileRing Ring() => (ExileRing)ring.GetValue(null);
        Require(ExileDrill.Active && chef.IsControlled && !chef.IsHoldingItem && rat && !rat.IsControlled &&
            !ExileDrill.Participant && Exile.Idle && !Ring().Live && ExileCourse.Rope == null && ExileCourse.Orders == null &&
            Jobs.State(chef) is { Style: ChefStyle.Exile, Wait: 0 }, "Exiler starts in the restaurant before casting");

        // 瞄准陪练跑道的一段空地。两次都由冲刺键落圈，第二次保持空圈等它消失。
        var feet = chef.CharacterController.bounds;
        var mouse = rat.CharacterController;
        var spot = mouse.bounds.center + Vector3.right * .8f;
        spot.y = mouse.bounds.min.y;
        Exercises.FaceChef(feet.center - Vector3.up * feet.extents.y, spot);
        yield return new WaitForSecondsRealtime(.35f);
        Require(Exile.CanDrop(chef), "the Exiler can aim at the floor beside the runner");
        foreach (var wait in RoomChecks.TestSprintTap())
            yield return wait;
        var drop = Ring();
        var move = LayoutDrills.Flat(new Vector3(drop.X, drop.Y, drop.Z) - mouse.bounds.center);
        float waitAtDrop = Jobs.State(chef).Wait;
        Require(drop.Live && Exile.Idle && chef.IsControlled && waitAtDrop > 0 &&
            move.magnitude > Exiler.RingRadius + ExileAim.Radius(mouse), "Shift leaves a live ring outside the rat's reach");
        float limit = Time.realtimeSinceStartup + 2f;
        if (retry)
        {
            while (Ring().Live && Time.realtimeSinceStartup < limit)
                yield return null;
            float left = Jobs.State(chef).Wait;
            Require(!Ring().Live && chef.IsControlled && !rat.IsControlled && Exile.Idle &&
                left > 0 && left <= waitAtDrop * .5f,
                "an empty ring expires and halves the remaining cooldown without changing seats");
            yield break;
        }

        // 只推动陪练进入圈，不指定命中者、挑战类型、胜负或回场位置。
        float hunger = rat.HungerAmountVar.Value;
        mouse.Move(move);
        var home = mouse.transform.position;
        Physics.SyncTransforms();
        while (ExileCourse.Rope == null && ExileCourse.Orders == null && Time.realtimeSinceStartup < limit)
            yield return null;
        var trial = Exile.State;
        Require(!Ring().Live && trial.Valid && trial.Rat == rat.NetworkObjectId && trial.Chef == chef.NetworkObjectId &&
            ExileDrill.Participant == rat && rat.IsControlled && !chef.IsControlled &&
            Round.ControlledPlayer(ExileDrill.ChefSeat) == chef && Round.ControlledPlayer(rat.OwnerClientId) == rat &&
            LayoutDrills.Flat(mouse.transform.position - ExileStage.Spawn).magnitude < .5f &&
            (trial.Kind == ExileKind.Rope ? ExileCourse.Rope is { Gap: true, Pace: RopePace.Fast } :
                trial.Kind == ExileKind.Order && ExileCourse.Orders?.Memory == trial.Memory),
            "walking into the ring starts the matching live challenge on the selected rat");

        // 不操作：跳缝会跌落，方向题会失败或超时。回场、扣饱食度和交还控制都须由正式结算触发。
        limit = Time.realtimeSinceStartup + Exiler.Seconds + 3f;
        while (ExileDrill.Participant && Time.realtimeSinceStartup < limit)
            yield return null;
        Require(Exile.Idle && !ExileDrill.Participant && chef.IsControlled && !rat.IsControlled &&
            ExileCourse.Rope == null && ExileCourse.Orders == null && rat.HungerAmountVar.Value < hunger &&
            LayoutDrills.Flat(mouse.transform.position - home).magnitude < .15f,
            "a failed trial returns the rat to its entry point, charges hunger and restores the chef");
    }
}
