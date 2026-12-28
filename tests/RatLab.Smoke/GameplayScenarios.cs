using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckGameplay()
    {
        SeatPlayers(4, 4);
        StartAs(920, Job.Glider);
        CheckGlideInput();
        CheckGuestGlide();
        CheckCagedScan();
        CheckPuppetView();
        CheckCloak();
        CheckRemoteCloak();
        CheckCloakLifetime();
        CheckObserverSwitch();
        CheckPuppet();
        CheckHeldDisconnect();
    }

    private static void CheckHeldDisconnect()
    {
        SeatPlayers(4, 4);
        EnterLobby(1210);
        StartRound(1211, OpeningDrill, ChefStyle.Listen);
        Fighter.Grab(Chef);
        Fighter.TauntServerRpc();
        Require(Last(Fighter).Struggle == 1, "the held player has a live struggle");
        Net.Disconnect(Fighter.OwnerClientId);
        RequireNoListeners(Fighter.HeldByVar.GetType(), Fighter.HeldByVar);
        Require(RatLab.API.Round.Active, "a remote player's departure does not stop the match");
    }

    // The fixture's native step models gravity and stamina, not horizontal thrust.
    // AppliedStep therefore exposes exactly what the real movement prefix added before Move.
    private static void CheckGlideInput()
    {
        var input = InputController.instance;
        var jump = input.PlayerInput.actions["Jump"];
        var fast = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Movement")
            .GetProperty("FastGlide", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        bool Fast() => (bool)fast.GetValue(null);
        Vector3 Step(float vertical = -.1f, float airborne = .3f)
        {
            Runner.Velocity = default;
            Runner.Airborne(airborne, vertical);
            Runner.SprintAmountVar.Value = .5f;
            Runner.PhysicsTick();
            Draw();
            return Runner.CharacterController.AppliedStep;
        }

        float air = .30f * .25f * Time.fixedDeltaTime;
        float sprint = .42f * .70f * Time.fixedDeltaTime;
        Runner.IsSprinting = false;
        jump.Held = true;
        input.Move = new Vector3(1);
        Require(Step(airborne: .2f).x == 0 && !UiProbe.Gliding, "jump grace excludes glide acceleration");
        Require(Step(.03f).x == 0 && !UiProbe.Gliding, "holding jump during ascent gives no horizontal bonus");
        Require(Step(-.005f).x == 0 && !UiProbe.Gliding, "a slow descent does not trigger glide thrust");
        var step = Step();
        Require(UiProbe.Gliding && !Fast() && Almost(step.x, air) && step.z == 0 && Almost(step.y, -.012f) &&
            Almost(Runner.SprintAmountVar.Value, .4964f), "a normal glide adds 25 percent air thrust and charges 18 percent per second");
        input.sprintHeld = true;
        Require(Almost(Step().x, air) && !Fast(), "holding sprint alone cannot bypass the native sprint gate");
        Runner.IsSprinting = true;
        step = Step();
        Require(Fast() && UiProbe.Gliding && Almost(step.x, sprint) && Almost(step.y, -.012f) &&
            Almost(Runner.SprintAmountVar.Value, .4924f), "sprint glide adds 70 percent sprint thrust and pays both costs once");
        input.Move = new Vector3(-3, 4);
        step = Step();
        Require(Fast() && Almost(step.x, -.6f * sprint) && Almost(step.z, .8f * sprint),
            "diagonal steering turns the extra displacement without multiplying it");
        input.Move = default;
        step = Step();
        Require(UiProbe.Gliding && !Fast() && step.x == 0 && step.z == 0 && Almost(step.y, -.012f),
            "a directionless glide limits descent without a sprint shove");
        input.Move = new Vector3(1);
        input.sprintHeld = false;
        Require(Almost(Step().x, air) && !Fast(), "releasing sprint removes the extra thrust on the same step");
        Runner.IsSprinting = false;
        jump.Held = false;
        Require(Step().x == 0 && !UiProbe.Gliding, "releasing jump immediately ends the glide");
        jump.Held = true;
        Runner.caged = true;
        Require(Step().x == 0 && !UiProbe.Gliding && Runner.SprintAmountVar.Value > .5f,
            "entering the cage cancels all glide thrust and energy cost");
        Physics.Wall = true;
        Runner.TapJump();
        Require(Step().y < -.1f && Runner.SprintAmountVar.Value > .5f, "a caged glider cannot kick off a wall");
        Physics.Wall = false;
        Runner.caged = false;
        Runner.HeldObject = new PickUpInteractable();
        Require(Step().x == 0 && !UiProbe.Gliding && Runner.SprintAmountVar.Value > .5f,
            "carrying an item leaves normal air movement and regeneration intact");
        Runner.HeldObject = null;
        Runner.Grab(Chef);
        Step();
        Require(Runner.IsHeldByChef && !UiProbe.Gliding && Runner.Velocity.x == 0 && Runner.SprintAmountVar.Value == .5f,
            "being held prevents glide acceleration and spending");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        jump.Held = false;
    }

    private static void CheckGuestGlide()
    {
        EnterLobby(921);
        Skill(nameof(Tuning.GlideSpeed)).Value = 10;
        Skill(nameof(Tuning.GlideSprint)).Value = 0;
        StartRound(922, new[] { Job.Scout, Job.Glider, Job.None, Job.None }, ChefStyle.Listen);
        Skill(nameof(Tuning.GlideSpeed)).Value = 25;
        Skill(nameof(Tuning.GlideSprint)).Value = 45;
        AsGuest(Fighter, messages =>
        {
            var input = InputController.instance;
            input.PlayerInput.actions["Jump"].Held = true;
            input.sprintHeld = Fighter.IsSprinting = true;
            Fighter.Airborne(.3f, -.1f);
            Fighter.PhysicsTick();
            Require(Almost(Fighter.CharacterController.AppliedStep.x, .42f * .10f * Time.fixedDeltaTime),
                "the remote glide uses the server's opening bonuses even after a settings edit");
            Fighter.Velocity = default;
            Fighter.caged = true;
            Fighter.Airborne(.3f, -.1f);
            Fighter.PhysicsTick();
            Draw();
            Require(!UiProbe.Gliding && Fighter.CharacterController.AppliedStep.x == 0,
                "the owner stops gliding on cage entry before any replacement frame arrives");
            input.PlayerInput.actions["Jump"].Held = input.sprintHeld = false;
            Fighter.caged = false;
        });
    }

    private static void CheckCagedScan()
    {
        StartAs(923, Job.Scout);
        Runner.TauntServerRpc();
        Require(Last(Runner).BoostUntil == 927, "scouting is active before cage entry");
        Runner.caged = true;
        Require(Last(Runner).BoostUntil == 0, "local vision stops before the first server update in the cage");
        Tick(923.25f);
        var stopped = Last(Runner);
        Require(stopped.BoostUntil <= Time.time && stopped.Energy == 2.5f && stopped.Wait > 0,
            "cage entry closes the scan and preserves its minimum spend");
        Runner.caged = false;
        Runner.TauntServerRpc();
        Require(Last(Runner).BoostUntil <= Time.time && Last(Runner).Wait == stopped.Wait,
            "release cannot refresh the scout cooldown");
    }

    private static void PressUse(float time)
    {
        InputController.instance.use = true;
        Tick(time);
        InputController.instance.use = false;
    }

    private static void CheckCloak()
    {
        SeatPlayers(4, 0);
        EnterLobby(929);
        var moving = (ConfigEntry<bool>)_advanced.Config.Items[("Match", "MoveEmptyCage")];
        bool previous = moving.Value;
        moving.Value = true;
        StartRound(930, OpeningDrill, ChefStyle.Cloak);
        moving.Value = previous;
        var door = Game.RatCage.CageDoorInteractable;
        var body = Chef.CharacterController.transform;
        body.position = Game.RatCage.transform.position;
        var input = InputController.instance;
        AudioProbe.Bells.Clear();
        int alerts = Game.alerts.Count;
        int moves = UiProbe.Moves;
        int sent = Bus.Sent.Count;
        Require(Last(Chef).Cloak == CloakPhase.None && door.CanBeInteractedBy(Chef) && AudioProbe.Matches(false),
            "the visible chef starts with native sound and an available cage prompt");
        CheckCloakMovement(1f);
        PressUse(930.125f);
        Require(Last(Chef).Cloak == CloakPhase.None && AudioProbe.Bells.Count == 0,
            "the ordinary use key cannot initiate a cloak while visible");
        var item = Chef.HoldCheese(930);
        input.sprint = true;
        Tick(930.25f);
        Require(Last(Chef).Cloak == CloakPhase.None && Last(Chef).Wait == 0 && AudioProbe.Bells.Count == 0,
            "a chef holding food cannot enter cloak or spend cooldown");
        item.Drop(Chef);
        door.StartInteract(Chef);
        input.sprint = true;
        Tick(931);
        var entering = Last(Chef);
        Require(entering.Cloak == CloakPhase.Entering && entering.CloakActor == Chef.NetworkObjectId && entering.CloakAt == 931 &&
            entering.Wait == 0 && Game.RatControllers.All(rat => Last(rat).Cloak == CloakPhase.Entering &&
                Last(rat).CloakActor == entering.CloakActor && Last(rat).CloakAt == entering.CloakAt),
            "all recipients receive the chef actor and the same start time without a cooldown");
        Draw();
        Require(AudioProbe.Bells.Count == 1 && AudioProbe.Bells[0].x == body.position.x &&
            !door.CanBeInteractedBy(Chef), "the first bell plays once at the chef and disables the cage prompt");
        CheckCloakRestrictions(CloakPhase.Entering);
        input.sprint = true;
        Tick(931.3125f);
        Require(Last(Chef).CloakAt == 931 && AudioProbe.Bells.Count == 1, "a repeated press cannot restart entry or ring early");
        body.position.x += .125f;
        GameCanvas.instance.SetScreen<PauseScreen>();
        Tick(931.375f);
        Draw();
        Draw();
        Require(UiProbe.Hud == null && UiProbe.CloakPhase == (int)CloakPhase.Entering &&
            AudioProbe.Bells.Count == 2 && AudioProbe.Bells[1].x == body.position.x,
            "the second bell follows the chef exactly once even while the skill bar is hidden");
        GameCanvas.instance.SetScreen<GameScreen>();
        Tick(931.6875f);
        Require(Last(Chef).Cloak == CloakPhase.Entering, "entry cannot finish before 0.70 seconds");
        Tick(931.703125f);
        Require(Last(Chef).Cloak == CloakPhase.Hidden && Last(Chef).Wait == 0 && AudioProbe.Bells.Count == 2,
            "entry completes after two beats without a third bell");
        CheckCloakRestrictions(CloakPhase.Hidden);
        door.Advance(.8f);
        Require(!door.IsTimingVar.Value && UiProbe.Moves == moves && Last(Chef).MoveWait == 0,
            "a hold started before cloaking cannot complete a cage move while hidden");
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(932);
        Tick(932.75f);
        Require(Last(Chef).HiddenUntil == 0 && !UiProbe.Hidden(Chef.NetworkObjectId, Time.time),
            "lying prone cannot stack breath with cloak");
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        Tick(970);
        Require(Last(Chef).Cloak == CloakPhase.Hidden && Last(Chef).Wait == 0 && AudioProbe.Bells.Count == 2,
            "remaining hidden for an extended interval neither exits nor repeats the bells");
        PressUse(971);
        Require(Last(Chef).Cloak == CloakPhase.Leaving && Last(Chef).CloakAt == 971 &&
            AudioProbe.Bells.Count == 3, "the native use key starts the three-bell exit only after full concealment");
        CheckCloakRestrictions(CloakPhase.Leaving);
        input.sprint = true;
        Tick(971.375f);
        Require(Last(Chef).CloakAt == 971 && AudioProbe.Bells.Count == 4, "a repeated press cannot restart the exit sequence");
        PressUse(971.6875f);
        Require(Last(Chef).Cloak == CloakPhase.Leaving && AudioProbe.Bells.Count == 4, "the third exit bell cannot play early");
        Tick(971.703125f);
        Draw();
        Tick(972.046875f);
        Require(Last(Chef).Cloak == CloakPhase.Leaving && Last(Chef).Wait == 0 && AudioProbe.Bells.Count == 5,
            "three exit bells leave the last partial beat protected");
        CheckCloakRestrictions(CloakPhase.Leaving);
        Time.time = 972.0625f;
        CheckCloakMovement(1f);
        CheckRestoredInteractions();
        Tick(Time.time);
        var visible = Last(Chef);
        Require(visible.Cloak == CloakPhase.None && visible.CloakActor == 0 && visible.Wait == 0 && visible.Cooldown == 0 &&
            AudioProbe.Matches(false) && UiProbe.CloakPhase == 0 && AudioProbe.Bells.Count == 5,
            "the chef is tangible and immediately ready after the 1.05-second exit");
        Require(Game.alerts.Count == alerts && Bus.Sent.Skip(sent).All(packet => packet.Bytes.Length == FrameBytes),
            "cloaking sends no separate casts or task alerts");
        input.sprint = true;
        Tick(972.09375f);
        PressUse(972.125f);
        Require(Last(Chef).Cloak == CloakPhase.Entering && Last(Chef).CloakAt == 972.09375 &&
            AudioProbe.Bells.Count == 6, "Shift can cloak again next frame and Use cannot cut entry short");
        Tick(973);
        input.sprint = true;
        Tick(973.125f);
        Require(Last(Chef).Cloak == CloakPhase.Leaving, "Shift remains available as a second exit control");
    }

    private static void CheckCloakRestrictions(CloakPhase phase)
    {
        CheckCloakMovement(phase == CloakPhase.Hidden ? 1.3f : .7f);
        int calls = Chef.ProcessedTargets;
        Chef.PossibleInteractables.Add(Game.RatCage.CageDoorInteractable);
        Chef.Interact();
        Require(Chef.ProcessedTargets == calls && Chef.PossibleInteractables.Count == 0 &&
            UiProbe.CloakActor == Chef.NetworkObjectId && UiProbe.CloakPhase == (int)phase && AudioProbe.Matches(true),
            $"{phase} blocks local interactions and routes the visual and audio state for the same actor");
        CheckHostRestrictions(phase);
    }

    private static void CheckCloakMovement(float factor)
    {
        float walk = Chef.Acceleration, crouch = Chef.CrouchAcceleration;
        Chef.PhysicsTick();
        Require(Almost(Chef.WalkDuringStep, walk * factor) && Almost(Chef.CrouchDuringStep, crouch * factor) &&
            Chef.Acceleration == walk && Chef.CrouchAcceleration == crouch,
            $"cloak scales walking and crouching by {factor} only for the current physics step");
    }

    private static void CheckHostRestrictions(CloakPhase phase)
    {
        var item = new PickUpInteractable();
        int grabs = Runner.pickup.grabs;
        Runner.Grab(Chef);
        item.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        Require(!Runner.IsHeldByChef && Runner.pickup.grabs == grabs && item.Pickups == 0 && !Chef.IsHoldingItem,
            $"{phase} denies rat and item pickups at the host even when local input is bypassed");
        var control = new CageDoorInteractable();
        control.StartTimedInteractionServerRpc(new(Chef));
        Require(!control.IsTimingVar.Value && !control.InteractingPlayer, $"{phase} rejects a direct timed interaction request");
        control.PerformTapServerRpc(new(Chef));
        Require(control.Taps == 0, $"{phase} rejects a direct tap request");
        control.StartTimedInteractionServerRpc(new(Fighter));
        control.PerformTapServerRpc(new(Fighter));
        Require(control.InteractingPlayer == Fighter && control.IsTimingVar.Value && control.Taps == 1,
            $"{phase} leaves rat interactions alone");
    }

    private static void CheckRestoredInteractions()
    {
        int calls = Chef.ProcessedTargets;
        Chef.PossibleInteractables.Clear();
        Chef.PossibleInteractables.Add(Game.RatCage.CageDoorInteractable);
        Chef.Interact();
        Runner.Grab(Chef);
        Require(Chef.ProcessedTargets == calls + 1 && Runner.IsHeldByChef,
            "native interaction and capture return as soon as the chef is visible");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        var item = new PickUpInteractable();
        item.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        Require(item.Pickups == 1 && Chef.HeldObject == item, "native item pickup also returns after cloak");
        item.Drop(Chef);
        var control = new CageDoorInteractable();
        control.StartTimedInteractionServerRpc(new(Chef));
        control.PerformTapServerRpc(new(Chef));
        Require(control.IsTimingVar.Value && control.InteractingPlayer == Chef && control.Taps == 1,
            "the visible chef regains both timed and tap interactions");
    }

    private static void CheckRemoteCloak()
    {
        SeatPlayers(8, 4);
        EnterLobby(990);
        var jobs = new Job[8];
        jobs[0] = Job.Medium;
        StartRound(991, jobs, ChefStyle.Cloak);
        Require(Last(Chef).Cloak == CloakPhase.None && AudioProbe.Matches(false), "a remote chef also starts visible");
        Runner.Grab(Chef);
        Request(4, 0);
        Require(Runner.IsHeldByChef && Last(Chef).Cloak == CloakPhase.None && Last(Chef).Wait == 0,
            "the host refuses a remote cloak request while carrying a rat");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        AudioProbe.Bells.Clear();
        Request(4, 0);
        var entering = Snapshot(Chef);
        var enteringRat = Snapshot(Fighter);
        int sent = Bus.Sent.Count;
        Request(4, 0);
        Draw();
        Require(Bus.Sent.Count == sent && Last(Runner).Cloak == CloakPhase.Entering &&
            AudioProbe.Bells.Count == 1 && AudioProbe.Matches(true),
            "a duplicate request cannot restart entry and the rat host keeps music without footsteps or jump scares");
        CheckHostRestrictions(CloakPhase.Entering);
        UiProbe.AllowSceneEffect = true;
        Runner.TauntServerRpc();
        Draw();
        Require(Game.GetControlledPlayerController() is GhostController && AudioProbe.Bells.Count == 1 &&
            AudioProbe.Matches(true), "a medium changing bodies during the first beat cannot replay it or restore footsteps");
        InputController.instance.taunt = true;
        Tick(991.375f);
        Require(Runner.IsControlled && Game.Ghosts.Count == 0, "cloak does not interfere with a medium returning to its body");
        Tick(991.75f);
        var hidden = Snapshot(Chef);
        var hiddenRat = Snapshot(Fighter);
        Require(Last(Chef).Cloak == CloakPhase.Hidden && Last(Chef).Wait == 0 &&
            AudioProbe.Bells.Count == 1 && AudioProbe.Matches(true),
            "a delayed update skips a missed bell without ending cloak or starting cooldown");
        CheckHostRestrictions(CloakPhase.Hidden);
        var item = new PickUpInteractable();
        item.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
        Require(item.HeldBy == Fighter, "a hidden chef never disables another player's pickups");
        item.Drop(Fighter);
        Tick(992);
        Request(4, 0);
        var leaving = Snapshot(Chef);
        var leavingRat = Snapshot(Fighter);
        sent = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == sent && Last(Chef).CloakAt == 992 && Last(Chef).Wait == 0,
            "the host refuses another remote press while leaving cloak");
        CheckHostRestrictions(CloakPhase.Leaving);
        Tick(993.125f);
        var visible = Snapshot(Chef);
        Require(Last(Chef).Cloak == CloakPhase.None && Last(Chef).Cooldown == 0 && Last(Chef).Wait == 0 && AudioProbe.Matches(false),
            "a visible remote chef has no eight-rat cooldown");
        Request(4, 0);
        Require(Last(Chef).Cloak == CloakPhase.Entering && Last(Chef).CloakAt == 993.125,
            "the host accepts a new remote cloak immediately after the exit completes");
        // RPCs can reach the host after a phase deadline but before its next Update.
        Time.time = 993.828125f;
        Request(4, 0);
        Require(Last(Chef).Cloak == CloakPhase.Leaving && Last(Chef).CloakAt == Time.time,
            "a remote press just after the entry deadline can reveal without an intervening update");
        Time.time = 994.890625f;
        Request(4, 0);
        Require(Last(Chef).Cloak == CloakPhase.Entering && Last(Chef).CloakAt == Time.time,
            "a remote press just after the exit deadline can cloak without an intervening update");
        Net.Disconnect(4);
        Tick(995);
        Require(Chef.IsSpawned && Last(Runner).Cloak == CloakPhase.None && AudioProbe.Matches(false),
            "a disconnected chef stops affecting rats before the old controller despawns");

        // Reconnect to each endpoint with the packets recorded before the departure.
        Time.time = 991;
        AsGuest(Chef, messages =>
        {
            InputController.instance.sprint = true;
            Tick(991.25f);
            Chef.PossibleInteractables.Add(Game.RatCage.CageDoorInteractable);
            Chef.Interact();
            Require(messages.Sent.Count == 0 && Chef.PossibleInteractables.Count == 0,
                "the remote owner cannot interact or send extra commands while entering");
            Time.time = 991.75f;
            messages.Inject(0, hidden);
            PressUse(992);
            var stop = messages.Sent.Single();
            Require(stop.Id == 0 && stop.Bytes.SequenceEqual(System.BitConverter.GetBytes(_epoch).Concat(new byte[] { 0 })),
                "a hidden guest pressing Use sends exactly one normal action command to leave");
            messages.Inject(0, leaving);
            InputController.instance.sprint = true;
            Tick(992.5f);
            Require(messages.Sent.Count == 1 && AudioProbe.Matches(true), "the guest cannot interrupt the exit transition");
            Time.time = 993.125f;
            Require(AudioProbe.Matches(false), "the server deadline restores sound before the next packet");
            messages.Inject(0, visible);
            Chef.PossibleInteractables.Add(Game.RatCage.CageDoorInteractable);
            Chef.Interact();
            Require(Chef.ProcessedTargets == 1, "a visible remote owner can interact again");
        }, entering);

        // Withhold the phase-completion packets. The synchronized deadline still applies to input.
        Time.time = 991;
        AsGuest(Chef, messages =>
        {
            PressUse(991.6875f);
            CheckCloakMovement(.7f);
            Require(messages.Sent.Count == 0, "Use cannot reveal during the final fraction of entry");
            PressUse(991.703125f);
            CheckCloakMovement(1.3f);
            Require(messages.Sent.Count == 1, "Use can reveal at the entry deadline before the hidden packet arrives");
            Time.time = 992;
            messages.Inject(0, leaving);
            InputController.instance.sprint = true;
            Tick(993.046875f);
            CheckCloakMovement(.7f);
            Require(messages.Sent.Count == 1, "Shift cannot cloak during the final fraction of exit");
            InputController.instance.sprint = true;
            Tick(993.0625f);
            CheckCloakMovement(1f);
            Require(messages.Sent.Count == 2, "Shift can cloak at the exit deadline before the visible packet arrives");
        }, entering);

        AudioProbe.Bells.Clear();
        Time.time = 991.375f;
        AsGuest(Fighter, messages =>
        {
            messages.Inject(0, enteringRat);
            Draw();
            Require(AudioProbe.Bells.Count == 1 && AudioProbe.Matches(true),
                "a late recipient plays only the current beat even if the same frame repeats");
            Time.time = 991.75f;
            messages.Inject(0, hiddenRat);
            Draw();
            Require(AudioProbe.Bells.Count == 1 && UiProbe.CloakPhase == (int)CloakPhase.Hidden && AudioProbe.Matches(true),
                "the guest receives hidden state without a delayed entry bell");
            Chef.NetworkObjectId++;
            Require(AudioProbe.Matches(false), "a replacement chef cannot inherit the old body's audio suppression");
            Chef.NetworkObjectId--;
            Time.time = 992;
            messages.Inject(0, leavingRat);
            Draw();
            Require(AudioProbe.Bells.Count == 2 && AudioProbe.Matches(true), "the guest receives the first exit bell");
            Game.CurrentGameState.Value = GameState.InLobby;
            Require(AudioProbe.Matches(false) && UiProbe.CloakPhase == 0,
                "leaving the world immediately removes the audio filter and releases the cloak view");
            Tick(992.375f);
            Draw();
            Require(AudioProbe.Bells.Count == 2, "an unfinished sequence cannot ring in the lobby");
        }, enteringRat);
    }

    private static void CheckCloakLifetime()
    {
        SeatPlayers(4, 0);
        EnterLobby(1020);
        Chef.NetworkObjectId = 0;
        StartRound(1021, OpeningDrill, ChefStyle.Cloak);
        InputController.instance.sprint = true;
        Tick(1021.125f);
        Tick(1022);
        Require(Last(Chef).Cloak == CloakPhase.Hidden && Last(Runner).CloakActor == 0 && AudioProbe.Matches(true),
            "a valid network object zero can cloak without being confused with an empty frame");
        Chef.NetworkObjectId = 501;
        CheckRestoredInteractions();
        Tick(1022.0625f);
        Require(Last(Chef).Actor == 501 && Last(Chef).Cloak == CloakPhase.None && Last(Runner).Cloak == CloakPhase.None &&
            AudioProbe.Matches(false), "reusing a controller with a new network ID clears the old cloak on both sides");

        InputController.instance.sprint = true;
        Tick(1022.25f);
        Require(Last(Chef).Cloak == CloakPhase.Entering, "the replacement chef can start a distinct cloak");
        Chef.IsSpawned = false;
        Tick(1022.375f);
        Draw();
        Require(Last(Runner).Cloak == CloakPhase.None && UiProbe.CloakPhase == 0 && UiProbe.Hud == null,
            "despawning the source mid-transition clears the recipients and local view");
        Chef.IsSpawned = true;
        Tick(1023);
        InputController.instance.sprint = true;
        Tick(1023.125f);
        var entry = Snapshot(Runner);
        Require(Last(Chef).Cloak == CloakPhase.Entering, "a fresh body can start a new sequence after despawn");
        StartRound(1023.25f, OpeningDrill, ChefStyle.Listen);
        Require(Last(Chef).Cloak == CloakPhase.None && AudioProbe.Matches(false) && UiProbe.CloakPhase == 0,
            "a direct new world cannot inherit cloak effects");
        CheckRestoredInteractions();
        AsGuest(Runner, messages =>
        {
            messages.Inject(0, entry);
            Draw();
            Require(UiProbe.CloakPhase == 0 && AudioProbe.Matches(false),
                "a previous epoch's entry frame cannot cloak the new chef");
        });
    }

    private static void CheckObserverSwitch()
    {
        SeatPlayers(4, 4);
        EnterLobby(1030);
        StartRound(1030.125f, new[] { Job.None, Job.Medium, Job.None, Job.None }, ChefStyle.Cloak);
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(1030.25f);
        int before = Bus.Sent.Count;
        Tick(1031);
        var breath = CheckWindow(before, EffectKind.Breath, Chef.NetworkObjectId, 1036);
        var ordinary = Snapshot(Other);
        Request(4, 0);
        var bodyFrame = Snapshot(Fighter);
        UiProbe.AllowSceneEffect = true;
        Fighter.TauntServerRpc();
        var ghost = Game.Ghosts.Single();
        var ghostFrame = Snapshot(ghost);
        Tick(1031.75f);
        var hidden = Snapshot(ghost);
        Request(1, 0);

        Time.time = 1031;
        AsGuest(Other, messages =>
        {
            messages.Inject(0, breath);
            Other.NetworkObjectId++;
            Draw();
            Require(UiProbe.Hud == null && AudioProbe.Matches(false, 50),
                "an ordinary rat changing bodies still hears footsteps while breath masks proximity music");
            Tick(1032.75f);
            Draw();
            Require(AudioProbe.Matches(false), "an expired frame restores music even before the breath deadline");
            Other.NetworkObjectId--;
        }, ordinary);

        // The ghost frame can arrive before native control changes.
        Time.time = 1031;
        AsGuest(Fighter, messages =>
        {
            messages.Inject(0, ghostFrame);
            Draw();
            Require(UiProbe.Hud == null && UiProbe.CloakPhase == (int)CloakPhase.Entering && AudioProbe.Matches(true),
                "an early ghost frame cannot give the old body a HUD or reveal the chef");
        }, bodyFrame);

        // Replay the opposite order, including a frame with no controlled character.
        Time.time = 1031;
        AudioProbe.Bells.Clear();
        AsGuest(Fighter, messages =>
        {
            Fighter.ControllingClientIdVar.Value = 999;
            Draw();
            Require(UiProbe.Hud == null && UiProbe.CloakPhase == (int)CloakPhase.Entering && AudioProbe.Bells.Count == 1,
                "relinquishing a body hides only the personal HUD");
            ghost.IsOwner = true;
            Game.Ghosts.Add(ghost);
            InputController.instance.taunt = true;
            Tick(1031.375f);
            Draw();
            Require(UiProbe.Hud == null && messages.Sent.Count == 0 && AudioProbe.Matches(true) && AudioProbe.Bells.Count == 2,
                "the new ghost hears the second bell without footsteps and cannot recall using the old body's frame");
            messages.Inject(0, ghostFrame);
            Draw();
            Require(UiProbe.Hud != null && AudioProbe.Bells.Count == 2 && AudioProbe.Matches(true),
                "receiving the ghost frame restores its HUD without repeating the bell");
            Time.time = 1031.75f;
            messages.Inject(0, hidden);
            Game.Ghosts.Remove(ghost);
            var revived = new RatController(Fighter.OwnerClientId) { IsOwner = true, NetworkObjectId = 881 };
            Game.RatControllers.Add(revived);
            Draw();
            Require(UiProbe.Hud == null && UiProbe.CloakPhase == (int)CloakPhase.Hidden && AudioProbe.Matches(true),
                "a revived rat keeps proximity music without footsteps, shake or scare before its own frame");
            Tick(1033.5f);
            Draw();
            Require(UiProbe.Hud == null && UiProbe.CloakPhase == 0 && AudioProbe.Matches(false),
                "a stale shared frame cannot suppress the new rat's audio");
            Game.RatControllers.Remove(revived);
            Fighter.ControllingClientIdVar.Value = Fighter.OwnerClientId;
        }, bodyFrame);
    }
}
