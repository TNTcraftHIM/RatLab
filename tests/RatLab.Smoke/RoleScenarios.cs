using System;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static readonly Job[] RatJobs =
    {
        Job.Scout, Job.Trickster, Job.Fighter, Job.Glider, Job.Shaman, Job.Medium, Job.Magician, Job.Puppeteer, Job.Strongman
    };

    private static bool Almost(float value, float expected) => Math.Abs(value - expected) < .00001f;

    private static void StartAs(float time, Job job)
    {
        EnterLobby(time - .25f);
        var info = job == Job.Scout ? Job.Medium : Job.Scout;
        var melee = job == Job.Fighter ? Job.Glider : Job.Fighter;
        StartRound(time, new[] { job, melee, Job.Trickster, info }, ChefStyle.Listen);
        Draw();
        Require(UiProbe.Hud?.StartsWith($"match/{job}/") == true, $"host plays {job}");
    }

    private static void CheckFighterSprint()
    {
        StartAs(45.75f, Job.Fighter);
        Runner.caged = true;
        float speed = Runner.Velocity.x;
        Runner.IsSprinting = false;
        Runner.SprintAmountVar.Value = 0;
        InputController.instance.sprintHeld = true;
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Draw();
        Require(UiProbe.BoostUntil == 0 && UiProbe.Wait == 0 && !Runner.IsSprinting,
            "a caged fighter cannot start or pay for a burst");
        Runner.caged = false;
        Runner.SprintAmountVar.Value = 0;
        Tick(46);
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Draw();
        Require(UiProbe.BoostUntil == 50 && UiProbe.Wait == 45, "release permits an immediate four-second burst");
        Require(Runner.IsSprinting && Runner.SprintAmountVar.Value == 0 && Runner.Velocity.x == speed,
            "an exhausted fighter can sprint without gaining stamina or acceleration");
        Runner.SprintAmountVar.Value = .32f;
        Runner.HeldObject = new PickUpInteractable();
        Runner.PhysicsTick();
        Require(Almost(Runner.SprintAmountVar.Value, .32f), "carrying an item preserves a fighter's active burst");
        Runner.HeldObject = null;
        Tick(49.75f);
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Draw();
        Require(Almost(Runner.SprintAmountVar.Value, .32f) && UiProbe.BoostUntil == 50 && Runner.Velocity.x == speed,
            "a repeated press preserves the original stamina deadline and normal speed");
        Tick(50);
        Runner.PhysicsTick();
        Require(Almost(Runner.SprintAmountVar.Value, .316f), "fighter resumes normal sprint cost at four seconds");
        InputController.instance.sprintHeld = false;
    }

    private static void CheckScout()
    {
        StartAs(50.75f, Job.Scout);
        Runner.caged = true;
        Physics.Wall = true;
        Runner.CharacterController.SimulateMovement = true;
        Runner.Velocity = default;
        Runner.PhysicsTick();
        Require(Runner.IsGroundedOrClimbing && Runner.CharacterController.AppliedStep.y == 0,
            "walking into a wall does not lift a scout");
        Runner.CharacterController.SimulateMovement = false;
        Physics.Wall = false;
        Runner.TauntServerRpc();
        var caged = Last(Runner);
        Require(caged.BoostUntil == 0 && caged.Wait == 0 && caged.Energy == 4,
            "a caged scout retains its full reserve without gaining vision");
        Runner.caged = false;
        Tick(51);
        Runner.IsSprinting = true;
        Runner.SprintAmountVar.Value = .32f;
        InputController.instance.sprintHeld = true;
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Draw();
        Require(UiProbe.BoostUntil == 55 && UiProbe.Energy == 4 && Last(Fighter).BoostUntil == 0,
            "a released scout receives its own four-second vision window");
        Require(Almost(Runner.SprintAmountVar.Value, .316f), "scanning costs normal sprint stamina");
        Runner.SprintAmountVar.Value = 0;
        Runner.PhysicsTick();
        Require(!Runner.IsSprinting, "scanning does not allow an exhausted sprint");
        Tick(52.5f);
        Runner.TauntServerRpc();
        Draw();
        Require(UiProbe.BoostUntil <= Time.time && Almost(UiProbe.Energy, 2.5f) && UiProbe.Wait > 0,
            "stopping the scan preserves unused energy");
        InputController.instance.sprintHeld = false;
    }

    private static void CheckFlight()
    {
        StartAs(56f, Job.Glider);
        var jump = InputController.instance.PlayerInput.actions["Jump"];
        Runner.IsSprinting = false;
        Runner.CharacterController.transform.position.y = 10;
        void Fall(float airborne = .3f, float energy = .50f)
        {
            Runner.Airborne(airborne, -.1f);
            Runner.SprintAmountVar.Value = energy;
            Runner.PhysicsTick();
            Draw();
        }
        Fall();
        Require(!UiProbe.Gliding && Runner.Velocity.y < -.1f, "no glide without held jump");
        jump.Held = true;
        Fall(.2f);
        Require(!UiProbe.Gliding, "ground grace period");
        Runner.HeldObject = new PickUpInteractable();
        Fall();
        Require(!UiProbe.Gliding, "no glide while carrying");
        Runner.HeldObject = null;
        Runner.TeleporterFadeProgress = .1f;
        Fall();
        Require(!UiProbe.Gliding, "no glide during transit");
        Runner.TeleporterFadeProgress = 0;
        Runner.CharacterController.transform.position.y = 9;
        Fall();
        Require(UiProbe.Gliding && Almost(Runner.Velocity.y, -.6f * Time.fixedDeltaTime),
            "glider caps falling after gravity");
        Require(Almost(Runner.SprintAmountVar.Value, .4964f), "gliding costs eighteen percent per second and replaces regeneration");
        Runner.IsSprinting = true;
        Fall();
        Require(Almost(Runner.SprintAmountVar.Value, .4924f), "glider cost stacks with sprint");
        Runner.IsSprinting = false;
        Fall(energy: .003f);
        Require(Runner.SprintAmountVar.Value == 0, "glider cannot overspend");
        Fall();
        Require(!UiProbe.Gliding && Runner.Velocity.y < -.1f, "no mid-air restart after exhaustion");
        jump.Held = false;
        for (int height = 8; height > 0; height -= 2)
        {
            Runner.CharacterController.transform.position.y = height;
            Fall();
        }
        Runner.CharacterController.transform.position.y = 0;
        Runner.IsGroundedOrClimbing = true;
        Runner.PhysicsTick();
        Require(Runner.HardLandings == 1, "exhausting the glide high above the ground still causes a hard landing");
        Runner.CharacterController.transform.position.y = 10;
        Fall();
        jump.Held = true;
        Runner.CharacterController.transform.position.y = 3;
        Fall();
        Require(UiProbe.Gliding, "a fresh jump can glide close to the floor");
        jump.Held = false;
        Runner.CharacterController.transform.position.y = 1;
        Fall();
        Runner.CharacterController.transform.position.y = 0;
        Runner.IsGroundedOrClimbing = true;
        Runner.PhysicsTick();
        Require(Runner.HardLandings == 1, "a low glide resets the fall distance before a short unassisted descent");
        Runner.CharacterController.transform.position.y = 10;
        Fall();
        jump.Held = true;
        Runner.CharacterController.transform.position.y = 6;
        Fall();
        Require(UiProbe.Gliding, "the high glide actually started");
        jump.Held = false;
        Runner.CharacterController.transform.position.y = 2;
        Fall();
        Runner.CharacterController.transform.position.y = 0;
        Runner.IsGroundedOrClimbing = true;
        Runner.PhysicsTick();
        Require(Runner.HardLandings == 2, "after release the full six-unit drop from the last glide counts");
        Runner.CharacterController.transform.position.y = 10;
        Fall();
        Runner.CharacterController.transform.position.y = 0;
        Runner.IsGroundedOrClimbing = true;
        Runner.PhysicsTick();
        Require(Runner.HardLandings == 3, "the next unassisted jump has normal fall damage");
        CheckWallJump();
        CheckWallClimb();
    }

    private static void CheckWallJump()
    {
        InputController.instance.Move = default;
        var body = Runner.CharacterController.transform;
        void Attempt(float energy = .5f, float airborne = .3f)
        {
            Runner.Velocity = default;
            Runner.Airborne(airborne, -.1f);
            Runner.SprintAmountVar.Value = energy;
            Runner.TapJump();
            Runner.PhysicsTick();
            Draw();
        }

        body.position = new Vector3(0, 10);
        Attempt();
        Require(Runner.Velocity.y < 0 && Runner.SprintAmountVar.Value > .5f, "a jump away from walls spends no kick energy");
        Physics.Wall = true;
        Attempt(airborne: .2f);
        Require(Runner.Velocity.y < 0, "wall jumps leave the original ground grace period alone");
        Attempt(energy: .249f);
        Require(Runner.Velocity.y < 0 && Runner.SprintAmountVar.Value > .249f, "a wall kick needs the full stamina cost");
        Runner.HeldObject = new PickUpInteractable();
        Attempt();
        Require(Runner.Velocity.y < 0, "a carrying glider cannot kick off a wall");
        Runner.HeldObject = null;
        body.position.y = 3;
        var jump = InputController.instance.PlayerInput.actions["Jump"];
        jump.Held = true;
        Attempt();
        Require(Almost(Runner.Velocity.x, -.08f) && Almost(Runner.Velocity.y, .08f) &&
            Almost(Runner.SprintAmountVar.Value, .25f) && !UiProbe.Gliding &&
            Almost(Physics.WallOrigin.y, Runner.CharacterController.bounds.center.y),
            "a fresh jump launches the glider up and away from the wall for a quarter of its stamina");
        jump.Held = false;
        body.position.x = -.07f;
        Attempt();
        Require(Runner.Velocity.y < 0 && Runner.SprintAmountVar.Value > .5f,
            "a second tap without clearing the wall cannot kick again");
        Physics.Wall = false;
        body.position.x = -.08f;
        Runner.PhysicsTick();
        Physics.Wall = true;
        body.position.x = 0;
        Attempt(.25f);
        Require(Runner.Velocity.y > 0 && Runner.SprintAmountVar.Value == 0,
            "moving away by eight hundredths re-arms the kick, including at exact cost");
        body.position.y = 0;
        Runner.IsGroundedOrClimbing = true;
        Runner.PhysicsTick();
        Require(Runner.HardLandings == 4, "a wall kick alone does not erase the original fall height");
        Attempt();
        Require(Runner.Velocity.y > 0, "landing re-arms the wall kick after exhaustion");
        Physics.Wall = false;
        Runner.IsGroundedOrClimbing = true;
        Runner.PhysicsTick();
    }

    private static void CheckWallClimb()
    {
        var input = InputController.instance;
        var jump = input.PlayerInput.actions["Jump"];
        var capsule = Runner.CharacterController;
        var body = capsule.transform;
        var climbing = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Movement")
            .GetProperty("Climbing", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        bool Climbing() => (bool)climbing.GetValue(null);
        float rise = 1.2f * Time.fixedDeltaTime;
        void Step(float airborne = .3f, float velocity = 0, float stamina = .5f)
        {
            Runner.Velocity = default;
            Runner.Airborne(airborne, velocity);
            Runner.SprintAmountVar.Value = stamina;
            Runner.PhysicsTick();
        }

        capsule.SimulateMovement = true;
        body.position = new Vector3(0, 1);
        Runner.caged = true;
        Physics.Wall = true;
        jump.Held = false;
        input.Move = new Vector3(1);
        Runner.Velocity = default;
        Runner.SprintAmountVar.Value = .75f;
        Runner.PhysicsTick();
        Require(!Climbing() && Runner.IsGroundedOrClimbing && capsule.AppliedStep.y == 0 &&
            Runner.SprintAmountVar.Value > .75f, "the cage blocks climbing and leaves native regeneration intact");
        Runner.caged = false;
        Runner.SprintAmountVar.Value = .75f;
        Runner.PhysicsTick();
        Require(Climbing() && !Runner.IsGroundedOrClimbing && Almost(capsule.AppliedStep.y, rise) &&
            Almost(Runner.SprintAmountVar.Value, .746f), "walking into a wall starts climbing from the floor after release");
        int jumps = Runner.NativeJumps;
        Runner.TapJump();
        Runner.PhysicsTick();
        Require(!Climbing() && Runner.NativeJumps == jumps && Almost(capsule.AppliedStep.x, -.08f) &&
            Almost(capsule.AppliedStep.y, .08f) && Almost(Runner.SprintAmountVar.Value, .496f),
            "a single tap on the second step kicks off without a second native jump");
        input.Move = default;
        Runner.IsGroundedOrClimbing = true;
        Runner.Velocity = default;
        Runner.PhysicsTick();
        jump.Held = true;
        Step();
        Require(!Climbing() && capsule.AppliedStep.y < 0, "holding jump without directional input cannot climb");
        jump.Held = false;
        input.Move = new Vector3(-1);
        Step();
        Require(!Climbing() && capsule.AppliedStep.y < 0, "steering away cannot attach to the wall behind the rat");
        input.Move = new Vector3(1);
        Physics.WallNormal = new Vector3(0, 1);
        Step();
        Require(!Climbing() && capsule.AppliedStep.y < 0, "a floor normal cannot be used as a wall");
        Physics.WallNormal = new Vector3(-.4f, 0, .916515f);
        Step();
        Require(!Climbing() && capsule.AppliedStep.y < 0, "glancing along the wall does not count as pushing into it");
        Physics.WallNormal = new Vector3(-1);
        Physics.WallDistance = .2f;
        Step();
        Require(!Climbing() && capsule.AppliedStep.y < 0, "a wall outside the capsule's reach cannot pull the rat upward");
        Physics.WallDistance = .12f;
        Runner.HeldObject = new PickUpInteractable();
        Step();
        Require(!Climbing() && Runner.SprintAmountVar.Value > .5f, "holding an item prevents climbing without a stamina charge");
        Runner.HeldObject = null;
        Step(velocity: .08f);
        Require(!Climbing() && Almost(capsule.AppliedStep.y, .075f) && Runner.SprintAmountVar.Value > .5f,
            "a faster native jump keeps its upward motion without a climbing charge");

        float start = body.position.y;
        Step(airborne: .01f);
        Require(Climbing() && Almost(Physics.WallOrigin.y, start + .12f) && Almost(capsule.AppliedStep.y, rise) &&
            Almost(body.position.y, start + rise) && Almost(Runner.SprintAmountVar.Value, .496f),
            "a wall beyond the local radius is reachable from the world bounds center at 1.2 units per second");
        for (int step = 1; step < 10; step++)
            Runner.PhysicsTick();
        Require(Climbing() && Almost(body.position.y, start + 10 * rise) && Almost(Runner.SprintAmountVar.Value, .46f),
            "holding into a wall maintains a fixed rise and drains one sprint budget");
        input.Move = default;
        Runner.PhysicsTick();
        Require(!Climbing() && Almost(capsule.AppliedStep.y, rise - Runner.Movement.Gravity * Time.fixedDeltaTime) &&
            Runner.SprintAmountVar.Value > .46f, "releasing the movement direction restores gravity and regeneration");
        input.Move = new Vector3(1);
        Runner.IsSprinting = true;
        Runner.Movement.SprintDuration = 4f;
        Step();
        Require(Climbing() && Almost(Runner.SprintAmountVar.Value, .495f),
            "climbing and sprinting use the configured sprint duration only once");
        Runner.IsSprinting = false;
        Runner.Movement.SprintDuration = 5f;
        Runner.TapJump();
        Step();
        Require(!Climbing() && Almost(capsule.AppliedStep.x, -.08f) && Almost(capsule.AppliedStep.y, .08f) &&
            Almost(Runner.SprintAmountVar.Value, .25f), "a new press kicks away instead of charging climb and kick together");

        input.Move = default;
        Runner.IsGroundedOrClimbing = true;
        Runner.Velocity = default;
        Runner.PhysicsTick();
        input.Move = new Vector3(1);
        Step(stamina: .001f);
        Require(Runner.SprintAmountVar.Value == 0, "a partial climbing step cannot overspend stamina");
        Step();
        Require(!Climbing() && capsule.AppliedStep.y < 0, "regenerated stamina cannot resume climbing in mid-air after exhaustion");
        input.Move = default;
        Runner.IsGroundedOrClimbing = true;
        Runner.Velocity = default;
        Runner.PhysicsTick();
        input.Move = new Vector3(1);
        Step();
        Require(Climbing(), "landing allows a new climb after exhaustion");
        void Land()
        {
            input.Move = default;
            body.position = default;
            Runner.IsGroundedOrClimbing = true;
            Runner.Velocity = default;
            Runner.PhysicsTick();
        }

        Land();
        int hard = Runner.HardLandings;
        Step();
        body.position.y = 5;
        input.Move = new Vector3(1);
        Step();
        Land();
        Require(Runner.HardLandings == hard + 1, "fall damage uses the last height actually reached while climbing");
        body.position.y = 8;
        Step();
        body.position.y = 2;
        capsule.Ceiling = true;
        input.Move = new Vector3(1);
        Step();
        Require(capsule.AppliedStep.y > 0 && !Climbing() && body.position.y == 2 && Runner.SprintAmountVar.Value >= .5f,
            "an attempted climb without upward movement does not spend stamina");
        capsule.Ceiling = false;
        Land();
        Require(Runner.HardLandings == hard + 2, "an obstructed climb does not erase the previous fall height");
        input.Move = new Vector3(1);
        jump.Held = false;
        Physics.Wall = false;
        capsule.SimulateMovement = false;
    }

    private static void CheckLocalSpirit()
    {
        StartAs(56.5f, Job.Medium);
        UiProbe.AllowSceneEffect = true;
        Runner.caged = true;
        Runner.TauntServerRpc();
        var spirit = Game.Ghosts.Single();
        Require(Game.GetControlledPlayerController() == spirit && !Runner.IsControlled, "the local medium can project from the cage");
        Require(AudioProbe.Matches(false), "a spirit retains native ghost music and footstep behavior");
        InputController.instance.taunt = true;
        Tick(56.6f);
        Require(spirit.IsControlled && Game.Ghosts.Count == 1, "same F press cannot recall");
        spirit.CharacterController.transform.position += new Vector3(2);
        InputController.instance.taunt = true;
        Tick(56.85f);
        Require(Game.Ghosts.Count == 1, "distant spirit cannot return");
        spirit.CharacterController.transform.position = Runner.CharacterController.transform.position;
        InputController.instance.taunt = true;
        Tick(56.95f);
        Draw();
        Require(Runner.IsControlled && Game.Ghosts.Count == 0 && UiProbe.Energy == 13f && Almost(UiProbe.Wait, 10),
            "local F returns to the same body and pays the 3 second minimum");
        Runner.caged = false;
    }

    private static void CheckSpiritRecharge()
    {
        StartAs(196, Job.Medium);
        Runner.TauntServerRpc();
        InputController.instance.taunt = true;
        Tick(196.5f);
        Require(Last(Runner).Energy == 13 && Last(Runner).Wait == 10, "early return reserves thirteen seconds and rests for ten");
        Tick(206.5f);
        Require(Last(Runner).Energy == 13 && Last(Runner).Wait == 0, "the reserve is unchanged at the end of the rest");
        Tick(209.5f);
        Require(Last(Runner).Energy == 14, "three seconds of recharge recover one second of spirit time");
    }

    private static void CheckSceneEffects()
    {
        EnterLobby(57);
        StartRound(58, new[] { Job.Trickster, Job.Shaman, Job.Glider, Job.Medium }, ChefStyle.Listen);
        Require(Last(1).Job == Job.Shaman && Last(2).Job == Job.Glider && Last(3).Job == Job.Medium,
            "new roles reach their own actors");
        UiProbe.AllowSceneEffect = false;
        Fighter.EnteredObject = new Component();
        Fighter.TauntServerRpc();
        Scout.TauntServerRpc();
        Other.TauntServerRpc();
        Tick(58.5f);
        Require(UiProbe.Thunder == 0 && Last(1).Wait == 0 && Game.Ghosts.Count == 0,
            "a shaman inside a container and a failed projection spend no cooldown");
        Fighter.EnteredObject = null;
        Fighter.caged = true;
        UiProbe.AllowSceneEffect = true;
        Scout.Grab(Chef);
        Require(Scout.IsHeldByChef, "the chef is holding a rat before thunder");
        Fighter.TauntServerRpc();
        Require(Last(1).Wait == 0 && UiProbe.Thunder == 0 && Scout.IsHeldByChef && Chef.HeldRat == Scout,
            "a caged shaman cannot drop a captive or spend thunder");
        Fighter.caged = false;
        Tick(58.5625f);
        Fighter.TauntServerRpc();
        Scout.TauntServerRpc();
        Other.TauntServerRpc();
        Require(Last(1).Wait == 90 && UiProbe.Thunder == 1 && !Scout.IsHeldByChef && Chef.HeldRat == null,
            "after release the shaman can free the captive with thunder");
        int alerts = Game.alerts.Count;
        Game.ShowAlertClientRpc(new Vector3(12));
        Game.ShowAlertWithIdClientRpc(new Vector3(13), new Unity.Collections.FixedString64Bytes("bell"));
        Require(Game.alerts.Count == alerts + 2, "thunder leaves ordinary task alerts intact");
        Require(Game.Ghosts.Count == 1 && Last(3).Actor == Game.Ghosts[0].NetworkObjectId,
            "medium frame follows spirit");
        Request(3, 0);
        Require(Game.Ghosts.Count == 1, "initial trigger cannot immediately recall a spirit");
        Tick(58.875f);
        Request(2, 0);
        Require(Game.Ghosts.Count == 1, "another player cannot return the spirit");
        Request(3, 0);
        Require(Game.Ghosts.Count == 0 && Last(3).Actor == Other.NetworkObjectId, "owner returns to own body");
        Tick(59);
        Fighter.TauntServerRpc();
        Scout.TauntServerRpc();
        Require(UiProbe.Thunder == 1, "a repeated taunt does not trigger thunder again");
    }

    private static void CheckStealth()
    {
        int before = Bus.Sent.Count;
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(160);
        Tick(160.45f);
        Require(Last(Chef).HiddenUntil == 0 && Bus.Sent.Skip(before).All(message => message.Bytes.Length == FrameBytes),
            "charging at the cage does not publish stealth");
        Tick(160.7f);
        var hidden = CheckWindow(before, EffectKind.Breath, Chef.NetworkObjectId, Time.time + 5d);
        var listener = Snapshot(Other);
        Require(Last(Chef).HiddenActor == Chef.NetworkObjectId && UiProbe.Hidden(Chef.NetworkObjectId, Time.time) &&
            Last(1).HiddenActor == 0 && Last(1).HiddenUntil == 0, "the chef can hide at the cage without leaking a HUD marker");
        before = Bus.Sent.Count;
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        Tick(162);
        var audible = CheckWindow(before, EffectKind.Breath, Chef.NetworkObjectId, 0);
        Require(Last(Chef).BreathWait == 20 && !UiProbe.Hidden(Chef.NetworkObjectId, Time.time),
            "standing restores the chef's sound and starts a twenty-second cooldown");
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(163);
        Tick(183);
        Require(Last(Chef).HiddenUntil == 0, "holding prone through cooldown cannot restart stealth");
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        Tick(184);
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(185);
        Tick(185.7f);
        Require(Last(Chef).HiddenActor == Chef.NetworkObjectId, "a fresh press starts another breath");
        Chef.NetworkObjectId++;
        Tick(186);
        Require(Last(Chef).HiddenUntil == 0 && Last(Chef).BreathWait == 20 && !UiProbe.Hidden(Chef.NetworkObjectId - 1, Time.time),
            "replacement clears the old sound filter and keeps the owner's cooldown");
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        var actor = Decode<Cast>(hidden).Actor;
        Chef.NetworkObjectId = actor;
        Time.time = 162;
        AsGuest(Other, messages =>
        {
            messages.Inject(1, hidden);
            Require(!UiProbe.Hidden(actor, Time.time), "a peer cannot turn on a remote effect");
            messages.Inject(0, hidden);
            Require(UiProbe.Hidden(actor, Time.time) && AudioProbe.Matches(false, 50),
                "breath suppresses proximity distance while retaining steps, shakes and line of sight");
            messages.Inject(0, audible);
            Require(!UiProbe.Hidden(actor, Time.time) && AudioProbe.Matches(false),
                "the server can clear an effect before its deadline");
        }, listener);
    }

    private static void CheckEscapeSprint()
    {
        SeatPlayers(4, 4);
        StartAs(190, Job.Fighter);
        Runner.Grab(Chef);
        EscapeOnce(Runner, 191.125f);
        Runner.IsSprinting = true;
        Runner.SprintAmountVar.Value = .5f;
        Runner.PhysicsTick();
        Require(!Runner.IsHeldByChef && Runner.SprintAmountVar.Value == .5f && Runner.Velocity.x == 0,
            "a successful local escape grants the same free sprint without acceleration");
        Tick(195.125f);
        Runner.PhysicsTick();
        Require(Almost(Runner.SprintAmountVar.Value, .496f) && Last(Runner).Wait == 41,
            "the escape burst ends after four seconds and leaves forty-one seconds of cooldown");
    }

    private static void CheckPersonalTimers()
    {
        SeatPlayers(8, 4);
        EnterLobby(230);
        StartRound(231);
        Request(4, 0);
        Require(Last(Chef).Wait == 26 && Last(Chef).Cooldown == 26, "eight rats shorten the chef cooldown to twenty-six seconds");
        SeatPlayers(11, 0);
        foreach (var rat in Game.RatControllers)
            rat.CharacterController.transform.position = new Vector3(6);
        EnterLobby(299);
        JobSwitch(Job.Puppeteer).Value = JobSwitch(Job.Strongman).Value = true;
        ((ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")]).Value = 9;
        StartRound(299.75f);
        var roles = Game.RatControllers.ToLookup(rat => Last(rat).Job);
        Require(roles[Job.None].Count() == 2 && RatJobs.All(job => roles[job].Count() == 1),
            "eleven rats get nine distinct skills and two ordinary seats");
        var fighter = roles[Job.Fighter].Single();
        var trickster = roles[Job.Trickster].Single();
        var scout = roles[Job.Scout].Single();
        var magician = roles[Job.Magician].Single();
        var shaman = roles[Job.Shaman].Single();
        var glider = roles[Job.Glider].Single();
        var ordinary = roles[Job.None].First();
        fighter.Grab(Chef);
        EscapeOnce(fighter, 301);
        Require(!fighter.IsHeldByChef && Last(fighter).Wait == 45 && Last(fighter).BoostUntil == 305 && Last(Chef).EscapeLock == 10,
            "escaping grants a four-second burst and starts the fighter's shared cooldown");
        CheckRemoteDecoy(trickster, ordinary);
        Require(Last(trickster).Wait == 30 && Last(trickster).BoostUntil == 303 && Last(ordinary).BoostUntil == 0,
            "only the trickster receives two seconds of acceleration");
        scout.TauntServerRpc();
        Require(Last(scout).BoostUntil == 305 && Last(scout).Energy == 4, "the scout has a full scan reserve");
        int thunder = UiProbe.Thunder;
        glider.TauntServerRpc();
        Require(UiProbe.Thunder == thunder, "a glider cannot summon thunder");
        Chef.CharacterController.transform.position = new Vector3(100);
        var food = Chef.HoldCheese(720);
        shaman.TauntServerRpc();
        Require(Last(shaman).Wait == 90 && Last(glider).Wait == 0 && UiProbe.Thunder == thunder + 1 &&
            !food.HeldBy && !Chef.HeldObject, "thunder drops a distant chef's held item immediately");
        var recovered = Chef.HoldCheese(721);
        // All rats start at x=6. Coincident positions cannot be exchanged.
        int beforeSwap = Bus.Sent.Count;
        magician.TauntServerRpc();
        var rejection = Effects(beforeSwap, EffectKind.NoSwap).Single();
        Require(rejection.Id == magician.OwnerClientId && magician.HungerAmountVar.Value == 1,
            "no valid destination only notifies the caster and costs no hunger");
        Tick(302);
        Require(Last(magician).Wait == 0, "rejected swap keeps the skill ready");
        Require(recovered.HeldBy == Chef, "no lingering thunder can drop a newly acquired item");
        recovered.Drop(Chef);
        var candidates = Game.RatControllers.Where(rat => rat != magician).Take(2).ToArray();
        var first = candidates[0];
        var second = candidates[1];
        first.CharacterController.transform.position = new Vector3(8);
        second.CharacterController.transform.position = new Vector3(10);
        beforeSwap = Bus.Sent.Count;
        magician.TauntServerRpc();
        Require(magician.CharacterController.transform.position.x == 8 && first.CharacterController.transform.position.x == 6 &&
            second.CharacterController.transform.position.x == 10, "the first swap exchanges positions with the first eligible rat");
        Require(Last(magician).Wait == 20 && Last(magician).BoostUntil == 0 && Almost(magician.HungerAmountVar.Value, .85f),
            "the magician pays fifteen percent and starts a twenty-second cooldown without a sprint boost");
        var notice = Effects(beforeSwap, EffectKind.Swapped).Single();
        var receipt = Effects(beforeSwap, EffectKind.Swapping).Single();
        Require(notice.Id == first.OwnerClientId && notice.Cast.Actor == magician.NetworkObjectId &&
            receipt.Id == magician.OwnerClientId && receipt.Cast.Actor == first.NetworkObjectId,
            "each participant receives only the other rat's identity");

        Tick(303);
        fighter.TauntServerRpc();
        Require(Last(fighter).Wait == 43 && Last(fighter).BoostUntil == 305 && Last(Chef).GripLock == 0 &&
            Last(Chef).EscapeLock == 8, "an active press cannot extend the burst earned by escaping");
        Tick(305);
        Require(Last(scout).Energy == 0 && Last(scout).BoostUntil <= Time.time && Last(scout).Wait > 0,
            "the scan ends when the reserve runs out");
        fighter.Grab(Chef);
        Tick(306);
        fighter.TauntServerRpc();
        Require(fighter.IsHeldByChef && Last(fighter).Wait == 40 && Last(fighter).Cooldown == 45 && Last(fighter).Struggle == 0,
            "the held fighter cannot begin another escape during cooldown");
        fighter.pickup.DropRatServerRpc(new(fighter), new(Chef));
        Tick(307);
        Require(Last(fighter).Wait == 39 && Last(fighter).Cooldown == 45, "release keeps the same cooldown");
        Tick(311);
        Require(Last(Chef).EscapeLock == 0, "chef immunity ends after ten seconds");
        magician.TauntServerRpc();
        Require(Last(magician).Wait == 11 && Almost(magician.HungerAmountVar.Value, .85f) &&
            magician.CharacterController.transform.position.x == 8, "cooldown blocks a second charge and teleport");
        Tick(322);
        magician.TauntServerRpc();
        Require(magician.CharacterController.transform.position.x == 10 && second.CharacterController.transform.position.x == 8 &&
            first.CharacterController.transform.position.x == 6 && Almost(magician.HungerAmountVar.Value, .7f) &&
            Last(magician).Wait == 20, "after twenty seconds the next swap skips the previous teammate");

        // The previous teammate is now the only one at a different position.
        foreach (var rat in Game.RatControllers.Where(rat => rat != second))
            rat.CharacterController.transform.position = new Vector3(10);
        Tick(342);
        magician.HungerAmountVar.Value = .14f;
        magician.TauntServerRpc();
        Require(Last(magician).Wait == 0 && magician.HungerAmountVar.Value == .14f && second.CharacterController.transform.position.x == 8,
            "insufficient hunger cannot pay for a swap");
        Tick(342.25f);
        magician.HungerAmountVar.Value = .15f;
        magician.caged = second.caged = true;
        beforeSwap = Bus.Sent.Count;
        magician.TauntServerRpc();
        Require(Effects(beforeSwap, EffectKind.NoSwap).Length == 1 && magician.HungerAmountVar.Value == .15f,
            "a swap between two caged rats remains invalid and costs nothing");
        second.caged = false;
        Tick(342.5f);
        magician.HeldObject = new PickUpInteractable();
        Physics.Wall = true;
        magician.TauntServerRpc();
        Physics.Wall = false;
        magician.HeldObject = null;
        Tick(343);
        Require(Last(magician).Wait == 0 && magician.HungerAmountVar.Value == .15f,
            "an obstructed item destination leaves both hunger and cooldown untouched");
        magician.TauntServerRpc();
        Require(magician.CharacterController.transform.position.x == 8 && second.CharacterController.transform.position.x == 10 &&
            magician.HungerAmountVar.Value == 0 && Last(magician).Wait == 20,
            "a caged magician can trade with the only outside teammate at exact cost");
        magician.caged = false;
        Tick(345.875f);
        fighter.TauntServerRpc();
        Require(Last(fighter).Wait == .125f && Last(fighter).BoostUntil <= Time.time,
            "manual stamina is still blocked just before forty-five seconds");
        Tick(346);
        fighter.TauntServerRpc();
        Require(Last(fighter).Wait == 45 && Last(fighter).BoostUntil == 350 && Last(Chef).EscapeLock == 0,
            "manual stamina becomes available at forty-five seconds without granting chef immunity");
        Tick(363);
        second.CharacterController.transform.position = new Vector3(12);
        magician.CharacterController.transform.position = new Vector3(10);
        second.Grab(Chef);
        magician.HungerAmountVar.Value = 1;
        magician.TauntServerRpc();
        Require(Chef.HeldRat == magician && magician.IsHeldByChef && !second.IsHeldByChef &&
            second.CharacterController.transform.position.x == 10 && !magician.pickup.CanDropVar.Value && magician.pickup.timer == 0,
            "swapping into a grip transfers the passenger and restarts the drop timer");
        magician.pickup.DropRatServerRpc(new(magician), new(Chef));
        Tick(389);
        fighter.Grab(Chef);
        Tick(390);
        fighter.TauntServerRpc();
        Require(fighter.IsHeldByChef && Last(fighter).Wait == 1 && Last(fighter).Struggle == 0,
            "a manual burst blocks the next escape for the full cooldown");
        Tick(390.9f);
        shaman.TauntServerRpc();
        Require(UiProbe.Thunder == thunder + 1, "thunder cannot repeat before its cooldown");
        Tick(391);
        shaman.TauntServerRpc();
        Require(UiProbe.Thunder == thunder + 2 && Last(shaman).Wait == 90, "thunder is ready again after ninety seconds");
        Require(!fighter.IsHeldByChef && Last(fighter).Wait == 0 && Last(fighter).BoostUntil <= Time.time,
            "thunder releases a fighter without granting an escape burst");
        fighter.Grab(Chef);
        EscapeOnce(fighter, 392.125f);
        Require(!fighter.IsHeldByChef && Last(fighter).Wait == 45 && Last(fighter).BoostUntil == 396.125 && Last(Chef).EscapeLock == 10,
            "one press escapes once manual stamina recovers, granting another burst");
        Tick(393);
        fighter.Grab(Chef);
        Require(!fighter.IsHeldByChef, "the chef cannot grab during the 1.25 seconds after escape");
        Tick(393.375f);
        fighter.Grab(Chef);
        Tick(395);
        Require(fighter.IsHeldByChef && Last(fighter).Wait == 42.125f && Last(fighter).EscapeLock == 7.125f,
            "a new hold shows the remaining escape cooldown and chef immunity");
        fighter.pickup.DropRatServerRpc(new(fighter), new(Chef));
        CheckGuestDecoy(trickster, ordinary);
    }

    private static void CheckFullDeck()
    {
        SeatPlayers(7, 0);
        EnterLobby(210);
        StartRound(210.25f);
        var defaults = Game.RatControllers.Select(r => Last(r).Job).ToArray();
        Require(defaults.Count(job => job == Job.None) == 4 &&
            defaults.Any(job => job is Job.Trickster or Job.Fighter or Job.Puppeteer or Job.Strongman) &&
            defaults.Any(job => job is Job.Scout or Job.Glider) &&
            defaults.Any(job => job is Job.Magician or Job.Medium or Job.Shaman),
            "seven rats default to one skill per group and four ordinary teammates");
        EnterLobby(210.5f);
        Require(_advanced.Config.Items.Keys.Count(key => key.Section == "Rats") == 10 &&
            JobSwitch(Job.Wildcard).Value && RatJobs.All(job => JobSwitch(job).Value), "all ten jobs default on");
        Require(new[] { Job.Trickster, Job.Fighter, Job.Puppeteer, Job.Strongman }.All(job => JobDraw.Duty(job) == "duty.vanguard") &&
            new[] { Job.Scout, Job.Glider, Job.Wildcard }.All(job => JobDraw.Duty(job) == "duty.ranger") &&
            new[] { Job.Magician, Job.Medium, Job.Shaman }.All(job => JobDraw.Duty(job) == "duty.support"),
            "the roster has four vanguards, three rangers and three supports");
        JobSwitch(Job.Wildcard).Value = JobSwitch(Job.Puppeteer).Value = JobSwitch(Job.Strongman).Value = false;
        ((ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")]).Value = 7;
        StartRound(211);
        var roles = Game.RatControllers.Select(r => Last(r).Job).ToArray();
        Require(roles.Length == 7 && RatJobs.Where(job => JobSwitch(job).Value).All(roles.Contains),
            "seven slots still deal every original skill when the later jobs are disabled");
        var chef = Last(Chef);
        Require(chef.Job == Job.Chef && chef.Wait == 0 && chef.BreathWait == 0 && chef.Cooldown == 30,
            "seven rats retain the thirty-second cooldown and a fresh chef");

        AssignDrill(roles, ChefStyle.Listen);
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(212);
        Tick(212.7f);
        Require(Last(Chef).HiddenActor == Chef.NetworkObjectId, "a new round permits immediate stealth at the cage");
        InputController.instance.sprint = true;
        Tick(212.75f);
        chef = Last(Chef);
        Require(chef.HiddenUntil == 0 && chef.Cue == Cue.Windup && chef.BreathWait == 20 && chef.Wait == 30,
            "using a main skill beside the cage breaks breath and starts the two separate timers");
        Chef.MovementStateVar.Value = ChefMovementState.Default;

        var medium = Game.RatControllers.Single(r => Last(r.OwnerClientId).Job == Job.Medium);
        medium.caged = false;
        medium.TauntServerRpc();
        Tick(228.7f);
        Require(Game.Ghosts.Count == 1 && medium.RatStateVar.Value != RatController.RatState.Dead,
            "the medium remains alive until the sixteen-second deadline");
        Tick(228.75f);
        Require(Game.Ghosts.Count == 1 && medium.RatStateVar.Value == RatController.RatState.Dead &&
            Last(medium).Energy == 0 && Last(medium).Job == Job.Ghost && Last(medium).Actor == Game.Ghosts[0].NetworkObjectId,
            "expired projection leaves control with the same ghost");
    }

    private static void CheckFillRoles()
    {
        // Four extra seats guarantee a second scout and trickster regardless of the repeat draw.
        SeatPlayers(13, 4);
        EnterLobby(473.1f);
        OpenPage("老鼠职业");
        Require(!UiProbe.Toggles["全员职业"] && UiProbe.Steps["技能鼠上限"] == 0, "fill is opt-in");
        Draw("全员职业");
        Draw();
        Require(UiProbe.Toggles["全员职业"] && !UiProbe.Steps.ContainsKey("技能鼠上限"), "fill hides the numeric cap");
        BackToRules();
        StartRound(473.25f);
        var roles = Game.RatControllers.ToLookup(rat => Last(rat).Job);
        Job[] repeatable = { Job.Scout, Job.Glider, Job.Trickster };
        Require(!roles.Contains(Job.None) && RatJobs.All(job => repeatable.Contains(job) ?
            roles[job].Count() is 2 or 3 : roles[job].Count() == 1), "only the three mobile jobs repeat when filling thirteen seats");
        var first = roles[Job.Scout].First();
        var second = roles[Job.Scout].Last();
        first.TauntServerRpc();
        second.TauntServerRpc();
        Require(Last(first).BoostUntil == 477.25 && Last(second).BoostUntil == 477.25, "two scouts can scan together");
        var trickster = roles[Job.Trickster].First();
        if (trickster.IsOwner)
            trickster.TauntServerRpc();
        else
            Bus.Inject(trickster.OwnerClientId, AimedRequest(45));
        Require(Last(trickster).Wait == 30 && Last(roles[Job.Trickster].Last()).Wait == 0,
            "one decoy leaves a second trickster ready");
        Tick(473.5f);
        first.TauntServerRpc();
        Require(Last(first).BoostUntil <= Time.time && Last(first).Energy == 2.5f &&
            Last(second).BoostUntil == 477.25, "ending one scan leaves the other deadline intact");

        EnterLobby(473.6f);
        OpenPage("老鼠职业");
        Draw("全员职业");
        Require(UiProbe.Steps["技能鼠上限"] == 0, "leaving fill restores the previous cap");
        Draw("全员职业");
        Draw("欺诈师");
        Draw("侦察员");
        Draw("飞鼠");
        BackToRules();
        StartRound(473.8f);
        var jobs = Game.RatControllers.Select(rat => Last(rat).Job).ToArray();
        Require(jobs.Count(job => job == Job.None) == 7 && RatJobs.Except(repeatable).All(job => jobs.Count(x => x == job) == 1),
            "fill cannot duplicate a unique job or re-enable a disabled one");
        Require(Last(second).BoostUntil == 0, "a new round clears unfinished scans");
        SeatPlayers(11, 4);
    }

    private static void CheckFilteredRoles()
    {
        EnterLobby(472);
        OpenPage("老鼠职业");
        string[] names = { "格斗家", "欺诈师", "飞鼠", "侦察员", "萨满", "通灵师", "魔术师", "傀儡师", "百变鼠", "大力士" };
        Require(!UiProbe.Toggles["百变鼠"] && names.Where(name => name != "百变鼠").All(name => UiProbe.Toggles[name]),
            "disabling wildcard leaves all nine fixed jobs available");
        Require(UiProbe.Steps["技能鼠上限"] == 9 && Draw("技能鼠上限+") && !Draw("技能鼠上限+") &&
            UiProbe.Steps["技能鼠上限"] == 10, "the skill limit stops at ten");
        for (int i = 0; i < 10; i++)
            Draw("技能鼠上限-");
        Require(!Draw("技能鼠上限-") && UiProbe.Steps["技能鼠上限"] == 0, "the skill limit stops at zero");
        BackToRules();
        StartRound(473);
        var rats = Game.RatControllers;
        Require(rats.All(rat => Last(rat).Job == Job.None) && Last(4).Style != ChefStyle.None,
            "zero skill slots leave all rats ordinary without disabling chefs");
        CheckFillRoles();
        EnterLobby(474);
        OpenPage("老鼠职业");
        Draw("恢复本页默认");
        Draw();
        Require(!UiProbe.Toggles["全员职业"] && UiProbe.Steps["技能鼠上限"] == 3 && names.All(name => UiProbe.Toggles[name]),
            "reset restores all jobs and three skill slots");
        foreach (string name in names.Where(name => name != "萨满"))
            Draw(name);
        BackToRules();
        OpenPage("厨师流派");
        foreach (string name in UiProbe.Toggles.Where(option => option.Value).Select(option => option.Key).ToArray())
            Draw(name);
        BackToRules();
        OpenPage("地图与任务");
        Draw("随机任务点");
        Draw("随机复活法阵");
        Draw("扩展任务池");
        BackToRules();
        StartRound(475);
        Draw();
        Require(rats.Count(rat => Last(rat).Job == Job.Shaman) == 1 &&
            rats.Count(rat => Last(rat).Job == Job.None) == rats.Count - 1,
            "the only enabled specialist is unique and all other rats stay ordinary");
        Require(Last(4).Job == Job.Chef && Last(4).Style == ChefStyle.None,
            "the chef keeps their team without drawing a disabled style");
        Require(Last(1).Layout == 0 && Last(4).Layout == 0 && Last(1).TaskProgress == 0,
            "the disabled pool and both map shuffles remain off");
        var ordinary = rats.First(rat => rat.OwnerClientId != 0 && Last(rat).Job == Job.None);
        int before = Bus.Sent.Count;
        ordinary.TauntServerRpc();
        Request(4, 0);
        Request(4, 64);
        Chef.CharacterController.transform.position = Game.RatCage.transform.position;
        var door = Game.RatCage.CageDoorInteractable;
        door.StartInteract(Chef);
        int moves = UiProbe.Moves;
        door.Advance(.8f);
        Require(Bus.Sent.Count == before && Last(4).Wait == 0 && Last(4).MoveWait < 0 &&
            !door.CanBeInteractedBy(Chef) && UiProbe.Moves == moves && !door.IsOpenVar.Value,
            "ordinary players and disabled native cage movement trigger no action");

        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        UiProbe.KitchenRunning = true;
        Tick(475.1f);
        UiProbe.StorageRunning = true;
        Tick(475.5f);
        Require(Last(4).TaskProgress == 0 && Last(ordinary).TaskProgress == 0,
            "operating both ovens cannot create progress for an unselected goal");
        UiProbe.KitchenRunning = UiProbe.StorageRunning = false;
        Tick(475.9f);
        Require(Last(4).BreathWait < 0 && Last(ordinary).HiddenUntil == 0, "lying prone cannot activate disabled stealth");
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        CheckClientFrames(ordinary);

        EnterLobby(476);
        OpenPage("老鼠职业");
        Draw("恢复本页默认");
        BackToRules();
        OpenPage("厨师流派");
        Require(UiProbe.Toggles.Values.All(on => !on), "restoring rat jobs does not change chef options");
        Draw("隐行者");
        BackToRules();
        StartRound(477);
        Draw();
        Require(rats.Count(rat => RatJobs.Contains(Last(rat).Job)) == 3 &&
            rats.Count(rat => Last(rat).Job == Job.None) == 8, "resetting jobs restores three skilled rats out of eleven");
        Require(Last(4).Style == ChefStyle.Cloak && Last(4).MoveWait < 0 &&
            Last(4).BreathWait < 0, "the sole style is assigned without restoring utilities");
        Require(Last(4).Layout == 0 && Last(4).TaskProgress == 0,
            "disabled map options persist on a new round");
        EnterLobby(478);
        OpenPage("老鼠职业");
        for (int i = 3; i < 10; i++)
            Draw("技能鼠上限+");
        BackToRules();
        OpenPage("厨师流派");
        Require(UiProbe.Steps.Count == 2 && Draw("报警前等待（秒）+") && Draw("投掷击晕（秒）-") &&
            UiProbe.Steps["报警前等待（秒）"] == 7 && UiProbe.Steps["投掷击晕（秒）"] == 34,
            "both host timers remain editable on the chef styles page with the styles disabled");
        Draw("恢复本页默认");
        Draw();
        Require(UiProbe.Toggles["回声者"] && UiProbe.Toggles["守望者"] && UiProbe.Toggles["隐行者"] &&
            UiProbe.Toggles["牧羊人"] && UiProbe.Toggles["投掷手"] && UiProbe.Toggles["追猎者"] &&
            UiProbe.Steps["报警前等待（秒）"] == 6 && UiProbe.Steps["投掷击晕（秒）"] == 35,
            "reset restores all six chef styles and their two timers");
        BackToRules();
        StartRound(479);
        Require(Last(4).BreathWait == 0 && Last(4).MoveWait < 0,
            "resetting the chef page restores the original utilities");
    }

    private static void CheckClientFrames(RatController ordinary)
    {
        byte[] chef = Snapshot(Chef);
        AsGuest(Chef, messages =>
        {
            Require(UiProbe.Hud == $"match/Chef/None/{Chef.NetworkObjectId}" && UiProbe.Style == (int)ChefStyle.None &&
                UiProbe.TaskProgress == 0, "a guest chef without a style receives no unselected task progress");
        }, chef, messages =>
        {
            void Reject(int offset, byte[] value, string reason)
            {
                byte[] invalid = (byte[])chef.Clone();
                value.CopyTo(invalid, sizeof(uint) + offset);
                messages.Inject(0, invalid);
                Draw();
                Require(UiProbe.Hud == null, reason);
            }

            messages.Inject(1, chef);
            Draw();
            Require(UiProbe.Hud == null, "another client cannot send a match frame");
            messages.Inject(0, chef, "ratlab.advanced.v15");
            messages.Inject(0, chef, TestProtocol.PreviousChannel);
            Draw();
            Require(UiProbe.Hud == null, "obsolete channels cannot start a session even with a valid current payload");
            foreach (int length in new[] { 152, 172, 173, 175, 176, 179, 180, 181, 184, 185, 186, 188, 201, 208, 209, 210, 211,
                217, 218, 219, 235, 237 })
            {
                var legacy = new byte[length];
                Array.Copy(chef, legacy, Math.Min(length, chef.Length));
                messages.Inject(0, legacy);
                Draw();
                Require(UiProbe.Hud == null, $"a {length}-byte frame cannot update the chef HUD");
            }
            foreach (int invalid in new[] { 5, 10, 26 << 8, 255 << 8, 4 << 16, 7 << 16, 91 << 16, 255 << 16, 1 << 24, -1 })
                Reject(133, BitConverter.GetBytes(invalid), "unknown or reserved task progress bytes are rejected");
            Reject(100, BitConverter.GetBytes(3079), "altar seven is invalid even within the last arrangement");
            Reject(100, BitConverter.GetBytes(3080), "a 385th arrangement cannot enter the guest view");
            Reject(20, BitConverter.GetBytes((int)Job.Wildcard), "the draw-only wildcard cannot appear as a current skill");
            Reject(20, BitConverter.GetBytes((int)Job.Mole), "a mole cannot be assigned without a matching owner");
            Reject(40, BitConverter.GetBytes((int)Cue.Devour + 1), "unknown ability cues cannot open a guest session");
            foreach (byte cost in new byte[] { 0, 21 })
                Reject(173, new[] { cost }, "the tug cost must be between one and twenty energy");
            Reject(96, BitConverter.GetBytes((int)ChefStyle.None + 1), "unknown chef styles cannot open a guest session");
            Reject(132, new byte[] { 4 }, "an unknown cloak phase cannot open the guest session");
            foreach (int offset in new[] { 176, 177 })
                Reject(offset, new byte[] { 101 }, "the server cannot send a movement bonus above 100 percent");
            foreach (byte cost in new byte[] { 0, 31 })
                Reject(178, new[] { cost }, "the puppet cost must be between one and thirty percentage points");
            foreach (byte drain in new byte[] { 0, 51 })
                Reject(179, new[] { drain }, "the puppet drain must be between one and fifty tenths");
            foreach (byte cooldown in new byte[] { 0, 4, 121 })
                Reject(180, new[] { cooldown }, "the puppet cooldown must be between five and 120 seconds");
            foreach (var (offset, value) in new[] { (181, 0), (181, 61), (182, 9), (182, 101), (183, 1), (183, 21),
                (184, 4), (184, 61), (185, 21) })
                Reject(offset, new[] { (byte)value }, $"out-of-range rush or hunt setting {value} at {offset}");
            Reject(186, new byte[] { 36 }, "an invalid carry tier cannot start the guest session");
            var body = BitConverter.GetBytes(Runner.NetworkObjectId);
            Reject(187, body.Concat(body).ToArray(), "a puppet cannot wear itself");
            Reject(227, new byte[] { 32 }, "a room with one chef cannot hold more than 31 caged rats");
            foreach (float distance in new[] { -2, -.1f, 12.1f, float.NaN, float.PositiveInfinity })
                Reject(228, BitConverter.GetBytes(distance), "trap distance must be the disabled sentinel or between zero and twelve");
            foreach (double time in new[] { -1d, double.NaN, double.PositiveInfinity })
            {
                Reject(60, BitConverter.GetBytes(time), "invalid listen deadlines cannot start a guest session");
                Reject(137, BitConverter.GetBytes(time), "invalid rotation deadlines cannot start the guest session");
                Reject(124, BitConverter.GetBytes(time), "invalid cloak deadlines cannot start the guest session");
                Reject(203, BitConverter.GetBytes(time), "invalid goal deadlines cannot start the guest session");
                Reject(219, BitConverter.GetBytes(time), "invalid hunt deadlines cannot start the guest session");
            }
        });
        AsGuest(ordinary, messages =>
        {
            Require(UiProbe.Hud == $"match/None/None/{ordinary.NetworkObjectId}" && UiProbe.TaskProgress == 0,
                "ordinary rats also receive the disabled task state");
        });
    }

    private static void CheckScarecrowReturn()
    {
        SeatPlayers(4, 0);
        EnterLobby(530);
        StartRound(531, OpeningDrill, ChefStyle.Scarecrow);
        var input = InputController.instance;
        var body = Chef.CharacterController.transform;
        body.position = new Vector3(11, 2, 3);
        int doubles = UiProbe.Doubles;
        input.sprint = true;
        Tick(532);
        Require(UiProbe.Doubles == doubles + 1 && Last(Chef).Wait == 30 && Last(Chef).GripLock == 0,
            "placing a scarecrow starts the primary cooldown without blocking grabs");
        body.position = new Vector3(24, 1, -4);
        int before = Bus.Sent.Count;
        input.sprint = true;
        Tick(533);
        Runner.Grab(Chef);
        Require(!Runner.IsHeldByChef && Chef.Teleports == 0 && Last(Chef).Wait == 29 && Last(Chef).EscapeLock == 0,
            "a second Shift starts return during cooldown without granting fighter immunity");
        input.sprint = true;
        Tick(533.25f);
        Tick(533.75f);
        Runner.Grab(Chef);
        Require(!Runner.IsHeldByChef && Chef.Teleports == 0 && body.position.x == 24,
            "the return does not land early and blocks grabs throughout windup");
        // NGO may deliver a grab after the deadline but before the host Update resolves the return.
        Time.time = 533.8125f;
        Runner.Grab(Chef);
        Require(!Runner.IsHeldByChef && Chef.Teleports == 0, "a pending landing blocks a grab at the old position");
        Tick(533.8125f);
        var landed = Last(Chef);
        Require(Chef.Teleports == 1 && body.position.x == 11 && body.position.y == 2 && body.position.z == 3 &&
            UiProbe.Doubles == doubles + 1 && Almost(landed.Wait, 562 - Time.time),
            "the owner returns once to the original point without restarting cooldown");
        Require(Effects(before, EffectKind.RecallStart).Length == 4 && Effects(before, EffectKind.RecallLand).Length == 4,
            "repeated Shift does not send duplicate return casts");
        Require(landed.GripLock == 0 && landed.EscapeLock == 0, "landing adds no grab lock or escape protection");
        Runner.Grab(Chef);
        Require(Runner.IsHeldByChef, "the chef can grab on the landing frame");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));

        SeatPlayers(4, 4);
        EnterLobby(540);
        StartRound(541, OpeningDrill, ChefStyle.Scarecrow);
        body = Chef.CharacterController.transform;
        body.position = new Vector3(14);
        before = Bus.Sent.Count;
        Request(4, 0);
        body.position = new Vector3(32);
        Tick(542);
        Request(4, 0);
        Tick(542.8125f);
        Require(Chef.Teleports == 0 && body.position.x == 32 && Almost(Last(Chef).Wait, 571 - Time.time),
            "the host does not move a remote chef's controller");
        byte[] start = Effects(before, EffectKind.RecallStart).Single(message => message.Id == 4).Bytes;
        byte[] land = Effects(before, EffectKind.RecallLand).Single(message => message.Id == 4).Bytes;
        AsGuest(Fighter, messages =>
        {
            messages.Inject(0, start);
            messages.Inject(0, land);
            Require(Chef.Teleports == 0, "the rat client cannot teleport another player's chef");
        });
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, land);
            Require(Chef.Teleports == 0, "a landing without the matching windup does not move a chef");
            messages.Inject(0, start);
            Chef.NetworkObjectId++;
            messages.Inject(0, land);
            Require(Chef.Teleports == 0, "a replacement chef cannot inherit the old object's pending return");
            Chef.NetworkObjectId--;
            messages.Inject(0, start);
            messages.Inject(1, land);
            Require(Chef.Teleports == 0, "a peer cannot teleport the chef");
            messages.Inject(0, land);
            messages.Inject(0, land);
            Require(Chef.Teleports == 1 && body.position.x == 14, "the remote owner applies the host's landing point once");
        });

        EnterLobby(550);
        StartRound(551, OpeningDrill, ChefStyle.Scarecrow);
        Request(4, 0);
        body.position = new Vector3(40);
        Tick(552);
        before = Bus.Sent.Count;
        Request(4, 0);
        Physics.Wall = true;
        Tick(552.8125f);
        Physics.Wall = false;
        Require(Effects(before, EffectKind.RecallBlocked).Length == 4 && UiProbe.Message == null &&
            Effects(before, EffectKind.RecallLand).Length == 0 && body.position.x == 40 && Last(Chef).Wait == 581 - Time.time,
            "a blocked landing sends no teleport and keeps the original cooldown");
        byte[] blockedStart = Effects(before, EffectKind.RecallStart).Single(message => message.Id == 4).Bytes;
        byte[] blocked = Effects(before, EffectKind.RecallBlocked).Single(message => message.Id == 4).Bytes;
        Tick(557);
        before = Bus.Sent.Count;
        Request(4, 0);
        Require(Bus.Sent.Count == before, "a blocked return cannot be replayed during cooldown");
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, blockedStart);
            messages.Inject(0, blocked);
            Require(UiProbe.Message == "折返已取消" && Chef.Teleports == 1, "only the chef receives the failed return notice");
        });
        CheckReturnSettings();
        CheckInterruptedReturn();
    }

    private static void CheckInterruptedReturn()
    {
        foreach (bool otherBan in new[] { false, true })
        {
            SeatPlayers(4, 0);
            EnterLobby(Time.time + 1);
            Skill(nameof(Tuning.RecallWindupTenths)).Value = 30;
            StartRound(Time.time + 1, OpeningDrill, ChefStyle.Scarecrow);
            Skill(nameof(Tuning.RecallWindupTenths)).Value = 8;
            InputController.instance.sprint = true;
            Tick(Time.time + 1);
            int before = Bus.Sent.Count;
            InputController.instance.sprint = true;
            Tick(Time.time + 1);
            Require(Last(Chef).GripLock == 3, "a three-second return reports its full windup");
            if (otherBan)
                RatLab.API.Capture.BlockGrabs(Chef, 4);
            var food = new PickUpInteractable();
            food.PickupServerRpc(new(Chef), Chef.OwnerClientId);
            Tick(Time.time + .25f);
            Require(Effects(before, EffectKind.RecallBlocked).Length == 4 && Chef.Teleports == 0,
                "picking up an item cancels the pending return before its deadline");
            food.Drop(Chef);
            Tick(Time.time + .5f);
            Runner.Grab(Chef);
            Require(Runner.IsHeldByChef == !otherBan && Last(Chef).GripLock == (otherBan ? 3.25f : 0f),
                "an interrupted return releases only its own grab restriction");
        }
    }

    private static void CheckReturnSettings()
    {
        SeatPlayers(4, 0);
        Chef.NetworkObjectId = 0;
        EnterLobby(560);
        Skill(nameof(Tuning.RecallWindupTenths)).Value = 5;
        StartRound(561, OpeningDrill, ChefStyle.Scarecrow);
        Skill(nameof(Tuning.RecallWindupTenths)).Value = 8;
        var input = InputController.instance;
        var body = Chef.CharacterController.transform;
        body.position = new Vector3(10);
        input.sprint = true;
        Tick(562);
        body.position = new Vector3(18);
        var food = Chef.HoldCheese(810);
        int before = Bus.Sent.Count;
        input.sprint = true;
        Tick(562.5f);
        Require(Effects(before, EffectKind.RecallStart).Length == 0 && Chef.Teleports == 0, "a chef cannot start return with full hands");
        food.Drop(Chef);
        input.sprint = true;
        Tick(563);
        CheckWindow(before, EffectKind.RecallStart, 0, 563.5);
        Tick(563.4375f);
        Runner.Grab(Chef);
        Require(!Runner.IsHeldByChef && Chef.Teleports == 0, "the custom windup still blocks grabbing until landing");
        // Only the server clock crosses the deadline. A local grab timer would remain active here.
        Net.ServerTime.Offset = .0625;
        Tick(563.4375f);
        Require(Chef.Teleports == 1 && body.position.x == 10 && Last(Chef).GripLock == 0 &&
            Last(Chef).Wait == 28.5f, "actor zero returns using the custom windup locked at round start");
        Runner.Grab(Chef);
        Require(Runner.IsHeldByChef, "the custom windup ends without any additional grab lock");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Net.ServerTime.Offset = 0;
        Tick(592);
        before = Bus.Sent.Count;
        input.sprint = true;
        Tick(592.25f);
        CheckCast(before, EffectKind.Scarecrow, Chef);
        Tick(602);
        before = Bus.Sent.Count;
        input.sprint = true;
        Tick(602.125f);
        CheckWindow(before, EffectKind.RecallStart, 0, 602.625);
        Tick(602.625f);
        Require(Chef.Teleports == 2 && Last(Chef).Wait == 622.25f - Time.time,
            "a return begun just before ten seconds finishes even after the decoy expires");
        Tick(622.25f);
        before = Bus.Sent.Count;
        input.sprint = true;
        Tick(622.5f);
        CheckCast(before, EffectKind.Scarecrow, Chef);
        Tick(632);
        before = Bus.Sent.Count;
        input.sprint = true;
        Tick(632.5f);
        Require(Effects(before, EffectKind.RecallStart).Length == 0 && Chef.Teleports == 2 && Last(Chef).Wait == 20,
            "at exactly ten seconds an expired scarecrow cannot be recalled");
    }

    private static void CheckRoomLimits()
    {
        SeatPlayers(12, 4);
        UnityEngine.Random.PickLast = true;
        EnterLobby(479);
        var cloak = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", nameof(ChefStyle.Cloak))];
        var shepherd = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", nameof(ChefStyle.Shepherd))];
        var bowler = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", nameof(ChefStyle.Bowler))];
        var hunter = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", nameof(ChefStyle.Hunter))];
        Require(cloak.Value && shepherd.Value && bowler.Value && hunter.Value &&
            _advanced.Config.Items.Keys.Count(key => key.Section == "Chef") == 8,
            "the chef section binds six styles and two utilities before filtering");
        shepherd.Value = bowler.Value = hunter.Value = false;
        if (_config == null)
        {
            JobSwitch(Job.Wildcard).Value = true;
            ((ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")]).Value = 10;
        }
        if (_config != null)
        {
            OpenPage("地图与任务");
            Draw("恢复本页默认");
            BackToRules();
        }
        StartRound(479.75f);
        Require(Last(Chef).Style == ChefStyle.Cloak && Last(Chef).Wait == 0 && Last(Chef).Cloak == CloakPhase.None,
            "the selected cloak style starts visible");
        Request(4, 0);
        Tick(481);
        Request(4, 0);
        Tick(482.8125f);
        Require(Last(Chef).Wait is > 7.95f and <= 8f && Last(Chef).Cooldown == 8 && Last(Chef).Cloak == CloakPhase.None,
            "cloak recovery stays at eight seconds even in the largest cooldown tier");
        AssignDrill(Game.RatControllers.Select(rat => Last(rat).Job).ToArray(), ChefStyle.Listen);
        Request(4, 0);
        Require(Last(Chef).Wait == 22 && Last(Chef).Cooldown == 22 && Last(Chef).Cue == Cue.Windup,
            "twelve rats still set a twenty-two-second cooldown for listening");
        Net.Disconnect(12);
        Game.RatControllers.RemoveAll(rat => rat.OwnerClientId == 12);
        Tick(483.8125f);
        Require(Last(Chef).Phase == Phase.Match && Last(Chef).Wait == 21 && Last(Chef).Cooldown == 22,
            "dropping to eleven rats does not change the opening cooldown");
        SeatPlayers(15, 4);
        EnterLobby(483.875f);
        bowler.Value = true;
        StartRound(484);
        Require(Last(Chef).Style == ChefStyle.Bowler && Last(Chef).Layout != 0 &&
            Last(Chef).TaskProgress == 0 && Last(Chef).Wait == 0 && Last(Chef).Cooldown == 0,
            "bowler joins the draw with default map rules and no throw cooldown even in a full room");
        var frames = Game.RatControllers.Select(rat => Last(rat)).ToArray();
        var rotating = frames.Single(frame => frame.RotationAt > 0);
        var fixedJobs = frames.Where(frame => frame.RotationAt == 0).Select(frame => frame.Job).ToArray();
        Require(frames.Length == 15 && fixedJobs.Count(job => job == Job.None) == 5 &&
            RatJobs.All(job => fixedJobs.Count(role => role == job) == 1) && JobDraw.CanRepeat(rotating.Job),
            "a full room has nine fixed jobs, one rotating job and five ordinary rats");
        JobSwitch(Job.Wildcard).Value = false;
        SeatPlayers(1, 0);
        EnterLobby(485);
        hunter.Value = true;
        StartRound(486);
        Require(Last(Chef).Style == ChefStyle.Hunter && Last(1).Phase == Phase.Match && Last(1).Job is Job.Scout or Job.Glider,
            "hunter joins the draw and a single rat gets a ranger");
        EnterLobby(486.25f);
        foreach (var job in RatJobs)
            JobSwitch(job).Value = job is Job.Magician or Job.Puppeteer;
        StartRound(486.5f);
        Require(Last(1).Job == Job.None, "a lone rat cannot draw either skill that requires a teammate");
        EnterLobby(486.625f);
        JobSwitch(Job.Wildcard).Value = true;
        StartRound(486.75f);
        Require(Last(1).Job == Job.None && Last(1).RotationAt > 0, "a lone wildcard cannot borrow either teammate skill");
        JobSwitch(Job.Wildcard).Value = false;
        foreach (var job in RatJobs)
            JobSwitch(job).Value = true;
        shepherd.Value = bowler.Value = hunter.Value = true;
        UnityEngine.Random.PickLast = false;
    }

    private static ConfigEntry<int> Skill(string name) => (ConfigEntry<int>)_advanced.Config.Items[("Skills", name)];

    private static void CheckSkillPages()
    {
        // An upgrade keeps the host's stored values until the host opts into the new balance.
        var previous = new[] { ("GlideCost", 25), ("GlideDescentTenths", 9),
            ("Spirit", 10), ("SpiritRest", 12), ("SpiritRecharge", 4), ("EchoTenths", 25), ("WarningTenths", 10),
            (nameof(Tuning.Scarecrow), 6) };
        foreach (var (key, value) in previous)
            Skill(key).Value = value;
        Skill("FighterCd").Value = 33;
        Draw();
        Require(previous.All(p => Skill(p.Item1).Value == p.Item2), "opening the menu alone keeps imported values");
        Draw("应用本版平衡");
        Require(previous.All(p => Skill(p.Item1).Value == (byte)typeof(Tuning).GetField(p.Item1).GetValue(Tuning.Defaults)),
            "the preset restores all eight rebalanced parameters including an imported six-second scarecrow");
        Skill(nameof(Tuning.Scarecrow)).Value = 11;
        Draw("应用本版平衡");
        Require(Skill(nameof(Tuning.Scarecrow)).Value == 10 && Skill("FighterCd").Value == 33,
            "the preset also resets a custom scarecrow duration while preserving unrelated skills");
        OpenPage("追逐参数");
        Require(UiProbe.Steps.Count == 14 && UiProbe.Scales["分身时长"] == 10 && !UiProbe.Steps.ContainsKey("挣脱按键次数"),
            "chase settings omit the retired fighter press count");
        Require(UiProbe.Steps["滑翔水平加速 %"] == 25 && UiProbe.Steps["滑翔冲刺追加 %"] == 45 &&
            Draw("滑翔水平加速 %+") && Draw("滑翔冲刺追加 %-") && Skill(nameof(Tuning.GlideSpeed)).Value == 26 &&
            Skill(nameof(Tuning.GlideSprint)).Value == 44, "the two glide bonuses change independently by a percentage point");
        Require(UiProbe.Steps["伪装消耗 %"] == 5 && UiProbe.Scales["伪装消耗 %"] == 1 &&
            Draw("伪装消耗 %+") && Skill(nameof(Tuning.PuppetCost)).Value == 6,
            "the puppeteer's initial hunger cost changes by a percentage point");
        Require(UiProbe.Steps["维持伪装 %/秒"] == 10 && UiProbe.Scales["维持伪装 %/秒"] == 10 &&
            Draw("维持伪装 %/秒-") && Skill(nameof(Tuning.PuppetDrainTenths)).Value == 9,
            "the additional hunger drain changes by a tenth of a point per second");
        var cooldown = Skill(nameof(Tuning.PuppetCd));
        Require(UiProbe.Steps["傀儡师冷却"] == 20 && UiProbe.Scales["傀儡师冷却"] == 1,
            "the puppeteer starts with a twenty-second cooldown in whole seconds");
        cooldown.Value = 5;
        Require(!Draw("傀儡师冷却-") && cooldown.Value == 5, "the shortest puppet cooldown is five seconds");
        cooldown.Value = 120;
        Require(!Draw("傀儡师冷却+") && cooldown.Value == 120, "the longest puppet cooldown is 120 seconds");
        Require(Draw("傀儡师冷却-") && cooldown.Value == 119, "one click removes one second of puppet cooldown");
        Draw("分身时长+");
        Require(Draw("蹬墙耗体 %+") && Skill(nameof(Tuning.WallCost)).Value == 26,
            "the wall jump cost is editable in percentage points");
        Require(Skill(nameof(Tuning.DecoyTenths)).Value == 23, "one click adds a tenth to the saved decoy duration");
        BackToRules();
        OpenPage("侦察与支援参数");
        Require(UiProbe.Steps.Count == 10 && UiProbe.Steps["侦察储备"] == 4 && UiProbe.Scales["侦察储备"] == 1,
            "ten support settings include the scout reserve in seconds");
        Draw("侦察储备+");
        Require(Draw("百变鼠轮换-") && Skill(nameof(Tuning.RotationSeconds)).Value == 29,
            "the wildcard period is editable in seconds");
        Draw("恢复本页默认");
        Require(Skill(nameof(Tuning.Scout)).Value == 4 && Skill(nameof(Tuning.DecoyTenths)).Value == 23 &&
            Skill(nameof(Tuning.RotationSeconds)).Value == 30 && Skill(nameof(Tuning.WallCost)).Value == 26 &&
            Skill(nameof(Tuning.PuppetCost)).Value == 6 && Skill(nameof(Tuning.PuppetDrainTenths)).Value == 9 &&
            cooldown.Value == 119,
            "resetting support does not change chase settings");
        BackToRules();
        OpenPage("厨师参数");
        Require(UiProbe.Steps.Count == 10 && !UiProbe.Steps.Keys.Any(key => key.StartsWith("隐行者")) &&
            !UiProbe.Steps.ContainsKey("落地禁抓"), "the chef page exposes the windup without an extra landing timer");
        Draw("折返读条+");
        Require(Skill(nameof(Tuning.RecallWindupTenths)).Value == 9 && UiProbe.Scales["折返读条"] == 10,
            "the return windup stays editable in tenths of a second");
        Skill(nameof(Tuning.Scarecrow)).Value = 11;
        Draw("恢复本页默认");
        Require(Skill(nameof(Tuning.Scarecrow)).Value == 10 && Skill(nameof(Tuning.GlideSpeed)).Value == 26,
            "resetting chef settings preserves the chase page");
        BackToRules();
        OpenPage("冲锋与追猎参数");
        var shove = (ConfigEntry<int>)_advanced.Config.Items[("Match", "ShoveTenths")];
        var controls = new (string Title, ConfigEntry<int> Entry, int Default, int Min, int Max, int Scale)[]
        {
            ("冲锋冷却", Skill(nameof(Tuning.StrongCd)), 5, 1, 60, 1),
            ("冲锋耗能", Skill(nameof(Tuning.StrongCost)), 35, 10, 100, 1),
            ("拉扯耗能", Skill(nameof(Tuning.PullCost)), 5, 1, 20, 1),
            ("拉扯挣脱次数", Skill(nameof(Tuning.StrongTugs)), 20, 1, 30, 1),
            ("击退厨师（米）", shove, 35, 5, 50, 10),
            ("追猎时长", Skill(nameof(Tuning.HuntSeconds)), 20, 2, 20, 1),
            ("循迹加速 %", Skill(nameof(Tuning.HuntSpeed)), 25, 5, 60, 1),
            ("每只笼鼠加耗 %", Skill(nameof(Tuning.HuntPressure)), 15, 0, 20, 1)
        };
        Require(UiProbe.Steps.Count == controls.Length, "the rush and hunt page has exactly eight controls");
        Require(UiProbe.Notes.Contains("挣脱共需 100 点力量，厨师会晕 1 秒"), "default tug cost fits one full reserve");
        Require(Draw("拉扯耗能+") && UiProbe.Notes.Contains("挣脱需 120 点，超过上限 100 点，只能拉扯") &&
            Skill(nameof(Tuning.PullCost)).Value == 6, "a costly combination warns without overriding the host");
        Require(Draw("恢复本页默认") && UiProbe.Notes.Contains("挣脱共需 100 点力量，厨师会晕 1 秒"),
            "resetting the page clears the warning immediately");
        foreach (var (title, value, initial, min, max, scale) in controls)
        {
            int step = initial == max || title == "拉扯挣脱次数" ? -1 : 1;
            Require(UiProbe.Steps[title] == initial && UiProbe.Scales[title] == scale &&
                Draw(title + (step > 0 ? "+" : "-")) && value.Value == initial + step,
                $"{title} changes by one step from its default");
            value.Value = min;
            Require(!Draw(title + "-") && value.Value == min && Draw(title + "+") && value.Value == min + 1,
                $"{title} stops at {min} and moves up");
            value.Value = max;
            Require(!Draw(title + "+") && value.Value == max && Draw(title + "-") && value.Value == max - 1,
                $"{title} stops at {max} and moves down");
        }
        Require(Draw("恢复本页默认") && controls.All(c => c.Entry.Value == c.Default && UiProbe.Steps[c.Title] == c.Default) &&
            cooldown.Value == 119,
            "resetting rush and hunt preserves the separate chase page");
        BackToRules();
        OpenPage("追逐参数");
        Draw("恢复本页默认");
        Require(cooldown.Value == 20 && Skill(nameof(Tuning.PuppetCost)).Value == 5 && Skill(nameof(Tuning.PuppetDrainTenths)).Value == 10 &&
            Skill(nameof(Tuning.GlideSpeed)).Value == 25 && Skill(nameof(Tuning.GlideSprint)).Value == 45,
            "resetting chase restores the puppet cooldown, both hunger costs and both glide settings");
        BackToRules();
    }

    private static void CheckSkillSettings()
    {
        var defaults = Tuning.Defaults;
        int HostSetting(string key) => ((ConfigEntry<int>)_advanced.Config.Items[("Match", key)]).Value;
        Require(HostSetting("WatchTenths") == 6 && HostSetting("ThrowStunTenths") == 35 && HostSetting("ShoveTenths") == 35,
            "the host keeps alert time, throw stun and knockback outside the per-frame skill payload");
        Require(defaults.Scarecrow == 10 && defaults.RecallWindupTenths == 8 && defaults.PullCost == 5 && defaults.StrongTugs == 20,
            "the scarecrow keeps the standard return windup and twenty default tugs cost exactly one full reserve");
        var fields = typeof(Tuning).GetFields(BindingFlags.Instance | BindingFlags.Public);
        Require(fields.Length == 41 && defaults.WallCost == 25 && defaults.RotationSeconds == 30 && defaults.PuppetCd == 20 &&
            defaults.PuppetCost == 5 && defaults.PuppetDrainTenths == 10 && defaults.GlideSpeed == 25 && defaults.GlideSprint == 45 &&
            defaults.StrongCd == 5 && defaults.StrongCost == 35 && defaults.HuntSeconds == 20 &&
            defaults.HuntSpeed == 25 && defaults.HuntPressure == 15 &&
            _advanced.Config.Items.Keys.Count(key => key.Section == "Skills") == fields.Length &&
            fields.All(field => Skill(field.Name).Value == (byte)field.GetValue(defaults)),
            "all 41 settings bind independently to defaults without obsolete keys");

        SeatPlayers(7, 0);
        EnterLobby(487);
        if (_config != null)
            CheckSkillPages();
        var custom = defaults;
        custom.FighterCd = 35;
        custom.StrongTugs = 19;
        custom.Stamina = 3;
        custom.ChefCd = 25;
        custom.PuppetCost = 30;
        custom.PuppetDrainTenths = 1;
        custom.PuppetCd = 120;
        custom.GlideSpeed = 0;
        custom.GlideSprint = 100;
        custom.StrongCd = 60;
        custom.StrongCost = 10;
        custom.PullCost = 20;
        custom.HuntSeconds = 8;
        custom.HuntSpeed = 5;
        custom.HuntPressure = 0;
        void Configure(Tuning settings)
        {
            Skill(nameof(Tuning.FighterCd)).Value = settings.FighterCd;
            Skill(nameof(Tuning.StrongTugs)).Value = settings.StrongTugs;
            Skill(nameof(Tuning.Stamina)).Value = settings.Stamina;
            Skill(nameof(Tuning.ChefCd)).Value = settings.ChefCd;
            Skill(nameof(Tuning.PuppetCost)).Value = settings.PuppetCost;
            Skill(nameof(Tuning.PuppetDrainTenths)).Value = settings.PuppetDrainTenths;
            Skill(nameof(Tuning.PuppetCd)).Value = settings.PuppetCd;
            Skill(nameof(Tuning.GlideSpeed)).Value = settings.GlideSpeed;
            Skill(nameof(Tuning.GlideSprint)).Value = settings.GlideSprint;
            Skill(nameof(Tuning.StrongCd)).Value = settings.StrongCd;
            Skill(nameof(Tuning.StrongCost)).Value = settings.StrongCost;
            Skill(nameof(Tuning.PullCost)).Value = settings.PullCost;
            Skill(nameof(Tuning.HuntSeconds)).Value = settings.HuntSeconds;
            Skill(nameof(Tuning.HuntSpeed)).Value = settings.HuntSpeed;
            Skill(nameof(Tuning.HuntPressure)).Value = settings.HuntPressure;
        }

        Configure(custom);
        StartRound(488);
        var fighter = Game.RatControllers.Single(rat => Last(rat).Job == Job.Fighter);
        Require(Last(Chef).Tuning.Equals(custom) && Game.RatControllers.All(rat => Last(rat).Tuning.Equals(custom)),
            "the host and every remote receive the same custom opening settings");

        // A configuration edit after the opening snapshot must not change either side's current timers.
        Configure(defaults);
        InputController.instance.sprint = true;
        Tick(488.125f);
        Require(Last(Chef).Wait == 25 && Last(Chef).Cooldown == 25, "the chef uses the opening cooldown");
        fighter.Grab(Chef);
        EscapeOnce(fighter, 489);
        var escaped = Last(fighter);
        Require(!fighter.IsHeldByChef && escaped.Tuning.Equals(custom) && escaped.Wait == 35 &&
            escaped.Cooldown == 35 && escaped.BoostUntil == 492,
            "one press frees the fighter regardless of the custom strongman tug threshold");
        Tick(523.875f);
        fighter.TauntServerRpc();
        Require(Last(fighter).Wait == .125f && Last(fighter).BoostUntil <= Time.time,
            "the configured cooldown still blocks an early burst");
        Tick(524);
        fighter.TauntServerRpc();
        Require(Last(fighter).Wait == 35 && Last(fighter).BoostUntil == 527, "the burst reopens at exactly thirty-five seconds");

        EnterLobby(525);
        StartRound(526);
        fighter = Game.RatControllers.Single(rat => Last(rat).Job == Job.Fighter);
        Require(Last(Chef).Tuning.Equals(defaults) && Last(fighter).Tuning.Equals(defaults) && Last(Chef).Cooldown == 30,
            "edits made during the previous match take effect on the next draw");
        fighter.Grab(Chef);
        EscapeOnce(fighter, 527.25f);
        Require(!fighter.IsHeldByChef && Last(fighter).Wait == 45 && Last(fighter).BoostUntil == 531.25,
            "the next match restores the four-second burst and forty-five-second cooldown on one press");
    }
}
