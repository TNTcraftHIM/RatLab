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
            JobSwitch(job).Value = job == Job.Puppeteer;
        StartRound(850.5f);
        var drawn = Game.RatControllers.Select(rat => Last(rat).Job).ToArray();
        Require(drawn.Count(job => job == Job.Puppeteer) == 1 && drawn.Count(job => job == Job.None) == 3,
            "spare slots cannot duplicate the puppeteer");
        foreach (var pair in switches)
            JobSwitch(pair.Key).Value = pair.Value;

        EnterLobby(850.75f);
        var lineup = new[] { Job.Puppeteer, Job.Fighter, Job.None, Job.None };
        StartRound(851, lineup, ChefStyle.Dash);
        var ordinary = Scout;
        UiProbe.AllowSceneEffect = false;
        int before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before, "failed scene checks do not publish a dash");
        Tick(851.5f);
        Require(Last(Chef).Wait == 0 && Last(Chef).GripLock == 0, "a failed dash spends no cooldown and cannot block grabs");

        UiProbe.AllowSceneEffect = true;
        before = Bus.Sent.Count;
        ordinary.TauntServerRpc();
        Request(Fighter.OwnerClientId, 0);
        Bus.Inject(Fighter.OwnerClientId, DecoyRequest(45));
        var food = Chef.HoldCheese(850);
        Request(Chef.OwnerClientId, 0);
        food.Drop(Chef);
        Require(Bus.Sent.Count == before, "ordinary taunts, wrong-role requests and a full-handed dash are rejected");

        Tick(852);
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        var dash = KitchenCast(before, EffectKind.Dash, Chef);
        var listener = Snapshot(ordinary);
        ordinary.Grab(Chef);
        Require(!ordinary.IsHeldByChef && Last(Chef).Style == ChefStyle.Dash && Last(Chef).GripLock > 0 &&
            Last(Chef).Wait == 30 && Last(Chef).Cooldown == 30, "dash spends the chef cooldown and immediately blocks grabs");
        Tick(852.125f);
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before, "a repeated dash produces no second cast or state update");
        Tick(853);
        ordinary.Grab(Chef);
        Require(ordinary.IsHeldByChef && Last(Chef).GripLock == 0 && Last(Chef).Wait == 29,
            "grabbing recovers while dash is still cooling down");
        ordinary.pickup.DropRatServerRpc(new(ordinary), new(Chef));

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
            messages.Inject(0, dash);
            Require(UiProbe.LastActor == Chef.NetworkObjectId, "the client receives the dashing chef's identity");
        }, listener);

        EnterLobby(882.125f);
        StartRound(882.25f, lineup, ChefStyle.Ticket);
        Require(Last(Chef).Wait == 0 && Last(Chef).GripLock == 0,
            "the next round clears the chef cooldown and the unfinished dash lock");
        ordinary.Grab(Chef);
        Require(ordinary.IsHeldByChef, "a new round releases the previous dash grab restriction");
        before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        ordinary.pickup.DropRatServerRpc(new(ordinary), new(Chef));
        UiProbe.AllowSceneEffect = false;
        Request(Chef.OwnerClientId, 0);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == 0, "carrying a rat or failing placement cannot spend a ticket");
        UiProbe.AllowSceneEffect = true;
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
            messages.Inject(0, dash);
            messages.Inject(Fighter.OwnerClientId, ticket);
            Require(UiProbe.LastActor == 0, "a prior round's effects and a peer's ticket are ignored");
            messages.Inject(0, ticket);
            Require(UiProbe.LastActor == Chef.NetworkObjectId, "a server ticket reaches the guest");
            // Only the receive boundary is under test here. Scene contact is outside the simulated world.
            var torn = (byte[])ticket.Clone();
            UiProbe.LastActor = 0;
            BitConverter.GetBytes((int)EffectKind.Bowling + 1).CopyTo(torn, sizeof(uint));
            messages.Inject(0, torn);
            Require(UiProbe.LastActor == 0, "an unknown effect beyond the v15 range cannot reach the scene");
            BitConverter.GetBytes((int)EffectKind.Torn).CopyTo(torn, sizeof(uint));
            messages.Inject(0, torn);
            Require(UiProbe.LastActor == Chef.NetworkObjectId, "the guest accepts a server tear notice");
        });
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
