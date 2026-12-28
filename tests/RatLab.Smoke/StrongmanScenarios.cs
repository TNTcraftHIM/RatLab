using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static RatEatable PickFood(RatController rat, ulong id, float amount, bool instant = true)
    {
        var meal = new RatEatable { NetworkObjectId = id, InstantlyEat = instant, FoodAmount = amount };
        meal.PickupInteractable.NetworkObjectId = id;
        meal.PickupInteractable.PickupServerRpc(new(rat), rat.OwnerClientId);
        return meal;
    }

    private static void CheckStrongman()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        var jobs = new[] { Job.Strongman, Job.None, Job.None };
        StartRound(Time.time + 1, jobs, ChefStyle.Listen);
        Runner.TauntServerRpc();
        Require(Last(Runner).Energy == 0 && Last(Runner).Cooldown == 5 && Last(Runner).Wait == 0,
            "the strongman starts empty and a failed rush never spends cooldown");
        var meal = PickFood(Runner, 4101, .25f, false);
        meal.StartInteract(Runner);
        meal.Advance(1.25f);
        Tick(Time.time + .5f);
        Require(Last(Runner).Energy == 0 && meal.Meals == 0 && Runner.HeldObject, "unfinished eating cannot charge a rush");
        meal.Advance(.25f);
        Tick(Time.time + .125f);
        Runner.TauntServerRpc();
        Require(meal.Meals == 1 && !Runner.HeldObject && Runner.HungerAmountVar.Value == 1 &&
            Last(Runner).Energy == 25 && Last(Runner).Wait == 0,
            "a completed timed meal at full hunger still grants its own value, too little for a rush");
        var wrong = PickFood(Fighter, 4102, .5f);
        wrong.IncrementFoodEatenServerRpc(Runner.OwnerClientId);
        wrong.CompleteInstantInteraction(Fighter);
        Runner.HungerAmountVar.Value = .1f;
        Runner.HungerAmountVar.Value = 1;
        Tick(Time.time + .5f);
        Require(Last(Runner).Energy == 25 && Last(Fighter).Energy == 0,
            "another rat's meal, a mismatched client ID and raw hunger changes grant no strength");
        meal = PickFood(Runner, 4103, .9f);
        meal.CompleteInstantInteraction(Runner);
        Tick(Time.time + .125f);
        Require(Last(Runner).Energy == 100, "instant food charges even at full hunger and stops at one hundred");
        var cargo = new PickUpInteractable();
        cargo.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Runner.TauntServerRpc();
        cargo.DropServerRpc(new(Runner));
        Runner.caged = true;
        Tick(Time.time + .5f);
        Runner.TauntServerRpc();
        Runner.caged = false;
        Require(Last(Runner).Energy == 100 && Last(Runner).Wait == 0, "holding an item or sitting in the cage spends nothing");

        Fighter.Grab(Chef);
        Scout.CharacterController.transform.position = new Vector3(3);
        Chef.CharacterController.transform.position = new Vector3(.45f);
        Runner.FirstPersonCameraPosition.eulerAngles = new Vector3(15, 90);
        var body = Runner.CharacterController;
        body.Contact = CollisionFlags.Below;
        body.SimulateMovement = true;
        Tick(Time.time + .5f);
        float start = Time.time;
        int before = Bus.Sent.Count;
        Runner.TauntServerRpc();
        Require(Last(Runner).Energy == 65 && Last(Runner).Wait == 5, "the accepted rush pays exactly thirty-five and starts its cooldown");
        Runner.PhysicsTick();
        Runner.PhysicsTick();
        var push = Effects(before, EffectKind.Rush).Single();
        var viewer = Snapshot(Chef);
        Require(push.Id == Chef.OwnerClientId && push.Cast.Actor == Chef.NetworkObjectId && push.Cast.Yaw == 1 &&
            Almost(push.Cast.X, 1) && Almost(push.Cast.Z, 0) && Almost(body.transform.position.x, 2f / 7f) &&
            Fighter.IsHeldByChef && Chef.HeldRat == Fighter && Decode<Frame>(viewer).GripLock == 0,
            "the first collision stops the charge and sends only the chef a push without dropping the passenger or banning grabs");
        Tick(start + 4.875f);
        Runner.TauntServerRpc();
        Require(Last(Runner).Energy == 65 && Last(Runner).Wait == .125f, "the last fraction of cooldown blocks a second payment");
        Chef.CharacterController.transform.position = new Vector3(5);
        Tick(start + 5);
        Runner.TauntServerRpc();
        body.Contact |= CollisionFlags.Sides;
        Runner.PhysicsTick();
        body.Contact = CollisionFlags.Below;
        Runner.PhysicsTick();
        Require(Last(Runner).Energy == 30 && Last(Runner).Wait == 5 && Almost(body.transform.position.x, 2f / 7f),
            "a second payment is accepted on the deadline and a side collision ends movement on the first step");

        Time.time = start;
        Chef.CharacterController.SimulateMovement = true;
        AsGuest(Chef, messages =>
        {
            messages.Inject(Fighter.OwnerClientId, push.Bytes);
            Chef.PhysicsTick();
            Require(Chef.CharacterController.transform.position.x == 5, "another guest cannot push the chef");
            messages.Inject(0, push.Bytes);
            for (int step = 0; step < 10; step++)
            {
                if (step == 4)
                    messages.Inject(0, push.Bytes);
                Chef.PhysicsTick();
            }
            Require(Almost(Chef.CharacterController.transform.position.x, 6) && Chef.HeldRat == Fighter,
                "the owning chef moves one unit in total despite a duplicate push and keeps the same grip");
        }, viewer);

        CheckRemoteRush();
        CheckStrongmanRotation();
        CheckLongRush();
        CheckTug();
    }

    private static void CheckLongRush()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(1, 1);
        StartRound(Time.time + 1, new[] { Job.Strongman }, ChefStyle.Listen);
        PickFood(Runner, 4301, .35f).CompleteInstantInteraction(Runner);
        Tick(Time.time + .125f);
        var body = Runner.CharacterController;
        body.Contact = CollisionFlags.Below;
        body.SimulateMovement = true;
        Chef.CharacterController.transform.position = new Vector3(0, 0, 1.7f);
        int before = Bus.Sent.Count;
        Runner.TauntServerRpc();
        for (int step = 0; step < 7; step++)
            Runner.PhysicsTick();
        Require(Almost(body.transform.position.z, 1) && Effects(before, EffectKind.Rush).Length == 0,
            "the first metre cannot hit a chef in the second metre");
        for (int step = 0; step < 8; step++)
            Runner.PhysicsTick();
        var hit = Effects(before, EffectKind.Rush).Single();
        Require(hit.Id == Chef.OwnerClientId && hit.Cast.Actor == Chef.NetworkObjectId && hit.Cast.Yaw == 1 &&
            body.transform.position.z is > 1.4f and < 1.7f && Last(Runner).Energy == 0 && Last(Runner).Wait == 5,
            "a collision in the second metre stops charging, pushes the chef once and retains the original payment");
    }

    private static void CheckRemoteRush()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        Skill(nameof(Tuning.StrongCost)).Value = 30;
        Skill(nameof(Tuning.StrongCd)).Value = 7;
        StartRound(Time.time + 1, new[] { Job.None, Job.Strongman, Job.None }, ChefStyle.Listen);
        Skill(nameof(Tuning.StrongCost)).Value = 35;
        Skill(nameof(Tuning.StrongCd)).Value = 5;
        var meal = PickFood(Fighter, 4104, .5f);
        // Deliver the food counter twice before the remaining native RPCs release the item.
        meal.IncrementFoodEatenServerRpc(Fighter.OwnerClientId);
        meal.CompleteInstantInteraction(Fighter);
        Tick(Time.time + .125f);
        var ready = Snapshot(Fighter);
        ulong id = Fighter.OwnerClientId;
        Require(meal.Meals == 2 && Last(Fighter).Energy == 50,
            "the remote meal charges its owner once despite duplicate native counter calls");
        Runner.CharacterController.transform.position = new Vector3(.4f);
        Chef.CharacterController.transform.position = new Vector3(.65f);
        Scout.CharacterController.transform.position = new Vector3(1);
        int before = Bus.Sent.Count;
        Fighter.TauntServerRpc();
        Bus.Inject(id, AimedRequest(float.NaN));
        Bus.Inject(id, AimedRequest(360));
        Bus.Inject(id, AimedRequest(90), "ratlab.advanced.v15");
        Bus.Inject(id, AimedRequest(90), TestProtocol.PreviousChannel);
        Require(Bus.Sent.Count == before, "the native remote taunt, old channel and invalid yaw cannot rush");
        Bus.Inject(id, AimedRequest(90));
        Bus.Inject(id, AimedRequest(90));
        var charge = Effects(before, EffectKind.Rush).Single();
        Require(charge.Id == id && charge.Cast.Actor == Fighter.NetworkObjectId && charge.Cast.Yaw == 0 &&
            Last(Fighter).Energy == 20 && Last(Fighter).Wait == 7,
            "one owner-only rush uses the opening cost and cooldown even after the settings change");
        Fighter.CharacterController.transform.position = new Vector3(.6f);
        Tick(Time.time + .125f);
        var stop = Effects(before, EffectKind.Rush).Single(m => m.Cast.Yaw == 3);
        Runner.PhysicsTick();
        Require(stop.Id == id && stop.Cast.Start == charge.Cast.Start && Runner.CharacterController.AppliedStep.y > 0 &&
            Runner.CharacterController.AppliedStep.x > 0 && Effects(before, EffectKind.Rush).Length == 2,
            "the first free teammate is tossed instead of the chef behind them and the original owner receives a matching stop");
        AsGuest(Fighter, messages =>
        {
            Fighter.FirstPersonCameraPosition.eulerAngles = new Vector3(35, 90);
            InputController.instance.taunt = true;
            Draw();
            var command = messages.Sent.Single();
            Require(command.Id == 0 && command.Bytes.SequenceEqual(AimedRequest(90)),
                "a guest strongman sends the same eight-byte horizontal aim request as a trickster");
            messages.Inject(0, charge.Bytes);
            Fighter.PhysicsTick();
            Require(Fighter.CharacterController.AppliedStep.x > 0, "a matching charge is applied on the guest's physical body");
            messages.Inject(0, stop.Bytes);
            messages.Inject(0, charge.Bytes);
            Fighter.PhysicsTick();
            Require(Fighter.CharacterController.AppliedStep.x == 0, "a replayed charge cannot restart a stopped body");
        }, ready, messages =>
        {
            foreach (float value in new[] { -1, 100.1f, float.NaN, float.PositiveInfinity })
            {
                var invalid = (byte[])ready.Clone();
                BitConverter.GetBytes(value).CopyTo(invalid, sizeof(uint) + 92);
                messages.Inject(0, invalid);
                Draw();
                Require(UiProbe.Hud == null, "invalid strength cannot open a guest session");
            }
        });
    }

    private static void CheckStrongmanRotation()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(1, 1);
        var saved = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        foreach (var job in saved.Keys)
            JobSwitch(job).Value = job is Job.Strongman or Job.Wildcard;
        float start = Time.time;
        StartRound(start);
        Require(Last(Runner).Job == Job.Strongman && Last(Runner).RotationAt > 0 && Last(Runner).Energy == 0,
            "a solo wildcard can borrow the strongman and begins without energy");
        var meal = PickFood(Runner, 4105, .5f);
        meal.CompleteInstantInteraction(Runner);
        Tick(start + .5f);
        float next = (float)Last(Runner).RotationAt;
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Tick(start + 1);
        Game.RatControllers[0] = new RatController(0) { NetworkObjectId = 4110 };
        Tick(start + 1.5f);
        Require(Last(Runner).Actor == 4110 && Last(Runner).Energy == 50, "strength follows the player into a replacement body");
        Tick(next);
        Require(Last(Runner).Job == Job.None && Last(Runner).Energy == 0, "a rotation away hides the stored strength");
        Tick((float)Last(Runner).RotationAt);
        Require(Last(Runner).Job == Job.Strongman && Last(Runner).Energy == 50, "returning to strongman restores the same reserve");
        EnterLobby(Time.time + 1);
        JobSwitch(Job.Wildcard).Value = false;
        StartRound(Time.time + 1);
        Require(Last(Runner).Job == Job.Strongman && Last(Runner).RotationAt == 0 && Last(Runner).Energy == 0,
            "a solo fixed strongman starts the next round with an empty reserve");
        Chef.CharacterController.transform.position = new Vector3(5);
        Runner.CharacterController.Contact = CollisionFlags.Below;
        Runner.CharacterController.SimulateMovement = true;
        PickFood(Runner, 4105, .35f).CompleteInstantInteraction(Runner);
        Tick(Time.time + .125f);
        Runner.TauntServerRpc();
        for (int step = 0; step < 7; step++)
            Runner.PhysicsTick();
        Require(Almost(Runner.CharacterController.transform.position.z, 1), "the rush covers one metre in the first 0.14 seconds");
        for (int step = 0; step < 8; step++)
            Runner.PhysicsTick();
        Require(Almost(Runner.CharacterController.transform.position.z, 2) && Last(Runner).Energy == 0 &&
            Last(Runner).Wait == 5, "a new round may reuse a food ID and rush two metres in 0.28 seconds without overshooting");
        foreach (var pair in saved)
            JobSwitch(pair.Key).Value = pair.Value;
    }
}
