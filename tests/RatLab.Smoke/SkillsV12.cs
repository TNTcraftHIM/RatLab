using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckKitchenSkills()
    {
        SeatPlayers(4, 4);
        EnterLobby(850);
        var switches = RatJobs.Concat(new[] { Job.Wildcard }).ToDictionary(job => job, job => JobSwitch(job).Value);
        foreach (var job in switches.Keys)
            JobSwitch(job).Value = job is Job.Bowl or Job.Spring;
        StartRound(850.5f);
        var drawn = Game.RatControllers.Select(rat => Last(rat).Job).ToArray();
        Require(drawn.Count(job => job == Job.Bowl) == 1 && drawn.Count(job => job == Job.Spring) == 1 &&
            drawn.Count(job => job == Job.None) == 2, "spare slots cannot duplicate either new job");
        foreach (var pair in switches)
            JobSwitch(pair.Key).Value = pair.Value;

        EnterLobby(850.75f);
        var lineup = new[] { Job.Bowl, Job.Spring, Job.None, Job.None };
        StartRound(851, lineup, ChefStyle.Dash);
        var bowl = Runner;
        var spring = Fighter;
        var ordinary = Scout;
        bowl.EnteredObject = new Component();
        bowl.SyncedVelocity.Value = new Vector3(2);
        spring.IsGroundedVar.Value = false;
        UiProbe.AllowSceneEffect = false;
        int before = Bus.Sent.Count;
        bowl.TauntServerRpc();
        spring.TauntServerRpc();
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before, "failed scene checks do not publish a bowl, springboard or dash");
        Tick(851.5f);
        Require(Last(bowl).Wait == 0 && Last(spring).Wait == 0 && Last(Chef).Wait == 0 && Last(Chef).GripLock == 0,
            "failed skills spend no cooldown and cannot block grabs");

        UiProbe.AllowSceneEffect = true;
        spring.IsGroundedVar.Value = true;
        before = Bus.Sent.Count;
        ordinary.TauntServerRpc();
        Request(spring.OwnerClientId, 0);
        Bus.Inject(spring.OwnerClientId, DecoyRequest(45));
        var food = Chef.HoldCheese(850);
        Request(Chef.OwnerClientId, 0);
        food.Drop(Chef);
        Require(Bus.Sent.Count == before, "ordinary taunts, wrong-role requests and a full-handed dash are rejected");

        bowl.caged = spring.caged = true;
        Tick(851.75f);
        before = Bus.Sent.Count;
        bowl.TauntServerRpc();
        spring.TauntServerRpc();
        Require(Bus.Sent.Count == before && Last(bowl).Wait == 0 && Last(spring).Wait == 0,
            "the cage blocks both a valid bowl exit and a clear springboard site without spending either skill");
        bowl.caged = spring.caged = false;
        Tick(852);
        bowl.TauntServerRpc();
        Require(Last(bowl).Job == Job.Bowl && Last(bowl).Wait == 18 && Last(bowl).Cooldown == 18 &&
            Last(spring).Wait == 0, "a successful bowl slide starts only its own eighteen-second cooldown");
        before = Bus.Sent.Count;
        spring.TauntServerRpc();
        var board = KitchenCast(before, EffectKind.Springboard, spring);
        Require(Last(spring).Job == Job.Spring && Last(spring).Wait == 25 && Last(spring).Cooldown == 25 &&
            Last(ordinary).Wait == 0, "placing a springboard spends twenty-five seconds for its owner alone");
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        var dash = KitchenCast(before, EffectKind.Dash, Chef);
        var listener = Snapshot(ordinary);
        ordinary.Grab(Chef);
        Require(!ordinary.IsHeldByChef && Last(Chef).Style == ChefStyle.Dash && Last(Chef).GripLock > 0 &&
            Last(Chef).Wait == 30 && Last(Chef).Cooldown == 30, "dash spends the chef cooldown and immediately blocks grabs");
        // A later frame bypasses the native same-frame taunt filter and exercises the host cooldowns.
        Tick(852.125f);
        before = Bus.Sent.Count;
        bowl.TauntServerRpc();
        spring.TauntServerRpc();
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before, "a repeated slide, springboard or dash produces no second cast or state update");
        Tick(853);
        ordinary.Grab(Chef);
        Require(ordinary.IsHeldByChef && Last(Chef).GripLock == 0 && Last(Chef).Wait == 29,
            "grabbing recovers while dash is still cooling down");
        ordinary.pickup.DropRatServerRpc(new(ordinary), new(Chef));

        Tick(869.875f);
        before = Bus.Sent.Count;
        bowl.TauntServerRpc();
        Require(Bus.Sent.Count == before && Last(bowl).Wait == .125f, "the bowl cannot slide before eighteen seconds");
        Tick(870);
        bowl.TauntServerRpc();
        Require(Last(bowl).Wait == 18 && Last(spring).Wait == 7, "the bowl reopens exactly at eighteen seconds");
        Tick(876.875f);
        before = Bus.Sent.Count;
        spring.TauntServerRpc();
        Require(Bus.Sent.Count == before && Last(spring).Wait == .125f, "the springboard cannot be placed early");
        Tick(877);
        spring.TauntServerRpc();
        KitchenCast(before, EffectKind.Springboard, spring);
        Require(Last(spring).Wait == 25 && Last(bowl).Wait == 11, "the springboard reopens exactly at twenty-five seconds");
        Tick(881.875f);
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == .125f, "a second dash cannot start early");
        Tick(882);
        Request(Chef.OwnerClientId, 0);
        KitchenCast(before, EffectKind.Dash, Chef);
        Require(Last(Chef).Wait == 30 && Last(Chef).GripLock > 0, "dash can start again at thirty seconds");

        Time.time = 852;
        AsGuest(ordinary, messages =>
        {
            UiProbe.LastActor = 0;
            messages.Inject(0, board);
            Require(UiProbe.LastActor == spring.NetworkObjectId && Almost(JumpStep(ordinary), .14f),
                "the client receives the springboard and can borrow one enhanced jump");
            messages.Inject(0, board);
            Require(Almost(JumpStep(ordinary), .1f), "a duplicate board packet cannot refresh a spent jump");
            messages.Inject(0, dash);
            Require(UiProbe.LastActor == Chef.NetworkObjectId, "the client receives the dashing chef's identity");
        }, listener);

        EnterLobby(882.125f);
        Skill(nameof(Tuning.BowlCd)).Value = 7;
        Skill(nameof(Tuning.SpringCd)).Value = 9;
        StartRound(882.25f, lineup, ChefStyle.Ticket);
        Skill(nameof(Tuning.BowlCd)).Value = 18;
        Skill(nameof(Tuning.SpringCd)).Value = 25;
        Require(Last(bowl).Wait == 0 && Last(spring).Wait == 0 && Last(Chef).Wait == 0 && Last(Chef).GripLock == 0,
            "the next round clears both rat cooldowns, the chef cooldown and the unfinished dash lock");
        ordinary.Grab(Chef);
        Require(ordinary.IsHeldByChef, "a new round releases the previous dash grab restriction");
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        ordinary.pickup.DropRatServerRpc(new(ordinary), new(Chef));
        UiProbe.AllowSceneEffect = false;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == 0, "carrying a rat or failing placement cannot spend a ticket");
        UiProbe.AllowSceneEffect = true;
        bowl.TauntServerRpc();
        spring.TauntServerRpc();
        Require(Last(bowl).Wait == 7 && Last(spring).Wait == 9, "both new skills use the cooldowns locked at round start");
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        KitchenCast(before, EffectKind.Ticket, Chef);
        Require(Last(Chef).Style == ChefStyle.Ticket && Last(Chef).Wait == 30 && Last(Chef).GripLock == 0,
            "a successful ticket spends the chef cooldown without blocking grabs");
        Tick(882.375f);
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before, "a duplicate request cannot place another ticket");
        Tick(912.125f);
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == .125f, "ticket cooldown cannot end early");
        Tick(912.25f);
        Request(Chef.OwnerClientId, 0);
        var ticket = KitchenCast(before, EffectKind.Ticket, Chef);
        Require(Last(Chef).Wait == 30, "a new ticket can be placed at the thirty-second boundary");

        AsGuest(ordinary, messages =>
        {
            UiProbe.LastActor = 0;
            messages.Inject(0, board);
            messages.Inject(0, dash);
            messages.Inject(spring.OwnerClientId, ticket);
            Require(UiProbe.LastActor == 0, "a prior round's effects and a peer's ticket are ignored");
            messages.Inject(0, ticket);
            Require(UiProbe.LastActor == Chef.NetworkObjectId, "a server ticket reaches the guest");
            // Only the receive boundary is under test here. Scene contact is outside the simulated world.
            var torn = (byte[])ticket.Clone();
            UiProbe.LastActor = 0;
            BitConverter.GetBytes((int)EffectKind.Springboard + 1).CopyTo(torn, sizeof(uint));
            messages.Inject(0, torn);
            Require(UiProbe.LastActor == 0, "an unknown effect beyond the v13 range cannot reach the scene");
            BitConverter.GetBytes((int)EffectKind.Torn).CopyTo(torn, sizeof(uint));
            messages.Inject(0, torn);
            Require(UiProbe.LastActor == Chef.NetworkObjectId, "the guest accepts a server tear notice");
        });
        bowl.EnteredObject = null;
    }

    private static float JumpStep(RatController rat)
    {
        rat.Velocity = default;
        rat.TapJump();
        rat.PhysicsTick();
        return rat.CharacterController.AppliedStep.y;
    }

    private static void CheckSpringCage()
    {
        // A medium can use its own skill from a cage. Borrowing a board still requires a free rat.
        var jobs = new[] { Job.Medium, Job.Spring, Job.None, Job.None };
        SeatPlayers(4, 4);
        EnterLobby(924);
        StartRound(925, jobs, ChefStyle.Listen);
        Fighter.TauntServerRpc();
        Runner.caged = true;
        Require(Almost(JumpStep(Runner), .1f), "the cage prevents borrowing even for a medium");
        Runner.caged = false;
        Physics.Wall = true;
        Require(Almost(JumpStep(Runner), .1f), "a wall blocks the jump without consuming the board");
        Physics.Wall = false;
        Require(Almost(JumpStep(Runner), .14f) && Almost(JumpStep(Runner), .1f),
            "the first unobstructed jump adds forty percent exactly once");

        StartRound(926, jobs, ChefStyle.Listen);
        Fighter.TauntServerRpc();
        Fighter.caged = true;
        int before = Bus.Sent.Count;
        Draw();
        Draw();
        var cancelled = Effects(before, EffectKind.Springboard);
        Require(cancelled.Select(m => m.Id).OrderBy(id => id).SequenceEqual(Net.ConnectedClientsIds.Where(id => id != Net.LocalClientId)
            .OrderBy(id => id)) && cancelled.All(m => m.Cast.Actor == Fighter.NetworkObjectId && m.Cast.Yaw == -1),
            "caging the source withdraws the board once for each guest");
        Fighter.caged = false;
        Require(Almost(JumpStep(Runner), .1f), "release does not revive the withdrawn board");
    }

    private static byte[] KitchenCast(int before, EffectKind kind, PlayerController actor)
    {
        var casts = Effects(before, kind);
        Require(casts.Select(item => item.Id).OrderBy(id => id).SequenceEqual(Net.ConnectedClientsIds
            .Where(id => id != Net.LocalClientId).OrderBy(id => id)) &&
            casts.All(item => item.Cast.Actor == actor.NetworkObjectId), $"one {kind} cast per guest with the correct actor");
        return casts.Single(item => item.Id == Scout.OwnerClientId).Bytes;
    }
}
