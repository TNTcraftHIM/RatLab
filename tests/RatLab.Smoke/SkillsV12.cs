using System;
using System.Linq;
using RatLab.Advanced;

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
        StartRound(851, lineup, ChefStyle.Scarecrow);
        var ordinary = Scout;
        int before = Bus.Sent.Count;
        ordinary.PressTaunt();
        Request(Fighter.OwnerClientId, 0);
        Bus.Inject(Fighter.OwnerClientId, AimedRequest(45));
        var food = Chef.HoldCheese(850);
        PressChefSkill(Chef.OwnerClientId, ChefStyle.Scarecrow);
        food.Drop(Chef);
        ordinary.Grab(Chef);
        PressChefSkill(Chef.OwnerClientId, ChefStyle.Scarecrow);
        ordinary.pickup.DropRatServerRpc(new(ordinary), new(Chef));
        Require(Bus.Sent.Count == before && Last(Chef).Wait == 0,
            "ordinary taunts, wrong-role requests and occupied hands cannot cast or spend a cooldown");

        Tick(852);
        before = Bus.Sent.Count;
        PressChefSkill(Chef.OwnerClientId, ChefStyle.Scarecrow);
        KitchenCast(before, EffectKind.Scarecrow, Chef);
        Require(Last(Chef).Wait == 30 && Last(Chef).Cooldown == 30 && Last(Chef).GripLock == 0,
            "placing a scarecrow spends the chef cooldown without blocking grabs");
        Tick(881.875f);
        before = Bus.Sent.Count;
        PressChefSkill(Chef.OwnerClientId, ChefStyle.Scarecrow);
        Require(Bus.Sent.Count == before && Last(Chef).Wait == .125f, "a second placement cannot start early");
        Tick(882);
        PressChefSkill(Chef.OwnerClientId, ChefStyle.Scarecrow);
        var previous = KitchenCast(before, EffectKind.Scarecrow, Chef);
        Require(Last(Chef).Wait == 30, "a new scarecrow can be placed at the thirty-second boundary");

        EnterLobby(882.125f);
        StartRound(882.25f, lineup, ChefStyle.Scarecrow);
        Require(Last(Chef).Wait == 0 && Last(Chef).GripLock == 0,
            "the next round clears the chef cooldown and permits a new placement");
        before = Bus.Sent.Count;
        PressChefSkill(Chef.OwnerClientId, ChefStyle.Scarecrow);
        var current = KitchenCast(before, EffectKind.Scarecrow, Chef);
        AsGuest(ordinary, messages =>
        {
            UiProbe.LastActor = 0;
            messages.Inject(0, previous);
            messages.Inject(Fighter.OwnerClientId, current);
            Require(UiProbe.LastActor == 0, "a prior round's effects and a peer's scarecrow are ignored");
            var invalid = (byte[])current.Clone();
            BitConverter.GetBytes(Enum.GetValues(typeof(EffectKind)).Cast<int>().Max() + 1).CopyTo(invalid, At<Cast>(nameof(Cast.Kind)));
            messages.Inject(0, invalid);
            Require(UiProbe.LastActor == 0, "an unknown effect beyond the last cast code cannot reach the scene");
            messages.Inject(0, current);
            Require(UiProbe.LastActor == Chef.NetworkObjectId, "the host's scarecrow reaches the guest");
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
