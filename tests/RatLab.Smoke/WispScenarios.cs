using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    // Independent checkpoints for sqrt(1/2), sqrt(3/4) and 125 ms of the default fade.
    private const float WispHalfRescueOpacity = .70710678f;
    private const float WispThreeQuarterRescueOpacity = .8660254f;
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

        void Visible(float opacity, string reason)
        {
            Draw();
            Require(Almost(UiProbe.WispOpacity, opacity) &&
                (opacity == 1 || UiProbe.WispChef == Chef && UiProbe.WispRat == Runner), reason);
        }
        Runner.Velocity = new Vector3(20);
        Visible(.1f, "the chef uses synchronized movement instead of a remote body's local velocity");
        Runner.SyncedVelocity.Value = new Vector3(.45f, -.6f);
        Tick(Time.time + .0625f);
        Visible(.475f, "ordinary movement reveals the Wisp at six opacity units per second");
        Visible(.475f, "drawing twice in one frame cannot advance the fade");
        Tick(Time.time + .0625f);
        Visible(.55f, "vertical movement contributes to the Wisp's speed");
        Runner.SyncedVelocity.Value = new Vector3(0, 0, -1.5f);
        Tick(Time.time + .0625f);
        Visible(.925f, "the next increase continues from the current opacity");
        Tick(Time.time + .0625f);
        Visible(1, "the Wisp is fully visible at the speed threshold");
        Runner.SyncedVelocity.Value = Vector3.zero;
        Visible(1, "an abrupt stop cannot flash straight to minimum opacity");
        Tick(Time.time + .125f);
        Visible(.71875f, "the stopped body fades more slowly than it appeared");
        Tick(Time.time + .375f);
        var food = new PickUpInteractable();
        food.PickupServerRpc(new(Runner), Runner.OwnerClientId);
        Visible(.1f, "a carrying Wisp still fades");
        Runner.IsSprinting = true;
        Runner.SyncedVelocity.Value = new Vector3(0, -.01f);
        Tick(Time.time + .125f);
        Visible(0, "the chef sees a grounded sprinting Wisp disappear despite tiny vertical jitter");
        Runner.IsGroundedVar.Value = false;
        Runner.SyncedVelocity.Value = Vector3.zero;
        Tick(Time.time + .125f);
        Visible(.1f, "a momentary stop in midair does not hide the Wisp");
        Runner.IsGroundedVar.Value = true;
        Runner.SyncedVelocity.Value = new Vector3(.75f);
        Tick(Time.time + .125f);
        Visible(.55f, "sprinting on the move uses ordinary speed visibility");
        Runner.SyncedVelocity.Value = Vector3.zero;
        Tick(Time.time + .5f);
        Visible(0, "the body can disappear while carrying an item");
        int sent = Bus.Sent.Count;
        Runner.TauntServerRpc();
        Require(Bus.Sent.Count == sent && Last(Runner).Wait == 0 && Last(Runner).Cooldown == 0 &&
            Last(Runner).Energy == 0 && Runner.HungerAmountVar.Value == 1 &&
            Runner.HeldObject == food && food.HeldBy == Runner && food.Drops == 0,
            "an unheld Wisp's native taunt cannot cast, spend or drop the carried item");
        food.DropServerRpc(new(Runner));
        Runner.IsSprinting = false;
        Tick(Time.time + .125f);
        Visible(.1f, "releasing sprint restores the stationary body without moving");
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
        Runner.TauntServerRpc();
        Require(Last(Runner).Struggle == 1 && Last(Runner).Wait == 0 &&
            Last(Chef).WispActorPlusOne == identity, "a held Wisp can struggle while keeping its identity");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Tick(Time.time + .125f);
        Visible(.71875f, "a release starts fading between two broadcasts");
        Tick(Time.time + .375f);
        Visible(.1f, "a released stationary Wisp fades back to minimum opacity");

        Scout.CharacterController.transform.position = new Vector3(5);
        Tick(Time.time + .125f);
        Fighter.TauntServerRpc();
        Require(Last(Chef).PuppetShell == Runner.NetworkObjectId, "the puppeteer has worn the Wisp");
        Visible(1, "a puppet shell cannot lend the Wisp fade to another rat");
        Tick(Time.time + .125f);
        Fighter.TauntServerRpc();
        Tick(Time.time + .5f);
        Visible(.1f, "unpairing restores the Wisp's own appearance");
        Runner.ControllingClientIdVar.Value = 999;
        Tick(Time.time + .5f);
        Require(Last(Chef).WispActorPlusOne == 0 && Last(Fighter).WispActorPlusOne == 0 && !UiProbe.WispRat,
            "a parked Wisp leaves both chef and teammate frames");
        var previous = Runner;
        Game.RatControllers[0] = new RatController(previous.OwnerClientId) { NetworkObjectId = 730, IsSprinting = false };
        Tick(Time.time + .5f);
        Require(Last(Chef).WispActorPlusOne == 731 && UiProbe.WispRat == Runner && previous != Runner &&
            Game.RatControllers.All(rat => Last(rat).WispActorPlusOne == 731),
            "every next frame points only to the replacement body");

        ShepherdRound(2, localChef: true, first: Job.Wisp);
        Require(Last(Chef).WispActorPlusOne != 0, "the shepherd initially sees the Wisp");
        Recruit(Runner);
        Require(Last(Chef).WispActorPlusOne == 0 && Last(Runner).WispActorPlusOne == 0 &&
            Last(Fighter).WispActorPlusOne == 0 && !UiProbe.WispRat, "recruitment withdraws the Wisp in all views");
        Recruit(Fighter);
        Require(Last(Runner).Job == Job.Wisp && Last(Fighter).Job == Job.Mole && UiProbe.WispRat == Runner &&
            Game.AllPlayerControllers.All(actor => Last(actor).WispActorPlusOne == Runner.NetworkObjectId + 1),
            "a live handoff restores the original Wisp identity on both teams");
        CheckGuestWisp();
        CheckWispObservers();
        CheckWispRotation();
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
        float firstFill = Time.deltaTime / door.InteractionTime;
        Require(door.IsTimingVar.Value && door.InteractingPlayer == Runner && Almost(door.FillAmountVar.Value, firstFill) &&
            Runner.PossibleInteractables.Count == 0, "the chef receives the opener and progress without the owner's candidates");
        Check(System.Math.Max(.1f, (float)System.Math.Sqrt(firstFill)), "the first cage tick applies the rescue floor");
        door.Advance(door.InteractionTime * .25f - Time.deltaTime);
        Check(.5f, "a quarter-open cage reveals half the Wisp immediately within the same frame");
        door.Advance(door.InteractionTime * .25f);
        Check(WispHalfRescueOpacity, "a half-open cage reveals about 71 percent of the Wisp");
        Tick(Time.time + .125f);
        Check(WispHalfRescueOpacity, "an unchanged rescue bar retains its square-root visibility floor");
        door.StopInteract(Runner);
        Require(!door.IsTimingVar.Value && door.InteractingPlayer == Runner && !door.IsOpenVar.Value && door.opens == opens,
            "cancellation leaves the last opener reference without completing the interaction");
        Check(WispHalfRescueOpacity, "cancelling the hold keeps the last displayed opacity in that frame");
        Tick(Time.time + .125f);
        Check(WispHalfRescueOpacity - WispFadeStep, "the inactive opener reference and retained fill cannot prolong the reveal");
        door.StartInteract(Runner);
        door.LateUpdate();
        Check(WispHalfRescueOpacity - WispFadeStep, "restarting the hold clears old progress without restarting the fade");
        Runner.SyncedVelocity.Value = new Vector3(.75f);
        door.Advance(door.InteractionTime * .25f - Time.deltaTime);
        Tick(Time.time + .125f);
        Check(.55f, "55 percent movement visibility exceeds the 50 percent floor at quarter progress");
        door.Advance(door.InteractionTime * .5f);
        Check(WispThreeQuarterRescueOpacity, "three-quarter progress overtakes movement during the same hold");
        door.Advance(door.InteractionTime);
        Require(door.IsOpenVar.Value && door.opens == opens + 1 && !door.IsTimingVar.Value,
            "completing the native hold opens the cage once");
        Tick(Time.time + .125f);
        Check(WispThreeQuarterRescueOpacity - WispFadeStep, "completion starts fading from the last displayed opacity");
        Tick(Time.time + .125f);
        Check(.55f, "the fade stops at the current movement opacity");
        door.IsOpenVar.Value = wasOpen;

        Runner.SyncedVelocity.Value = Vector3.zero;
        Tick(Time.time + .25f);
        Check(.1f, "stopping after the rescue finishes the fade");
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Tick(Time.time + .5f);
        var help = Fighter.Revive;
        help.StartInteract(Runner);
        help.LateUpdate();
        help.Advance(help.InteractionTime * .5f - Time.deltaTime);
        Require(help.IsTimingVar.Value && help.InteractingPlayer == Runner, "the Wisp starts waking a teammate");
        Check(WispHalfRescueOpacity, "waking a teammate uses the same half-progress reveal as opening a cage");
        help.Advance(help.InteractionTime);
        Require(!help.IsTimingVar.Value && help.Revives == 1 && !Fighter.IsStunnedOrDead(),
            "the Wisp's appearance does not interfere with the revive");
        Tick(Time.time + .5f);
        Check(.1f, "completing a wake releases the visibility floor");
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .5f);
        Require(help.CanBeInteractedBy(Runner), "the naturally awakened teammate still needs treatment");
        help.StartInteract(Runner);
        help.LateUpdate();
        help.Advance(help.InteractionTime * .75f - Time.deltaTime);
        Check(WispThreeQuarterRescueOpacity, "treating an awake teammate uses the square root of native progress");
        help.Advance(help.InteractionTime);
        Require(!help.IsTimingVar.Value && help.Revives == 1 && !help.CanBeInteractedBy(Runner),
            "treatment finishes without an extra native wake");
        Tick(Time.time + .5f);
        Check(.1f, "after treatment the passive fade resumes without another key press");

        var emergency = new EmergencyInteractable();
        emergency.StartInteract(Runner);
        emergency.LateUpdate();
        Require(emergency.IsTimingVar.Value && emergency.FillAmountVar.Value is > 0 and < .1f,
            "a non-rescue hold has barely begun");
        Check(1, "other holds still reveal the Wisp in full immediately");
        emergency.StopInteract(Runner);
        Tick(Time.time + .125f);
        Check(.71875f, "cancelling an ordinary hold starts fading from full visibility");
        Tick(Time.time + .5f);
        Check(.1f, "the ordinary hold no longer forces visibility");
        Require(Last(Runner).Job == Job.Wisp && Last(Runner).Wait == 0 && Last(Runner).Cooldown == 0,
            "sprint and rescue leave the Wisp role active without a skill cooldown");
    }

    private static void CheckWispSprint()
    {
        var input = InputController.instance;
        var move = input.Move;
        bool held = input.sprintHeld;
        input.Move = Vector3.zero;
        Runner.SprintAmountVar.Value = .5f;
        input.sprintHeld = Runner.IsSprinting = true;
        Runner.PhysicsTick();
        Tick(Time.time + .125f);
        Draw();
        Require(Almost(Runner.SprintAmountVar.Value, .496f) && Runner.MoveDuringStep == Vector3.zero &&
            UiProbe.WispMeter == 0 && UiProbe.WispRat == Runner && UiProbe.WispOpacity == 0,
            "standing sprint costs one native step and hides the owner's third-person body at zero on the meter");
        var door = Game.RatCage.CageDoorInteractable;
        bool wasOpen = door.IsOpenVar.Value;
        door.IsOpenVar.Value = false;
        Runner.InFirstPersonVar.Value = true;
        door.StartInteract(Runner);
        door.LateUpdate();
        door.Advance(door.InteractionTime * .5f - Time.deltaTime);
        Draw();
        Require(Runner.InFirstPerson() && !UiProbe.WispRat && Almost(UiProbe.WispMeter, WispHalfRescueOpacity),
            "native first person hides the owner's body while the meter shows the square-root reveal");
        door.StopInteract(Runner);
        door.IsOpenVar.Value = wasOpen;
        Tick(Time.time + .125f);
        Draw();
        Require(!UiProbe.WispRat && Almost(UiProbe.WispMeter, WispHalfRescueOpacity - WispFadeStep),
            "first person preserves the fade after cancelling the rescue");
        Runner.InFirstPersonVar.Value = false;
        Draw();
        Require(UiProbe.WispRat == Runner && Almost(UiProbe.WispOpacity, WispHalfRescueOpacity - WispFadeStep) &&
            Almost(UiProbe.WispOpacity, UiProbe.WispMeter), "returning to third person resumes the same fade");
        Tick(Time.time + .375f);
        Draw();
        Require(UiProbe.WispMeter == 0, "the owner's meter fades back to zero after cancelling while sprinting");
        input.sprintHeld = Runner.IsSprinting = false;
        Runner.PhysicsTick();
        Tick(Time.time + .125f);
        Draw();
        Require(Almost(Runner.SprintAmountVar.Value, .5f) && Almost(UiProbe.WispMeter, .1f),
            "releasing sprint restores the owner's ten percent indicator and normal regeneration");
        input.sprintHeld = Runner.IsSprinting = true;
        Runner.SprintAmountVar.Value = .006f;
        Runner.PhysicsTick();
        Tick(Time.time + .125f);
        Draw();
        Require(UiProbe.WispMeter == 0 && Runner.SprintAmountVar.Value > 0, "the last partial reserve still hides the Wisp");
        Runner.PhysicsTick();
        Tick(Time.time + .125f);
        Draw();
        Require(Runner.IsSprinting && Runner.SprintAmountVar.Value == 0 && Almost(UiProbe.WispMeter, .1f),
            "an exhausted Wisp reappears even before the sprint flag clears");
        Runner.IsSprinting = false;
        input.sprintHeld = held;
        input.Move = move;
        Runner.SprintAmountVar.Value = 1;
    }

    private static void CheckGuestWisp()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(2, 2);
        Runner.IsSprinting = false;
        Runner.NetworkObjectId = 0;
        var breath = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", "Breath")];
        bool enabled = breath.Value;
        breath.Value = true;
        StartRound(Time.time + 1, new[] { Job.Wisp, Job.None }, ChefStyle.Listen);
        breath.Value = enabled;
        Require(Last(Runner).Job == Job.Wisp && Last(Runner).WispActorPlusOne == 1 &&
            Last(Chef).WispActorPlusOne == 1 && UiProbe.WispRat == Runner && Almost(UiProbe.WispMeter, .1f) &&
            Almost(UiProbe.WispOpacity, UiProbe.WispMeter), "network body zero is visible to its owner and the chef");
        CheckWispSprint();
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(Time.time + .125f);
        Tick(Time.time + .625f);
        var chefFrame = Snapshot(Chef);
        var hiding = Decode<Frame>(chefFrame);
        Require(hiding.HiddenUntil > Time.time && hiding.HiddenActor == Chef.NetworkObjectId &&
            hiding.WispActorPlusOne == 1 && Last(Runner).HiddenUntil == 0 && Last(Runner).WispActorPlusOne == 1,
            "the shared Wisp identity leaves the chef's breath deadline private");
        Runner.SyncedVelocity.Value = new Vector3(.75f);
        int before = Bus.Sent.Count;
        Request(Chef.OwnerClientId, 0);
        float scan = (float)Last(Chef).CueUntil;
        Tick(scan + .125f);
        var echo = Effects(before, EffectKind.Echo).Single();
        Require(Last(Chef).HiddenUntil == 0 && Last(Chef).WispActorPlusOne == 1 && Last(Chef).Cue == Cue.Heard &&
            Last(Runner).Cue == Cue.Detected && echo.Id == Chef.OwnerClientId && echo.Cast.Actor == Runner.NetworkObjectId &&
            echo.Cast.Start == Time.time + 1.5, "listening breaks breath and detects a moving Wisp with body ID zero");
        Runner.SyncedVelocity.Value = Vector3.zero;
        Tick(scan + Last(Chef).Tuning.ListenScanTenths / 10f + .125f);
        var heard = Snapshot(Chef);
        Require(Last(Chef).WispActorPlusOne == 1 && Last(Chef).Cue == Cue.Heard && NoMark(Last(Chef)) &&
            Last(Runner).Cue == Cue.Detected && Effects(before, EffectKind.Echo).Length == 1,
            "fading back to stillness preserves the Wisp hit without a second position");
        AsGuest(Chef, messages =>
        {
            Require(UiProbe.WispRat == Runner && UiProbe.WispChef == Chef && Almost(UiProbe.WispOpacity, .1f),
                "a guest chef can resolve a host rat without the host's connection table");
            Runner.IsSprinting = true;
            Tick(Time.time + .125f);
            Draw();
            Require(UiProbe.WispOpacity == 0 && UiProbe.WispMeter < 0,
                "a guest chef sees synchronized standing sprint without receiving the owner's meter");
            var door = Game.RatCage.CageDoorInteractable;
            door.StartInteract(Runner);
            // On a guest only the replicated fill changes. LateUpdate never advances a server timer.
            door.FillAmountVar.Value = .04f;
            door.LateUpdate();
            Draw();
            Require(door.IsTimingVar.Value && door.InteractingPlayer == Runner && Almost(UiProbe.WispOpacity, .2f),
                "four percent rescue progress reveals twenty percent of a fully concealed Wisp on the guest");
            door.FillAmountVar.Value = .5f;
            Draw();
            Require(Almost(UiProbe.WispOpacity, WispHalfRescueOpacity), "replicated rescue progress needs no new role frame");
            door.StopInteract(Runner);
            Tick(Time.time + .125f);
            Draw();
            Require(Almost(UiProbe.WispOpacity, WispHalfRescueOpacity - WispFadeStep),
                "a cancelled guest rescue fades from its last displayed opacity");
            Tick(Time.time + .25f);
            Draw();
            Require(UiProbe.WispOpacity == 0, "holding sprint through cancellation hides the Wisp again");
            Runner.SprintAmountVar.Value = 0;
            Tick(Time.time + .125f);
            Draw();
            Require(Almost(UiProbe.WispOpacity, .1f) && messages.Sent.Count == 0,
                "the guest sees exhausted sprint return to ten percent without sending a request");
            Runner.IsSprinting = false;
            Runner.SprintAmountVar.Value = 1;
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
        foreach (var (still, fullTenths, halfway) in new[] { (0, 5, .5f), (60, 40, .8f) })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 0);
            Runner.IsSprinting = false;
            OpenWithSkills(() => StartRound(Time.time + 1, new[] { Job.Wisp, Job.None, Job.None }, ChefStyle.Listen),
                (nameof(Tuning.WispOpacity), still), (nameof(Tuning.WispFullTenths), fullTenths));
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
                    Require(state.Job == job && state.WispActorPlusOne == identity &&
                        state.Tuning.WispOpacity == still && state.Tuning.WispFullTenths == fullTenths,
                        $"the guest {job} receives the current body and opening settings");
                    void Check(float expected, string action)
                    {
                        Draw();
                        Require(UiProbe.WispRat == Runner && Almost(UiProbe.WispOpacity, expected) &&
                            (viewer == Runner ? Almost(UiProbe.WispMeter, expected) : UiProbe.WispMeter < 0),
                            $"the guest {job} sees {expected} opacity {action} with a {still}% resting setting");
                    }
                    Check(still / 100f, "at rest");
                    Runner.SyncedVelocity.Value = new Vector3(fullTenths / 20f);
                    Tick(Time.time + .25f);
                    Check(halfway, "at half speed");
                    Runner.SyncedVelocity.Value = new Vector3(fullTenths / 10f);
                    Tick(Time.time + .25f);
                    Check(1, "at the full visibility threshold");
                    Runner.SyncedVelocity.Value = Vector3.zero;
                    Tick(Time.time + .5f);
                    Check(still / 100f, "after stopping");
                    var door = Game.RatCage.CageDoorInteractable;
                    door.StartInteract(Runner);
                    door.FillAmountVar.Value = .25f;
                    door.LateUpdate();
                    Check(System.Math.Max(still / 100f, .5f), "at one-quarter rescue progress");
                    door.FillAmountVar.Value = .75f;
                    Check(WispThreeQuarterRescueOpacity, "at three-quarter rescue progress");
                    door.StopInteract(Runner);
                    Tick(Time.time + .5f);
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
        var slots = (ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")];
        int original = slots.Value;
        var saved = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        foreach (var job in saved.Keys)
            JobSwitch(job).Value = job is Job.Wildcard or Job.Wisp;
        slots.Value = 1;
        StartRound(Time.time + 1);
        slots.Value = original;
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
        Tick((float)Last(Runner).RotationAt);
        Require(Last(Runner).Job == Job.Wisp && Last(Runner).WispActorPlusOne == first.Actor + 1 &&
            Last(Chef).WispActorPlusOne == first.Actor + 1 && UiProbe.WispRat == Runner,
            "the next Wisp turn restores the shared identity");
        EnterLobby(Time.time + 1);
        Require(!UiProbe.WispRat && UiProbe.WispOpacity == 1, "the lobby has no leftover Wisp");
    }
}
