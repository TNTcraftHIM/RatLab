using System.Collections;
using System.Collections.Generic;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckKitchenSkills(ChefController chef, RatController rat)
    {
        var step = new WaitForFixedUpdate();
        DrillInput.Move = Vector2.zero;
        Session.Style = ChefStyle.Listen;
        var body = chef.CharacterController.transform;
        // 对照完全相同的起点和原版移动步数。陪练只模拟阵容席位，真实抓持和移动仍走游戏。
        var seats = new Dictionary<ulong, Job>();
        for (ulong id = 1; id <= 12; id++)
            seats[id] = Job.None;
        var styles = new Dictionary<ulong, ChefStyle> { [chef.OwnerClientId] = ChefStyle.None };
        float baseline = 0;
        foreach (bool quick in new[] { false, true })
        {
            Room.Select(Course.Listening);
            Exercises.Assist(Course.Listening);
            Jobs.Start(seats, styles, quickCarry: quick);
            yield return Delay(.55f);
            var grip = rat.GetComponentInChildren<RatPickupInteractable>();
            grip.PickUpRatServerRpc(new(rat), new(chef));
            yield return Delay(.2f);
            Check("native carry acquired", chef.HeldRat == rat && LocalView.CarryBoost(chef) == (quick ? 35 : 0));
            var start = body.position;
            var initial = chef.Acceleration;
            var aim = body.forward;
            DrillInput.Move = Vector2.up;
            for (int n = 0; n < 12; n++)
                yield return step;
            DrillInput.Move = Vector2.zero;
            float travel = Vector3.Dot(body.position - start, aim);
            Room.Trace($"Carry: quick={quick} advance={travel}");
            if (!quick)
                baseline = travel;
            else
                Check("faster delivery with the original controller", baseline > .05f && travel > baseline * 1.2f);
            grip.DropRatServerRpc(new(rat), new(chef));
            Check("release removes the bonus and restores native acceleration", !chef.HeldRat &&
                LocalView.CarryBoost(chef) == 0 && chef.Acceleration == initial);
        }
        DrillInput.Move = null;
    }
}
