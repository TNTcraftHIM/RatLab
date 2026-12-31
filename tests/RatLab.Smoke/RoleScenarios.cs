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
        Job.Scout, Job.Trickster, Job.Fighter, Job.Glider, Job.Shaman, Job.Medium, Job.Magician, Job.Puppeteer
    };

    private static bool Almost(float value, float expected) => Math.Abs(value - expected) < .00001f;

    private static (int Smoke, int Sound) WarpCheckpoint() => (UiProbe.WarpSmoke.Count, AudioProbe.WarpSounds.Count);

    private static void CheckWarp((int Smoke, int Sound) start, string stage, params Vector3[] points)
    {
        var smoke = UiProbe.WarpSmoke.Skip(start.Smoke).ToArray();
        var sounds = AudioProbe.WarpSounds.Skip(start.Sound).ToArray();
        Require(smoke.Length == points.Length && sounds.Length == points.Length &&
            points.All(point => smoke.Count(p => p == point) == 1 && sounds.Count(p => p == point) == 1),
            $"{stage}: expected {points.Length} distinct warp points, got {smoke.Length} smoke and {sounds.Length} sound events");
    }

    private static UiProbe.AwayMark Away(Vector3 home) => UiProbe.AwaySigns.Single(sign => sign.At == home);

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
        int sent = Bus.Sent.Count;
        Runner.TauntServerRpc();
        Runner.PhysicsTick();
        Draw();
        Require(Bus.Sent.Count == sent, "opening a local scan does not refresh other players");
        Require(UiProbe.BoostUntil == 55 && UiProbe.Energy == 4 && Last(Fighter).BoostUntil == 0,
            "a released scout receives its own four-second vision window");
        Require(Almost(Runner.SprintAmountVar.Value, .316f), "scanning costs normal sprint stamina");
        Runner.SprintAmountVar.Value = 0;
        Runner.PhysicsTick();
        Require(!Runner.IsSprinting, "scanning does not allow an exhausted sprint");
        Tick(52.5f);
        sent = Bus.Sent.Count;
        Runner.TauntServerRpc();
        Draw();
        Require(Bus.Sent.Count == sent, "closing a local scan keeps the refill delay private");
        Require(Decode<Frame>(UiProbe.LocalFrame) is { BoostUntil: 0, Energy: 2.5f, Wait: 0, Cooldown: 6 },
            "the local HUD gets both a ready 2.5 seconds and the delay before refilling");
        Tick(53);
        Runner.TauntServerRpc();
        Draw();
        Require(Decode<Frame>(UiProbe.LocalFrame) is { BoostUntil: 55.5, Energy: 2.5f, Wait: 0, Cooldown: 0 },
            "the second window uses the remaining time and clears the inactive refill delay");
        Tick(53.25f);
        Runner.TauntServerRpc();
        Draw();
        Require(Decode<Frame>(UiProbe.LocalFrame) is { BoostUntil: 0, Energy: 1, Wait: 9, Cooldown: 6 },
            "the HUD distinguishes six seconds to refill from nine seconds to scan again");
        Tick(54);
        Runner.TauntServerRpc();
        Draw();
        Require(Decode<Frame>(UiProbe.LocalFrame) is { BoostUntil: 0, Energy: 1, Wait: 8.25f, Cooldown: 5.25f },
            "a denied press restarts neither timer");
        InputController.instance.sprintHeld = false;

        EnterLobby(54.25f);
        StartRound(54.5f, OpeningDrill, ChefStyle.Listen);
        Tick(54.625f);
        sent = Bus.Sent.Count;
        Scout.TauntServerRpc();
        Require(Bus.Sent.Count == sent + 1 && Last(Scout).BoostUntil == 58.625,
            "opening a remote scan immediately updates just the scout");
        Tick(54.75f);
        Scout.TauntServerRpc();
        Require(Bus.Sent.Count == sent + 2 && Bus.Sent[sent + 1].Id == Scout.OwnerClientId &&
            Last(Scout) is { BoostUntil: 0, Energy: 2.5f, Cooldown: 6 },
            "closing a remote scan only sends the remaining reserve to its owner");
        Tick(55);
        Require(RefreshedAllPeers(sent + 2),
            "neither private update postpones the scheduled refresh for the other players");
    }

    private static bool RefreshedAllPeers(int start) =>
        Bus.Sent.Skip(start).Where(m => m.Channel == TestProtocol.Channel && m.Bytes.Length == FrameBytes)
            .Select(m => m.Id).SequenceEqual(Net.ConnectedClientsIds.Where(id => id != Net.LocalClientId));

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
        Runner.Teleport = new TeleportTube();
        Fall();
        Require(!UiProbe.Gliding, "no glide while physically inside a tube");
        Runner.Teleport = null;
        Runner.TeleporterFadeProgress = .1f;
        Runner.CharacterController.transform.position.y = 9;
        Fall();
        Runner.TeleporterFadeProgress = 0;
        Require(UiProbe.Gliding && Almost(Runner.Velocity.y, -.6f * Time.fixedDeltaTime),
            "the glider caps falling after gravity as soon as it leaves the tube, even during the screen fade");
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
        Require(Runner.IsControlled && Runner.caged && Game.Ghosts.Count == 0 && UiProbe.Energy == 13f && UiProbe.Wait == 0,
            "local F returns to the caged body with thirteen seconds ready after the minimum spend");
        Runner.caged = false;
    }

    private static void CheckSpiritRecharge()
    {
        StartAs(196, Job.Medium);
        Runner.TauntServerRpc();
        InputController.instance.taunt = true;
        Tick(196.5f);
        // The restored rat can observe the same F later in the frame than the ghost.
        Runner.TauntServerRpc();
        Require(Runner.IsControlled && Game.Ghosts.Count == 0 &&
            Last(Runner) is { Energy: 13, Wait: 0, Cooldown: 0, BoostUntil: 0 } && Last(Runner).Tuning.SpiritRest == 0,
            "the return press cannot also start another projection even without a refill delay");
        Tick(196.5f);
        Runner.TauntServerRpc();
        var again = Last(Runner);
        Require(Game.Ghosts.Count == 1 && again.Actor == Game.Ghosts[0].NetworkObjectId &&
            again.Energy == 13 && again.BoostUntil == Time.time + 13d,
            "a fresh press on the next frame projects for the remaining thirteen seconds");
        InputController.instance.taunt = true;
        Tick(197);
        Require(Last(Runner) is { Energy: 10, Wait: 0, Cooldown: 0, BoostUntil: 0 }, "a second short trip pays another three seconds");
        Tick(198.5f);
        Require(Last(Runner) is { Energy: 10.5f, Wait: 0, Cooldown: 0 },
            "the default refill starts immediately on return and restores half a second in 1.5 seconds");
        Tick(200);
        Require(Last(Runner).Energy == 11, "three seconds of recharge recover one second of spirit time");
        Tick(215);
        Require(Last(Runner) is { Energy: 16, Wait: 0, Cooldown: 0 }, "a full reserve no longer has a timer");
    }

    private static void CheckSceneEffects()
    {
        EnterLobby(57);
        StartRound(58, new[] { Job.Trickster, Job.Shaman, Job.Glider, Job.Medium }, ChefStyle.Listen);
        Require(Last(1).Job == Job.Shaman && Last(2).Job == Job.Glider && Last(3).Job == Job.Medium,
            "new roles reach their own actors");
        UiProbe.AllowSceneEffect = false;
        Fighter.EnteredObject = new RatEnterable();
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
        int beforeThunder = Bus.Sent.Count;
        Fighter.TauntServerRpc();
        Scout.TauntServerRpc();
        Other.TauntServerRpc();
        Require(Last(1).Wait == 90 && UiProbe.Thunder == 1 && !Scout.IsHeldByChef && Chef.HeldRat == null,
            "after release the shaman can free the captive with thunder");
        var drops = Effects(beforeThunder, EffectKind.ThunderDrop);
        Require(drops.Length == 2 && drops.All(m => m.Cast.Actor == Chef.NetworkObjectId) &&
            drops.Any(m => m.Id == Chef.OwnerClientId) && drops.Any(m => m.Id == Fighter.OwnerClientId),
            "only the affected chef and shaman receive one drop notice each");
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
        Request(3, 5);
        Require(Game.Ghosts.Count == 1, "a different player or a delayed afterlife request cannot return the active spirit");
        Request(3, 0);
        Require(Game.Ghosts.Count == 0 && Last(3).Actor == Other.NetworkObjectId && Last(3) is { Energy: 13, Wait: 0 },
            "the remote owner returns to the original body with its remaining reserve ready");
        Tick(59);
        Fighter.TauntServerRpc();
        Scout.TauntServerRpc();
        Require(UiProbe.Thunder == 1, "a repeated taunt does not trigger thunder again");
        Other.TauntServerRpc();
        Request(3, 0);
        float reserve = 13f + .125f / 3;
        Require(Game.Ghosts.Count == 1 && Last(3).Actor == Game.Ghosts[0].NetworkObjectId &&
            Almost(Last(3).Energy, reserve) && Last(3).Cooldown == 0 && Almost((float)(Last(3).BoostUntil - 59), reserve),
            "the next projection includes the fraction recharged since return and rejects an early recall");
        var ghostFrame = Snapshot(Other);
        Tick(59.5f);
        Request(3, 0);
        Require(Game.Ghosts.Count == 0 && Last(3).Actor == Other.NetworkObjectId && Almost(Last(3).Energy, reserve - 3) &&
            Last(3) is { Wait: 0, Cooldown: 0 },
            "the guest's second return publishes the twice-paid reserve");
        AsGuest(Other, _ => Require(Almost(UiProbe.Energy, reserve - 3) && UiProbe.Wait == 0 && UiProbe.BoostUntil == 0,
            "the guest sees the remaining reserve ready on its own body"), beforeFrame: messages =>
        {
            // Native control can return before the personal frame catches up.
            messages.Inject(0, ghostFrame);
            InputController.instance.taunt = true;
            Tick(59.5625f);
            Draw();
            Require(UiProbe.LocalFrame == null && messages.Sent.Count == 0,
                "an old ghost frame cannot draw on the restored body or turn its taunt into another recall");
        });

        StartRound(59.625f, OpeningDrill, ChefStyle.Listen);
        Scout.Grab(Chef);
        uint oldEpoch = _epoch;
        int restarted = -1;
        void Restart(RatController previous, RatController current)
        {
            StartRound(59.75f, OpeningDrill, ChefStyle.Listen);
            restarted = Bus.Sent.Count;
        }
        Chef.HeldRatVar.OnValueChanged += Restart;
        Other.TauntServerRpc();
        Chef.HeldRatVar.OnValueChanged -= Restart;
        Require(restarted >= 0 && _epoch != oldEpoch && Last(Other) is { Job: Job.Shaman, Wait: 0 },
            "restarting inside a thunder drop leaves the next shaman ready");
        Require(!Effects(restarted, EffectKind.ThunderDrop).Any() && Bus.Sent.Count == restarted,
            "the interrupted cast cannot send drop notices or another frame into the new match");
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
        EscapeAfterPresses(Runner, 191.125f);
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
        foreach (var (rats, seconds) in new[] { (8, 29), (9, 27), (10, 26), (13, 22) })
        {
            SeatPlayers((ulong)rats, 4);
            EnterLobby(230 + (rats - 8) * 2);
            StartRound(Time.time + 1);
            Request(4, 0);
            var opening = Last(Chef);
            Require(opening.Wait == seconds && opening.Cooldown == seconds,
                $"a remote chef with {rats} starting rats spends the advertised {seconds} seconds");
        }
        SeatPlayers(11, 0);
        foreach (var rat in Game.RatControllers)
            rat.CharacterController.transform.position = new Vector3(6);
        EnterLobby(299);
        JobSwitch(Job.Puppeteer).Value = true;
        ((ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")]).Value = 8;
        StartRound(299.75f);
        var roles = Game.RatControllers.ToLookup(rat => Last(rat).Job);
        Require(roles[Job.None].Count() == 3 && RatJobs.All(job => roles[job].Count() == 1),
            "eleven rats get eight distinct skills and three ordinary seats");
        var fighter = roles[Job.Fighter].Single();
        var trickster = roles[Job.Trickster].Single();
        var scout = roles[Job.Scout].Single();
        var magician = roles[Job.Magician].Single();
        var shaman = roles[Job.Shaman].Single();
        var glider = roles[Job.Glider].Single();
        var ordinary = roles[Job.None].First();
        fighter.Grab(Chef);
        EscapeAfterPresses(fighter, 301);
        Require(!fighter.IsHeldByChef && Last(fighter).Wait == 45 && Last(fighter).BoostUntil == 305 && Last(Chef).EscapeLock == 10,
            "escaping grants a four-second burst and starts the fighter's shared cooldown");
        CheckRemoteDecoy(trickster, ordinary);
        Require(Last(trickster).Wait == 30 && Last(trickster).BoostUntil == 304 && Last(ordinary).BoostUntil == 0,
            "only the trickster receives three seconds of acceleration");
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
        var warp = WarpCheckpoint();
        magician.TauntServerRpc();
        var rejection = Effects(beforeSwap, EffectKind.NoSwap).Single();
        Require(rejection.Id == magician.OwnerClientId && magician.HungerAmountVar.Value == 1,
            "no valid destination only notifies the caster and costs no hunger");
        CheckWarp(warp, "no destination produces no warp effects");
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
        warp = WarpCheckpoint();
        magician.TauntServerRpc();
        Require(magician.CharacterController.transform.position.x == 8 && first.CharacterController.transform.position.x == 6 &&
            second.CharacterController.transform.position.x == 10, "the first swap exchanges positions with the first eligible rat");
        CheckWarp(warp, "the host plays both endpoints once", new Vector3(6), new Vector3(8));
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
        Require(Last(scout) is { Energy: 0, BoostUntil: 0, Wait: 15, Cooldown: 6 },
            "an exhausted scout waits six seconds to refill and another nine to start scanning");
        fighter.Grab(Chef);
        Tick(306);
        fighter.TauntServerRpc();
        Require(fighter.IsHeldByChef && Last(fighter).Wait == 40 && Last(fighter).Cooldown == 45 && Last(fighter).Struggle == 1,
            "a fighter on cooldown can start a normal tug while the escape remains unavailable");
        fighter.pickup.DropRatServerRpc(new(fighter), new(Chef));
        Tick(307);
        Require(Last(fighter).Wait == 39 && Last(fighter).Cooldown == 45, "release keeps the same cooldown");
        Tick(311);
        Require(Last(Chef).EscapeLock == 0, "chef immunity ends after ten seconds");
        var skipped = CarryForMove(first, 725);
        var selected = CarryForMove(second, 726);
        warp = WarpCheckpoint();
        magician.TauntServerRpc();
        Require(Last(magician).Wait == 11 && Almost(magician.HungerAmountVar.Value, .85f) &&
            magician.CharacterController.transform.position.x == 8 && skipped.Drops == 0 && selected.Drops == 0,
            "cooldown blocks a second charge, teleport and any candidate drops");
        CheckWarp(warp, "cooldown produces no warp effects");
        Tick(322);
        warp = WarpCheckpoint();
        magician.TauntServerRpc();
        Require(magician.CharacterController.transform.position.x == 10 && second.CharacterController.transform.position.x == 8 &&
            first.CharacterController.transform.position.x == 6 && Almost(magician.HungerAmountVar.Value, .7f) &&
            Last(magician).Wait == 20, "after twenty seconds the next swap skips the previous teammate");
        CheckWarp(warp, "the next exchange leaves the skipped teammate silent", new Vector3(8), new Vector3(10));
        RequireLeftBehind(selected, second, new Vector3(10));
        Require(first.HeldObject == skipped && skipped.HeldBy == first && skipped.Drops == 0,
            "examining and skipping the previous teammate leaves their item untouched");
        skipped.Drop(first);

        // The previous teammate is now the only one at a different position.
        foreach (var rat in Game.RatControllers.Where(rat => rat != second))
            rat.CharacterController.transform.position = new Vector3(10);
        Tick(342);
        var origin = magician.FirstPersonCameraPosition.position = magician.CharacterController.transform.position;
        var destination = second.FirstPersonCameraPosition.position = second.CharacterController.transform.position;
        warp = WarpCheckpoint();
        var sign = CarryForMove(magician, 722, sign: true);
        var meal = PickFood(second, 723, .25f, instant: false);
        var foodItem = meal.PickupInteractable;
        var actions = UiProbe.Interactables;
        UiProbe.Interactables = new Interactable[] { meal };
        meal.StartInteract(second);
        meal.Advance(.75f);
        void StillHolding(string reason)
        {
            Require(magician.HeldObject == sign && second.HeldObject == foodItem && sign.Drops == 0 && foodItem.Drops == 0 &&
                magician.CharacterController.transform.position == origin && second.CharacterController.transform.position == destination &&
                meal.IsTimingVar.Value && meal.InteractingPlayer == second && meal.FillAmountVar.Value == .5f, reason);
        }
        magician.HungerAmountVar.Value = .14f;
        magician.TauntServerRpc();
        Require(Last(magician).Wait == 0 && magician.HungerAmountVar.Value == .14f && second.CharacterController.transform.position.x == 8,
            "insufficient hunger cannot pay for a swap");
        StillHolding("an unaffordable swap cannot release either item or interrupt a teammate's meal");
        Tick(342.25f);
        magician.HungerAmountVar.Value = .15f;
        magician.caged = second.caged = true;
        beforeSwap = Bus.Sent.Count;
        magician.TauntServerRpc();
        Require(Effects(beforeSwap, EffectKind.NoSwap).Length == 1 && magician.HungerAmountVar.Value == .15f,
            "a swap between two caged rats remains invalid and costs nothing");
        StillHolding("the same-cage rejection preserves both items and the ongoing bite");
        second.caged = false;
        Tick(342.5f);
        foodItem.HeldByVar.Value = new(first);
        magician.TauntServerRpc();
        StillHolding("a one-sided second grip cannot release the caster's valid sign");
        Require(foodItem.HeldBy == first, "a rejected swap never rewrites a foreign holder");
        foodItem.HeldByVar.Value = new(second);
        Tick(342.625f);
        foodItem.OwnerClientId = first.OwnerClientId;
        magician.TauntServerRpc();
        StillHolding("a stale item owner blocks both drops even when the holder links agree");
        foodItem.OwnerClientId = second.OwnerClientId;
        Tick(342.75f);
        sign.IsSpawned = false;
        magician.TauntServerRpc();
        StillHolding("a despawning item in the caster's hands cannot force the target to release");
        sign.IsSpawned = true;
        Tick(342.875f);
        second.Teleport = new Component();
        magician.TauntServerRpc();
        StillHolding("a teammate entering a teleport tube remains ineligible with their cargo intact");
        second.Teleport = null;
        Tick(343);
        second.DeathZone = new DeathZone();
        magician.TauntServerRpc();
        StillHolding("the magician cannot pull a teammate out of a death zone");
        second.DeathZone = null;
        Tick(343.5f);
        Require(Last(magician).Wait == 0 && magician.HungerAmountVar.Value == .15f &&
            Effects(beforeSwap, EffectKind.Swapped).Length == 0 && Effects(beforeSwap, EffectKind.Swapping).Length == 0,
            "invalid links and unsafe states leave hunger, cooldown and success notices untouched");
        CheckWarp(warp, "rejected grip and unsafe swaps leave both effects silent");
        // The former sign grip would hit the wall, but the rat's body fits and the sign stays behind.
        Physics.LandingObstacle = new Bounds { center = destination + sign.holdOffset, extents = new Vector3(.03f, .03f, .03f) };
        magician.TauntServerRpc();
        Physics.LandingObstacle = null;
        meal.Advance(1);
        UiProbe.Interactables = actions;
        Require(magician.CharacterController.transform.position.x == 8 && second.CharacterController.transform.position.x == 10 &&
            magician.HungerAmountVar.Value == 0 && Last(magician).Wait == 20,
            "a caged magician can trade with the only outside teammate at exact cost");
        CheckWarp(warp, "a successful exchange out of the cage plays both endpoints", origin, destination);
        RequireLeftBehind(sign, magician, origin);
        RequireLeftBehind(foodItem, second, destination);
        Require(!meal.IsTimingVar.Value && meal.Meals == 0 && meal.IsSpawned && second.HungerAmountVar.Value == 1,
            "a successful forced move interrupts the unfinished meal without consuming it");
        magician.caged = false;
        Tick(345.875f);
        fighter.TauntServerRpc();
        Require(Last(fighter).Wait == .125f && Last(fighter).BoostUntil <= Time.time,
            "manual stamina is still blocked just before forty-five seconds");
        Tick(346);
        fighter.TauntServerRpc();
        Require(Last(fighter).Wait == 45 && Last(fighter).BoostUntil == 350 && Last(Chef).EscapeLock == 0,
            "manual stamina becomes available at forty-five seconds without granting chef immunity");
        Tick(364);
        second.CharacterController.transform.position = new Vector3(12);
        magician.CharacterController.transform.position = new Vector3(10);
        second.Grab(Chef);
        magician.HungerAmountVar.Value = 1;
        var cargo = CarryForMove(magician, 724);
        magician.pickup.IsSpawned = false;
        magician.TauntServerRpc();
        Tick(364.5f);
        Require(Chef.HeldRat == second && cargo.Drops == 0 && cargo.HeldBy == magician && magician.HeldObject == cargo &&
            magician.HungerAmountVar.Value == 1 && Last(magician).Wait == 0,
            "an unavailable replacement grip cannot displace the passenger or release the magician's item");
        magician.pickup.IsSpawned = true;
        beforeSwap = Bus.Sent.Count;
        magician.TauntServerRpc();
        Require(RefreshedAllPeers(beforeSwap), "a free magician swapping into a grip immediately refreshes every player");
        Require(Chef.HeldRat == magician && magician.IsHeldByChef && !second.IsHeldByChef &&
            second.CharacterController.transform.position.x == 10 && !magician.pickup.CanDropVar.Value && magician.pickup.timer == 0,
            "swapping into a grip transfers the passenger and restarts the drop timer");
        RequireLeftBehind(cargo, magician, new Vector3(10));
        magician.pickup.DropRatServerRpc(new(magician), new(Chef));
        Tick(389);
        fighter.Grab(Chef);
        Tick(390);
        fighter.TauntServerRpc();
        Require(fighter.IsHeldByChef && Last(fighter).Wait == 1 && Last(fighter).Struggle == 1,
            "a manual burst permits ordinary tugs but blocks escape for the full cooldown");
        Tick(390.9f);
        shaman.TauntServerRpc();
        Require(UiProbe.Thunder == thunder + 1, "thunder cannot repeat before its cooldown");
        Tick(391);
        shaman.TauntServerRpc();
        Require(UiProbe.Thunder == thunder + 2 && Last(shaman).Wait == 90, "thunder is ready again after ninety seconds");
        Require(!fighter.IsHeldByChef && Last(fighter).Wait == 0 && Last(fighter).BoostUntil <= Time.time,
            "thunder releases a fighter without granting an escape burst");
        fighter.Grab(Chef);
        EscapeAfterPresses(fighter, 392.125f);
        Require(!fighter.IsHeldByChef && Last(fighter).Wait == 45 && Last(fighter).BoostUntil == 396.125 && Last(Chef).EscapeLock == 10,
            "a complete series escapes once manual stamina recovers and grants another burst");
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

    private static void CheckGuestItemAlignment()
    {
        var roles = MatchOption("Enabled");
        bool saved = roles.Value;
        foreach (bool enabled in new[] { false, true })
        {
            SeatPlayers(2, 2);
            roles.Value = enabled;
            ReportTaskVersions(RatLab.API.Panel.Version);
            StartSession(Time.time + 1, enabled ? Phase.Match : Phase.Tasks);
            var rat = Fighter;
            var item = CarryForMove(rat, 727);
            AsGuest(rat, messages =>
            {
                var body = rat.CharacterController.transform;
                var entrance = new TeleportTube { LinkedTeleporter = new TeleportTube() };
                var exit = entrance.LinkedTeleporter.TargetTransform;
                exit.position = new Vector3(2, 1, 4);
                item.IsOwner = true;
                rat.UseTeleporter(entrance);
                Require(body.position == exit.position && item.transform.position == exit.position + item.holdOffset &&
                    item.Alignments == 1 && rat.ControllerEnabled && item.HeldBy == rat && rat.HeldObject == item,
                    "a guest can still carry a valid item through a linked native tube");

                // RC3b: the transfer to the host preceded both replicated hand references.
                var start = item.transform.position;
                var arrival = new Vector3(8, 0, -3);
                item.OwnerClientId = 0;
                item.IsOwner = false;
                var warp = WarpCheckpoint();
                var points = enabled ? new[] { arrival } : Array.Empty<Vector3>();
                rat.MoveToCageClientRpc(arrival, Quaternion.identity);
                CheckWarp(warp, "a guest sees one non-cage arrival only in role matches", points);
                Require(body.position == arrival && rat.ControllerEnabled && item.Alignments == (enabled ? 1 : 2) &&
                    item.transform.position == (enabled ? start : arrival + item.holdOffset),
                    "only a role match suppresses the initial alignment of an item already returned to the host");
                body.position += Vector3.up;
                rat.Update();
                Require(body.position == arrival && rat.ControllerEnabled && item.Alignments == (enabled ? 1 : 3) &&
                    item.transform.position == (enabled ? start : arrival + item.holdOffset) &&
                    item.HeldBy == rat && rat.HeldObject == item && item.Sends == 0,
                    "the delayed owner teleport uses the same guard and leaves both references for replication");
                CheckWarp(warp, "the owner's delayed alignment cannot replay the effects", points);
                warp = WarpCheckpoint();
                Runner.MoveToCageClientRpc(Game.RatCage.RatTargetTransform.position, Quaternion.identity);
                CheckWarp(warp, "an ordinary cage delivery is silent on the observing client");
                if (!enabled)
                    return;

                // The opposite ordering can clear or replace the holder before ownership arrives.
                item.IsOwner = true;
                item.OwnerClientId = rat.OwnerClientId;
                item.HeldByVar.Value = default;
                rat.AlignDuringTeleport();
                Require(rat.ControllerEnabled && item.Alignments == 1 && item.transform.position == start,
                    "a missing reverse link cannot strand the guest with a disabled controller");
                item.HeldByVar.Value = new(Runner);
                rat.AlignDuringTeleport();
                Require(rat.ControllerEnabled && item.Alignments == 1 && item.HeldBy == Runner && item.transform.position == start,
                    "a stale forward link cannot move another rat's item");
                item.HeldByVar.Value = new(rat);
                exit.position = new Vector3(-3, 0, 2);
                rat.UseTeleporter(entrance);
                Require(rat.ControllerEnabled && body.position == exit.position && item.Alignments == 2 &&
                    item.transform.position == exit.position + item.holdOffset && item.Drops == 0 && item.Sends == 0 &&
                    messages.Sent.Count == 0, "a valid new grip resumes normal tube alignment without a new request");
            });
        }
        roles.Value = saved;
    }

    private static void CheckFullDeck()
    {
        SeatPlayers(7, 0);
        EnterLobby(210);
        StartRound(210.25f);
        var defaults = Game.RatControllers.Select(r => Last(r).Job).ToArray();
        Require(defaults.Count(job => job == Job.None) == 4 &&
            defaults.Any(job => job is Job.Trickster or Job.Fighter or Job.Puppeteer) &&
            defaults.Any(job => job is Job.Scout or Job.Glider or Job.Wisp) &&
            defaults.Any(job => job is Job.Magician or Job.Medium or Job.Shaman or Job.Tarot),
            "seven rats default to one skill per group and four ordinary teammates");
        EnterLobby(210.5f);
        Require(_advanced.Config.Items.Keys.Count(key => key.Section == "Rats") == 11 &&
            JobDraw.Roles.All(job => JobSwitch(job).Value), "all eleven rat roles are enabled by default");
        Require(new[] { Job.Trickster, Job.Fighter, Job.Puppeteer }.All(job => JobDraw.Duty(job) == "duty.vanguard") &&
            new[] { Job.Scout, Job.Glider, Job.Wildcard, Job.Wisp }.All(job => JobDraw.Duty(job) == "duty.ranger") &&
            new[] { Job.Magician, Job.Medium, Job.Shaman, Job.Tarot }.All(job => JobDraw.Duty(job) == "duty.support"),
            "the roster has three vanguards, four rangers and four supports");
        JobSwitch(Job.Tarot).Value = false;
        JobSwitch(Job.Wisp).Value = JobSwitch(Job.Wildcard).Value = JobSwitch(Job.Puppeteer).Value = false;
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
            Last(medium) is { Energy: 0, Job: Job.Medium, BoostUntil: 0 } && Last(medium).Actor == Game.Ghosts[0].NetworkObjectId,
            "expiry leaves the original ghost eligible for a first-death return without an active timer");
    }

    private static void CheckFillRoles()
    {
        // Five extra seats guarantee a second scout and trickster regardless of the repeat draw.
        SeatPlayers(13, 4);
        EnterLobby(473.1f);
        OpenRolesPage();
        Require(!UiProbe.Toggles["全员职业"] && UiProbe.Steps["技能鼠上限"] == 0, "fill is opt-in");
        var copy = new RatLab.API.TextTable(_advanced.GetType(), "settings");
        Require(UiProbe.Notes.Contains(copy.Format("rats.zero", 13)), "zero cap counts rats, not the chef");
        Draw("全员职业");
        Draw();
        Require(UiProbe.Toggles["全员职业"] && !UiProbe.Steps.ContainsKey("技能鼠上限"), "fill hides the numeric cap");
        Require(UiProbe.Notes.Contains(copy.Format("rats.repeat-pool", 13, 5, 3)), "fill ignores the hidden zero cap");
        BackToPage("职业与任务");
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
        OpenRolesPage();
        Draw("全员职业");
        Require(UiProbe.Steps["技能鼠上限"] == 0, "leaving fill restores the previous cap");
        Draw("全员职业");
        BackToPage("职业与任务");
        OpenPage("老鼠职业");
        Draw("欺诈师");
        Draw("侦察员");
        Draw("飞鼠");
        Require(UiProbe.Notes.Contains(copy.Format("rats.draw", 5, 8)), "unique roles cannot fill the room alone");
        Draw("百变鼠");
        Require(UiProbe.Notes.Contains(copy.Format("rats.empty", 6, 7)), "the unused skill pool really is empty");
        Draw("侦察员");
        Require(UiProbe.Notes.Contains(copy.Format("rats.single", 13, "侦察员", 7)), "the one repeatable role fills the extra seats");
        Net.ConnectedClients.Add(31, new object());
        Draw();
        Require(UiProbe.Notes.Contains(copy.Format("rats.single", 14, "侦察员", 8)), "a new connection updates an open page before spawning");
        Net.Disconnect(31);
        Draw("侦察员");
        Draw("百变鼠");
        BackToPage("职业与任务");
        OpenFeature("职业对抗");
        Require(UiProbe.Notes.Contains(copy.Format("rats.draw", 5, 8)), "a departure restores the previous preview on the versus page");
        BackToPage("职业与任务");
        BackToRules();
        StartRound(473.8f);
        var jobs = Game.RatControllers.Select(rat => Last(rat).Job).ToArray();
        Require(jobs.Count(job => job == Job.None) == 8 && RatJobs.Except(repeatable).All(job => jobs.Count(x => x == job) == 1),
            "fill cannot duplicate a unique job or re-enable a disabled one");
        Require(Last(second).BoostUntil == 0, "a new round clears unfinished scans");
        SeatPlayers(11, 4);
    }

    private static void CheckFilteredRoles()
    {
        EnterLobby(472);
        OpenPage("职业与任务");
        OpenPage("老鼠职业");
        string[] names = { "格斗家", "欺诈师", "飞鼠", "侦察员", "萨满", "通灵师", "魔术师", "傀儡师", "百变鼠" };
        Require(!UiProbe.Toggles["百变鼠"] && !UiProbe.Toggles["幽影"] && !UiProbe.Toggles["塔罗师"] &&
            names.Where(name => name != "百变鼠").All(name => UiProbe.Toggles[name]),
            "excluding Wildcard, Wisp and Tarot leaves eight fixed jobs available");
        BackToPage("职业与任务");
        OpenFeature("职业对抗");
        Require(UiProbe.Steps["技能鼠上限"] == 8 && Draw("技能鼠上限+") && Draw("技能鼠上限+") &&
            Draw("技能鼠上限+") && !Draw("技能鼠上限+") && UiProbe.Steps["技能鼠上限"] == 11,
            "the skill limit stops at eleven");
        for (int i = 0; i < 11; i++)
            Draw("技能鼠上限-");
        Require(!Draw("技能鼠上限-") && UiProbe.Steps["技能鼠上限"] == 0, "the skill limit stops at zero");
        BackToPage("职业与任务");
        BackToRules();
        StartRound(473);
        var rats = Game.RatControllers;
        Require(rats.All(rat => Last(rat).Job == Job.None) && Last(4).Style != ChefStyle.None,
            "zero skill slots leave all rats ordinary without disabling chefs");
        CheckFillRoles();
        EnterLobby(474);
        OpenRolesPage();
        Require(UiProbe.Toggles["全员职业"] && !UiProbe.Steps.ContainsKey("技能鼠上限"),
            "the previous round's fill setting is retained");
        Require(Draw("恢复本页默认"), "reset the role page");
        Draw();
        Require(MatchOption("Enabled").Value && MatchOption("Tasks").Value &&
            !UiProbe.Toggles["全员职业"] && UiProbe.Steps["技能鼠上限"] == 3 &&
            !JobSwitch(Job.Scout).Value && !JobSwitch(Job.Trickster).Value && !JobSwitch(Job.Glider).Value &&
            MatchOption("MoveEmptyCage").Value && UiProbe.Toggles["鼠夹与受伤"],
            "role reset restores fill, cap and traps without touching either master, jobs or utilities");
        BackToPage("职业与任务");
        OpenPage("老鼠职业");
        Require(Draw("幽影") && JobSwitch(Job.Wisp).Value && Draw("幽影") && !JobSwitch(Job.Wisp).Value,
            "the host can enable and exclude Wisp independently");
        Draw("恢复本页默认");
        Draw();
        Require(UiProbe.Toggles.Count == 11 && names.All(name => UiProbe.Toggles[name]) && UiProbe.Toggles["塔罗师"] &&
            UiProbe.Toggles["幽影"] && JobSwitch(Job.Wisp).Value && JobSwitch(Job.Tarot).Value &&
            !MatchOption("FillRoles").Value && MatchOption("Enabled").Value,
            "the rat list restores eleven jobs without changing the module switches");
        Draw("塔罗师");
        Draw("幽影");
        foreach (string name in names.Where(name => name != "萨满"))
            Draw(name);
        BackToPage("职业与任务");
        OpenPage("厨师流派");
        foreach (string name in UiProbe.Toggles.Where(option => option.Value).Select(option => option.Key).ToArray())
            Draw(name);
        BackToPage("职业与任务");
        OpenFeature("职业对抗");
        OpenPage("厨师通用");
        foreach (string name in UiProbe.Toggles.Where(option => option.Value).Select(option => option.Key).ToArray())
            Draw(name);
        Require(UiProbe.Toggles.Values.All(on => !on) && UiProbe.Steps.Count == 3,
            "disabling all utilities leaves breath and cage timers accessible");
        OpenPage("基础冷却");
        Require(UiProbe.Toggles.Count == 0 && UiProbe.Steps.Count == 3,
            "the three base cooldowns remain accessible with all utilities off");
        BackToPage("厨师通用");
        BackToPage("职业对抗");
        BackToPage("职业与任务");
        OpenFeature("任务异化");
        Draw("随机任务点");
        Draw("随机复活法阵");
        Draw("扩展任务池");
        BackToPage("职业与任务");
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
        OpenPage("职业与任务");
        OpenPage("老鼠职业");
        Draw("恢复本页默认");
        BackToPage("职业与任务");
        OpenFeature("职业对抗");
        Require(UiProbe.Steps["技能鼠上限"] == 3, "the reset role list keeps three slots");
        BackToPage("职业与任务");
        OpenPage("厨师流派");
        Require(UiProbe.Toggles.Values.All(on => !on), "restoring rat jobs does not change chef options");
        Draw("隐行者");
        BackToPage("职业与任务");
        BackToRules();
        StartRound(477);
        Draw();
        Require(rats.Count(rat => JobDraw.Roles.Contains(Last(rat).Job)) == 3 &&
            rats.Count(rat => Last(rat).Job == Job.None) == 8, "resetting jobs restores three skilled rats out of eleven");
        Require(Last(4).Style == ChefStyle.Cloak && Last(4).MoveWait < 0 &&
            Last(4).BreathWait < 0, "the sole style is assigned without restoring utilities");
        Require(Last(4).Layout == 0 && Last(4).TaskProgress == 0,
            "disabled map options persist on a new round");
        EnterLobby(478);
        OpenRolesPage();
        for (int i = 3; i < 9; i++)
            Draw("技能鼠上限+");
        BackToPage("职业与任务");
        OpenPage("厨师流派");
        Require(UiProbe.Steps.Count == 0 && !UiProbe.Toggles["守望者"] && !UiProbe.Toggles["追猎者"],
            "the chef list leaves numeric controls to their disabled style pages");
        OpenFeature("守望者");
        Require(Draw("报警前等待（秒）+") && UiProbe.Steps["报警前等待（秒）"] == 7,
            "the warning remains editable with Warden disabled");
        BackToPage("厨师流派");
        OpenFeature("追猎者");
        Require(Draw("追猎时长（秒）-") && UiProbe.Steps["追猎时长（秒）"] == 19,
            "the duration remains editable with Hunter disabled");
        BackToPage("厨师流派");
        Draw("恢复本页默认");
        Draw();
        Require(UiProbe.Toggles.Count == 8 && UiProbe.Toggles["枪手"] && UiProbe.Toggles["放逐者"] &&
            UiProbe.Toggles["赌徒"] &&
            UiProbe.Toggles["循声者"] && UiProbe.Toggles["守望者"] &&
            UiProbe.Toggles["隐行者"] && UiProbe.Toggles["牧羊人"] && UiProbe.Toggles["追猎者"] &&
            HostTimer("WatchTenths").Value == 7 && Skill(nameof(Tuning.HuntSeconds)).Value == 19,
            "the chef list reset restores eight styles without editing detail values");
        OpenFeature("守望者");
        Require(Draw("恢复本页默认") && UiProbe.Steps["报警前等待（秒）"] == 6 && Skill(nameof(Tuning.HuntSeconds)).Value == 19,
            "resetting Warden preserves Hunter");
        BackToPage("厨师流派");
        OpenFeature("追猎者");
        Require(Draw("恢复本页默认") && UiProbe.Steps["追猎时长（秒）"] == 20, "reset Hunter independently");
        BackToPage("厨师流派");
        BackToPage("职业与任务");
        OpenFeature("职业对抗");
        OpenPage("厨师通用");
        Require(UiProbe.Toggles.Values.All(on => !on) && Draw("恢复本页默认") &&
            UiProbe.Toggles["屏息"] && UiProbe.Toggles["大房抱鼠加速"] && UiProbe.Toggles["厨师可搬空笼"],
            "the utility page owns its own reset");
        BackToPage("职业对抗");
        Require(UiProbe.Steps["技能鼠上限"] == 9 && !MatchOption("ExpandedGoals").Value,
            "style and utility resets leave the cap and map options untouched");
        BackToPage("职业与任务");
        BackToRules();
        StartRound(479);
        Require(Last(4).BreathWait == 0 && Last(4).MoveWait == 0,
            "resetting the utility page readies both breath and cage movement for the next chef");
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
                value.CopyTo(invalid, offset);
                messages.Inject(0, invalid);
                Draw();
                Require(UiProbe.Hud == null, reason);
            }

            messages.Inject(1, chef);
            Draw();
            Require(UiProbe.Hud == null, "another client cannot send a match frame");
            messages.Inject(0, chef, "ratlab.advanced.v15");
            messages.Inject(0, chef, "ratlab.advanced.v27");
            messages.Inject(0, chef, "ratlab.advanced.v39");
            messages.Inject(0, chef, "ratlab.advanced.v42");
            messages.Inject(0, chef, "ratlab.advanced.v44");
            messages.Inject(0, chef, "ratlab.advanced.v45");
            messages.Inject(0, chef, "ratlab.advanced.v46");
            messages.Inject(0, chef, "ratlab.advanced.v47");
            messages.Inject(0, chef, "ratlab.advanced.v48");
            messages.Inject(0, chef, "ratlab.advanced.v49");
            messages.Inject(0, chef, "ratlab.advanced.v50");
            messages.Inject(0, chef, "ratlab.advanced.v51");
            messages.Inject(0, chef, "ratlab.advanced.v52");
            messages.Inject(0, chef, TestProtocol.PreviousChannel);
            messages.Inject(0, chef, OtherPatchChannel);
            Draw();
            Require(UiProbe.Hud == null && UiProbe.LocalFrame == null,
                "neither legacy nor other patch channels can start a session with a valid current payload");
            foreach (int length in new[] { 152, 172, 173, 175, 176, 179, 180, 181, 184, 185, 186, 188, 201, 208, 209, 210, 211,
                217, 218, 219, 233, 234, 235, 236, 237, 238, 299, 300, 301, 344, 345, 346, 368, 369, 370, 377, 378, 379, 380,
                400, 401, 402, 404, 405, 406, FrameBytes - 1, FrameBytes + 1 })
            {
                var legacy = new byte[length];
                Array.Copy(chef, legacy, Math.Min(length, chef.Length));
                messages.Inject(0, legacy);
                Draw();
                Require(UiProbe.Hud == null, $"a {length}-byte frame cannot update the chef HUD");
            }
            foreach (int invalid in new[] { 5, 10, 5 << 4, 26 << 8, 255 << 8, 4 << 16, 7 << 16, 91 << 16, 255 << 16, 118 << 24, 255 << 24, -1 })
                Reject(Wire(nameof(Frame.TaskProgress)), BitConverter.GetBytes(invalid), "unknown or reserved task progress bytes are rejected");
            Reject(Wire(nameof(Frame.Layout)), BitConverter.GetBytes(3079), "altar seven is invalid even within the last arrangement");
            Reject(Wire(nameof(Frame.Layout)), BitConverter.GetBytes(3080), "a 385th arrangement cannot enter the guest view");
            Reject(Wire(nameof(Frame.Job)), BitConverter.GetBytes((int)Job.Wildcard), "the draw-only wildcard cannot appear as a current skill");
            Reject(Wire(nameof(Frame.Job)), BitConverter.GetBytes((int)Job.Tarot + 1), "unknown jobs cannot start a guest session");
            Reject(Wire(nameof(Frame.Job)), BitConverter.GetBytes((int)Job.Mole), "a mole cannot be assigned without a matching owner");
            Reject(Wire(nameof(Frame.Cue)), BitConverter.GetBytes((int)Cue.Listening + 1), "unknown ability cues cannot open a guest session");
            Reject(Wire(nameof(Frame.WispActorPlusOne)), BitConverter.GetBytes(Chef.NetworkObjectId + 1), "the chef cannot be their own Wisp target");
            Reject(Wire(nameof(Frame.Struggle)), BitConverter.GetBytes(1), "a chef cannot have passenger struggle progress");
            foreach (byte presses in new byte[] { 0, 1, 3, 9, 29, 31, 32 })
                Reject(Setting(nameof(Tuning.FighterTugs)), new[] { presses }, "the fighter must need an even number of presses from two to thirty");
            foreach (int offset in new[] { Setting(nameof(Tuning.ScoutRest)), Setting(nameof(Tuning.SpiritRest)) })
                Reject(offset, new byte[] { 61 }, "a host cannot set a reserve refill delay longer than a minute");
            foreach (float cooldown in new[] { -1f, float.NaN, float.PositiveInfinity })
                Reject(Wire(nameof(Frame.Cooldown)), BitConverter.GetBytes(cooldown), "a negative or nonfinite cooldown cannot reach the HUD");
            Reject(Wire(nameof(Frame.Style)), BitConverter.GetBytes((int)ChefStyle.Gambler + 1), "unknown chef styles cannot open a guest session");
            Reject(Wire(nameof(Frame.Features)), new[] { unchecked((byte)~TaskFeatures.All) }, "reserved feature bits cannot open a role session");
            Reject(InDuel(nameof(DuelState.Phase)), new byte[] { 5 }, "an unknown duel phase cannot open a guest session");
            Reject(InDuel(nameof(DuelState.Chef)), BitConverter.GetBytes(1UL), "a cleared duel cannot retain a chef");
            Reject(InExile(nameof(ExileState.Kind)), new byte[] { 3 }, "an unknown challenge cannot open a guest session");
            Reject(InExile(nameof(ExileState.Seed)), BitConverter.GetBytes(1u), "a cleared exile cannot retain a random seed");
            Reject(Wire(nameof(Frame.GunRecallUntil)), BitConverter.GetBytes(501d), "a chef without the Gunslinger style cannot receive a gun recall deadline");
            foreach (byte invalid in new byte[] { 1, 3, 5, 7, 8, 255 })
                Reject(Wire(nameof(Frame.CageMultiplier)), new[] { invalid }, "an unsupported cage multiplier cannot open a guest session");
            Reject(Wire(nameof(Frame.Cloak)), new byte[] { 4 }, "an unknown cloak phase cannot open the guest session");
            foreach (int offset in new[] { Setting(nameof(Tuning.GlideSpeed)), Setting(nameof(Tuning.GlideSprint)) })
                Reject(offset, new byte[] { 101 }, "the server cannot send a movement bonus above 100 percent");
            foreach (byte cost in new byte[] { 0, 31 })
                Reject(Setting(nameof(Tuning.PuppetCost)), new[] { cost }, "the puppet cost must be between one and thirty percentage points");
            foreach (byte drain in new byte[] { 0, 51 })
                Reject(Setting(nameof(Tuning.PuppetDrainTenths)), new[] { drain }, "the puppet drain must be between one and fifty tenths");
            foreach (byte cooldown in new byte[] { 0, 4, 121 })
                Reject(Setting(nameof(Tuning.PuppetCd)), new[] { cooldown }, "the puppet cooldown must be between five and 120 seconds");
            foreach (var (field, value) in new[] { (nameof(Tuning.HuntSeconds), 1), (nameof(Tuning.HuntSeconds), 21),
                (nameof(Tuning.HuntSpeed), 4), (nameof(Tuning.HuntSpeed), 61), (nameof(Tuning.HuntPressure), 21) })
                Reject(Setting(field), new[] { (byte)value }, $"out-of-range hunt setting {field} {value}");
            Reject(Setting(nameof(Tuning.CloakCd)), new byte[] { 91 }, "the first new tuning byte rejects excessive cloak cooldown");
            Reject(Setting(nameof(Tuning.PatrolChaseTenths)), new byte[] { 9 }, "the chase speed cannot be below one");
            foreach (byte value in new byte[] { 0, 29, 181, 255 })
                Reject(Setting(nameof(Tuning.GunRecallCd)), new[] { value }, "the gun recall cooldown is limited to 30 through 180 seconds");
            foreach (var (field, min, max) in new[] { (nameof(Tuning.TarotCooldown), 10, 120), (nameof(Tuning.GambleRange), 2, 12),
                (nameof(Tuning.GambleSeconds), 2, 10), (nameof(Tuning.GambleCooldown), 15, 120) })
                foreach (int value in new[] { min - 1, max + 1 })
                    Reject(Setting(field), new[] { (byte)value }, $"out-of-range role setting {field} {value}");
            Reject(Wire(nameof(Frame.CarryBoost)), new byte[] { 36 }, "an invalid carry tier cannot start the guest session");
            var body = BitConverter.GetBytes(Runner.NetworkObjectId);
            Reject(Wire(nameof(Frame.PuppetActor)), body.Concat(body).ToArray(), "a puppet cannot wear itself");
            Reject(Wire(nameof(Frame.HuntTier)), new byte[] { 32 }, "a room with one chef cannot hold more than 31 caged rats");
            foreach (float injury in new[] { -2, -.1f, 1, 11.9f, 12.1f, float.NaN, float.PositiveInfinity })
                Reject(Wire(nameof(Frame.TrapMeters)), BitConverter.GetBytes(injury), "only the disabled, healthy and injured flags can open a session");
            foreach (double time in new[] { -1d, double.NaN, double.PositiveInfinity })
            {
                Reject(Wire(nameof(Frame.CueUntil)), BitConverter.GetBytes(time), "invalid listen deadlines cannot start a guest session");
                Reject(Wire(nameof(Frame.HiddenUntil)), BitConverter.GetBytes(time), "invalid breath deadlines cannot start a guest session");
                Reject(Wire(nameof(Frame.RotationAt)), BitConverter.GetBytes(time), "invalid rotation deadlines cannot start the guest session");
                Reject(Wire(nameof(Frame.CloakAt)), BitConverter.GetBytes(time), "invalid cloak deadlines cannot start the guest session");
                Reject(Wire(nameof(Frame.GoalLockUntil)), BitConverter.GetBytes(time), "invalid goal deadlines cannot start the guest session");
                Reject(Wire(nameof(Frame.HuntUntil)), BitConverter.GetBytes(time), "invalid hunt deadlines cannot start the guest session");
                Reject(Wire(nameof(Frame.GunRecallUntil)), BitConverter.GetBytes(time), "invalid gun recall deadlines cannot start the guest session");
            }
        });
        AsGuest(ordinary, messages =>
        {
            Require(UiProbe.Hud == $"match/None/None/{ordinary.NetworkObjectId}" && UiProbe.TaskProgress == 0,
                "ordinary rats also receive the disabled task state");
        }, beforeFrame: messages =>
        {
            foreach (var (field, value) in new[] { (nameof(Frame.WispActorPlusOne), BitConverter.GetBytes(ordinary.NetworkObjectId + 1)),
                (nameof(Frame.HiddenUntil), BitConverter.GetBytes(1d)) })
            {
                var invalid = (byte[])Snapshot(ordinary).Clone();
                value.CopyTo(invalid, Wire(field));
                messages.Inject(0, invalid);
                Draw();
                Require(UiProbe.LocalFrame == null, "an ordinary rat cannot identify itself as the Wisp or receive the chef's breath");
            }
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
        var anchor = UiProbe.ChefDouble();
        var stop = new Vector3(12, 2, 4);
        anchor.SetPositionAndRotation(stop, Quaternion.Euler(0, 315, 0));
        anchor.eulerAngles = new Vector3(0, 315);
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
        Require(Chef.Teleports == 1 && body.position == stop && !UiProbe.ChefDouble() &&
            UiProbe.Doubles == doubles + 1 && Almost(landed.Wait, 562 - Time.time),
            "the owner returns once to the robot's latest point without restarting cooldown");
        var starts = Effects(before, EffectKind.RecallStart);
        Require(starts.Length == 4 && starts.All(m => m.Cast.Yaw == 315 &&
            new Vector3(m.Cast.X, m.Cast.Y, m.Cast.Z) == stop) && Effects(before, EffectKind.RecallLand).Length == 4,
            "all guests receive the same frozen pose and repeated Shift does not duplicate the windup");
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
        byte[] placed = Effects(before, EffectKind.Scarecrow).Single(message => message.Id == 4).Bytes;
        byte[] start = Effects(before, EffectKind.RecallStart).Single(message => message.Id == 4).Bytes;
        byte[] land = Effects(before, EffectKind.RecallLand).Single(message => message.Id == 4).Bytes;
        AsGuest(Fighter, messages =>
        {
            messages.Inject(0, placed);
            messages.Inject(0, start);
            messages.Inject(0, land);
            Require(Chef.Teleports == 0, "the rat client cannot teleport another player's chef");
        });
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, placed);
            messages.Inject(0, land);
            Require(Chef.Teleports == 0, "a landing without the matching windup does not move a chef");
            messages.Inject(0, start);
            Chef.NetworkObjectId++;
            messages.Inject(0, land);
            Require(Chef.Teleports == 0, "a replacement chef cannot inherit the old object's pending return");
            Chef.NetworkObjectId--;
        });
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, placed);
            messages.Inject(0, start);
            messages.Inject(1, land);
            Require(Chef.Teleports == 0, "a peer cannot teleport the chef");
            messages.Inject(0, land);
            messages.Inject(0, land);
            Require(Chef.Teleports == 1 && body.position.x == 14, "the remote owner applies the host's landing point once");
        });

        EnterLobby(550);
        StartRound(551, OpeningDrill, ChefStyle.Scarecrow);
        before = Bus.Sent.Count;
        Request(4, 0);
        byte[] blockedPlacement = Effects(before, EffectKind.Scarecrow).Single(message => message.Id == 4).Bytes;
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
            messages.Inject(0, blockedPlacement);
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
        float life = Skill(nameof(Tuning.Scarecrow)).Value;
        Tick(592 + life);
        before = Bus.Sent.Count;
        input.sprint = true;
        Tick(592.125f + life);
        CheckWindow(before, EffectKind.RecallStart, 0, 592.625 + life);
        Tick(592.625f + life);
        Require(Chef.Teleports == 2 && Last(Chef).Wait == 622.25f - Time.time,
            "a return begun just before the decoy expires still finishes afterwards");
        Tick(622.25f);
        before = Bus.Sent.Count;
        input.sprint = true;
        Tick(622.5f);
        CheckCast(before, EffectKind.Scarecrow, Chef);
        Tick(622 + life);
        before = Bus.Sent.Count;
        input.sprint = true;
        Tick(622.5f + life);
        Require(Effects(before, EffectKind.RecallStart).Length == 0 && Chef.Teleports == 2 && Last(Chef).Wait == 652.5f - Time.time,
            "at the exact end of its life an expired scarecrow cannot be recalled");
    }

    private static void CheckRoomLimits()
    {
        SeatPlayers(12, 4);
        UnityEngine.Random.PickLast = true;
        EnterLobby(479);
        var shepherd = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", nameof(ChefStyle.Shepherd))];
        var hunter = (ConfigEntry<bool>)_advanced.Config.Items[("Chef", nameof(ChefStyle.Hunter))];
        var slots = (ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")];
        Require(JobDraw.Styles.All(style => StyleOption(style).Value) &&
            _advanced.Config.Items.Keys.Count(key => key.Section == "Chef") == 10,
            "the chef section binds eight enabled styles and two utilities");
        StyleOption(ChefStyle.Gambler).Value = JobSwitch(Job.Tarot).Value = false;
        StyleOption(ChefStyle.Gunslinger).Value = StyleOption(ChefStyle.Exile).Value = false;
        JobSwitch(Job.Wisp).Value = false;
        shepherd.Value = hunter.Value = false;
        if (_config == null)
        {
            JobSwitch(Job.Wildcard).Value = true;
            slots.Value = 9;
        }
        if (_config != null)
        {
            OpenTasksPage();
            Draw("恢复本页默认");
            BackToPage("职业与任务");
            BackToRules();
        }
        StartRound(479.5f);
        Require(Last(Chef).Style == ChefStyle.Cloak && Last(Chef).Wait == 0 && Last(Chef).Cloak == CloakPhase.None,
            "the selected cloak style starts visible");
        Request(4, 0);
        Tick(481);
        Request(4, 0);
        Tick(482.5f);
        Require(Last(Chef).Wait is > 7.95f and <= 8f && Last(Chef).Cooldown == 8 && Last(Chef).Cloak == CloakPhase.None,
            "cloak recovery stays at eight seconds in a twelve-rat room");
        AssignDrill(Game.RatControllers.Select(rat => Last(rat).Job).ToArray(), ChefStyle.Listen);
        Request(4, 0);
        Require(Last(Chef).Wait == 23 && Last(Chef).Cooldown == 23 && Last(Chef).Cue == Cue.Windup,
            "twelve rats set a 23-second cooldown for listening");
        Net.Disconnect(12);
        Game.RatControllers.RemoveAll(rat => rat.OwnerClientId == 12);
        Tick(483.5f);
        Require(Last(Chef).Phase == Phase.Match && Last(Chef).Wait == 22 && Last(Chef).Cooldown == 23,
            "dropping to eleven rats does not change the opening cooldown");
        SeatPlayers(15, 4);
        EnterLobby(483.875f);
        shepherd.Value = true;
        StartRound(484);
        Require(Last(Chef).Style == ChefStyle.Shepherd && Last(Chef).Layout != 0 &&
            Last(Chef).TaskProgress == 0 && Last(Chef).Wait == 0 && Last(Chef).Cooldown == 0,
            "a full room can draw Shepherd with default map rules and no cooldown");
        var frames = Game.RatControllers.Select(rat => Last(rat)).ToArray();
        var rotating = frames.Single(frame => frame.RotationAt > 0);
        var fixedJobs = frames.Where(frame => frame.RotationAt == 0).Select(frame => frame.Job).ToArray();
        Require(frames.Length == 15 && fixedJobs.Count(job => job == Job.None) == 6 &&
            RatJobs.All(job => fixedJobs.Count(role => role == job) == 1) && JobDraw.CanRepeat(rotating.Job),
            "a full room has eight fixed jobs, one rotating job and six ordinary rats");
        EnterLobby(484.25f);
        JobSwitch(Job.Wisp).Value = true;
        slots.Value = 10;
        StartRound(484.5f);
        frames = Game.RatControllers.Select(rat => Last(rat)).ToArray();
        var wisp = frames.Single(frame => frame.Job == Job.Wisp);
        Require(frames.Count(frame => frame.Job == Job.None) == 5 && wisp.RotationAt == 0 &&
            JobDraw.CanRepeat(frames.Single(frame => frame.RotationAt > 0).Job) &&
            Last(Chef).WispActorPlusOne == wisp.Actor + 1 && frames.All(frame => frame.WispActorPlusOne == wisp.Actor + 1),
            "the tenth slot admits one fixed Wisp while the wildcard borrows a repeatable skill");
        slots.Value = 9;
        JobSwitch(Job.Wisp).Value = false;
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
        Require(Last(1).Job == Job.None, "a lone rat cannot draw Magician or Puppeteer");
        EnterLobby(486.625f);
        JobSwitch(Job.Wildcard).Value = true;
        StartRound(486.75f);
        Require(Last(1).Job == Job.None && Last(1).RotationAt > 0, "a lone wildcard cannot borrow a teammate skill");
        JobSwitch(Job.Wildcard).Value = false;
        foreach (var job in RatJobs)
            JobSwitch(job).Value = true;
        shepherd.Value = hunter.Value = true;
        StyleOption(ChefStyle.Gunslinger).Value = StyleOption(ChefStyle.Exile).Value = true;
        StyleOption(ChefStyle.Gambler).Value = JobSwitch(Job.Tarot).Value = true;
        JobSwitch(Job.Wisp).Value = true;
        UnityEngine.Random.PickLast = false;
    }

    private static ConfigEntry<int> Skill(string name) => (ConfigEntry<int>)_advanced.Config.Items[("Skills", name)];

    // Restore the lobby values before acting so live effects must use the opening snapshot.
    private static void OpenWithSkills(Action open, params (string Key, int Value)[] options)
    {
        var previous = options.ToDictionary(option => option.Key, option => Skill(option.Key).Value);
        try
        {
            foreach (var (key, value) in options)
                Skill(key).Value = value;
            open();
        }
        finally
        {
            foreach (var pair in previous)
                Skill(pair.Key).Value = pair.Value;
        }
    }

    private static void CheckTricksterPresets()
    {
        var type = _advanced.GetType().Assembly.GetType("RatLab.Advanced.HostOptions", throwOnError: true);
        const string duration = nameof(Tuning.SixDecoyTenths);
        const string sprint = nameof(Tuning.SixDecoyBoostSeconds);
        void Check(int? savedDuration, int? savedBoost)
        {
            var config = new ConfigFile { SaveOnConfigSet = false };
            config.Saved[("Skills", "DecoyTenths")] = 25;
            config.Saved[("Skills", "Boost")] = 4;
            config.Saved[("Skills", "TricksterCd")] = 33;
            if (savedDuration is int durationTenths)
                config.Saved[("Skills", duration)] = durationTenths;
            if (savedBoost is int seconds)
                config.Saved[("Skills", sprint)] = seconds;

            Activator.CreateInstance(type, config);
            config.Save();
            ConfigEntry<int> Entry(string key) => (ConfigEntry<int>)config.Items[("Skills", key)];
            Require(Entry(duration).Value == (savedDuration ?? 30) && Entry(sprint).Value == (savedBoost ?? 3) &&
                Entry(duration).DefaultValue == 30 && Entry(sprint).DefaultValue == 3 && Entry("TricksterCd").Value == 33 &&
                !config.Items.ContainsKey(("Skills", "DecoyTenths")) && !config.Items.ContainsKey(("Skills", "Boost")) &&
                config.Saved[("Skills", "DecoyTenths")] is 25 && config.Saved[("Skills", "Boost")] is 4,
                $"current timers {savedDuration}/{savedBoost} load independently and leave obsolete entries untouched");
        }
        Check(null, null);
        Check(17, null);
        Check(null, 5);
        Check(22, 2);
        Check(100, 10);
    }

    private static void CheckSkillSettings()
    {
        CheckTricksterPresets();
        var defaults = Tuning.Defaults;
        Require(HostTimer("WatchTenths").Value == 6, "the host keeps alert time outside the per-frame skill payload");
        Require(defaults.Scarecrow == 15 && defaults.RecallWindupTenths == 8 && defaults.FighterTugs == 8 &&
            defaults.DuelStunTenths == 15,
            "the opening defaults keep the return windup, eight effective escape presses and a 1.5-second duel stun");
        var fields = typeof(Tuning).GetFields(BindingFlags.Instance | BindingFlags.Public);
        Require(defaults.GunRecallCd == 90 && defaults.SixDecoyTenths == 30 && defaults.SixDecoyBoostSeconds == 3 &&
            defaults.TarotCooldown == 30 && defaults.GambleRange == 6 && defaults.GambleSeconds == 6 && defaults.GambleCooldown == 30 &&
            defaults.WallCost == 25 && defaults.RotationSeconds == 30 && defaults.PuppetCd == 20 &&
            defaults.PuppetCost == 5 && defaults.PuppetDrainTenths == 10 && defaults.GlideSpeed == 25 && defaults.GlideSprint == 45 &&
            defaults.HuntSeconds == 20 && defaults.HuntSpeed == 25 && defaults.HuntPressure == 15 &&
            _advanced.Config.Items.Keys.Count(key => key.Section == "Skills") == fields.Length &&
            fields.All(field => Skill(field.Name).Value == (byte)field.GetValue(defaults)),
            "every tuning field binds independently to its default without obsolete keys");

        SeatPlayers(7, 0);
        EnterLobby(487);
        if (_config != null)
            CheckSkillPages();
        var custom = defaults;
        custom.FighterCd = 35;
        custom.FighterTugs = 6;
        custom.Stamina = 3;
        custom.ChefCd = 25;
        custom.PuppetCost = 30;
        custom.PuppetDrainTenths = 1;
        custom.PuppetCd = 120;
        custom.GlideSpeed = 0;
        custom.GlideSprint = 100;
        custom.HuntSeconds = 8;
        custom.HuntSpeed = 5;
        custom.HuntPressure = 0;
        void Configure(Tuning settings)
        {
            Skill(nameof(Tuning.FighterCd)).Value = settings.FighterCd;
            Skill(nameof(Tuning.FighterTugs)).Value = settings.FighterTugs;
            Skill(nameof(Tuning.Stamina)).Value = settings.Stamina;
            Skill(nameof(Tuning.ChefCd)).Value = settings.ChefCd;
            Skill(nameof(Tuning.PuppetCost)).Value = settings.PuppetCost;
            Skill(nameof(Tuning.PuppetDrainTenths)).Value = settings.PuppetDrainTenths;
            Skill(nameof(Tuning.PuppetCd)).Value = settings.PuppetCd;
            Skill(nameof(Tuning.GlideSpeed)).Value = settings.GlideSpeed;
            Skill(nameof(Tuning.GlideSprint)).Value = settings.GlideSprint;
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
        EscapeAfterPresses(fighter, 489, required: 6);
        var escaped = Last(fighter);
        Require(!fighter.IsHeldByChef && escaped.Tuning.Equals(custom) && escaped.Wait == 35 &&
            escaped.Cooldown == 35 && escaped.BoostUntil == 492,
            "the sixth press frees the fighter using the threshold and timers captured at match start");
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
        EscapeAfterPresses(fighter, 527.25f);
        Require(!fighter.IsHeldByChef && Last(fighter).Wait == 45 && Last(fighter).BoostUntil == 531.25,
            "the next match restores eight presses, the four-second burst and forty-five-second cooldown");
    }
}
