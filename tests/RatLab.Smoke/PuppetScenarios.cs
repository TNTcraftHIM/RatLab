using System;
using System.Linq;
using System.Reflection;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static readonly Job[] PuppetDrill = { Job.Puppeteer, Job.Fighter, Job.Scout, Job.Magician };

    // GunTarget snapshots the bounds. Refresh every body on the ray when the rats move.
    private static void AimPuppetAt(RatController target, float distance = .2f)
    {
        Runner.FirstPersonCameraPosition.position = Runner.CharacterController.bounds.center;
        Runner.FirstPersonCameraPosition.forward = new Vector3(1);
        target.CharacterController.transform.position = Runner.FirstPersonCameraPosition.position +
            new Vector3(distance) - Vector3.up * target.CharacterController.WorldExtents.y;
        GunRange.Objects = Game.RatControllers.Where(rat => rat != Runner).Select(GunTarget).ToArray();
    }

    private static void CheckPuppet()
    {
        SeatPlayers(4, 4);
        EnterLobby(1040);
        StartRound(1041, PuppetDrill, ChefStyle.Listen);
        Scout.CharacterController.transform.position = new Vector3(.25f);
        Other.CharacterController.transform.position = new Vector3(5);
        AimPuppetAt(Fighter);
        void Reject(string reason)
        {
            Tick(Time.time + .125f);
            float hunger = Runner.HungerAmountVar.Value;
            int before = Bus.Sent.Count;
            Runner.PressTaunt();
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
        Scout.EnteredObject = new RatEnterable();
        Reject("neither a caged nor a hidden rat can serve as a puppet");
        Fighter.caged = false;
        Scout.EnteredObject = null;
        var meal = PickFood(Fighter, 1046, .25f, instant: false);
        var cheese = meal.PickupInteractable;
        Scout.CharacterController.transform.position = new Vector3(3);
        AimPuppetAt(Fighter);
        cheese.HeldByVar.Value = new(Scout);
        Reject("an item held by a different rat cannot be removed to start the disguise");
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
        Scout.CharacterController.transform.position = new Vector3(.25f);
        AimPuppetAt(Fighter);
        var door = new CageDoorInteractable();
        UiProbe.Interactables = new Interactable[] { door };
        door.StartInteract(Runner);
        Reject("an ongoing interaction by the actor prevents pairing");
        door.StopInteract(Runner);
        door.StartInteract(Fighter);
        var cargo = CarryForMove(Scout, 1047, sign: true);
        Runner.PressTaunt();
        Require(Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == 1 &&
            door.InteractingPlayer == Fighter && door.IsTimingVar.Value && Scout.HeldObject == cargo && cargo.Drops == 0,
            "a timer starting on the front rat before LateUpdate cannot redirect the press to the rat behind it");
        Fighter.CharacterController.transform.position = Vector3.forward * .2f;
        AimPuppetAt(Scout, .25f);
        Tick(1042);
        Runner.PressTaunt();
        Require(Last(Chef).PuppetActor == Runner.NetworkObjectId && Last(Fighter).PuppetShell == Scout.NetworkObjectId &&
            Last(Runner).PuppetShell == Scout.NetworkObjectId && door.InteractingPlayer == Fighter && door.IsTimingVar.Value,
            "aiming at the other teammate leaves the nearer rat's interaction running");
        RequireLeftBehind(cargo, Scout, new Vector3(.25f));
        door.StopInteract(Fighter);
        UiProbe.Interactables = Array.Empty<Interactable>();
        Require(Almost(Runner.HungerAmountVar.Value, .95f) && Scout.HungerAmountVar.Value == 1 &&
            Last(Runner).Wait == 20 && Last(Runner).Cooldown == 20 && Last(Scout).Wait == 0 && Last(Fighter).Wait == 0,
            "only the actor pays five points and starts a twenty-second cooldown on pairing");

        int sent = Bus.Sent.Count;
        Scout.PressTaunt();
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
        PressListen(Chef.OwnerClientId);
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
        Runner.PressTaunt();
        Require(Last(Chef).PuppetActor == 0 && Last(Scout).PuppetShell == 0 && Almost(Runner.HungerAmountVar.Value, .94f) &&
            Last(Runner).Wait == 19 && Last(Runner).Cooldown == 20 && Last(Runner).BoostUntil == 0,
            "voluntary release during cooldown costs nothing and grants no escape boost");
        Tick(1043.125f);
        Scout.PressTaunt();
        Require(Last(Scout).BoostUntil > Time.time, "the released passenger can immediately use their own skill");
        door.StartTimedInteractionServerRpc(new(Scout));
        door.PerformTapServerRpc(new(Scout));
        item.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        Require(door.InteractingPlayer == Scout && door.Taps == 1 && item.HeldBy == Scout && Scout.HeldObject == item,
            "the released passenger regains normal interaction immediately");
        door.StopInteract(Scout);
        item.Drop(Scout);
        AimPuppetAt(Scout);
        Tick(1061.875f);
        sent = Bus.Sent.Count;
        Runner.PressTaunt();
        Require(Bus.Sent.Count == sent && Last(Runner).Wait == .125f && Last(Scout).PuppetActor == 0 &&
            Almost(Runner.HungerAmountVar.Value, .94f), "an early retry after voluntary release costs nothing");
        Tick(1062);
        Runner.PressTaunt();
        Require(Last(Scout).PuppetActor == Runner.NetworkObjectId && Last(Runner).Wait == 20 &&
            Almost(Runner.HungerAmountVar.Value, .89f), "the cooldown expires exactly twenty seconds after pairing");
        Time.deltaTime = 1;
        for (int second = 1; second <= 20; second++)
            Tick(1062 + second);
        Time.deltaTime = delta;
        Require(Last(Runner).Wait == 0 && Last(Scout).PuppetActor == Runner.NetworkObjectId &&
            Almost(Runner.HungerAmountVar.Value, .69f), "the cooldown can expire while the passenger remains attached");
        Runner.PressTaunt();
        Require(Last(Runner).Wait == 0 && Last(Scout).PuppetActor == 0 && Almost(Runner.HungerAmountVar.Value, .69f) &&
            Last(Runner).BoostUntil == 0, "voluntary release after cooldown also stays free and grants no boost");

        CheckPuppetCapture();
        CheckPuppetRaces();
        CheckPuppetTube();
        CheckPuppetCosts();
        CheckPuppetCleanup();
        CheckPuppetTarget();
        CheckPuppetRequest();
        CheckPuppetBowl();
        CheckPuppetEscape();
        CheckPuppetGrabBoostRegression();
        CheckPuppetRotationRelease();
        CheckStunnedPassenger();
        GunRange.Objects = null;
    }

    private static void CheckStunnedPassenger()
    {
        var traps = MatchOption("Traps");
        bool saved = traps.Value;
        float delta = Time.deltaTime;
        var actions = UiProbe.Interactables;
        var target = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Puppet", throwOnError: true)
            .GetMethod("HasTarget", BindingFlags.Static | BindingFlags.NonPublic);
        bool Available() => (bool)target.Invoke(null, new object[] { Runner });
        void Prepare(bool enhanced, bool observe)
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 3);
            traps.Value = enhanced;
            StartRound(Time.time + 1, new[] { Job.Puppeteer, Job.Fighter, Job.None }, ChefStyle.Listen);
            Scout.CharacterController.transform.position = new Vector3(3);
            AimPuppetAt(Fighter);
            Fighter.RatStateVar.Value = RatController.RatState.Stunned;
            if (observe)
                Tick(Time.time + .5f);
        }
        try
        {
            Time.deltaTime = .25f;
            foreach (bool enhanced in new[] { false, true })
            {
                Prepare(enhanced, observe: true);
                var help = Fighter.Revive;
                UiProbe.Interactables = new Interactable[] { help };
                Scout.CharacterController.transform.position = new Vector3(.4f);
                help.StartInteract(Scout);
                help.LateUpdate();
                Require(!Available(), "a teammate's active revival cannot be interrupted by the disguise prompt");
                Runner.PressTaunt();
                Require(Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == 1 &&
                    help.IsTimingVar.Value && help.InteractingPlayer == Scout && help.FillAmountVar.Value == .25f,
                    "an attempted disguise preserves the live rescue, its progress and the caster's resources");
                help.StopInteract(Scout);
                Scout.CharacterController.transform.position = new Vector3(3);
                Tick(Time.time + .125f);
                Require(Available(), "a stunned live teammate becomes eligible after the rescue stops");
                Runner.PressTaunt();
                Require(Last(Runner).PuppetShell == Fighter.NetworkObjectId && Last(Runner).Wait == 20 &&
                    Almost(Runner.HungerAmountVar.Value, .95f), "wearing a stunned ally spends the ordinary cost once");
                Runner.CharacterController.transform.position = new Vector3(3);
                Draw();
                Require(Fighter.CharacterController.transform.position == Runner.CharacterController.transform.position &&
                    Fighter.RatStateVar.Value == RatController.RatState.Stunned && !help.CanBeInteractedBy(Scout),
                    "the unconscious passenger follows without becoming a second rescue target");
                help.StartTimedInteractionServerRpc(new(Scout));
                Tick(Time.time + .5f);
                Require(!help.IsTimingVar.Value && help.Revives == 0 && Last(Fighter).TrapMeters == (enhanced ? 12 : -1),
                    "a late revival request cannot treat the passenger in either trap mode");
                Runner.PressTaunt();
                Require(Last(Runner).PuppetShell == 0 && Last(Runner).BoostUntil == 0 &&
                    Fighter.RatStateVar.Value == RatController.RatState.Stunned && help.CanBeInteractedBy(Scout),
                    "voluntary release restores the native rescue without waking the ally or granting escape speed");
                help.StartInteract(Scout);
                help.Advance(1);
                Require(help.Revives == 1 && !Fighter.IsStunnedOrDead(), "a released passenger can still be revived once");
            }

            Prepare(enhanced: true, observe: false);
            Runner.PressTaunt();
            Require(Last(Fighter).PuppetActor == Runner.NetworkObjectId && Last(Fighter).TrapMeters == 12,
                "a disguise starting before the first host injury tick retains the new injury");
            Fighter.RatStateVar.Value = RatController.RatState.Normal;
            Tick(Time.time + .5f);
            Require(Last(Fighter).PuppetActor == Runner.NetworkObjectId && Last(Fighter).TrapMeters == 12 &&
                Last(Runner).Wait == 19.5f && Almost(Runner.HungerAmountVar.Value, .9475f),
                "a natural wake keeps the same disguise, injury, ongoing drain and original cooldown");
            Runner.PressTaunt();
            Scout.CharacterController.transform.position = Fighter.CharacterController.transform.position;
            Require(Fighter.Revive.CanBeInteractedBy(Scout) && Fighter.Revive.Revives == 0 && Last(Fighter).TrapMeters == 12,
                "a naturally awakened ally can still receive treatment after release");

            foreach (string end in new[] { "capture", "death", "disconnect" })
            {
                Prepare(enhanced: true, observe: false);
                Runner.PressTaunt();
                double until = Net.ServerTime.Time + 2;
                if (end == "capture")
                    Runner.Grab(Chef);
                else if (end == "death")
                    Fighter.RatStateVar.Value = RatController.RatState.Dead;
                else
                    Net.Disconnect(Fighter.OwnerClientId);
                Tick(Time.time + .5f);
                Require(Last(Runner).PuppetShell == 0 && Last(Runner).BoostUntil == (end == "capture" ? until : 0) &&
                    (end == "capture" ? Chef.HeldRat == Fighter && Fighter.RatStateVar.Value == RatController.RatState.Stunned :
                        !Chef.HeldRat), $"stunned passenger {end} ends the disguise and only a real capture grants the boost");
            }
        }
        finally
        {
            UiProbe.Interactables = actions;
            Time.deltaTime = delta;
            traps.Value = saved;
        }
    }

    private static void CheckPuppetTarget()
    {
        var target = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Puppet", throwOnError: true)
            .GetMethod("HasTarget", BindingFlags.Static | BindingFlags.NonPublic);
        bool Available() => (bool)target.Invoke(null, new object[] { Runner });
        void RejectStart(string reason)
        {
            Tick(Time.time + .125f);
            Require(!Available(), reason);
            Runner.PressTaunt();
            Require(Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == 1, reason);
        }

        EnterLobby(Time.time + 1);
        SeatPlayers(2, 2);
        StartRound(Time.time + 1, new[] { Job.Puppeteer, Job.Fighter }, ChefStyle.Listen);
        AimPuppetAt(Fighter, .251f);
        Require(!Available(), "a teammate just outside reach cannot enable disguise");
        Runner.PressTaunt();
        Require(Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == 1,
            "a taunt with no target costs nothing");
        AimPuppetAt(Fighter, .25f);
        Require(Available(), "a live teammate on the exact reach boundary enables disguise");
        Runner.EmoteIndexVar.Value = 1;
        RejectStart("an emote without a crosshair cannot use the previous eye direction");
        Runner.EmoteIndexVar.Value = -1;
        Runner.FirstPersonCameraPosition.forward = Vector3.forward;
        RejectStart("a point-blank teammate outside the crosshair cannot be worn");
        AimPuppetAt(Fighter);
        GunRange.Objects = new[] { GunTarget(Fighter), new Collider
        {
            bounds = new Bounds(Runner.FirstPersonCameraPosition.position + new Vector3(.05f), Vector3.one * .02f)
        } };
        RejectStart("an obstruction across only the eye ray blocks the disguise");
        AimPuppetAt(Fighter, .25f);
        Physics.Wall = true;
        Require(!Available(), "a wall immediately hides an otherwise eligible target");
        Physics.Wall = false;
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Require(!Available(), "a dying teammate still in control is unavailable");
        Fighter.ControllingClientIdVar.Value = 999;
        Require(Available(), "the parked corpse can be worn");
        Fighter.CharacterController.transform.position = new Vector3(.2f, 0, .12f);
        var grab = GunTarget(Fighter);
        grab.Tag = "Untagged";
        grab.gameObject.transform.name = "GrabSize";
        grab.bounds.extents = Vector3.one * .15f;
        GunRange.Objects = new[] { grab, GunTarget(Fighter) };
        RejectStart("clipping only a nearby corpse's GrabSize cannot start a disguise");
        var extents = Fighter.CharacterController.WorldExtents;
        Fighter.CharacterController.WorldExtents = extents * 1.5f;
        AimPuppetAt(Fighter, .301f);
        RejectStart("a larger corpse one millimetre outside its own contact distance is out of reach");
        AimPuppetAt(Fighter, .30f);
        Require(Available(), "a larger corpse is eligible at the sum of both radii plus five centimetres");
        Fighter.CharacterController.WorldExtents = extents;
        AimPuppetAt(Fighter, .25f);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Fighter.ControllingClientIdVar.Value = Fighter.OwnerClientId;

        var door = new CageDoorInteractable();
        var previous = UiProbe.Interactables;
        UiProbe.Interactables = new Interactable[] { door };
        foreach (var busy in new[] { Runner, Fighter })
        {
            busy.Teleport = new TeleportTube();
            RejectStart("either rat entering a tube prevents starting a disguise");
            busy.Teleport = null;
            busy.TeleporterFadeProgress = .25f;
            Require(Available(), "the local screen fade on either rat does not hide a target outside the tube");
            busy.TeleporterFadeProgress = 0;
            var bowl = new RatEnterable();
            bowl.LetRatEnterServerRpc(new(busy));
            RejectStart("neither rat can start a disguise from inside a bowl");
            bowl.LetRatLeaveServerRpc();

            door.StartInteract(busy);
            door.LateUpdate();
            Tick(Time.time + .125f);
            Require(!Available(), "a native timer on either body prevents the disguise prompt");
            Runner.PressTaunt();
            Require(door.IsTimingVar.Value && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0,
                "a taunt cannot interrupt the ongoing interaction or start cooldown");
            door.StopInteract(busy);
            Require(Available(), "stopping the native timer restores the target");
        }
        UiProbe.Interactables = previous;
        Runner.Grab(Chef);
        Tick(Time.time + .125f);
        Require(!Available(), "being held suppresses the target even with a free teammate nearby");
        Runner.PressTaunt();
        Require(Last(Runner).Struggle == 1 && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0,
            "a held puppeteer struggles without attempting a disguise");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Tick(Time.time + .125f);
        Runner.TeleporterFadeProgress = .25f;
        Runner.PressTaunt();
        Runner.TeleporterFadeProgress = 0;
        Require(!Available() && Last(Runner).PuppetShell == Fighter.NetworkObjectId && Last(Runner).Wait == 20,
            "the host accepts a disguise during the local screen fade and only release remains available");
        Tick(Time.time + .125f);
        Runner.PressTaunt();
        AimPuppetAt(Fighter);
        Require(Available() && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 19.875f,
            "after release the reachable target and remaining cooldown are independent");
    }

    private static void CheckPuppetRequest()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        StartRound(Time.time + 1, new[] { Job.Puppeteer, Job.Fighter, Job.Scout }, ChefStyle.Listen);
        var opening = Snapshot(Runner);
        Scout.CharacterController.transform.position = Vector3.forward * .2f;
        AimPuppetAt(Fighter, .25f);
        var request = PuppetPacket(Runner, Fighter.NetworkObjectId + 1);
        int sent = Bus.Sent.Count;
        Fighter.CharacterController.transform.position = new Vector3(.251f);
        Bus.Inject(Runner.OwnerClientId, request);
        Fighter.CharacterController.transform.position = new Vector3(.25f);
        Fighter.caged = true;
        Bus.Inject(Runner.OwnerClientId, request);
        Fighter.caged = false;
        Require(Bus.Sent.Count == sent && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0 &&
            Runner.HungerAmountVar.Value == 1, "a target moving out of reach or entering a cage cannot redirect a guest's press");
        var size = Runner.CharacterController.WorldExtents;
        Runner.CharacterController.WorldExtents = size * .5f;
        Bus.Inject(Runner.OwnerClientId, request);
        Runner.CharacterController.WorldExtents = size;
        Runner.EmoteIndexVar.Value = 1;
        Bus.Inject(Runner.OwnerClientId, request);
        Runner.EmoteIndexVar.Value = -1;
        Require(Bus.Sent.Count == sent && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 0 &&
            Runner.HungerAmountVar.Value == 1, "the host also rechecks the puppeteer's own size and emote state");
        Bus.Inject(Runner.OwnerClientId, request);
        Require(Last(Chef).PuppetShell == Fighter.NetworkObjectId && Last(Runner).Wait == 20 &&
            Almost(Runner.HungerAmountVar.Value, .95f), "the host wears the requested body even with another rat closer");

        AsGuest(Runner, messages =>
        {
            AimPuppetAt(Fighter, .25f);
            Runner.EmoteIndexVar.Value = 1;
            InputController.instance.taunt = true;
            Draw();
            Require(messages.Sent.Count == 0, "a guest with no crosshair submits no disguise request");
            Runner.EmoteIndexVar.Value = -1;
            InputController.instance.taunt = true;
            Draw();
            var press = Decode<PressMessage>(messages.Sent.Single().Bytes).Read();
            Require(press.Role == RoleKeys.Of(Job.Puppeteer) && press.TargetPlusOne == Fighter.NetworkObjectId + 1,
                "the guest sends the aimed body even with a closer rat at the side");
        }, opening);
    }

    private static void CheckPuppetTube()
    {
        SeatPlayers(2, 2);
        EnterLobby(Time.time + .125f);
        StartRound(Time.time + .125f, new[] { Job.Puppeteer, Job.Fighter }, ChefStyle.Listen);
        AimPuppetAt(Fighter);
        Runner.PressTaunt();
        var entrance = new TeleportTube { LinkedTeleporter = new TeleportTube() };
        var exit = entrance.LinkedTeleporter.TargetTransform;
        exit.position = new Vector3(4, 1, -3);
        void Follow(string stage)
        {
            Tick(Time.time + .5f);
            Draw();
            Require(Last(Fighter).PuppetActor == Runner.NetworkObjectId && Last(Chef).PuppetShell == Fighter.NetworkObjectId &&
                Fighter.CharacterController.transform.position == Runner.CharacterController.transform.position, stage);
        }

        // Collider contacts and fades on the two bodies need not change on the same host frame.
        float delta = Time.deltaTime;
        Time.deltaTime = .5f;
        Runner.Teleport = entrance;
        Follow("the pilot can enter the tube with a live passenger");
        Runner.UseTeleporter(entrance);
        Runner.Teleport = null;
        Fighter.Teleport = entrance;
        Follow("the passenger follows to the linked exit while still touching the entrance");
        Fighter.Teleport = null;
        Runner.TeleporterFadeProgress = .25f;
        Follow("a lingering fade on the pilot cannot break the disguise");
        Runner.TeleporterFadeProgress = 0;
        Fighter.TeleporterFadeProgress = .25f;
        Follow("the passenger may finish fading later than the pilot");
        Fighter.TeleporterFadeProgress = 0;
        Follow("the live passenger stays attached after both fades have cleared");
        Time.deltaTime = delta;
        var carried = Snapshot(Fighter);
        Require(Fighter.CharacterController.transform.position == exit.position && Fighter.BodyMoves == 0 &&
            Fighter.ControllingClientIdVar.Value == Fighter.OwnerClientId && Fighter.HungerAmountVar.Value == 1 &&
            Almost(Runner.HungerAmountVar.Value, .925f) && Last(Runner).Wait == 17.5f && Last(Runner).BoostUntil == 0,
            "the original passenger follows without a second teleport, new charge, cooldown reset or boost");

        entrance.LinkedTeleporter.LinkedTeleporter = entrance;
        Runner.UseTeleporter(entrance.LinkedTeleporter);
        Runner.TeleporterFadeProgress = .25f;
        Draw();
        double until = Net.ServerTime.Time + 2;
        Runner.Grab(Chef);
        Tick(Time.time + .125f);
        Require(Chef.HeldRat == Fighter && !Runner.IsHeldByChef && Last(Fighter).PuppetActor == 0 &&
            Last(Runner).BoostUntil == until, "a real grab during the exit fade still catches the passenger and starts escape");
        Runner.Teleport = entrance;
        CheckPuppetStep(1f);
        Runner.Teleport = null;
        CheckPuppetStep(1.35f);
        Runner.TeleporterFadeProgress = 0;
        var released = Snapshot(Fighter);
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Runner.CharacterController.transform.position = exit.position;
        AsGuest(Fighter, messages =>
        {
            Fighter.CharacterController.transform.position = Vector3.zero;
            Fighter.PhysicsTick();
            Require(!Fighter.CanControlCharacter() && Fighter.CharacterController.transform.position == exit.position,
                "the passenger's own physics step follows the exit without regaining input");
            messages.Inject(0, released);
            Require(Fighter.CanControlCharacter(), "the released passenger regains control after the chef drops them");
        }, carried);

        SeatPlayers(2, 0);
        StartRound(Time.time + .125f, new[] { Job.Puppeteer, Job.Fighter }, ChefStyle.Listen);
        Runner.PressPuppet(Fighter.NetworkObject);
        Runner.Teleport = entrance;
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .5f);
        Require(Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 19.5f && Last(Runner).BoostUntil == 0,
            "entering a tube cannot keep a dying passenger attached or reward a capture");
    }

    private static void CheckPuppetBowl()
    {
        void Pair()
        {
            SeatPlayers(3, 0);
            EnterLobby(Time.time + .125f);
            StartRound(Time.time + .125f, new[] { Job.Puppeteer, Job.Fighter, Job.None }, ChefStyle.Listen);
            Scout.CharacterController.transform.position = new Vector3(3);
            Runner.PressPuppet(Fighter.NetworkObject);
            Require(Last(Runner).PuppetShell == Fighter.NetworkObjectId, "the remote pilot has a live passenger");
        }

        Pair();
        var bowl = new RatEnterable();
        var other = new RatEnterable();
        bowl.LetRatEnterServerRpc(new(Fighter));
        Require(!Fighter.EnteredObject && !bowl.EnteredBy && bowl.IsOwner,
            "a delayed passenger request cannot take ownership of the bowl");
        other.LetRatEnterServerRpc(new(Scout));
        other.LetRatEnterServerRpc(new(Runner));
        Require(other.EnteredBy == Scout && !Runner.EnteredObject, "the pilot cannot replace another occupant");
        other.LetRatLeaveServerRpc();
        bowl.LetRatEnterServerRpc(new(Runner));
        bowl.LetRatEnterServerRpc(new(Scout));
        other.LetRatEnterServerRpc(new(Runner));
        Tick(Time.time + .5f);
        Require(bowl.EnteredBy == Runner && Runner.EnteredObject == bowl && bowl.OwnerClientId == Runner.OwnerClientId &&
            !Fighter.EnteredObject && !Scout.EnteredObject && !other.EnteredBy && Last(Fighter).PuppetActor == Runner.NetworkObjectId,
            "only the pilot owns one bowl and the passenger stays paired across stale entries");
        Require(!Runner.pickup.CanBeInteractedBy(Chef) && !Fighter.pickup.CanBeInteractedBy(Chef),
            "neither body offers a grab through the bowl");
        Runner.Grab(Chef);
        Fighter.Grab(Chef);
        Require(!Chef.HeldRat && Runner.pickup.grabs == 0 && Fighter.pickup.grabs == 0,
            "direct server requests against either body cannot grab through the bowl");

        // Voluntary exit before a pickup of the now empty bowl cannot grant a boost.
        bowl.LetRatLeaveServerRpc();
        bowl.Pickup.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        bowl.LetRatEnterServerRpc(new(Runner));
        Tick(Time.time + .5f);
        Require(!Runner.EnteredObject && !bowl.EnteredBy && Chef.HeldObject == bowl.Pickup &&
            Last(Chef).PuppetShell == Fighter.NetworkObjectId && Last(Runner).Wait == 19 && Last(Runner).BoostUntil == 0,
            "lifting the bowl preserves the disguise and a late entry cannot reclaim the held bowl");
        bowl.Pickup.Drop(Chef);
        Require(Runner.pickup.CanBeInteractedBy(Chef) && Fighter.pickup.CanBeInteractedBy(Chef),
            "the empty-handed chef can target both bodies again");
        double until = Net.ServerTime.Time + 2;
        Runner.Grab(Chef);
        bowl.LetRatEnterServerRpc(new(Fighter));
        Tick(Time.time + .125f);
        Require(Chef.HeldRat == Fighter && Last(Chef).PuppetActor == 0 && Last(Runner).BoostUntil == until &&
            !Fighter.EnteredObject && !bowl.EnteredBy && bowl.LeaveCalls == 1,
            "after uncovering, capture redirects once and a late entry cannot hide the captured passenger");

        Pair();
        bowl = new RatEnterable();
        bowl.LetRatEnterServerRpc(new(Runner));
        until = Net.ServerTime.Time + 2;
        bowl.Pickup.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        Tick(Time.time + .125f);
        Require(bowl.LeaveCalls == 1 && !bowl.EnteredBy && Chef.HeldObject == bowl.Pickup &&
            Last(Runner).PuppetShell == Fighter.NetworkObjectId && Last(Runner).BoostUntil == until,
            "a chef lifting an occupied bowl grants escape while the original passenger stays attached");
        Runner.PressPuppet();
        Require(Last(Runner).PuppetShell == 0 && Last(Runner).BoostUntil == until,
            "voluntary release preserves the remaining boost without restarting it");

        Pair();
        bowl = new RatEnterable();
        bowl.LetRatEnterServerRpc(new(Runner));
        Tick(Time.time + .5f);
        var covered = Snapshot(Fighter);
        Runner.PressPuppet();
        var released = Snapshot(Fighter);
        Require(!Runner.EnteredObject && !bowl.EnteredBy && bowl.IsOwner && bowl.LeaveCalls == 1 &&
            Last(Fighter).PuppetActor == 0 && Last(Runner).Wait == 19.5f && Last(Runner).BoostUntil == 0,
            "voluntary release leaves the bowl exactly once and keeps cooldown without granting escape");

        // Replay the guest's pair and release before the native bowl references have cleared there.
        Runner.EnteredObject = bowl;
        bowl.EnteredBy = Runner;
        AsGuest(Fighter, messages =>
        {
            Physics.CameraWallX = .001f;
            GameCamera.instance.LateUpdate();
            Physics.CameraWallX = float.PositiveInfinity;
            Require(GameCamera.instance.Target == Runner && GameCamera.instance.Cam.cullingMask != 0 &&
                !Fighter.CanControlCharacter(), "the passenger follows the pilot without blacking out under the bowl");
            messages.Inject(0, released);
            Require(Fighter.CanControlCharacter() && bowl.LeaveCalls == 1,
                "receiving the release restores input without a second exit request from the guest");
        }, covered);
        Runner.EnteredObject = null;
        bowl.EnteredBy = null;
    }

    private static void CheckPuppetCapture()
    {
        SeatPlayers(4, 4);
        EnterLobby(1090);
        StartRound(1091, PuppetDrill, ChefStyle.Listen);
        Scout.CharacterController.transform.position = new Vector3(.251f);
        Other.CharacterController.transform.position = new Vector3(3);
        AimPuppetAt(Fighter, .25f);
        Runner.PressTaunt();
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
        AimPuppetAt(Fighter);
        float hunger = Runner.HungerAmountVar.Value;
        Runner.PressTaunt();
        Require(Last(Chef).PuppetActor == 0 && Runner.HungerAmountVar.Value == hunger && Last(Runner).BoostUntil == 1093.5,
            "dropping the passenger and retrying during cooldown do not cancel or renew the boost");
        Tick(1093.5f);
        Require(Last(Runner).BoostUntil == 0 && Last(Runner).Wait == 17.5f,
            "the host clears the escape at the two-second boundary while the pairing cooldown continues");
        CheckPuppetStep(1f);

        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Tick(1111);
        Runner.PressTaunt();
        Require(Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == hunger,
            "a dead body still controlled by its owner and a rat beyond reach are excluded");
        Fighter.ControllingClientIdVar.Value = 999;
        var stale = CarryForMove(Fighter, 1052);
        Tick(1111.125f);
        Runner.PressTaunt();
        Require(Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == hunger &&
            stale.HeldBy == Fighter && Fighter.HeldObject == stale && stale.Drops == 0,
            "a parked corpse with stale cargo does not receive the living teammate's forced drop");
        stale.Drop(Fighter);
        Tick(1111.25f);
        Runner.PressTaunt();
        Require(Last(Chef).PuppetShell == Fighter.NetworkObjectId && Fighter.RatStateVar.Value == RatController.RatState.Dead &&
            Last(Runner).Wait == 20, "a parked corpse starts the same cooldown without revival");
        Runner.Grab(Chef);
        Tick(1111.375f);
        Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && !Runner.IsHeldByChef && Last(Chef).PuppetShell == 0 &&
            Fighter.RatStateVar.Value == RatController.RatState.Dead && Fighter.ControllingClientIdVar.Value == 999 &&
            Last(Runner).BoostUntil == 1113.25,
            "the same two-second escape applies to a captured corpse without changing its state or controller");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        AimPuppetAt(Fighter);
        Tick(1131.125f);
        Runner.PressTaunt();
        Require(Last(Runner).Wait == .125f && Last(Chef).PuppetActor == 0, "grabbing a corpse cannot shorten cooldown");
        Tick(1131.25f);
        Runner.PressTaunt();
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
        Runner.PressPuppet(Fighter.NetworkObject);
        Require(Last(Runner).PuppetShell == Fighter.NetworkObjectId, "the remote puppeteer has a passenger");
        Fighter.HeldByVar.Value = new(Chef);
        Tick(Time.time + .5f);
        Require(!Chef.HeldRat && Last(Runner).BoostUntil == 0,
            "a one-sided holder reference cannot certify a successful capture");
        Fighter.HeldByVar.Value = default;

        double offset = Net.ServerTime.Offset;
        Net.ServerTime.Offset = 7.5;
        StartRound(Time.time + .125f, jobs, ChefStyle.Listen);
        Runner.PressPuppet(Fighter.NetworkObject);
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
        var pool = JobDraw.Roles.Where(job => job != Job.Wildcard && JobDraw.EnabledByDefault(job)).ToList();
        Require(pool.Count == 10 && pool.Contains(Job.Tarot), "a default wildcard drill includes Tarot");
        var pick = UnityEngine.Random.Pick;
        UnityEngine.Random.Pick = (low, high) => low == 0 && high == pool.Count ? pool.IndexOf(Job.Puppeteer) : null;
        StartRound(Time.time + .125f, new[] { Job.Wildcard, Job.None }, ChefStyle.Listen);
        UnityEngine.Random.Pick = pick;
        Runner.PressPuppet(Fighter.NetworkObject);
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
            AimPuppetAt(Fighter);
            Runner.PressTaunt();
            paired = Snapshot(Fighter);
            Require(Decode<Frame>(paired).PuppetShell == Fighter.NetworkObjectId, "the fighter is the live outer rat");
            float hunger = Runner.HungerAmountVar.Value;
            double until = Net.ServerTime.Time + 2;
            target.Grab(Chef);
            Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && !Runner.IsHeldByChef, "the outer rat is held");
            Scout.PressTaunt();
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
        Skill("puppeteer.cost").Value = 7;
        Skill("puppeteer.drain").Value = 15;
        Skill("puppeteer.cooldown").Value = 5;
        StartRound(1141, new[] { Job.Puppeteer, Job.None }, ChefStyle.Listen);
        Skill("puppeteer.cost").Value = 5;
        Skill("puppeteer.drain").Value = 10;
        Skill("puppeteer.cooldown").Value = 20;
        Runner.HungerAmountVar.Value = .08f;
        Runner.PressPuppet(Fighter.NetworkObject);
        Require(Almost(Runner.HungerAmountVar.Value, .01f) && Last(Runner).PuppetShell == Fighter.NetworkObjectId &&
            Last(Runner).Cooldown == 5 && Last(Runner).Wait == 5 && Last(Fighter).Wait == 0,
            "a remote actor uses the opening cost and personal cooldown after the config changes");
        float delta = Time.deltaTime;
        Time.deltaTime = .5f;
        Tick(1141.5f);
        Require(Almost(Runner.HungerAmountVar.Value, .0025f) && Last(Chef).PuppetActor == Runner.NetworkObjectId,
            "the locked drain is charged proportionally to elapsed time");
        var bowl = new RatEnterable();
        bowl.LetRatEnterServerRpc(new(Runner));
        Require(bowl.EnteredBy == Runner, "the nearly exhausted pilot can still enter the bowl");
        Tick(1142);
        Time.deltaTime = delta;
        Require(Runner.HungerAmountVar.Value == 0 && Last(Runner).PuppetActor == 0 && Last(Fighter).PuppetShell == 0 &&
            Last(Runner).Wait == 4 && Last(Runner).BoostUntil == 0 && !bowl.EnteredBy && !Runner.EnteredObject &&
            bowl.LeaveCalls == 1, "exhaustion exits the bowl once and preserves cooldown without granting a boost");
        Runner.HungerAmountVar.Value = 1;
        Tick(1143);
        Runner.PressPuppet(Fighter.NetworkObject);
        Require(Runner.HungerAmountVar.Value == 1 && Last(Runner).Wait == 3 && Last(Fighter).PuppetActor == 0,
            "a released puppet charges no further upkeep and refilling hunger cannot bypass cooldown");
        Tick(1146);
        Runner.PressPuppet(Fighter.NetworkObject);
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
        Scout.CharacterController.transform.position = new Vector3(.25f);
        Other.CharacterController.transform.position = Vector3.back * .24f;
        AimPuppetAt(Fighter);
        var nearest = CarryForMove(Fighter, 1152);
        var farther = CarryForMove(Scout, 1153);
        Runner.PressTaunt();
        Require(Last(Chef).PuppetShell == Fighter.NetworkObjectId,
            "a farther empty-handed rat cannot displace the nearest eligible carrying teammate");
        RequireLeftBehind(nearest, Fighter, new Vector3(.2f));
        Require(Scout.HeldObject == farther && farther.HeldBy == Scout && farther.Drops == 0,
            "scanning a second teammate does not drop that teammate's item");
        Fighter.Teleport = new TeleportTube();
        Net.Disconnect(Fighter.OwnerClientId);
        Tick(1151.125f);
        Require(Last(Chef).PuppetShell == 0 && !Runner.IsHeldByChef && Last(Runner).Wait == 19.875f &&
            Last(Runner).BoostUntil == 0, "a passenger disconnect in a tube still releases without a boost or refund");
        Fighter.Teleport = null;
        Net.ConnectedClients.Add(Fighter.OwnerClientId, new object());
        Tick(1151.625f);
        Require(Last(Fighter).PuppetActor == 0 && Last(Runner).PuppetShell == 0 && Last(Runner).Wait == 19.375f,
            "reconnecting after the tube cannot restore a released pair");
        Net.Disconnect(Fighter.OwnerClientId);
        Tick(1171);
        AimPuppetAt(Fighter);
        Runner.PressTaunt();
        Require(Last(Chef).PuppetShell == 0 && Last(Runner).Wait == 0 && Scout.HeldObject == farther && farther.Drops == 0,
            "a stale disconnected body cannot be selected or redirect the press to the next rat");
        Fighter.CharacterController.transform.position = Vector3.forward * .2f;
        AimPuppetAt(Scout, .25f);
        Runner.PressTaunt();
        Require(Last(Chef).PuppetShell == Scout.NetworkObjectId, "aiming at the connected rat still starts the disguise");
        RequireLeftBehind(farther, Scout, new Vector3(.25f));
        Scout.IsSpawned = false;
        Tick(1171.125f);
        Require(Last(Chef).PuppetActor == 0 && Last(Runner).Wait == 19.875f && Last(Runner).BoostUntil == 0,
            "despawning the passenger ends the pairing without granting a boost or refunding cooldown");
        Scout.IsSpawned = true;
        Tick(1191);
        AimPuppetAt(Scout);
        Runner.PressTaunt();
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
            AimPuppetAt(Fighter);
            Runner.PressTaunt();
            Require(Last(Fighter).PuppetShell == Fighter.NetworkObjectId, "the next round starts paired");
        }
        old.HeldByVar.OnValueChanged += Restart;
        AimPuppetAt(Fighter);
        Runner.PressTaunt();
        Runner.Grab(Chef);
        old.HeldByVar.OnValueChanged -= Restart;
        RequireNoListeners(old.HeldByVar.GetType(), old.HeldByVar);
        Tick(1193.5f);
        Require(Fighter != old && Last(Fighter).PuppetShell == Fighter.NetworkObjectId && Last(Runner).BoostUntil == 0,
            "a stale capture callback cannot release or boost the new pair with reused object IDs");
    }

    // 回归：替身被厨师抓走后，OnTick -> OnStop 只调 Puppet.Uncover 保留近 2 秒脱身加速；
    // 换招或散场走 OnEnd -> Puppet.Release 才清掉加速。同时复核准星选人和重复起手包不揭开。
    private static void CheckPuppetGrabBoostRegression()
    {
        SeatPlayers(3, 3);
        EnterLobby(Time.time + .125f);
        StartRound(Time.time + .125f, new[] { Job.Puppeteer, Job.Fighter, Job.Scout }, ChefStyle.Listen);
        Fighter.CharacterController.transform.position = Vector3.forward * .2f;
        AimPuppetAt(Scout, .25f);
        Runner.PressTaunt();
        Require(Last(Chef).PuppetShell == Scout.NetworkObjectId && Last(Runner).BoostUntil == 0 &&
            (RatLab.API.Round.SituationOf(Scout) & RatLab.API.Situation.Away) != 0,
            "preview and start occupy the aimed rat even when a closer rat is first in RatControllers");

        double until = Net.ServerTime.Time + 2;
        Runner.Grab(Chef);
        // 连续推进两拍，确保 Puppet.Tick 与 RoleRuntime.Tick (OnTick -> Stop -> OnStop) 都跑完。
        Tick(Time.time + .0625f);
        Tick(Time.time + .0625f);
        double remaining = Last(Runner).BoostUntil - Net.ServerTime.Time;
        Require(Chef.HeldRat == Scout && Last(Runner).PuppetShell == 0 && Last(Runner).BoostUntil == until &&
            remaining > 1.85 && remaining < 2.0 &&
            (RatLab.API.Round.SituationOf(Scout) & RatLab.API.Situation.Away) == 0,
            $"grabbing the puppeteer's shell leaves nearly 2s escape boost intact across OnTick->OnStop and releases Occupy (remaining={remaining})");
        CheckPuppetStep(1.35f);

        // 对照 OnEnd (Puppet.Release)：百变鼠在脱身加速期间轮换出傀儡师，OnEnd 必须清掉加速。
        SeatPlayers(2, 0);
        EnterLobby(Time.time + .125f);
        var pool = JobDraw.Roles.Where(job => job != Job.Wildcard && JobDraw.EnabledByDefault(job)).ToList();
        var pick = UnityEngine.Random.Pick;
        UnityEngine.Random.Pick = (low, high) => low == 0 && high == pool.Count ? pool.IndexOf(Job.Puppeteer) : null;
        StartRound(Time.time + .125f, new[] { Job.Wildcard, Job.None }, ChefStyle.Listen);
        UnityEngine.Random.Pick = pick;
        Runner.PressPuppet(Fighter.NetworkObject);
        // 重复的带目标起手包不能触发 OnAgain 揭开伪装。
        Runner.PressPuppet(Fighter.NetworkObject);
        Require(Last(Runner).PuppetShell == Fighter.NetworkObjectId,
            "a replayed targeted RolePress cannot uncover an active rat disguise");
        double wildcardUntil = Net.ServerTime.Time + 2;
        Runner.Grab(Chef);
        Tick(Time.time + .0625f);
        double wildcardRemaining = Last(Runner).BoostUntil - Net.ServerTime.Time;
        Require(Last(Runner).PuppetShell == 0 && Last(Runner).BoostUntil == wildcardUntil &&
            wildcardRemaining > 1.9 && wildcardRemaining < 2.0,
            "a remote wildcard puppeteer also keeps nearly 2s escape boost after OnTick->OnStop");
        double offset = Net.ServerTime.Offset;
        Net.ServerTime.Offset = Last(Runner).RotationAt - Time.time;
        Tick(Time.time);
        Require(Last(Runner).Job != Job.Puppeteer && Last(Runner).BoostUntil == 0,
            "rotating out of puppetry invokes OnEnd (Puppet.Release) and clears the remaining escape boost");
        Net.ServerTime.Offset = offset;
    }
}
