using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    // Independent checkpoints for 10% at rest and the fixture's 1.68 m/s sprint:
    // (sqrt(.1) + (1 - sqrt(.1)) * strength)^2 with strength (v / 1.68)^2 or .3 + .7 * progress.
    private const float WispQuiet = .162767f, WispWalk = .442348f;
    private const float WispQuarterHold = .410906f, WispHalfHold = .578634f, WispThreeQuarterHold = .774998f;
    private const float WispFadeStep = 2.25f * .125f;

    private static void CheckWisp()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        Runner.IsSprinting = false;
        StartRound(Time.time + 1, new[] { Job.Wisp, Job.Puppeteer, Job.None }, ChefStyle.Listen);
        var identity = Runner.NetworkObjectId + 1;
        Require(Last(Chef).WispActorPlusOne == identity && Last(Runner).Job == Job.Wisp &&
            Game.RatControllers.All(rat => Last(rat).WispActorPlusOne == identity),
            "the chef, teammates and Wisp receive the same body identifier");
        CheckWispLookups(identity);

        void Visible(float opacity, string reason)
        {
            Draw();
            Require(Almost(UiProbe.WispOpacity, opacity) &&
                (opacity == 1 || UiProbe.WispChef == Chef && UiProbe.WispRat == Runner), reason);
        }
        Runner.Velocity = new Vector3(20);
        Visible(.1f, "the chef uses synchronized movement instead of a remote body's local velocity");
        Runner.SyncedVelocity.Value = new Vector3(.72f, -.96f);
        Tick(Time.time + .03125f);
        Visible(.2875f, "movement reveals the Wisp at six opacity units per second");
        Visible(.2875f, "drawing twice in one frame cannot advance the fade");
        Tick(Time.time + .0625f);
        Visible(WispWalk, "walking stops at 44 percent, and vertical movement counts toward the speed");
        Runner.SyncedVelocity.Value = new Vector3(0, 0, -1.68f);
        Tick(Time.time + .0625f);
        Visible(WispWalk + .375f, "the next increase continues from the current opacity");
        Tick(Time.time + .0625f);
        Visible(1, "a sprinting Wisp is fully visible");
        Runner.SyncedVelocity.Value = Vector3.zero;
        Visible(1, "an abrupt stop cannot flash straight to minimum opacity");
        Tick(Time.time + .125f);
        Visible(.71875f, "the stopped body fades more slowly than it appeared");
        Tick(Time.time + .375f);
        var food = new PickUpInteractable();
        food.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Visible(.1f, "a carrying Wisp still fades");
        Runner.IsSprinting = true;
        Tick(Time.time + .125f);
        Visible(.1f, "holding sprint without moving no longer hides the Wisp");
        Runner.IsSprinting = false;
        Tick(Time.time + 1);
        Visible(.05f, "standing still for a while halves the remaining opacity");
        Runner.SyncedVelocity.Value = new Vector3(.6f);
        Tick(Time.time + .125f);
        Visible(WispQuiet, "half of walking speed shows 16 percent");
        Runner.SyncedVelocity.Value = Vector3.zero;
        Tick(Time.time + .5f);
        Visible(.1f, "the longer wait starts again after moving");
        int sent = Bus.Sent.Count;
        Runner.PressTaunt();
        Require(Bus.Sent.Count == sent && Last(Runner).Wait == 0 && Last(Runner).Cooldown == 0 &&
            Last(Runner).Energy == 0 && Runner.HungerAmountVar.Value == 1 &&
            Runner.HeldObject == food && food.HeldBy == Runner && food.Drops == 0,
            "an unheld Wisp's native taunt cannot cast, spend or drop the carried item");
        food.DropServerRpc(new(Runner));
        CheckWispTimers();
        Runner.caged = true;
        Visible(1, "cage entry restores opacity before the next broadcast");
        Runner.caged = false;
        Runner.Teleport = new Component();
        Visible(1, "a Wisp in a pipe is visible");
        Runner.Teleport = null;
        Runner.EnteredObject = new RatEnterable();
        Visible(1, "inside an object the original appearance takes over");
        Runner.EnteredObject = null;
        Runner.RatStateVar.Value = RatController.RatState.Stunned;
        Visible(1, "a stunned Wisp is visible");
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Visible(1, "a dead Wisp is visible");
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .5f);
        Visible(.1f, "normal movement rules resume after recovery");
        Runner.Grab(Chef);
        Visible(1, "a capture immediately reveals the Wisp");
        Tick(Time.time + .125f);
        Runner.PressTaunt();
        Require(Last(Runner).Struggle == 1 && Last(Runner).Wait == 0 &&
            Last(Chef).WispActorPlusOne == identity, "a held Wisp can struggle while keeping its identity");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Tick(Time.time + .125f);
        Visible(.71875f, "a release starts fading between two broadcasts");
        Tick(Time.time + .375f);
        Visible(.1f, "a released stationary Wisp fades back to minimum opacity");

        Scout.CharacterController.transform.position = new Vector3(5);
        Tick(Time.time + .125f);
        Fighter.PressPuppet(Runner.NetworkObject);
        Require(Last(Chef).PuppetShell == Runner.NetworkObjectId, "the puppeteer has worn the Wisp");
        Visible(1, "a puppet shell cannot lend the Wisp fade to another rat");
        Tick(Time.time + .125f);
        Fighter.PressPuppet();
        Tick(Time.time + .5f);
        Visible(.1f, "unpairing restores the Wisp's own appearance");
        Runner.ControllingClientIdVar.Value = 999;
        Tick(Time.time + .5f);
        Require(Last(Chef).WispActorPlusOne == 0 && Last(Fighter).WispActorPlusOne == 0 && !UiProbe.WispRat,
            "a parked Wisp leaves both chef and teammate frames");
        CheckWispLookups(0);
        var previous = Runner;
        Game.RatControllers[0] = new RatController(previous.OwnerClientId) { NetworkObjectId = 730, IsSprinting = false };
        Tick(Time.time + .5f);
        Require(Last(Chef).WispActorPlusOne == 731 && UiProbe.WispRat == Runner && previous != Runner &&
            Game.RatControllers.All(rat => Last(rat).WispActorPlusOne == 731),
            "every next frame points only to the replacement body");
        CheckWispLookups(731);

        ShepherdRound(3, localChef: true, first: Job.Wisp);
        Require(Last(Chef).WispActorPlusOne != 0, "the shepherd initially sees the Wisp");
        Recruit(Runner);
        Require(Last(Chef).WispActorPlusOne == 0 && Last(Runner).WispActorPlusOne == 0 &&
            Last(Fighter).WispActorPlusOne == 0 && !UiProbe.WispRat, "recruitment withdraws the Wisp in all views");
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Recruit(Fighter);
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .5f);
        Require(Last(Runner).Job == Job.Wisp && Last(Fighter).Job == Job.Mole && UiProbe.WispRat == Runner &&
            Game.AllPlayerControllers.All(actor => Last(actor).WispActorPlusOne == Runner.NetworkObjectId + 1),
            "revival after replacement restores the original Wisp identity on both teams");
        CheckGuestWisp();
        CheckWispObservers();
        CheckWispRotation();
    }

    private static void CheckWispLookups(ulong expected, bool assigned = true)
    {
        var plugin = _advanced.GetType();
        var state = plugin.Assembly.GetType("RatLab.Advanced.Jobs").GetMethod("State");
        var refresh = plugin.GetMethod("Refresh", BindingFlags.Static | BindingFlags.NonPublic);
        ulong owner = Runner.OwnerClientId;
        int searches = assigned ? 1 : 0;
        int lookups = 0;
        Game.BodyLookup = id => { if (id == owner) lookups++; };
        try
        {
            var single = state.Invoke(null, new object[] { Chef });
            var actor = (ulong)single.GetType().GetField(nameof(Frame.WispActorPlusOne)).GetValue(single);
            Require(lookups == searches && actor == expected,
                $"a single chef frame resolves Wisp {expected} independently ({lookups} lookups)");

            // One recipient lookup for this seat, plus one shared Wisp search even when the body is parked.
            lookups = 0;
            int sent = Bus.Sent.Count;
            refresh.Invoke(null, null);
            Require(lookups == 1 + searches &&
                StatePackets(sent, roles: true).All(bytes => DecodeSnapshot(bytes).WispActorPlusOne == expected),
                $"one broadcast shares Wisp {expected} across recipients ({lookups} lookups for seat {owner})");
        }
        finally
        {
            Game.BodyLookup = null;
        }
    }

    private static void CheckWispTimers()
    {
        var door = Game.RatCage.CageDoorInteractable;
        bool wasOpen = door.IsOpenVar.Value;
        door.IsOpenVar.Value = false;
        int opens = door.opens;
        void Check(float expected, string reason)
        {
            Draw();
            Require(UiProbe.WispRat == Runner && Almost(UiProbe.WispOpacity, expected), reason);
        }

        // Only the owner maintains PossibleInteractables. The chef sees the timer on the mechanism.
        door.StartInteract(Fighter);
        door.LateUpdate();
        door.Advance(door.InteractionTime * .5f);
        Require(door.IsTimingVar.Value && door.InteractingPlayer == Fighter, "another rat started opening the cage");
        Check(.1f, "a teammate's timer leaves the stationary Wisp faded");
        door.StopInteract(Fighter);
        door.StartInteract(Runner);
        door.LateUpdate();
        Require(door.IsTimingVar.Value && door.InteractingPlayer == Runner &&
            Almost(door.FillAmountVar.Value, Time.deltaTime / door.InteractionTime) &&
            Runner.PossibleInteractables.Count == 0, "the chef receives the opener and progress without the owner's candidates");
        door.Advance(door.InteractionTime * .25f - Time.deltaTime);
        Check(.1f, "a hold cannot flash the body within the frame that starts it");
        Tick(Time.time + .125f);
        Check(WispQuarterHold, "a quarter-open cage shows 41 percent of the Wisp");
        door.Advance(door.InteractionTime * .25f);
        Tick(Time.time + .125f);
        Check(WispHalfHold, "a half-open cage shows 58 percent of the Wisp");
        Tick(Time.time + .125f);
        Check(WispHalfHold, "an unchanged bar keeps its opacity");
        door.StopInteract(Runner);
        Require(!door.IsTimingVar.Value && door.InteractingPlayer == Runner && !door.IsOpenVar.Value && door.opens == opens,
            "cancellation leaves the last opener reference without completing the interaction");
        Check(WispHalfHold, "cancelling the hold keeps the last displayed opacity in that frame");
        Tick(Time.time + .125f);
        Check(WispHalfHold - WispFadeStep, "the inactive opener reference and retained fill cannot prolong the reveal");
        door.StartInteract(Runner);
        door.LateUpdate();
        Check(WispHalfHold - WispFadeStep, "restarting the hold clears old progress without restarting the fade");
        Runner.SyncedVelocity.Value = new Vector3(1.2f);
        door.Advance(door.InteractionTime * .25f - Time.deltaTime);
        Tick(Time.time + .125f);
        Check(WispWalk, "walking shows more than a quarter-finished hold");
        door.Advance(door.InteractionTime * .5f);
        Tick(Time.time + .125f);
        Check(WispThreeQuarterHold, "three-quarter progress overtakes movement during the same hold");
        door.Advance(door.InteractionTime);
        Require(door.IsOpenVar.Value && door.opens == opens + 1 && !door.IsTimingVar.Value,
            "completing the native hold opens the cage once");
        Tick(Time.time + .125f);
        Check(WispThreeQuarterHold - WispFadeStep, "completion starts fading from the last displayed opacity");
        Tick(Time.time + .125f);
        Check(WispWalk, "the fade stops at the current movement opacity");
        door.IsOpenVar.Value = wasOpen;

        Runner.SyncedVelocity.Value = Vector3.zero;
        Tick(Time.time + .25f);
        Check(.1f, "stopping after the rescue finishes the fade");
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Tick(Time.time + .5f);
        var help = Fighter.Revive;
        var emergency = new EmergencyInteractable();
        foreach (var (action, name) in new (Interactable, string)[] { (help, "waking a teammate"), (emergency, "the alarm button") })
        {
            action.StartInteract(Runner);
            action.LateUpdate();
            action.Advance(action.InteractionTime * .5f - Time.deltaTime);
            Require(action.IsTimingVar.Value && action.InteractingPlayer == Runner, $"the Wisp starts {name}");
            Tick(Time.time + .125f);
            Check(WispHalfHold, $"{name} reveals as much as opening a cage at the same progress");
            action.Advance(action.InteractionTime);
            Tick(Time.time + .5f);
            Check(.1f, $"finishing {name} fades back without another key press");
        }
        Require(help.Revives == 1 && !Fighter.IsStunnedOrDead(), "the Wisp's appearance does not interfere with the revive");
        Require(Last(Runner).Job == Job.Wisp && Last(Runner).Wait == 0 && Last(Runner).Cooldown == 0,
            "holding actions leaves the Wisp role active without a skill cooldown");
    }

    // The owner toggles the step locally. Every machine mutes the footsteps from the synchronized speed.
    private static void CheckQuietStep()
    {
        var input = InputController.instance;
        var move = input.Move;
        var movement = Runner.Movement;
        float walk = movement.Acceleration;
        movement.Acceleration = .3f;
        input.Move = new Vector3(1);
        Runner.SimulateThrust = true;
        Runner.IsSprinting = false;
        var step = _advanced.GetType().Assembly.GetType("RatLab.Advanced.QuietStep").GetMethod("On", BindingFlags.NonPublic | BindingFlags.Static);
        bool Quiet() => (bool)step.Invoke(null, new object[] { Runner });
        // Exercise the real body and action checks. The Test Room reads the rendered interaction row.
        var show = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Wisp").GetMethod("CanShowStep", BindingFlags.NonPublic | BindingFlags.Static);
        bool Offered() => (bool)show.Invoke(null, new object[] { Runner });
        bool Tap()
        {
            input.prone = true;
            Runner.Update();
            return Quiet();
        }
        // The fixture integrates displacement per step. Eighty steps settle within a millimetre per second.
        float Pace()
        {
            Runner.Velocity = Vector3.zero;
            for (int i = 0; i < 80; i++)
                Runner.PhysicsTick();
            return Runner.Velocity.x / Time.fixedDeltaTime;
        }
        bool Heard(float speed, SurfaceType surface = SurfaceType.Wood)
        {
            Runner.SyncedVelocity.Value = new Vector3(speed);
            int before = Runner.Footsteps;
            Runner.PlayFootstepSound(Vector3.zero, new SurfaceDataStore { SurfaceType = surface });
            return Runner.Footsteps > before;
        }

        Require(!Quiet() && Almost(Pace(), 1.2f), "the Wisp normally walks at the stock pace");
        Require(Offered(), "the free Wisp can enter quiet step");
        Require(Tap() && Almost(Pace(), .6f), "one tap halves the walking pace");
        Runner.Update();
        Require(Quiet(), "the quiet step stays on after the key is released");
        Require(Offered(), "quiet step leaves its exit action available");
        Require(!Tap() && Almost(Pace(), 1.2f), "another tap restores the stock pace");
        Require(Offered(), "walking restores the quiet step action");
        Require(Tap(), "the quiet step starts again");
        Runner.IsSprinting = true;
        Runner.Update();
        Require(!Quiet() && Runner.IsSprinting, "starting to sprint leaves the quiet step");
        Require(Tap() && !Runner.IsSprinting, "tapping during a sprint slows down instead");
        var door = Game.RatCage.CageDoorInteractable;
        bool wasOpen = door.IsOpenVar.Value;
        door.IsOpenVar.Value = false;
        door.StartInteract(Runner);
        Runner.CurrentInteractable = door;
        Require(door.IsTimingVar.Value && door.InteractingPlayer == Runner && !Offered(),
            "native interaction takes the prompt before the first timer update");
        Runner.CurrentInteractable = null;
        door.LateUpdate();
        Require(!Offered(), "the active hold still hides the action without a local candidate");
        Require(Tap(), "the key answers the timing check during a hold and cannot leave the quiet step");
        door.StopInteract(Runner);
        door.IsOpenVar.Value = wasOpen;
        Require(Offered() && Quiet(), "cancelling the hold restores the exit action");
        Runner.Grab(Chef);
        Runner.Update();
        Require(!Quiet(), "a capture ends the quiet step");
        Require(!Offered() && !Tap(), "the held Wisp cannot toggle quiet step during a struggle");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Runner.Update();
        Require(!Quiet(), "a release does not bring it back");
        Require(Offered(), "the released Wisp can choose quiet step again");
        foreach (var (state, reason) in new[] { (RatController.RatState.Stunned, "stun"), (RatController.RatState.Dead, "death") })
        {
            Require(Tap(), "the quiet step starts before the " + reason);
            Runner.RatStateVar.Value = state;
            Runner.Update();
            Require(!Offered(), "a " + reason + " hides the quiet step action");
            Runner.RatStateVar.Value = RatController.RatState.Normal;
            Require(!Quiet(), "a " + reason + " ends the quiet step");
        }
        Require(Tap(), "the quiet step starts before the cage");
        Runner.caged = true;
        Runner.Update();
        Require(!Offered() && !Tap(), "a caged Wisp cannot toggle quiet step");
        Runner.caged = false;
        Require(!Quiet(), "the cage ends the quiet step");
        Require(!Heard(.6f) && Heard(1.2f) && Heard(1.68f), "only the quiet pace is silent");
        Require(!Heard(.45f, SurfaceType.Water) && Heard(.7f, SurfaceType.Water), "water slows both paces and moves the limit with them");
        Require(Heard(0) == false && Fighter.Footsteps == 0, "no step is invented for a resting body");
        Fighter.SyncedVelocity.Value = new Vector3(.6f);
        Fighter.PlayFootstepSound(Vector3.zero, new SurfaceDataStore());
        Require(Fighter.Footsteps == 1, "a teammate walking as slowly still makes sound");
        Fighter.SyncedVelocity.Value = Vector3.zero;

        Runner.SyncedVelocity.Value = Vector3.zero;
        Runner.Velocity = Vector3.zero;
        Runner.SimulateThrust = false;
        movement.Acceleration = walk;
        input.Move = move;
        Runner.SprintAmountVar.Value = 1;
    }

    private static void CheckGuestWisp()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(2, 2);
        Runner.IsSprinting = false;
        Runner.NetworkObjectId = 0;
        StartRound(Time.time + 1, new[] { Job.Wisp, Job.None }, ChefStyle.Listen);
        Require(Last(Runner).Job == Job.Wisp && Last(Runner).WispActorPlusOne == 1 &&
            Last(Chef).WispActorPlusOne == 1 && UiProbe.WispRat == Runner && Almost(UiProbe.WispMeter, .1f) &&
            Almost(UiProbe.WispOpacity, UiProbe.WispMeter), "network body zero is visible to its owner and the chef");
        CheckQuietStep();
        var chefFrame = Snapshot(Chef);
        Runner.SyncedVelocity.Value = new Vector3(1.2f);
        int before = Bus.Sent.Count;
        PressListen(Chef.OwnerClientId);
        float scan = (float)Last(Chef).CueUntil;
        Tick(scan + .125f);
        var echo = Effects(before, EffectKind.Echo).Single();
        Require(Last(Chef).WispActorPlusOne == 1 && Last(Chef).Cue == Cue.Heard &&
            Last(Runner).Cue == Cue.Detected && echo.Id == Chef.OwnerClientId && echo.Cast.Actor == Runner.NetworkObjectId &&
            echo.Cast.Start == Time.time + 1.5, "listening detects a moving Wisp with body ID zero");
        Runner.SyncedVelocity.Value = Vector3.zero;
        Tick(scan + Locked("listen.scan") / 10f + .125f);
        var heard = Snapshot(Chef);
        Require(Last(Chef).WispActorPlusOne == 1 && Last(Chef).Cue == Cue.Heard && NoMark(Last(Chef)) &&
            Last(Runner).Cue == Cue.Detected && Effects(before, EffectKind.Echo).Length == 1,
            "fading back to stillness preserves the Wisp hit without a second position");
        AsGuest(Chef, messages =>
        {
            Require(UiProbe.WispRat == Runner && UiProbe.WispChef == Chef && Almost(UiProbe.WispOpacity, .1f),
                "a guest chef can resolve a host rat without the host's connection table");
            Require(UiProbe.WispMeter < 0, "a guest chef does not receive the owner's meter");
            var door = Game.RatCage.CageDoorInteractable;
            door.StartInteract(Runner);
            // On a guest only the replicated fill changes. LateUpdate never advances a server timer.
            door.FillAmountVar.Value = .25f;
            door.LateUpdate();
            Tick(Time.time + .125f);
            Draw();
            Require(door.IsTimingVar.Value && door.InteractingPlayer == Runner && Almost(UiProbe.WispOpacity, WispQuarterHold),
                "the guest sees the same opacity as the host at a quarter of the hold");
            door.FillAmountVar.Value = .5f;
            Tick(Time.time + .125f);
            Draw();
            Require(Almost(UiProbe.WispOpacity, WispHalfHold), "replicated progress needs no new role frame");
            door.StopInteract(Runner);
            Tick(Time.time + .125f);
            Draw();
            Require(Almost(UiProbe.WispOpacity, WispHalfHold - WispFadeStep) && messages.Sent.Count == 0,
                "a cancelled guest rescue fades from its last displayed opacity without sending a request");
            Runner.ControllingClientIdVar.Value = 999;
            Draw();
            Require(UiProbe.WispOpacity == 1, "a guest restores the parked body before a replacement frame");
            Runner.ControllingClientIdVar.Value = Runner.OwnerClientId;
            Runner.IsSpawned = false;
            Draw();
            Require(!UiProbe.WispRat, "a retained frame cannot fade a despawned rat");
            Runner.IsSpawned = true;
            GameCamera.instance.InFreeModeOrEndOfGame = true;
            Tick(Time.time + .5f);
            Draw();
            Require(UiProbe.WispRat == Runner && Almost(UiProbe.WispOpacity, .1f),
                "a free camera in the active match sees the same stationary Wisp");
            GameCamera.instance.InFreeModeOrEndOfGame = false;
            Draw();
            Require(UiProbe.WispRat == Runner && Almost(UiProbe.WispOpacity, .1f),
                "returning to the chef preserves opacity");
            int resets = UiProbe.WispResets;
            Tick(Time.time + 1.75f);
            Draw();
            Require(UiProbe.WispResets > resets && !UiProbe.WispRat && UiProbe.WispOpacity == 1,
                "an expired guest frame resets the view even while the native actors remain");
            messages.Inject(0, heard);
            Draw();
            Require(UiProbe.WispRat == Runner && messages.Sent.Count == 0,
                "fresh frames restore the fade without a skill request");
        }, chefFrame);
        Require(!UiProbe.WispRat && UiProbe.WispOpacity == 1, "changing the network manager releases the old Wisp");
    }

    private static void CheckWispObservers()
    {
        // Resting, half of sprint speed, one-quarter and three-quarter progress, from the same formula.
        foreach (var (still, halfway, quarter, threeQuarters) in new[] { (0, .0625f, .225625f, .680625f), (60, .690474f, .777330f, .922664f) })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 0);
            Runner.IsSprinting = false;
            OpenWithSkills(() => StartRound(Time.time + 1, new[] { Job.Wisp, Job.None, Job.None }, ChefStyle.Listen),
                ("wisp.opacity", still));
            Scout.RatStateVar.Value = RatController.RatState.Dead;
            Scout.ControllingClientIdVar.Value = 999;
            var ghost = new GhostController
            {
                OwnerClientId = Scout.OwnerClientId,
                ControllingClientIdVar = new(Scout.OwnerClientId),
                NetworkObjectId = 817
            };
            Game.Ghosts.Add(ghost);
            Tick(Time.time + .5f);
            ulong identity = Runner.NetworkObjectId + 1;
            Require(Last(Chef).WispActorPlusOne == identity && Almost(UiProbe.WispOpacity, still / 100f) &&
                Last(ghost).Job == Job.Ghost && Last(ghost).WispActorPlusOne == identity,
                "the host chef and a newly spawned ghost retain the same Wisp after the lobby settings change");

            foreach (var (viewer, job) in new (PlayerController, Job)[]
                { (Runner, Job.Wisp), (Fighter, Job.None), (ghost, Job.Ghost) })
            {
                // The Wisp's own first-person preference must not hide its body from other viewers.
                Runner.InFirstPersonVar.Value = viewer != Runner;
                AsGuest(viewer, messages =>
                {
                    var state = Decode<Frame>(UiProbe.LocalFrame);
                    Require(state.Job == job && state.WispActorPlusOne == identity, $"the guest {job} receives the current body");
                    void Check(float expected, string action)
                    {
                        Draw();
                        Require(UiProbe.WispRat == Runner && Almost(UiProbe.WispOpacity, expected) &&
                            (viewer == Runner ? Almost(UiProbe.WispMeter, expected) : UiProbe.WispMeter < 0),
                            $"the guest {job} sees {expected} opacity {action} with a {still}% resting setting");
                    }
                    Check(still / 100f, "at rest");
                    Runner.SyncedVelocity.Value = new Vector3(.84f);
                    Tick(Time.time + .125f);
                    Check(halfway, "at half the sprint speed");
                    Runner.SyncedVelocity.Value = new Vector3(1.68f);
                    Tick(Time.time + .25f);
                    Check(1, "at a sprint");
                    Runner.SyncedVelocity.Value = Vector3.zero;
                    Tick(Time.time + .4375f);
                    Check(still / 100f, "after stopping");
                    var door = Game.RatCage.CageDoorInteractable;
                    door.StartInteract(Runner);
                    door.FillAmountVar.Value = .25f;
                    door.LateUpdate();
                    Tick(Time.time + .125f);
                    Check(quarter, "at one-quarter progress");
                    door.FillAmountVar.Value = .75f;
                    Tick(Time.time + .125f);
                    Check(threeQuarters, "at three-quarter progress");
                    door.StopInteract(Runner);
                    Tick(Time.time + .4375f);
                    Check(still / 100f, "after cancelling");
                    Require(messages.Sent.Count == 0, "Wisp appearance changes require no guest skill request");
                });
            }
        }
    }

    private static void CheckWispRotation()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(1, 0);
        Runner.IsSprinting = false;
        var saved = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        foreach (var job in saved.Keys)
            JobSwitch(job).Value = job is Job.Wildcard or Job.Wisp;
        StartRound(Time.time + 1);
        foreach (var pair in saved)
            JobSwitch(pair.Key).Value = pair.Value;
        var first = Last(Runner);
        Require(first.Job == Job.Wisp && first.RotationAt > Time.time && first.WispActorPlusOne == first.Actor + 1 &&
            Last(Chef).WispActorPlusOne == Runner.NetworkObjectId + 1 && UiProbe.WispRat == Runner,
            "a wildcard borrowing the only eligible skill is the current Wisp");
        int resets = UiProbe.WispResets;
        Tick((float)first.RotationAt);
        Require(UiProbe.WispResets > resets && !UiProbe.WispRat,
            "rotation releases faded materials before a same-frame decoy can copy them");
        Require(Last(Runner).Job == Job.None && Last(Runner).WispActorPlusOne == 0 &&
            Last(Chef).WispActorPlusOne == 0 && !UiProbe.WispRat,
            "the wildcard's empty turn withdraws the Wisp in both views at the cutoff");
        CheckWispLookups(0, assigned: false);
        Tick((float)Last(Runner).RotationAt);
        Require(Last(Runner).Job == Job.Wisp && Last(Runner).WispActorPlusOne == first.Actor + 1 &&
            Last(Chef).WispActorPlusOne == first.Actor + 1 && UiProbe.WispRat == Runner,
            "the next Wisp turn restores the shared identity");
        EnterLobby(Time.time + 1);
        Require(!UiProbe.WispRat && UiProbe.WispOpacity == 1, "the lobby has no leftover Wisp");
    }
}
