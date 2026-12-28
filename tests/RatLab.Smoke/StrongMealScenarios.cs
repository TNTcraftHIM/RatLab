using System;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckStrongMeal()
    {
        var input = InputController.instance;
        bool sprint = input.sprintHeld;
        bool wall = Physics.Wall;
        var path = Physics.Path;
        try
        {
            Physics.Wall = false;
            Physics.Path = Array.Empty<Collider>();
            input.sprintHeld = false;
            StartMealRound(false);
            CheckMealPriority();
            // 客机按的是救援。请求到达房主前，这只鼠已自然醒来。
            var delayed = Fighter.Revive;
            delayed.StartTimedInteractionServerRpc(new(Runner));
            delayed.Advance(.5f);
            Tick(Time.time + .5f);
            Require(Last(Fighter).Cue != Cue.Devour, "a delayed native rescue must never become a bite");
            delayed.Advance(.5f);
            Tick(Time.time + .5f);
            Require(!Fighter.IsStunnedOrDead() && Last(Runner).Energy == 0 && Last(Runner).BoostUntil == 0,
                "a stale rescue pays no meal and the intended teammate stays alive");
            CheckMealTiming();
            StartMealRound(true);
            CheckMealLocalVictim();
            CheckMealCorpseReuse(false);
            CheckMealCorpseReuse(true);
            StartMealRound(true);
            CheckMealBody();
        }
        finally
        {
            input.sprintHeld = sprint;
            Physics.Wall = wall;
            Physics.Path = path;
        }
    }

    private static byte[] MealPacket(RatController eater, RatController victim, byte corpse = 0)
    {
        using var packet = new Unity.Netcode.FastBufferWriter(21, Unity.Collections.Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(new MealIntent { Eater = eater.NetworkObjectId, Target = victim.NetworkObjectId, Corpse = corpse });
        return packet.Data;
    }

    private static void CheckMealLocalVictim()
    {
        var victim = Runner;
        var eater = Fighter;
        var action = victim.Revive;
        var carried = new PickUpInteractable { NetworkObjectId = 6700 };
        carried.PickupServerRpc(new(victim), victim.OwnerClientId);
        var request = MealPacket(eater, victim);
        Bus.Inject(Scout.OwnerClientId, request);
        Bus.Inject(eater.OwnerClientId, MealPacket(eater, victim, 1));
        Require(!action.IsTimingVar.Value, "a different eater or changed life state cannot begin a meal");
        Bus.Inject(eater.OwnerClientId, request);
        action.Advance(.5f);
        Bus.Inject(eater.OwnerClientId, request);
        Tick(Time.time + .5f);
        Require(Last(victim).Cue == Cue.Devour && Last(eater).Cue != Cue.Devour,
            "an eater on a client also warns a live victim on the host");
        action.Advance(.5f);
        Tick(Time.time + .25f);
        Require(victim.IsSpawned && victim.RatStateVar.Value == RatController.RatState.Dead &&
            !victim.HeldObject && carried.IsSpawned && !carried.HeldBy && Last(eater).Energy == 35,
            "local death uses the native action and releases the original held object");
        var ghost = new GhostController { OwnerClientId = 0, ControllingClientIdVar = new(0) };
        victim.ControllingClientIdVar.Value = 999;
        Game.Ghosts.Add(ghost);
        Tick(Time.time + .5f);
        Require(!victim.IsSpawned && Game.GetControlledPlayerController() == ghost && Last(ghost).Job == Job.Ghost,
            "after the native control transfer the host owns only the ghost");
    }

    private static void StartMealRound(bool remote)
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, remote ? new[] { Job.None, Job.Strongman, Job.None } :
            new[] { Job.Strongman, Job.None, Job.None }, ChefStyle.Listen);
        Fighter.CharacterController.transform.position = new Vector3(.2f);
        Scout.CharacterController.transform.position = new Vector3(.3f);
        Chef.CharacterController.transform.position = new Vector3(4);
        Tick(Time.time + .5f);
    }

    private static void CheckMealPriority()
    {
        var action = Fighter.Revive;
        Require(action.InteractionTime == 1 && action.CanBeInteractedBy(Runner) &&
            !action.CanBeInteractedBy(Scout) && !Runner.Revive.CanBeInteractedBy(Runner),
            "the native one-second action is offered only to a different strongman");

        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        action.StartInteract(Runner);
        action.Advance(.5f);
        Tick(Time.time + .5f);
        Require(Last(Fighter).Cue != Cue.Devour, "reviving a stunned teammate gives no devour warning");
        action.Advance(.5f);
        Require(action.Revives == 1 && !Fighter.IsStunnedOrDead(), "stun rescue has priority over a meal");

        new Mousetrap().Hit(Fighter);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .5f);
        Require(Last(Fighter).TrapMeters == 12 && action.CanBeInteractedBy(Runner), "the awake victim needs trap help");
        action.StartInteract(Runner);
        action.Advance(.5f);
        Tick(Time.time + .5f);
        Require(Last(Fighter).Cue != Cue.Devour, "treating a trap injury gives no devour warning");
        action.Advance(.5f);
        Tick(Time.time + .5f);
        Require(Last(Fighter).TrapMeters == 0 && !Fighter.IsStunnedOrDead() && action.Revives == 1 &&
            Last(Runner).BoostUntil == 0 && Last(Runner).Energy == 0, "trap help releases the injury without paying a meal");
    }

    private static void CheckMealTiming()
    {
        var action = Fighter.Revive;
        action.StartInteract(Runner);
        action.Advance(.5f);
        Tick(Time.time + .5f);
        Require(action.IsTimingVar.Value && action.InteractingPlayer == Runner && action.FillAmountVar.Value == .5f &&
            Last(Fighter).Cue == Cue.Devour && Last(Scout).Cue != Cue.Devour && Last(Chef).Cue != Cue.Devour &&
            Last(Runner).Energy == 0, "only the live victim is warned before completion");
        action.StopInteract(Runner);
        Require(Last(Fighter).Cue != Cue.Devour && action.IsTimingVar.Subscribers == 0,
            "releasing the input immediately clears the personal warning and timer binding");
        action.Advance(1);
        Tick(Time.time + .5f);
        Require(Last(Fighter).Cue != Cue.Devour && Last(Runner).Energy == 0 && Last(Runner).BoostUntil == 0 &&
            !Fighter.IsStunnedOrDead() && !action.IsTimingVar.Value, "letting go cancels the bite and clears the warning");

        // 两次原版交互可能在同一帧收齐。第二个请求是救援，不能继承已经取消的进食。
        action.StartInteract(Runner);
        action.Advance(.25f);
        action.StopInteract(Runner);
        action.StartTimedInteractionServerRpc(new(Runner));
        action.Advance(1f);
        Tick(Time.time + 1);
        Require(Last(Runner).Energy == 0 && Last(Runner).BoostUntil == 0 && !Fighter.IsStunnedOrDead() &&
            action.IsTimingVar.Subscribers == 0, "a same-tick native rescue cannot inherit a cancelled meal");

        action.StartInteract(Runner);
        action.Advance(.5f);
        Physics.Wall = true;
        action.Advance(.5f);
        Physics.Wall = false;
        Tick(Time.time + .5f);
        Require(!action.IsTimingVar.Value && Last(Runner).Energy == 0 && !Fighter.IsStunnedOrDead(),
            "a new wall at completion prevents the meal");

        action.StartInteract(Runner);
        action.Advance(.75f);
        Tick(Time.time + .75f);
        Require(Last(Runner).Energy == 0 && Last(Fighter).Cue == Cue.Devour, "a fresh attempt restarts the full timer");
        action.Advance(.25f);
        float end = Time.time + 15;
        Tick(Time.time + .25f);
        Require(!action.IsTimingVar.Value && Last(Runner).Energy == 35 && Last(Runner).BoostUntil == end && action.IsTimingVar.Subscribers == 0 &&
            Last(Fighter).Cue != Cue.Devour && !Scout.Revive.CanBeInteractedBy(Runner) && Last(Scout).BoostUntil == 0,
            "a finished meal grants exactly one rush and fifteen seconds only to the eater");

        // 客机还没上报死亡。服务器不能替它改状态或提前移除原身。
        var victim = Fighter;
        Require(victim.IsSpawned && !victim.IsStunnedOrDead(), "remote death awaits the owner");
        victim.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .25f);
        Require(victim.IsSpawned && Last(Runner).BoostUntil == end, "the corpse remains until control transfers");
        victim.Grab(Chef);
        Require(!Chef.HeldRat && !victim.IsHeldByChef && victim.pickup.grabs == 0,
            "the chef cannot suspend the ghost handoff by grabbing an already eaten body");
        var spare = Scout;
        var ghost = new GhostController { OwnerClientId = victim.OwnerClientId, ControllingClientIdVar = new(victim.OwnerClientId) };
        victim.ControllingClientIdVar.Value = 999;
        Game.Ghosts.Add(ghost);
        Tick(Time.time + .5f);
        Require(!victim.IsSpawned && Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) == ghost,
            "retiring a parked body preserves the original ghost");

        InputController.instance.sprintHeld = true;
        Runner.IsSprinting = false;
        Runner.SprintAmountVar.Value = 0;
        Runner.PhysicsTick();
        Require(Runner.IsSprinting && Runner.SprintAmountVar.Value == 0,
            "even an exhausted eater can sprint without gaining permanent stamina");
        Runner.SprintAmountVar.Value = .32f;
        Tick(end - .125f);
        Runner.PhysicsTick();
        Require(Almost(Runner.SprintAmountVar.Value, .32f) && !spare.Revive.CanBeInteractedBy(Runner),
            "a fed strongman can sprint freely but cannot eat again before expiry");
        Tick(end);
        Runner.PhysicsTick();
        Require(Runner.SprintAmountVar.Value < .32f && spare.Revive.CanBeInteractedBy(Runner),
            "the original sprint cost and meal interaction return at the deadline");
        InputController.instance.sprintHeld = false;
    }

    private static void CheckMealCorpseReuse(bool eaten)
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new[] { Job.Strongman, Job.None, Job.Puppeteer }, ChefStyle.Listen);
        var corpse = Fighter;
        var actor = Scout;
        // 只有尸体在傀儡师身边。大力士在另一侧，两人都够得到同一具身体。
        corpse.CharacterController.transform.position = new Vector3(.45f);
        actor.CharacterController.transform.position = new Vector3(.9f);
        corpse.RatStateVar.Value = RatController.RatState.Dead;
        corpse.ControllingClientIdVar.Value = 999;
        var ghost = new GhostController { OwnerClientId = corpse.OwnerClientId, ControllingClientIdVar = new(corpse.OwnerClientId) };
        Game.Ghosts.Add(ghost);
        Tick(Time.time + .5f);
        if (eaten)
        {
            var bite = corpse.Revive;
            Require(bite.CanBeInteractedBy(Runner), "a parked corpse is eligible for the first meal");
            bite.StartInteract(Runner);
            bite.Advance(1f);
        }

        // 抓取和套身都在房主下一次清理之前到达。不能靠物件先消失让检查通过。
        Require(corpse.IsSpawned && !Chef.IsHoldingItem, "the original corpse is present before the next host tick");
        corpse.Grab(Chef);
        Require(corpse.IsHeldByChef == !eaten && (Chef.HeldRat == corpse) == !eaten,
            "the chef can pick up an ordinary corpse but cannot reuse a finished meal");
        if (!eaten)
            corpse.pickup.DropRatServerRpc(new(corpse), new(Chef));
        actor.TauntServerRpc();
        var state = Last(actor);
        Require((state.PuppetShell == corpse.NetworkObjectId) == !eaten && (state.Wait > 0) == !eaten &&
            Almost(actor.HungerAmountVar.Value, eaten ? 1f : .95f),
            "only an ordinary corpse can become a puppet or cost hunger and cooldown");
        Tick(Time.time + .5f);
        Require(corpse.IsSpawned == !eaten && Last(Runner).Energy == (eaten ? 35 : 0) &&
            Game.GetControlledPlayerControllerForClient(ghost.OwnerClientId) == ghost,
            "the meal pays once, the consumed corpse retires and its original ghost stays controlled");
    }

    private static void CheckMealBody()
    {
        var eater = Fighter;
        var corpse = Runner;
        corpse.RatStateVar.Value = RatController.RatState.Dead;
        var action = corpse.Revive;
        Bus.Inject(eater.OwnerClientId, MealPacket(eater, corpse, 1));
        action.Advance(.5f);
        Tick(Time.time + .5f);
        Require(Last(corpse).Cue != Cue.Devour && Last(eater).Energy == 0, "a corpse needs no victim warning");
        action.Advance(.5f);
        float end = Time.time + 15;
        Tick(Time.time + .25f);
        Require(action.Revives == 0 && corpse.RatStateVar.Value == RatController.RatState.Dead &&
            Last(eater).BoostUntil == end && Last(eater).Energy == 35, "a corpse never invokes revive or pays twice");
        eater.RatStateVar.Value = RatController.RatState.Dead;
        eater.ControllingClientIdVar.Value = 999;
        var next = new RatController(eater.OwnerClientId) { NetworkObjectId = 6701 };
        Game.RatControllers.Add(next);
        Tick(Time.time + .5f);
        Require(Last(next).Actor == next.NetworkObjectId && Last(next).BoostUntil == 0,
            "a replacement body inherits no feast");
        Bus.Inject(next.OwnerClientId, MealPacket(next, corpse, 1));
        action.Advance(1);
        Tick(Time.time + .5f);
        Require(Last(next).BoostUntil == 0 && Last(next).Energy == 35,
            "replaying the original corpse cannot pay the new body");

        var other = Scout;
        AsGuest(next, messages =>
        {
            Require(other.Revive.CanBeInteractedBy(next), "the remote strongman sees the live interaction");
            other.Revive.StartInteract(next);
            Require(messages.Sent.Count == 1 && System.Linq.Enumerable.SequenceEqual(messages.Sent[0].Bytes, MealPacket(next, other)),
                "a living target uses an explicit meal request, not the rescue RPC");
            other.RatStateVar.Value = RatController.RatState.Dead;
            Require(other.Revive.CanBeInteractedBy(next), "the remote strongman sees the corpse interaction");
        });
    }
}
