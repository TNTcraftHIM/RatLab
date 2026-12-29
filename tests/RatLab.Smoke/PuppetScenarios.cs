using System;
using System.Linq;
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
                Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 0 && Last(Runner).BoostUntil == 0, reason);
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
            Last(Runner).Wait == 19 && Last(Runner).Cooldown == 20 && Last(Runner).BoostUntil == 0,
            "voluntary release during cooldown costs nothing and grants no escape boost");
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
        Require(Last(Runner).Wait == 0 && Last(Scout).PuppetActor == 0 && Almost(Runner.HungerAmountVar.Value, .69f) &&
            Last(Runner).BoostUntil == 0, "voluntary release after cooldown also stays free and grants no boost");

        CheckPuppetCapture();
        CheckPuppetRaces();
        CheckPuppetCosts();
        CheckPuppetCleanup();
        CheckPuppetTarget();
        CheckPuppetEscape();
        CheckPuppetRotationRelease();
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
        Tick(1091.5f);
        Require(Last(Runner).PuppetShell == Fighter.NetworkObjectId && Last(Runner).BoostUntil == 0,
            "pairing and failed grabs leave the disguise in place without a boost");
        CheckPuppetStep(1f);
        Runner.Grab(Chef);
        Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && !Runner.IsHeldByChef &&
            Runner.pickup.grabs == 0 && Fighter.pickup.grabs == 1, "an inner hit grabs only the real outer body once");
        Tick(1091.625f);
        Require(Last(Chef).PuppetShell == 0 && Last(Runner).PuppetActor == 0 && Chef.HeldRat == Fighter &&
            Last(Runner).Wait == 19.375f && Last(Runner).BoostUntil == 1093.5 && Last(Fighter).BoostUntil == 0,
            "only the actor gains two seconds from the real grab while the chef keeps the passenger and cooldown runs");
        CheckPuppetStep(1.35f);
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        float hunger = Runner.HungerAmountVar.Value;
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetActor == 0 && Runner.HungerAmountVar.Value == hunger && Last(Runner).BoostUntil == 1093.5,
            "dropping the passenger and retrying during cooldown do not cancel or renew the boost");
        Tick(1093.5f);
        Require(Last(Runner).BoostUntil == 0 && Last(Runner).Wait == 17.5f,
            "the host clears the escape at the two-second boundary while the pairing cooldown continues");
        CheckPuppetStep(1f);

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
            Fighter.RatStateVar.Value == RatController.RatState.Dead && Fighter.ControllingClientIdVar.Value == 999 &&
            Last(Runner).BoostUntil == 1113.25,
            "the same two-second escape applies to a captured corpse without changing its state or controller");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Tick(1131.125f);
        Runner.TauntServerRpc();
        Require(Last(Runner).Wait == .125f && Last(Chef).PuppetActor == 0, "grabbing a corpse cannot shorten cooldown");
        Tick(1131.25f);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetShell == Fighter.NetworkObjectId, "a dropped corpse can be worn again at the deadline");
        Fighter.Grab(Chef);
        Tick(1131.375f);
        Require(Chef.HeldRat == Fighter && Fighter.pickup.grabs == 3 && Last(Chef).PuppetActor == 0 &&
            Last(Runner).BoostUntil == 1133.25, "picking the corpse directly grants the same boost with one native grab");
    }

    private static void CheckPuppetStep(float factor, bool sprint = false, bool airborne = false, bool idle = false)
    {
        var input = InputController.instance;
        var camera = GameCamera.instance.transform;
        var prior = (input.Move, input.sprintHeld, camera.right);
        var rat = Runner;
        var saved = (rat.Velocity, rat.IsGroundedOrClimbing, rat.IsSprinting, rat.SprintAmountVar.Value, rat.SimulateThrust);
        var movement = rat.Movement;
        float thrust = sprint ? movement.SprintAcceleration : airborne ? movement.AirAcceleration : movement.Acceleration;
        if (rat.HeldObject)
            thrust *= movement.HoldingObjectAccelerationRatio;
        float dt = Time.fixedDeltaTime;
        float drag = airborne ? movement.AirDrag : movement.Drag;
        float cost = dt / movement.SprintDuration;
        camera.right = new Vector3(1);
        input.Move = idle ? Vector3.zero : new Vector3(1);
        input.sprintHeld = rat.IsSprinting = sprint;
        rat.SprintAmountVar.Value = sprint ? .5f : 0;
        rat.IsGroundedOrClimbing = !airborne;
        rat.Velocity = Vector3.zero;
        rat.SimulateThrust = true;
        rat.PhysicsTick();
        var step = rat.CharacterController.AppliedStep;
        Require(Almost(step.x, idle ? 0 : thrust * dt * drag * factor) && step.z == 0 &&
            Almost(step.y, airborne ? -movement.Gravity * dt : 0) && rat.IsSprinting == sprint &&
            Almost(rat.SprintAmountVar.Value, sprint ? .5f - cost : cost),
            $"puppet thrust x{factor} keeps native gravity and stamina (sprint={sprint}, air={airborne}, idle={idle}, x={step.x})");
        (input.Move, input.sprintHeld, camera.right) = prior;
        (rat.Velocity, rat.IsGroundedOrClimbing, rat.IsSprinting, rat.SprintAmountVar.Value, rat.SimulateThrust) = saved;
    }

    private static void CheckPuppetEscape()
    {
        SeatPlayers(2, 0);
        EnterLobby(Time.time + .125f);
        var jobs = new[] { Job.Puppeteer, Job.None };
        StartRound(Time.time + .125f, jobs, ChefStyle.Listen);
        Runner.TauntServerRpc();
        Require(Last(Runner).PuppetShell == Fighter.NetworkObjectId, "the remote puppeteer has a passenger");
        Fighter.HeldByVar.Value = new(Chef);
        Tick(Time.time + .5f);
        Require(!Chef.HeldRat && Last(Runner).BoostUntil == 0,
            "a one-sided holder reference cannot certify a successful capture");
        Fighter.HeldByVar.Value = default;

        double offset = Net.ServerTime.Offset;
        Net.ServerTime.Offset = 7.5;
        StartRound(Time.time + .125f, jobs, ChefStyle.Listen);
        Runner.TauntServerRpc();
        var paired = Snapshot(Runner);
        Tick(Time.time + .5f);
        double until = Net.ServerTime.Time + 2;
        Fighter.Grab(Chef);
        Tick(Time.time + .125f);
        var captured = Snapshot(Runner);
        Require(Chef.HeldRat == Fighter && Decode<Frame>(captured).BoostUntil == until &&
            Last(Fighter).BoostUntil == 0 && Last(Chef).BoostUntil == 0,
            "a direct live capture sends only the remote actor a deadline on the server clock");
        Tick(Time.time + .5f);
        Require(Last(Runner).BoostUntil == until && Last(Runner).Wait == 18.875f,
            "subsequent broadcasts keep the original capture deadline and pairing cooldown");
        Net.ServerTime.Offset = offset;
        AsGuest(Runner, messages =>
        {
            var clock = Runner.NetworkManager.ServerTime;
            clock.Offset = until - Time.time - 1;
            messages.Inject(Fighter.OwnerClientId, captured);
            CheckPuppetStep(1f);
            messages.Inject(0, captured);
            CheckPuppetStep(1.35f);
            CheckPuppetStep(1.35f, sprint: true);
            CheckPuppetStep(1.35f, airborne: true);
            CheckPuppetStep(1.35f, idle: true);
            Runner.HeldObject = new PickUpInteractable();
            Runner.Movement.HoldingObjectAccelerationRatio = .625f;
            CheckPuppetStep(1.35f);
            Runner.HeldObject = null;
            Runner.caged = true;
            CheckPuppetStep(1f);
            Runner.caged = false;
            Runner.NetworkObjectId += 1000;
            CheckPuppetStep(1f);
            Runner.NetworkObjectId -= 1000;

            // 只推进服务器时钟。本地收包时间和物理步数量不能延长加速。
            clock.Offset = until - Time.time - .015625;
            messages.Inject(0, captured);
            CheckPuppetStep(1.35f);
            clock.Offset = until - Time.time;
            CheckPuppetStep(1f);
            messages.Inject(0, captured);
            CheckPuppetStep(1f);
            Require(messages.Sent.Count == 0, "the escape needs no guest action or extra network requests");
        }, paired);
    }

    private static void CheckPuppetRotationRelease()
    {
        SeatPlayers(2, 0);
        EnterLobby(Time.time + .125f);
        var pool = JobDraw.Roles.Where(job => job != Job.Wildcard).ToList();
        var pick = UnityEngine.Random.Pick;
        UnityEngine.Random.Pick = (low, high) => low == 0 && high == pool.Count ? pool.IndexOf(Job.Puppeteer) : null;
        StartRound(Time.time + .125f, new[] { Job.Wildcard, Job.None }, ChefStyle.Listen);
        UnityEngine.Random.Pick = pick;
        Runner.TauntServerRpc();
        var paired = Last(Runner);
        Require(paired.Job == Job.Puppeteer && paired.RotationAt > Net.ServerTime.Time &&
            paired.PuppetShell == Fighter.NetworkObjectId, "the wildcard has a live disguise before changing skills");
        double offset = Net.ServerTime.Offset;
        Net.ServerTime.Offset = paired.RotationAt - Time.time;
        Tick(Time.time);
        Require(Last(Runner).Job != Job.Puppeteer && Last(Runner).BoostUntil == 0 && Last(Fighter).PuppetShell == 0,
            "rotating out of puppetry releases the passenger without a capture bonus");
        Net.ServerTime.Offset = offset;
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
            double until = Net.ServerTime.Time + 2;
            target.Grab(Chef);
            Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && !Runner.IsHeldByChef, "the outer rat is held");
            Scout.TauntServerRpc();
            Require(!Chef.HeldRat && !Fighter.IsHeldByChef, "thunder drops the passenger before the next host update");
            Tick(Time.time + .125f);
            Require(Last(Chef).PuppetActor == 0 && Last(Fighter).PuppetShell == 0 && Runner.HungerAmountVar.Value == hunger &&
                Last(Runner).Wait == 19.875f && Last(Runner).BoostUntil == until,
                "a same-frame thunder drop preserves the original capture deadline and ends upkeep");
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
            Last(Runner).Wait == 4 && Last(Runner).BoostUntil == 0,
            "exhaustion preserves the remaining cooldown without granting a boost");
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
        Require(Last(Chef).PuppetShell == 0 && !Runner.IsHeldByChef && Last(Runner).Wait == 19.875f &&
            Last(Runner).BoostUntil == 0, "a passenger disconnect releases the disguise without a boost or cooldown refund");
        Tick(1171);
        Runner.TauntServerRpc();
        Require(Last(Chef).PuppetShell == Scout.NetworkObjectId, "a stale disconnected body cannot be reselected");
        RequireLeftBehind(farther, Scout, new Vector3(.2f));
        Scout.IsSpawned = false;
        Tick(1171.125f);
        Require(Last(Chef).PuppetActor == 0 && Last(Runner).Wait == 19.875f && Last(Runner).BoostUntil == 0,
            "despawning the passenger ends the pairing without granting a boost or refunding cooldown");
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
        Require(Fighter != old && Last(Fighter).PuppetShell == Fighter.NetworkObjectId && Last(Runner).BoostUntil == 0,
            "a stale capture callback cannot release or boost the new pair with reused object IDs");
    }
}
