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
        Session.Style = ChefStyle.Dash;
        Room.Select(Course.Listening);
        yield return Delay(.6f);
        var body = chef.CharacterController.transform;
        var position = body.position;
        var aim = body.forward;
        Check("dash starts and locks grabs", Room.TryChefSkill() && Jobs.State(chef).GripLock > 0);
        yield return Delay(.2f);
        Check("warning precedes the dash", Vector3.Distance(body.position, position) < .05f);
        yield return Delay(.65f);
        float advance = Vector3.Dot(body.position - position, aim);
        Room.Trace($"Dash: advance={advance}, waits={Jobs.State(chef).Wait}");
        Check("dash follows the original heading then restores grabbing", advance > .2f &&
            advance <= DashRules.Distance + .12f && Jobs.State(chef).GripLock == 0 && Jobs.State(chef).Wait > 28);

        Session.Style = ChefStyle.Ticket;
        Room.Select(Course.Listening);
        Exercises.Assist(Course.Listening);
        yield return Delay(.55f);
        Check("the ticket can be placed on the floor", Room.TryChefSkill());
        var paper = Object.FindFirstObjectByType<TicketPaper>();
        Check("a visible ticket remains for a stationary rat", paper && !Room.TryChefSkill());
        if (paper)
        {
            rat.TeleportTo(paper.transform.position + Vector3.up * .015f, Quaternion.identity);
            yield return Delay(.35f);
            Check("a real rat crossing tears the ticket without refunding it", !paper && Jobs.State(chef).Wait > 29);
        }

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
            aim = body.forward;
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
