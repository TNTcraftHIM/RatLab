using System;
using System.Reflection;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static readonly Job[] PuppetDrill = { Job.Puppeteer, Job.Fighter, Job.Scout, Job.Magician };

    private static void CheckPuppet()
    {
        SeatPlayers(4, 4);
        EnterLobby(1040);
        StartRound(1041, PuppetDrill, ChefStyle.Listen);
        Fighter.CharacterController.transform.position = new Vector3(.1f);
        Scout.CharacterController.transform.position = new Vector3(.2f);
        Other.CharacterController.transform.position = new Vector3(5);
        void Reject(string reason)
        {
            Tick(Time.time + .125f);
            float hunger = Runner.HungerAmountVar.Value;
            int before = Bus.Sent.Count;
            Runner.TauntServerRpc();
            Require(Bus.Sent.Count == before && Runner.HungerAmountVar.Value == hunger &&
                Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 0, reason);
        }

        Runner.HungerAmountVar.Value = .05f;
        Reject("a puppeteer cannot spend the last five points of hunger");
        Runner.HungerAmountVar.Value = 1;
        Runner.caged = true;
        Reject("a caged puppeteer cannot take an uncaged teammate");
        Runner.caged = false;
        var own = CarryForMove(Runner, 1045);
        Reject("the puppeteer needs empty hands");
        Require(Runner.HeldObject == own && own.HeldBy == Runner && own.Drops == 0,
            "a rejected actor retains their own item");
        own.Drop(Runner);
        Fighter.caged = true;
        Scout.EnteredObject = new Component();
        Reject("neither a caged nor a hidden rat can serve as a puppet");
        Fighter.caged = false;
        Scout.EnteredObject = null;
        var meal = PickFood(Fighter, 1046, .25f, instant: false);
        var cheese = meal.PickupInteractable;
        Scout.RatStateVar.Value = RatController.RatState.Stunned;
        cheese.HeldByVar.Value = new(Scout);
        Reject("a mismatched holder and a stunned teammate are both ineligible");
        Require(cheese.HeldBy == Scout && Fighter.HeldObject == cheese && cheese.Drops == 0,
            "a rejected pairing cannot repair the mismatched link by dropping a foreign item");
        cheese.HeldByVar.Value = new(Fighter);
        Physics.Wall = true;
        Reject("a carrying teammate behind a wall cannot be worn");
        Physics.Wall = false;
        UiProbe.Interactables = new Interactable[] { meal };
        meal.StartInteract(Fighter);
        meal.Advance(.75f);
        Reject("a teammate eating their held food is still busy");
        Require(cheese.HeldBy == Fighter && Fighter.HeldObject == cheese && cheese.Drops == 0 &&
            meal.IsTimingVar.Value && meal.InteractingPlayer == Fighter && meal.FillAmountVar.Value == .5f,
            "rejected pairing cannot release the food or interrupt eating");
        meal.StopInteract(Fighter);
        cheese.Drop(Fighter);
        Scout.RatStateVar.Value = RatController.RatState.Normal;
        var door = new CageDoorInteractable();
        UiProbe.Interactables = new Interactable[] { door };
        door.StartInteract(Runner);
        Reject("an ongoing interaction by the actor prevents pairing");
        door.StopInteract(Runner);
        door.StartInteract(Fighter);
        var cargo = CarryForMove(Scout, 1047, sign: true);
        Tick(1042);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetActor == Runner.NetworkObjectId && Last(Fighter).PuppetShell == Scout.NetworkObjectId &&
            Last(Runner).PuppetShell == Scout.NetworkObjectId && door.InteractingPlayer == Fighter && door.IsTimingVar.Value,
            "a busy nearest teammate is skipped without cancelling their interaction");
        RequireLeftBehind(cargo, Scout, new Vector3(.2f));
        door.StopInteract(Fighter);
        UiProbe.Interactables = Array.Empty<Interactable>();
        Require(Almost(Runner.HungerAmountVar.Value, .95f) && Scout.HungerAmountVar.Value == 1 &&
            Last(Runner).Wait == 20 && Last(Runner).Cooldown == 20 && Last(Scout).Wait == 0 && Last(Fighter).Wait == 0,
            "only the actor pays five points and starts a twenty-second cooldown on pairing");

        int sent = Bus.Sent.Count;
        Scout.TauntServerRpc();
        Require(Bus.Sent.Count == sent && Last(Scout).BoostUntil == 0 && Last(Scout).Energy == 4,
            "a passenger cannot start a scan through an already submitted native taunt");
        var item = new PickUpInteractable();
        door.StartTimedInteractionServerRpc(new(Scout));
        door.PerformTapServerRpc(new(Scout));
        item.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        Require(!door.IsTimingVar.Value && door.Taps == 0 && !item.HeldBy && !Scout.HeldObject,
            "delayed passenger requests cannot start a timer, tap or pick up an item");
        door.StartTimedInteractionServerRpc(new(Runner));
        Require(door.InteractingPlayer == Runner, "the pilot can still interact");
        door.StopInteract(Runner);
        Runner.CharacterController.transform.position = new Vector3(3);
        Draw();
        Require(Scout.CharacterController.transform.position.x == 3 && Scout.IsSpawned &&
            Scout.ControllingClientIdVar.Value == Scout.OwnerClientId, "the original passenger follows with ownership intact");
        Request(Chef.OwnerClientId, 0);
        Require(Last(Runner).Cue == Cue.Windup && Last(Scout).Cue == Cue.None,
            "listening counts the actor without a duplicate warning for the outer body");

        float delta = Time.deltaTime;
        Time.deltaTime = .25f;
        for (int i = 1; i <= 4; i++)
        {
            Tick(1042 + i * .25f);
            Draw();
            Draw();
        }
        Time.deltaTime = delta;
        Require(Almost(Runner.HungerAmountVar.Value, .94f) && Scout.HungerAmountVar.Value == 1,
            "one second costs one additional point even when the HUD draws twice per tick");
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetActor == 0 && Last(Scout).PuppetShell == 0 && Almost(Runner.HungerAmountVar.Value, .94f) &&
            Last(Runner).Wait == 19 && Last(Runner).Cooldown == 20,
            "a second taunt releases the passenger during cooldown without charging or restarting the clock");
        Tick(1043.125f);
        Scout.TauntServerRpc();
        Require(Last(Scout).BoostUntil > Time.time, "the released passenger can immediately use their own skill");
        door.StartTimedInteractionServerRpc(new(Scout));
        door.PerformTapServerRpc(new(Scout));
        item.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        Require(door.InteractingPlayer == Scout && door.Taps == 1 && item.HeldBy == Scout && Scout.HeldObject == item,
            "the released passenger regains normal interaction immediately");
        door.StopInteract(Scout);
        item.Drop(Scout);
        Tick(1061.875f);
        sent = Bus.Sent.Count;
        Runner.TauntServerRpc();
        Require(Bus.Sent.Count == sent && Last(Runner).Wait == .125f && Last(Scout).PuppetActor == 0 &&
            Almost(Runner.HungerAmountVar.Value, .94f), "an early retry after voluntary release costs nothing");
        Tick(1062);
        Runner.TauntServerRpc();
        Require(Last(Scout).PuppetActor == Runner.NetworkObjectId && Last(Runner).Wait == 20 &&
            Almost(Runner.HungerAmountVar.Value, .89f), "the cooldown expires exactly twenty seconds after pairing");
        Time.deltaTime = 1;
        for (int second = 1; second <= 20; second++)
            Tick(1062 + second);
        Time.deltaTime = delta;
        Require(Last(Runner).Wait == 0 && Last(Scout).PuppetActor == Runner.NetworkObjectId &&
            Almost(Runner.HungerAmountVar.Value, .69f), "the cooldown can expire while the passenger remains attached");
        Runner.TauntServerRpc();
        Require(Last(Runner).Wait == 0 && Last(Scout).PuppetActor == 0 && Almost(Runner.HungerAmountVar.Value, .69f),
            "release after cooldown also remains free");

        CheckPuppetCapture();
        CheckPuppetRaces();
        CheckPuppetCosts();
        CheckPuppetCleanup();
        CheckPuppetTarget();
    }

    private static void CheckPuppetTarget()
    {
        var target = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Puppet", throwOnError: true)
            .GetMethod("HasTarget", BindingFlags.Static | BindingFlags.NonPublic);
        bool Available() => (bool)target.Invoke(null, new object[] { Runner });

        EnterLobby(Time.time + 1);
        SeatPlayers(2, 2);
        StartRound(Time.time + 1, new[] { Job.Puppeteer, Job.Fighter }, ChefStyle.Listen);
        Fighter.CharacterController.transform.position = new Vector3(.751f);
        Require(!Available(), "a teammate just outside reach cannot enable disguise");
        Runner.TauntServerRpc();
        Require(Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == 1,
            "a taunt with no target costs nothing");
        Fighter.CharacterController.transform.position = new Vector3(.75f);
        Require(Available(), "a live teammate on the exact reach boundary enables disguise");
        Physics.Wall = true;
        Require(!Available(), "a wall immediately hides an otherwise eligible target");
        Physics.Wall = false;
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Require(!Available(), "a dying teammate still in control is unavailable");
        Fighter.ControllingClientIdVar.Value = 999;
        Require(Available(), "the parked corpse can be worn");
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Fighter.ControllingClientIdVar.Value = Fighter.OwnerClientId;

        var door = new CageDoorInteractable();
        var previous = UiProbe.Interactables;
        UiProbe.Interactables = new Interactable[] { door };
        foreach (var busy in new[] { Runner, Fighter })
        {
            door.StartInteract(busy);
            door.LateUpdate();
            Tick(Time.time + .125f);
            Require(!Available(), "a native timer on either body prevents the disguise prompt");
            Runner.TauntServerRpc();
            Require(door.IsTimingVar.Value && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0,
                "a taunt cannot interrupt the ongoing interaction or start cooldown");
            door.StopInteract(busy);
            Require(Available(), "stopping the native timer restores the target");
        }
        UiProbe.Interactables = previous;
        Runner.Grab(Chef);
        Tick(Time.time + .125f);
        Require(!Available(), "being held suppresses the target even with a free teammate nearby");
        Runner.TauntServerRpc();
        Require(Last(Runner).Struggle == 1 && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0,
            "a held puppeteer struggles without attempting a disguise");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Tick(Time.time + .125f);
        Runner.TauntServerRpc();
        Require(!Available() && Last(Runner).PuppetShell == Fighter.NetworkObjectId,
            "a paired puppeteer has only the release action");
        Tick(Time.time + .125f);
        Runner.TauntServerRpc();
        Require(Available() && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 19.875f,
            "after release the reachable target and remaining cooldown are independent");
    }

    private static void CheckPuppetCapture()
    {
        SeatPlayers(4, 4);
        EnterLobby(1090);
        StartRound(1091, PuppetDrill, ChefStyle.Listen);
        Fighter.CharacterController.transform.position = new Vector3(.75f);
        Scout.CharacterController.transform.position = new Vector3(.751f);
        Other.CharacterController.transform.position = new Vector3(3);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetShell == Fighter.NetworkObjectId, "the exact reach boundary is eligible");
        RatLab.API.Capture.BlockGrabs(Chef, .25f);
        Runner.Grab(Chef);
        Fighter.Grab(Chef);
        Require(!Chef.HeldRat && Runner.pickup.grabs == 0 && Fighter.pickup.grabs == 0,
            "neither inner nor outer targeting bypasses a grab ban");
        Tick(1091.25f);
        var food = Chef.HoldCheese(1051);
        Runner.Grab(Chef);
        Require(!Chef.HeldRat && Chef.HeldObject == food, "redirection cannot bypass occupied hands");
        food.Drop(Chef);
        Fighter.pickup.IsSpawned = false;
        Runner.Grab(Chef);
        Require(!Chef.HeldRat && !Runner.IsHeldByChef, "an unavailable outer pickup never falls back to the actor");
        Fighter.pickup.IsSpawned = true;
        Runner.Grab(Chef);
        Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && !Runner.IsHeldByChef &&
            Runner.pickup.grabs == 0 && Fighter.pickup.grabs == 1, "an inner hit grabs only the real outer body once");
        Tick(1091.375f);
        Require(Last(Chef).PuppetShell == 0 && Last(Runner).PuppetActor == 0 && Chef.HeldRat == Fighter &&
            Last(Runner).Wait == 19.625f, "capture releases the actor without dropping the passenger or resetting cooldown");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        float hunger = Runner.HungerAmountVar.Value;
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetActor == 0 && Runner.HungerAmountVar.Value == hunger,
            "a dropped teammate cannot be worn again during cooldown");

        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Tick(1111);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == hunger,
            "a dead body still controlled by its owner and a rat beyond reach are excluded");
        Fighter.ControllingClientIdVar.Value = 999;
        var stale = CarryForMove(Fighter, 1052);
        Tick(1111.125f);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == hunger &&
            stale.HeldBy == Fighter && Fighter.HeldObject == stale && stale.Drops == 0,
            "a parked corpse with stale cargo does not receive the living teammate's forced drop");
        stale.Drop(Fighter);
        Tick(1111.25f);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetShell == Fighter.NetworkObjectId && Fighter.RatStateVar.Value == RatController.RatState.Dead &&
            Last(Runner).Wait == 20, "a parked corpse starts the same cooldown without revival");
        Runner.Grab(Chef);
        Tick(1111.375f);
        Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && !Runner.IsHeldByChef && Last(Chef).PuppetShell == 0 &&
            Fighter.RatStateVar.Value == RatController.RatState.Dead && Fighter.ControllingClientIdVar.Value == 999,
            "the chef keeps the captured corpse without changing its state or controller");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Tick(1131.125f);
        Runner.TauntServerRpc();
        Require(Last(Runner).Wait == .125f && Last(Chef).PuppetActor == 0, "grabbing a corpse cannot shorten cooldown");
        Tick(1131.25f);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetShell == Fighter.NetworkObjectId, "a dropped corpse can be worn again at the deadline");
        Fighter.Grab(Chef);
        Tick(1131.375f);
        Require(Chef.HeldRat == Fighter && Fighter.pickup.grabs == 3 && Last(Chef).PuppetActor == 0,
            "directly picking the outer body performs exactly one native grab");
    }

    private static void CheckPuppetRaces()
    {
        SeatPlayers(3, 3);
        Scout.CharacterController.transform.position = new Vector3(2);
        byte[] paired = null;
        foreach (var target in new[] { Runner, Fighter })
        {
            EnterLobby(Time.time + .125f);
            StartRound(Time.time + .125f, new[] { Job.Puppeteer, Job.Fighter, Job.Shaman }, ChefStyle.Listen);
            Runner.TauntServerRpc();
            paired = Snapshot(Fighter);
            Require(Decode<Frame>(paired).PuppetShell == Fighter.NetworkObjectId, "the fighter is the live outer rat");
            float hunger = Runner.HungerAmountVar.Value;
            target.Grab(Chef);
            Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && !Runner.IsHeldByChef, "the outer rat is held");
            Scout.TauntServerRpc();
            Require(!Chef.HeldRat && !Fighter.IsHeldByChef, "thunder drops the passenger before the next host update");
            Tick(Time.time + .125f);
            Require(Last(Chef).PuppetActor == 0 && Last(Fighter).PuppetShell == 0 && Runner.HungerAmountVar.Value == hunger &&
                Last(Runner).Wait == 19.875f,
                "a successful grab ends the pairing and upkeep even when thunder releases the rat in the same frame");
            RequireNoListeners(Fighter.HeldByVar.GetType(), Fighter.HeldByVar);
        }

        AsGuest(Fighter, messages =>
        {
            void Free(string reason)
            {
                int jumps = Fighter.NativeJumps;
                Fighter.TapJump();
                Fighter.PhysicsTick();
                Require(Fighter.CanControlCharacter() && Fighter.NativeJumps == jumps + 1, reason);
            }
            Require(!Fighter.CanControlCharacter(), "the guest starts as the passenger");
            Time.time += 2;
            Free("a stale frame cannot suppress a jump before Update or drawing");
            messages.Inject(0, paired);
            Require(!Fighter.CanControlCharacter(), "a fresh pair restores the passenger view");
            Runner.RatStateVar.Value = RatController.RatState.Stunned;
            Free("a stunned actor cannot consume the passenger's jump");
            Runner.RatStateVar.Value = RatController.RatState.Dead;
            Free("a dead actor cannot consume the passenger's jump");
            Runner.RatStateVar.Value = RatController.RatState.Normal;
            Runner.HeldByVar.Value = new(Chef);
            Chef.HeldRat = Runner;
            Free("a held actor cannot consume the passenger's jump");
            Runner.HeldByVar.Value = default;
            Chef.HeldRat = null;
            messages.Inject(0, paired);
            Runner.IsSpawned = false;
            Free("a despawned actor cannot consume the passenger's jump");
            Runner.IsSpawned = true;
            messages.Inject(0, paired);
            Game.CurrentGameResult.Value = GameResult.Over;
            Free("a finished match cannot suppress inputs before polling");
            Game.CurrentGameResult.Value = GameResult.None;
        }, paired);
    }

    private static void CheckPuppetCosts()
    {
        SeatPlayers(2, 0);
        EnterLobby(1140);
        Skill(nameof(Tuning.PuppetCost)).Value = 7;
        Skill(nameof(Tuning.PuppetDrainTenths)).Value = 15;
        Skill(nameof(Tuning.PuppetCd)).Value = 5;
        StartRound(1141, new[] { Job.Puppeteer, Job.None }, ChefStyle.Listen);
        Skill(nameof(Tuning.PuppetCost)).Value = 5;
        Skill(nameof(Tuning.PuppetDrainTenths)).Value = 10;
        Skill(nameof(Tuning.PuppetCd)).Value = 20;
        Runner.HungerAmountVar.Value = .08f;
        Runner.TauntServerRpc();
        Require(Almost(Runner.HungerAmountVar.Value, .01f) && Last(Runner).PuppetShell == Fighter.NetworkObjectId &&
            Last(Runner).Cooldown == 5 && Last(Runner).Wait == 5 && Last(Fighter).Wait == 0,
            "a remote actor uses the opening cost and personal cooldown after the config changes");
        float delta = Time.deltaTime;
        Time.deltaTime = .5f;
        Tick(1141.5f);
        Require(Almost(Runner.HungerAmountVar.Value, .0025f) && Last(Chef).PuppetActor == Runner.NetworkObjectId,
            "the locked drain is charged proportionally to elapsed time");
        Tick(1142);
        Time.deltaTime = delta;
        Require(Runner.HungerAmountVar.Value == 0 && Last(Runner).PuppetActor == 0 && Last(Fighter).PuppetShell == 0 &&
            Last(Runner).Wait == 4, "exhaustion releases both sides and preserves the remaining cooldown");
        Runner.HungerAmountVar.Value = 1;
        Tick(1143);
        Runner.TauntServerRpc();
        Require(Runner.HungerAmountVar.Value == 1 && Last(Runner).Wait == 3 && Last(Fighter).PuppetActor == 0,
            "a released puppet charges no further upkeep and refilling hunger cannot bypass cooldown");
        Tick(1146);
        Runner.TauntServerRpc();
        Require(Last(Fighter).PuppetActor == Runner.NetworkObjectId && Last(Runner).Wait == 5,
            "the remote owner can wear the same teammate at the custom deadline");
        Net.Disconnect(Runner.OwnerClientId);
        Tick(1146.125f);
        Require(Last(Chef).PuppetActor == 0 && Last(Fighter).PuppetShell == 0 && Fighter.IsSpawned,
            "the passenger is released when the remote puppeteer disconnects");
    }

    private static void CheckPuppetCleanup()
    {
        SeatPlayers(4, 4);
        EnterLobby(1150);
        StartRound(1151, PuppetDrill, ChefStyle.Listen);
        Fighter.CharacterController.transform.position = new Vector3(.1f);
        Scout.CharacterController.transform.position = new Vector3(.2f);
        Other.CharacterController.transform.position = new Vector3(.3f);
        var nearest = CarryForMove(Fighter, 1152);
        var farther = CarryForMove(Scout, 1153);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetShell == Fighter.NetworkObjectId,
            "a farther empty-handed rat cannot displace the nearest eligible carrying teammate");
        RequireLeftBehind(nearest, Fighter, new Vector3(.1f));
        Require(Scout.HeldObject == farther && farther.HeldBy == Scout && farther.Drops == 0,
            "scanning a second teammate does not drop that teammate's item");
        Net.Disconnect(Fighter.OwnerClientId);
        Tick(1151.125f);
        Require(Last(Chef).PuppetShell == 0 && !Runner.IsHeldByChef && Last(Runner).Wait == 19.875f,
            "a disconnected passenger is released before despawn while the next round uses the default cooldown");
        Tick(1171);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetShell == Scout.NetworkObjectId, "a stale disconnected body cannot be reselected");
        RequireLeftBehind(farther, Scout, new Vector3(.2f));
        Scout.IsSpawned = false;
        Tick(1171.125f);
        Require(Last(Chef).PuppetActor == 0 && Last(Runner).Wait == 19.875f,
            "despawning the passenger ends the pairing without refunding cooldown");
        Scout.IsSpawned = true;
        Tick(1191);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetActor == Runner.NetworkObjectId, "the actor can pair again after a despawn");
        StartRound(1191.375f, PuppetDrill, ChefStyle.Listen);
        Require(Last(Chef).PuppetActor == 0 && Last(Scout).PuppetShell == 0 && Last(Runner).Wait == 0,
            "a direct restart cannot carry either body or the actor's cooldown into a new match");
        SeatPlayers(4, 4);
        StartRound(1192, PuppetDrill, ChefStyle.Listen);
        var old = Fighter;
        void Restart(Unity.Netcode.NetworkBehaviourReference before, Unity.Netcode.NetworkBehaviourReference after)
        {
            SeatPlayers(4, 4);
            StartRound(1193, PuppetDrill, ChefStyle.Listen);
            Runner.TauntServerRpc();
            Require(Last(Fighter).PuppetShell == Fighter.NetworkObjectId, "the next round starts paired");
        }
        old.HeldByVar.OnValueChanged += Restart;
        Runner.TauntServerRpc();
        Runner.Grab(Chef);
        old.HeldByVar.OnValueChanged -= Restart;
        RequireNoListeners(old.HeldByVar.GetType(), old.HeldByVar);
        Tick(1193.5f);
        Require(Fighter != old && Last(Fighter).PuppetShell == Fighter.NetworkObjectId,
            "a capture callback from the old round must not release the new pair with reused object IDs");
    }
}
