using System;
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
        CheckGlidePitch();
        CheckGlideCamera();
        CheckGuestGlide();
        CheckCagedScan();
        CheckScoutCloak();
        CheckPuppetView();
        CheckCloak();
        CheckRemoteCloak();
        CheckCloakLifetime();
        CheckObserverSwitch();
        CheckCloakSettings();
        CheckPuppet();
        CheckProps();
        CheckHeldDisconnect();
        CheckSpiritThreshold();
        CheckScoutRefill();
        CheckScoutCover();
    }

    // The chef's viewport also requires CanLocate. The active scan has its own visibility and reserve.
    private static void CheckScoutCover()
    {
        var assembly = _advanced.GetType().Assembly;
        var locate = assembly.GetType("RatLab.Advanced.RatStatus").GetMethod("CanLocate");
        var scan = assembly.GetType("RatLab.Advanced.LocalView")
            .GetMethod("Scouting", BindingFlags.Static | BindingFlags.NonPublic);
        bool Locatable() => (bool)locate.Invoke(null, new object[] { Runner, false });
        bool Scanning() => (bool)scan.Invoke(null, new object[] { Runner, null });
        void SetCover(Component cover)
        {
            Runner.EnteredObject = cover as RatEnterable;
            Runner.Teleport = cover as TeleportTube;
        }
        void Open()
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(2, 2);
            StartRound(Time.time + 1, new[] { Job.Scout, Job.None }, ChefStyle.Listen);
        }

        foreach (var cover in new Component[] { new RatEnterable(), new TeleportTube() })
        {
            Open();
            SetCover(cover);
            Runner.PressTaunt();
            double deadline = Net.ServerTime.Time + 4;
            Require(!Locatable() && Scanning() && Last(Runner).BoostUntil == deadline,
                $"a scout inside {cover.GetType().Name} cannot be located but can start a full scan");
            SetCover(null);
            Tick(Time.time + .5f);
            Require(Locatable() && Scanning() && Last(Runner).Energy == 3.5f && Last(Runner).BoostUntil == deadline,
                "leaving cover restores eligibility and keeps the scan that started inside");

            Open();
            Runner.PressTaunt();
            deadline = Net.ServerTime.Time + 4;
            Require(Locatable() && Scanning() && Last(Runner).BoostUntil == deadline, "a scout in the open starts a full scan");
            SetCover(cover);
            Tick(Time.time + .5f);
            var hidden = Last(Runner);
            Require(!Locatable() && Scanning() && hidden.BoostUntil == deadline && hidden.Energy == 3.5f,
                $"entering {cover.GetType().Name} blocks location while the scan keeps spending its reserve");
            SetCover(null);
            Tick(Time.time + .5f);
            var outside = Last(Runner);
            Require(Locatable() && Scanning() && outside.BoostUntil == deadline && outside.Energy == 3,
                "leaving cover mid-scan restores eligibility without refreshing the scan");
            SetCover(cover);
            Runner.PressTaunt();
            Require(!Scanning() && Last(Runner) is { BoostUntil: 0, Energy: 2.5f, Wait: 0, Cooldown: 6 },
                "a delivered taunt can close the hidden scan for the usual minimum cost");
            SetCover(null);
        }
    }

    private static void CheckSpiritThreshold()
    {
        // One extra 1/128 s leaves 3.9921875 s. Use binary fractions so the threshold is exact.
        bool previous = UiProbe.AllowSceneEffect;
        UiProbe.AllowSceneEffect = true;
        foreach (var (delay, extra) in new[] { (0, 0f), (0, .0078125f), (10, 0f), (10, .0078125f) })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(2, 0);
            OpenWithSkills(() => StartRound(Time.time + 1, new[] { Job.Medium, Job.None }, ChefStyle.Listen),
                ("medium.rest", delay));
            Runner.PressTaunt();
            float returned = Time.time + 12 + extra;
            Tick(returned);
            PressMedium(Runner.OwnerClientId);
            var body = Last(Runner);
            Require(Game.Ghosts.Count == 0 && body.Actor == Runner.NetworkObjectId && body.Energy == 4 - extra &&
                body.Cooldown == delay && body.Wait == (extra == 0 ? 0 : delay + 3 * extra),
                "the owner's refill delay blocks activation only when less than four seconds remain");
            Tick(returned);
            if (extra > 0)
            {
                int projections = UiProbe.Projections;
                Runner.PressTaunt();
                Tick(returned + delay);
                Require(Last(Runner).Energy == body.Energy && Last(Runner).Wait == 3 * extra && Last(Runner).Cooldown == 0,
                    "the refill begins at the configured boundary without granting the missing fraction early");
                Tick(returned + delay + 2 * extra);
                Runner.PressTaunt();
                Require(Game.Ghosts.Count == 0 && UiProbe.Projections == projections,
                    "neither a sub-threshold reserve nor an early retry creates a ghost");
                Tick(returned + delay + 3 * extra);
            }
            Runner.PressTaunt();
            var ghost = Last(Runner);
            Require(Game.Ghosts.Count == 1 && ghost.Actor == Game.Ghosts[0].NetworkObjectId &&
                ghost.Energy == 4 && ghost.Cooldown == 0 && ghost.BoostUntil == Net.ServerTime.Time + 4,
                "exactly four seconds allow another trip on the next input or the precise refill deadline");
            Tick(Time.time + .5f);
            PressMedium(Runner.OwnerClientId);
            Require(Game.Ghosts.Count == 0 && Last(Runner).Energy == 1 && Last(Runner).Wait == delay + 9 &&
                Last(Runner).Cooldown == delay, "the three-second minimum leaves one second and nine more seconds of refilling");
        }
        UiProbe.AllowSceneEffect = previous;
    }

    private static void CheckScoutRefill()
    {
        foreach (int delay in new[] { 0, 6, 12, 60 })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(2, 0);
            OpenWithSkills(() => StartRound(Time.time + 1, new[] { Job.Scout, Job.None }, ChefStyle.Listen),
                ("scout.rest", delay));
            Runner.PressTaunt();
            Tick(Time.time + .25f);
            Runner.PressTaunt();
            var ready = Snapshot(Runner);
            Require(Last(Runner) is { Energy: 2.5f, Wait: 0 } && Last(Runner).Cooldown == delay,
                "enough remaining scan time always permits a restart during a refill delay");
            Tick(Time.time);
            Runner.PressTaunt();
            Require(Last(Runner).BoostUntil == Net.ServerTime.Time + 2.5 && Last(Runner).Cooldown == 0,
                "the next input reopens the scan and removes the old inactive countdown");
            Tick(Time.time + .25f);
            Runner.PressTaunt();
            float stopped = Time.time;
            var waiting = Snapshot(Runner);
            Require(Last(Runner).Energy == 1 && Last(Runner).Wait == delay + 3 && Last(Runner).Cooldown == delay,
                "two short scans cost three seconds and need half a unit of refill after the selected delay");
            Tick(stopped + delay);
            Require(Last(Runner) is { Energy: 1, Wait: 3, Cooldown: 0 }, "a zero delay skips only the pause before refilling");
            Tick(stopped + delay + 1.5f);
            var refilling = Snapshot(Runner);
            Require(Last(Runner) is { Energy: 1.25f, Wait: 1.5f, Cooldown: 0 },
                "the refill rate remains one second per six seconds with every delay");
            Tick(stopped + delay + 2.984375f);
            int before = Bus.Sent.Count;
            Runner.PressTaunt();
            Require(Bus.Sent.Count == before && Last(Runner).BoostUntil == 0, "an almost full threshold cannot activate early");
            Tick(stopped + delay + 3);
            Runner.PressTaunt();
            Require(Last(Runner).Energy == 1.5f && Last(Runner).BoostUntil == Net.ServerTime.Time + 1.5,
                "an exact 1.5 seconds reopens the skill, including after a saved twelve-second delay");

            AsGuest(Runner, messages =>
            {
                Require(Decode<Frame>(UiProbe.LocalFrame).Cooldown == delay && UiProbe.Wait == 0,
                    "the guest receives the host refill delay independently of availability");
                messages.Inject(0, waiting);
                Draw();
                Require(Decode<Frame>(UiProbe.LocalFrame).Cooldown == delay && UiProbe.Wait == delay + 3,
                    "the next frame supplies both countdowns to the guest HUD");
                messages.Inject(0, refilling);
                Draw();
                Require(Decode<Frame>(UiProbe.LocalFrame).Cooldown == 0 && UiProbe.Wait == 1.5f && UiProbe.Energy == 1.25f,
                    "refilling with too little energy has a remaining wait but no startup delay");
            }, ready);
        }
    }

    private static void CheckHeldDisconnect()
    {
        SeatPlayers(4, 4);
        EnterLobby(1210);
        StartRound(1211, TugDrill, ChefStyle.Listen);
        StartHeldTug();
        Net.Disconnect(Fighter.OwnerClientId);
        RequireNoListeners(Fighter.HeldByVar.GetType(), Fighter.HeldByVar);
        Require(RatLab.API.Round.Active, "a remote player's departure does not stop the match");
    }

    // 平时跑动的镜头，低头 15 度，对应平飞。
    private static readonly Vector3 LevelView = new(0, -.258819f, .965926f);

    // The fixture's native step models gravity and stamina, not horizontal thrust.
    // AppliedStep therefore exposes exactly what the real movement prefix added before Move.
    private static void CheckGlideInput()
    {
        var input = InputController.instance;
        var jump = input.PlayerInput.actions["Jump"];
        var fast = _advanced.GetType().Assembly.GetType("RatLab.Advanced.Movement")
            .GetProperty("FastGlide", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        bool Fast() => (bool)fast.GetValue(null);
        var camera = GameCamera.instance.transform;
        var forward = camera.forward;
        camera.forward = LevelView;
        Vector3 Step(float vertical = -.1f, float airborne = .3f)
        {
            Runner.Velocity = default;
            Runner.Airborne(airborne, vertical);
            Runner.SprintAmountVar.Value = .5f;
            Runner.PhysicsTick();
            Draw();
            return Runner.CharacterController.AppliedStep;
        }

        // 连续飞到速度稳定，返回水平速度。
        float Cruise()
        {
            Runner.SimulateThrust = true;
            Runner.CharacterController.velocity = default;
            Runner.Airborne(.3f, -.1f);
            for (int i = 0; i < 400; i++)
            {
                Runner.SprintAmountVar.Value = .5f;
                Runner.PhysicsTick();
            }
            Draw();
            Runner.SimulateThrust = false;
            var velocity = Runner.CharacterController.velocity;
            Require(UiProbe.Gliding && Math.Abs(velocity.y + .6f) < .01f, "level flight settles at the chosen descent");
            return (float)Math.Sqrt(velocity.x * velocity.x + velocity.z * velocity.z);
        }

        Runner.IsSprinting = false;
        jump.Held = true;
        input.Move = new Vector3(1);
        Require(Step(airborne: .2f).x == 0 && !UiProbe.Gliding, "jump grace excludes glide acceleration");
        Require(Step(.03f).x == 0 && !UiProbe.Gliding, "holding jump during ascent gives no horizontal bonus");
        Step(-.005f);
        Require(UiProbe.Gliding, "the wing opens as soon as the rat starts falling");
        Require(Math.Abs(Cruise() - 4.25f) < .01f && !Fast() && Almost(Runner.SprintAmountVar.Value, .4964f),
            "level flight settles at 4.25 metres per second and charges 18 percent per second");
        var right = Runner.CharacterController.velocity;
        input.sprintHeld = true;
        Require(Math.Abs(Cruise() - 4.25f) < .01f && !Fast(), "holding sprint alone cannot bypass the native sprint gate");
        Runner.IsSprinting = true;
        Require(Math.Abs(Cruise() - 5.38f) < .01f && Fast() && Almost(Runner.SprintAmountVar.Value, .4924f),
            "sprint glide settles at 5.38 metres per second and pays both costs once");
        input.sprintHeld = false;
        Step();
        Require(UiProbe.Gliding && !Fast(), "releasing sprint slows the glide on the same step");
        Runner.IsSprinting = false;
        input.Move = new Vector3(-1);
        Cruise();
        var left = Runner.CharacterController.velocity;
        Require(right.x > 2.5f && Math.Abs(left.x + right.x) < .01f && Math.Abs(left.z - right.z) < .01f,
            "strafing settles on the view's diagonal on both sides");
        input.Move = default;
        Require(Math.Abs(Cruise() - 4.25f) < .01f && Runner.CharacterController.velocity.z > 4.2f,
            "a directionless glide keeps flying where it was going");
        input.Move = new Vector3(1);
        Runner.CharacterController.velocity = default;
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
        camera.forward = forward;
    }

    private static void CheckGlidePitch()
    {
        var input = InputController.instance;
        var camera = GameCamera.instance.transform;
        var body = Runner.CharacterController;
        var jump = input.PlayerInput.actions["Jump"];
        var saved = (input.Move, camera.forward, body.transform.position, Runner.InFirstPersonVar.Value);
        jump.Held = true;
        input.Move = Vector3.up;
        Runner.InFirstPersonVar.Value = true;
        Runner.SprintAmountVar.Value = .8f;
        Runner.Airborne(.4f, -.06f);
        body.SimulateMovement = true;
        camera.forward = new Vector3(0, -.8f, .6f);
        // The fixture can apply thrust in world axes. Zero stick isolates the wing and its drag correction.
        Runner.SimulateThrust = true;
        input.Move = default;
        body.velocity = new Vector3(0, -3f, 1.12f);
        Runner.Velocity = body.velocity * Time.fixedDeltaTime;
        for (int i = 0; i < 29; i++)
            Runner.PhysicsTick();
        Require(body.velocity.z > 4f && body.velocity.y < -3f, "a dive accelerates without the ordinary sink cap");
        float before = Runner.SprintAmountVar.Value;
        camera.forward = new Vector3(0, .6f, .8f);
        Runner.PhysicsTick();
        Require(body.velocity.y < -2f, "the pull cannot reverse the downward velocity instantly");
        for (int i = 1; i < 14; i++)
            Runner.PhysicsTick();
        Require(body.velocity.y > 1f && Almost(Runner.SprintAmountVar.Value, before - .0036f * 14),
            "a continuous dive and climb pays once on each actual flight step");
        camera.forward = LevelView;
        Runner.PhysicsTick();
        Require(body.velocity.y > 0 && Almost(Runner.SprintAmountVar.Value, before - .0036f * 15),
            "looking level during the pull keeps momentum and charges for the rise");
        body.Ceiling = true;
        body.Contact = CollisionFlags.Above;
        before = Runner.SprintAmountVar.Value;
        Runner.PhysicsTick();
        Require(Runner.Velocity.y == 0f && Runner.SprintAmountVar.Value > before,
            "a ceiling stops the pull-up without charging another glide");
        body.Ceiling = false;
        body.Contact = CollisionFlags.None;
        camera.forward = new Vector3(0, .6f, .8f);
        Runner.Airborne(.4f, -.06f);
        Runner.Velocity.z = 15f * Time.fixedDeltaTime;
        body.velocity = default;
        Runner.PhysicsTick();
        Require(body.velocity.y < 0f && body.velocity.z < .01f, "wall pressure cannot buy height");
        body.SimulateMovement = Runner.SimulateThrust = jump.Held = false;
        (input.Move, camera.forward, body.transform.position, Runner.InFirstPersonVar.Value) = saved;
        Runner.Velocity = body.velocity = default;
    }

    private static void CheckGlideCamera()
    {
        var input = InputController.instance;
        var jump = input.PlayerInput.actions["Jump"];
        var rig = GameCamera.instance;
        var view = rig.Cam;
        var saved = (input.Move, rig.transform.forward, Runner.InFirstPersonVar.Value, Time.deltaTime, view.fieldOfView,
            GameCanvas.instance.CurrentScreen, view.transform.rotation);
        var dive = new Vector3(0, -.866f, .5f);
        Time.deltaTime = Time.fixedDeltaTime;
        rig.SimulateFov = true;
        float Roll() => (view.transform.rotation * new Vector3(1)).y;
        void Frames(int count)
        {
            for (int i = 0; i < count; i++)
            {
                Runner.SprintAmountVar.Value = .8f;
                Runner.PhysicsTick();
                rig.LateUpdate();
            }
        }
        void Fly(bool first, Vector3 look, int count)
        {
            Runner.InFirstPersonVar.Value = first;
            Runner.CharacterController.velocity = default;
            Runner.Airborne(.4f, -.06f);
            jump.Held = Runner.SimulateThrust = true;
            input.Move = default;
            rig.transform.forward = look;
            Frames(count);
            Draw();
            Require(UiProbe.Gliding, "the camera fixture is actually gliding");
        }

        GameCanvas.instance.CurrentScreen = new GameScreen();
        Fly(first: false, LevelView, 400);
        Require(Math.Abs(view.fieldOfView - rig.RatFov) < .05f && Math.Abs(Roll()) < .001f, "level cruise leaves the stock view alone");
        input.Move = new Vector3(1);
        Frames(5);
        float right = Roll();
        Runner.PhysicsTick();
        Require(Roll() == 0f, "strafing is measured from an upright camera at every physics step");
        input.Move = default;
        Fly(first: false, LevelView, 400);
        input.Move = new Vector3(-1);
        Frames(5);
        Require(right < -.01f && Math.Abs(Roll() + right) < .001f && right > -.0872f, "the camera leans into turns on both sides, never past five degrees");
        Fly(first: false, dive, 300);
        Require(view.fieldOfView > rig.RatFov + 8f && view.fieldOfView <= rig.RatFov + 10f, "a fast dive widens the orbit view by up to ten degrees");
        float wide = view.fieldOfView;
        jump.Held = false;
        Frames(1);
        Require(view.fieldOfView < wide && view.fieldOfView > rig.RatFov, "folding eases the view back instead of snapping");
        Frames((int)Math.Ceiling(.2f / Time.deltaTime));
        Require(view.fieldOfView == rig.RatFov && Roll() == 0f, "the stock view is back within a fifth of a second");
        Fly(first: true, dive, 300);
        Require(view.fieldOfView > rig.FirstPersonRatFov + 4.5f && view.fieldOfView <= rig.FirstPersonRatFov + 6.01f,
            "first person widens by up to six degrees without feeding back into the stock easing");
        GameCanvas.instance.CurrentScreen = new PauseScreen();
        Frames(1);
        Require(Math.Abs(view.fieldOfView - rig.FirstPersonRatFov) < .05f, "opening the menu removes the glide view on the same frame");
        GameCanvas.instance.CurrentScreen = new GameScreen();
        Fly(first: false, dive, 300);
        Runner.Grab(Chef);
        Frames(1);
        Require(view.fieldOfView == rig.RatFov && Roll() == 0f, "being held removes the glide view on the same frame");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        rig.SimulateFov = Runner.SimulateThrust = jump.Held = false;
        (input.Move, rig.transform.forward, Runner.InFirstPersonVar.Value, Time.deltaTime, view.fieldOfView,
            GameCanvas.instance.CurrentScreen, view.transform.rotation) = saved;
        Runner.Velocity = Runner.CharacterController.velocity = default;
    }

    private static void CheckGuestGlide()
    {
        EnterLobby(921);
        Skill("glider.glide-speed").Value = 10;
        Skill("glider.glide-sprint").Value = 0;
        StartRound(922, new[] { Job.Scout, Job.Glider, Job.None, Job.None }, ChefStyle.Listen);
        Skill("glider.glide-speed").Value = 25;
        Skill("glider.glide-sprint").Value = 45;
        var camera = GameCamera.instance.transform;
        var forward = camera.forward;
        camera.forward = new Vector3(0, -.8f, .6f);
        InputController.instance.PlayerInput.actions["Jump"].Held = true;
        Runner.Airborne(.4f, -.06f);
        Runner.SprintAmountVar.Value = .5f;
        Runner.PhysicsTick();
        Draw();
        Require(!UiProbe.Gliding && Almost(Runner.Velocity.y, -.065f) && Runner.SprintAmountVar.Value > .5f,
            "a former glider now playing scout cannot dive or spend wing stamina");
        InputController.instance.PlayerInput.actions["Jump"].Held = false;
        camera.forward = forward;
        AsGuest(Fighter, messages =>
        {
            var input = InputController.instance;
            input.PlayerInput.actions["Jump"].Held = true;
            input.sprintHeld = Fighter.IsSprinting = true;
            Fighter.Airborne(.3f, -.1f);
            Fighter.SimulateThrust = true;
            camera.forward = LevelView;
            for (int i = 0; i < 400; i++)
            {
                Fighter.SprintAmountVar.Value = .5f;
                Fighter.PhysicsTick();
            }
            Fighter.SimulateThrust = false;
            var cruise = Fighter.CharacterController.velocity;
            Require(Math.Abs(Math.Sqrt(cruise.x * cruise.x + cruise.z * cruise.z) - 4.54) < .01,
                "the remote glide uses the server's opening bonuses even after a settings edit");
            camera.forward = new Vector3(0, -.8f, .6f);
            Fighter.CharacterController.velocity = new Vector3(0, -3f, 1.12f);
            Fighter.PhysicsTick();
            Require(Fighter.Velocity.y < -.04f, "the guest glider can dive without a practice room");
            camera.forward = forward;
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
        Runner.PressTaunt();
        Require(Last(Runner).BoostUntil == 927 && UiProbe.ScoutVision, "scouting is active before cage entry");
        Runner.Grab(Chef);
        Require(Runner.IsHeldByChef && Last(Runner).BoostUntil == 927 && !UiProbe.ScoutVision,
            "pickup interrupts local scout sight while the previous active frame is still current");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Runner.caged = true;
        Require(Last(Runner).BoostUntil == 0 && !UiProbe.ScoutVision,
            "local vision stops before the first server update in the cage");
        Tick(923.25f);
        var stopped = Last(Runner);
        Require(stopped.BoostUntil <= Time.time && stopped.Energy == 2.5f && stopped.Wait == 0 && stopped.Cooldown == 6,
            "cage entry closes the scan and starts the delay after its minimum spend");
        Runner.PressTaunt();
        Require(Last(Runner).BoostUntil == 0 && Last(Runner).Energy == 2.5f,
            "being ready never bypasses a closed cage");
        Runner.caged = false;
        Tick(923.5f);
        Runner.PressTaunt();
        Require(Last(Runner).BoostUntil == 926 && Last(Runner).Energy == 2.5f && UiProbe.ScoutVision,
            "release permits reusing the remainder without refreshing to a full reserve");
        Runner.RatStateVar.Value = RatController.RatState.Stunned;
        Require(Last(Runner).BoostUntil == 926 && !UiProbe.ScoutVision,
            "stun interrupts local scout sight before the host settles the second glance");
        Tick(923.75f);
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        Require(Last(Runner) is { BoostUntil: 0, Energy: 1, Wait: 9, Cooldown: 6 },
            "an interrupted second glance is charged exactly once");
    }

    private static void PressUse(float time)
    {
        InputController.instance.use = true;
        Tick(time);
        Draw();
        InputController.instance.use = false;
    }

    private static void ShiftAt(float time)
    {
        InputController.instance.sprint = true;
        Tick(time);
        if (InputController.instance.sprint)
            Draw();
        InputController.instance.sprint = false;
    }

    private static void PressCloak(ulong id) =>
        Bus.Inject(id, PressPacket(RoleKeys.Of(ChefStyle.Cloak), Time.time, default, Vector3.forward));

    private static byte[] RevealPacket() =>
        System.BitConverter.GetBytes(_epoch).Concat(new[] { (byte)Message.Send })
            .Concat(System.BitConverter.GetBytes(RoleKeys.Of(ChefStyle.Cloak)))
            .Concat(new byte[] { 1 }).ToArray();

    private static void CheckScoutCloak()
    {
        var gate = _advanced.GetType().Assembly.GetType("RatLab.Advanced.LocalView")
            .GetMethod("Scouting", BindingFlags.Static | BindingFlags.NonPublic);
        bool Active(RatController rat) => (bool)gate.Invoke(null, new object[] { rat, null });
        SeatPlayers(4, 4);
        EnterLobby(925);
        StartRound(926, new[] { Job.Scout, Job.None, Job.None, Job.None }, ChefStyle.Cloak);
        PressCloak(Chef.OwnerClientId);
        Require(!Active(Runner), "an idle scout has no special sight during cloak entry");
        Runner.PressTaunt();
        Require(Last(Runner).Cloak == CloakPhase.Entering && Active(Runner) && !Active(Fighter),
            "only the active scout sees the entering chef");
        Tick(927.5f);
        Require(Last(Runner).Cloak == CloakPhase.Hidden && Active(Runner), "the scout retains sight at zero opacity");
        Runner.caged = true;
        Require(!Active(Runner), "a cage blocks the silhouette even before the next personal frame");
        Runner.caged = false;
        PressCloak(Chef.OwnerClientId);
        Require(Last(Runner).Cloak == CloakPhase.Leaving && Active(Runner), "the scout sees the entire exit transition");
        Tick(927.75f);
        Runner.PressTaunt();
        Require(!Active(Runner) && Last(Runner).Cloak == CloakPhase.Leaving,
            "stopping scout sight leaves the chef's cloak untouched");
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
        AudioProbe.Clear();
        var camera = GameCamera.instance;
        var originalPosition = camera.transform.position;
        camera.transform.position = body.position;
        int alerts = Game.alerts.Count;
        int moves = UiProbe.Moves;
        int sent = Bus.Sent.Count;
        Require(Last(Chef).Cloak == CloakPhase.None && door.CanBeInteractedBy(Chef) && AudioProbe.Matches(false),
            "the visible chef starts with native sound and an available cage prompt");
        CheckCloakMovement(1f);
        PressUse(930.125f);
        Require(Last(Chef).Cloak == CloakPhase.None && AudioProbe.Beats(0),
            "the ordinary use key cannot initiate a cloak while visible");
        var item = Chef.HoldCheese(930);
        ShiftAt(930.25f);
        Require(Last(Chef).Cloak == CloakPhase.None && Last(Chef).Wait == 0 && AudioProbe.Beats(0),
            "a chef holding food cannot enter cloak or spend cooldown");
        item.Drop(Chef);
        door.StartInteract(Chef);
        ShiftAt(931);
        var entering = Last(Chef);
        Require(entering.Cloak == CloakPhase.Entering && entering.CloakActor == Chef.NetworkObjectId && entering.CloakAt == 931 &&
            entering.Wait == 0 && Game.RatControllers.All(rat => Last(rat).Cloak == CloakPhase.Entering &&
                Last(rat).CloakActor == entering.CloakActor && Last(rat).CloakAt == entering.CloakAt),
            "all recipients receive the chef actor and the same start time without a cooldown");
        Draw();
        Require(AudioProbe.Beats(1) && AudioProbe.Chimes[0] == body.position && camera.Screenshake == 0 &&
            !door.CanBeInteractedBy(Chef), "one spatial chime starts at the chef without adding camera shake");
        CheckCloakRestrictions(CloakPhase.Entering, 1f);
        ShiftAt(931.734375f);
        Require(Last(Chef).CloakAt == 931 && AudioProbe.Beats(1), "a repeated press cannot restart entry or play a beat early");
        body.position.x += .125f;
        Chef.MovementStateVar.Value = ChefMovementState.Crouching;
        GameCanvas.instance.SetScreen<PauseScreen>();
        Tick(931.75f);
        Draw();
        Draw();
        Require(UiProbe.Hud == null && UiProbe.CloakPhase == (int)CloakPhase.Entering &&
            AudioProbe.Beats(2) && AudioProbe.Chimes[1] == body.position,
            "the second spatial chime follows even a crouched chef while the skill bar is hidden");
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        GameCanvas.instance.SetScreen<GameScreen>();
        Tick(932.484375f);
        CheckCloakMovement(1f);
        Require(Last(Chef).Cloak == CloakPhase.Entering, "entry cannot finish before 1.5 seconds");
        Tick(932.5f);
        Require(Last(Chef).Cloak == CloakPhase.Hidden && Last(Chef).Wait == 0 && AudioProbe.Beats(2),
            "entry completes after two beats without a third chime");
        CheckCloakRestrictions(CloakPhase.Hidden, 1.3f);
        door.Advance(.8f);
        Require(!door.IsTimingVar.Value && UiProbe.Moves == moves && Last(Chef).MoveWait == 0,
            "a hold started before cloaking cannot complete a cage move while hidden");
        Chef.MovementStateVar.Value = ChefMovementState.Prone;
        Tick(932.625f);
        Tick(933.375f);
        Require(Last(Chef).HiddenUntil == 0 && !UiProbe.Hidden(Chef.NetworkObjectId, Time.time),
            "lying prone cannot stack breath with cloak");
        Chef.MovementStateVar.Value = ChefMovementState.Default;
        Tick(970);
        Require(Last(Chef).Cloak == CloakPhase.Hidden && Last(Chef).Wait == 0 && AudioProbe.Beats(2),
            "remaining hidden for an extended interval neither exits nor repeats the chimes");
        PressUse(971);
        Require(Last(Chef).Cloak == CloakPhase.Leaving && Last(Chef).CloakAt == 971 &&
            AudioProbe.Beats(3), "the native use key starts the three-chime exit only after full concealment");
        CheckCloakRestrictions(CloakPhase.Leaving, 1.3f);
        Tick(971.25f);
        CheckCloakMovement(.7461591f);
        Tick(971.484375f);
        Require(AudioProbe.Beats(3), "the second exit chime waits until 0.5 seconds");
        ShiftAt(971.5f);
        CheckCloakMovement(.35f);
        Require(Last(Chef).CloakAt == 971 && AudioProbe.Beats(4), "a repeated press cannot restart the exit sequence");
        PressUse(971.984375f);
        Require(Last(Chef).Cloak == CloakPhase.Leaving && AudioProbe.Beats(4), "the third exit chime cannot play early");
        Tick(972);
        Draw();
        CheckCloakMovement(.35f);
        Require(AudioProbe.Beats(5), "the third exit chime sounds at one second");
        Tick(972.375f);
        CheckCloakRestrictions(CloakPhase.Leaving, .39814815f);
        Tick(972.484375f);
        Require(Last(Chef).Cloak == CloakPhase.Leaving && Last(Chef).Wait == 0 && AudioProbe.Beats(5),
            "three exit chimes leave interaction blocked for the full 1.5 seconds");
        Time.time = 972.5f;
        CheckCloakMovement(1f);
        CheckRestoredInteractions();
        Tick(Time.time);
        var visible = Last(Chef);
        Require(visible.Cloak == CloakPhase.None && visible.CloakActor == Chef.NetworkObjectId && visible.CloakAt == 971 &&
            Game.RatControllers.All(rat => Last(rat).Cloak == CloakPhase.None && Last(rat).CloakActor == 0 && Last(rat).CloakAt == 0) &&
            visible.Wait == 8 &&
            visible.Cooldown == 8 && AudioProbe.Matches(false) && UiProbe.CloakPhase == 0 && AudioProbe.Beats(5) &&
            camera.Screenshake == 0, "visibility restores interaction and starts the eight-second cooldown after the third chime");
        camera.transform.position = originalPosition;
        Require(Game.alerts.Count == alerts && Bus.Sent.Skip(sent).All(packet => Is<StateMessage>(packet.Bytes)),
            "cloaking sends no separate casts or task alerts");
        ShiftAt(972.625f);
        CheckCloakMovement(1.1880787f);
        Tick(973);
        CheckCloakMovement(1.5f);
        Runner.Grab(Chef);
        Require(Runner.IsHeldByChef, "the visible chef can grab during the burst");
        CheckCloakMovement(1.5f);
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        Tick(973.375f);
        CheckCloakMovement(1.462963f);
        Tick(973.5f);
        CheckCloakMovement(1f);
        Tick(974);
        Require(Last(Chef).CloakAt == 0 && Last(Chef).CloakActor == 0 && Last(Chef).Wait > 0,
            "the chef's private burst timestamp clears while the cooldown continues");
        Tick(980.4375f);
        Require(Last(Chef).Cloak == CloakPhase.None && Last(Chef).Wait > 0 && AudioProbe.Beats(5),
            "retrying during cooldown cannot start a new sound sequence");
        Tick(981.25f);
        ShiftAt(981.28125f);
        PressUse(981.3125f);
        Require(Last(Chef).Cloak == CloakPhase.Entering && Last(Chef).CloakAt == 981.28125 &&
            AudioProbe.Beats(6), "Shift starts one new beat after cooldown and Use cannot cut entry short");
        Tick(982.8125f);
        ShiftAt(982.875f);
        Require(Last(Chef).Cloak == CloakPhase.Leaving, "Shift remains available as a second exit control");
    }

    private static void CheckCloakRestrictions(CloakPhase phase, float factor)
    {
        CheckCloakMovement(factor);
        int calls = Chef.ProcessedTargets;
        Chef.PossibleInteractables.Add(Game.RatCage.CageDoorInteractable);
        Chef.Interact();
        Require(Chef.ProcessedTargets == calls && Chef.PossibleInteractables.Count == 0 &&
            UiProbe.CloakActor == Chef.NetworkObjectId && UiProbe.CloakPhase == (int)phase && AudioProbe.Matches(phase == CloakPhase.Hidden),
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

    private static void CheckCloakSettings()
    {
        foreach (bool fastEntry in new[] { true, false })
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(8, 0);
            Chef.NetworkObjectId = 0;
            // Use the real draw to retain the eight-rat carrying bonus.
            var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
            foreach (var style in JobDraw.Styles)
                StyleOption(style).Value = style == ChefStyle.Cloak;
            OpenWithSkills(() => StartRound(Time.time + 1),
                ("cloak.cooldown", fastEntry ? 0 : 90),
                ("cloak.enter", fastEntry ? 4 : 40),
                ("cloak.exit", fastEntry ? 50 : 6),
                ("cloak.slow", fastEntry ? 95 : 0),
                ("cloak.speed", fastEntry ? 100 : 0));
            foreach (var pair in styles)
                StyleOption(pair.Key).Value = pair.Value;
            float start = Time.time;
            PressShift();
            Tick(start + (fastEntry ? .390625f : 3.984375f));
            Require(Last(Chef).Cloak == CloakPhase.Entering, "the configured entry cannot end early");
            CheckCloakMovement(1f);
            Tick(start + (fastEntry ? .40625f : 4));
            Require(Last(Chef).Cloak == CloakPhase.Hidden, "the chef reaches the configured entry deadline");
            CheckCloakMovement(fastEntry ? 2f : 1f);
            PressShift();
            float exit = Time.time;
            Tick(exit + (fastEntry ? 2.5f : .3125f));
            Require(Last(Chef).Cloak == CloakPhase.Leaving, "exit duration is independent of entry");
            CheckCloakMovement(fastEntry ? .05f : 1f);
            Tick(exit + (fastEntry ? 5 : .609375f));
            var frame = Last(Chef);
            Require(frame.Cloak == CloakPhase.None && frame.CloakAt == exit && frame.CloakActor == 0 &&
                frame.Cooldown == (fastEntry ? 0 : 90) && Almost(frame.Wait, fastEntry ? 0 : 89.990625f),
                "body zero gets a private burst with the configured recovery from the precise exit deadline");
            Tick(exit + (fastEntry ? 5.5f : 1.125f));
            Runner.Grab(Chef);
            Require(Runner.IsHeldByChef && Last(Chef).CarryBoost > 0, "the burst overlaps the large-room carry bonus");
            CheckCloakMovement(1.5f);
            Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
            PressShift();
            Require(Last(Chef).Cloak == (fastEntry ? CloakPhase.Entering : CloakPhase.None),
                "only zero cooldown allows an immediate new entry during the burst");
            CheckCloakMovement(fastEntry ? 1f : 1.5f);
        }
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
        jobs[1] = Job.Scout;
        StartRound(991, jobs, ChefStyle.Cloak);
        Require(Last(Chef).Cloak == CloakPhase.None && AudioProbe.Matches(false), "a remote chef also starts visible");
        Runner.Grab(Chef);
        PressCloak(4);
        Require(Runner.IsHeldByChef && Last(Chef).Cloak == CloakPhase.None && Last(Chef).Wait == 0,
            "the host refuses a remote cloak request while carrying a rat");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        AudioProbe.Clear();
        var camera = GameCamera.instance;
        var previousPosition = camera.transform.position;
        var previousRotation = camera.transform.rotation;
        var feet = Chef.CharacterController.bounds.center;
        feet.y = Chef.CharacterController.bounds.min.y;
        camera.transform.position = feet + Vector3.up * 2.5f;
        Fighter.PressTaunt();
        Require(Last(Fighter).Job == Job.Scout && Last(Fighter).BoostUntil > 994.5,
            "the remote scout is scanning across both cloak transitions");
        PressCloak(4);
        var entering = Snapshot(Chef);
        var enteringRat = Snapshot(Fighter);
        PressCloak(4);
        Draw();
        Require(Last(Chef).CloakAt == 991 && Last(Runner).Cloak == CloakPhase.Entering &&
            AudioProbe.Beats(1) && AudioProbe.Matches(false),
            "the rat host gets one entry chime while movement and proximity cues stay native");
        Require(camera.Screenshake == 0 && SameAim(camera.transform.rotation, previousRotation),
            "a nearby entry chime cannot rotate or shake the camera");
        CheckHostRestrictions(CloakPhase.Entering);
        UiProbe.AllowSceneEffect = true;
        Runner.PressTaunt();
        Draw();
        Require(Game.GetControlledPlayerController() is GhostController && AudioProbe.Beats(1) &&
            AudioProbe.Matches(false), "a medium changing bodies during entry keeps native footsteps and no repeated chime");
        InputController.instance.taunt = true;
        Tick(991.375f);
        Draw();
        Require(Runner.IsControlled && Game.Ghosts.Count == 0, "cloak does not interfere with a medium returning to its body");
        Tick(992.5625f);
        var hidden = Snapshot(Chef);
        var hiddenRat = Snapshot(Fighter);
        Require(Last(Chef).Cloak == CloakPhase.Hidden && Last(Chef).Wait == 0 &&
            AudioProbe.Beats(1) && AudioProbe.Matches(true),
            "a delayed update skips a missed chime without ending cloak or starting cooldown");
        Require(camera.Screenshake == 0, "full concealment adds no shake or delayed chime");
        CheckHostRestrictions(CloakPhase.Hidden);
        var item = new PickUpInteractable();
        item.PickupServerRpc(new(Fighter), Fighter.OwnerClientId);
        Require(item.HeldBy == Fighter, "a hidden chef never disables another player's pickups");
        item.Drop(Fighter);
        Tick(993);
        PressCloak(4);
        var leaving = Snapshot(Chef);
        var leavingRat = Snapshot(Fighter);
        PressCloak(4);
        Require(Last(Chef).Cloak == CloakPhase.Leaving && Last(Chef).CloakAt == 993 && Last(Chef).Wait == 0,
            "the host refuses another remote press while leaving cloak");
        CheckHostRestrictions(CloakPhase.Leaving);
        Tick(994.5f);
        var visible = Snapshot(Chef);
        Require(Last(Chef).Cloak == CloakPhase.None && Last(Chef).Cooldown == 8 &&
            Last(Chef).CloakAt == 993 && Last(Chef).CloakActor == Chef.NetworkObjectId &&
            Last(Fighter).CloakAt == 0 && Last(Fighter).CloakActor == 0 && Last(Chef).Wait == 8 && AudioProbe.Matches(false),
            "only the remote chef gets the burst origin as the eight-second cooldown begins");
        Time.time = 1002.4375f;
        PressCloak(4);
        Require(Last(Chef).Cloak == CloakPhase.None, "the host rejects a remote retry just before cooldown ends");
        Time.time = 1002.5f;
        PressCloak(4);
        Require(Last(Chef).Cloak == CloakPhase.Entering && Last(Chef).CloakAt == Time.time,
            "the host accepts a new cloak after the full cooldown");
        // RPCs can arrive after a phase deadline but before the host's next Update.
        Time.time = 1004;
        PressCloak(4);
        Require(Last(Chef).Cloak == CloakPhase.Leaving && Last(Chef).CloakAt == Time.time,
            "a remote press just after the entry deadline can reveal without an intervening update");
        Time.time = 1005.5f;
        PressCloak(4);
        Tick(1005.5625f);
        Require(Last(Chef).Cloak == CloakPhase.None && Last(Chef).Wait is > 7.9f and <= 8f,
            "a remote press at the exit deadline cannot bypass the cooldown");
        Time.time = 1013.5f;
        PressCloak(4);
        Require(Last(Chef).Cloak == CloakPhase.Entering, "remote concealment is available after cooldown");
        Net.Disconnect(4);
        Tick(1014);
        Require(Chef.IsSpawned && Last(Runner).Cloak == CloakPhase.None && AudioProbe.Matches(false),
            "a disconnected chef stops affecting rats before the old controller despawns");

        // Reconnect to each endpoint with the packets recorded before the departure.
        Time.time = 991;
        AsGuest(Chef, messages =>
        {
            ShiftAt(991.25f);
            Chef.PossibleInteractables.Add(Game.RatCage.CageDoorInteractable);
            Chef.Interact();
            Require(messages.Sent.Count == 0 && Chef.PossibleInteractables.Count == 0,
                "the remote owner cannot interact or send extra commands while entering");
            Time.time = 992.5625f;
            messages.Inject(0, hidden);
            PressUse(993);
            var stop = messages.Sent.Single();
            Require(stop.Id == 0 && stop.Bytes.SequenceEqual(RevealPacket()),
                "a hidden guest pressing Use sends exactly one reveal signal to leave");
            messages.Inject(0, leaving);
            ShiftAt(993.5f);
            Require(messages.Sent.Count == 1 && AudioProbe.Matches(false), "native steps resume at reveal without interrupting the transition");
            Time.time = 994.125f;
            messages.Inject(0, leaving);
            Time.time = 994.5f;
            Require(AudioProbe.Matches(false), "the server deadline restores sound before the next packet");
            messages.Inject(0, visible);
            Chef.PossibleInteractables.Add(Game.RatCage.CageDoorInteractable);
            Chef.Interact();
            Require(Chef.ProcessedTargets == 1, "a visible remote owner can interact again");
            Tick(995);
            CheckCloakMovement(1.5f);
            Tick(995.5f);
            CheckCloakMovement(1f);
        }, entering);

        // Withhold the phase-completion packets. The synchronized deadline still applies to input.
        Time.time = 991;
        AsGuest(Chef, messages =>
        {
            Time.time = 992;
            messages.Inject(0, entering);
            PressUse(992.484375f);
            CheckCloakMovement(1f);
            Require(messages.Sent.Count == 0, "Use cannot reveal during the final fraction of entry");
            PressUse(992.5f);
            CheckCloakMovement(1.3f);
            Require(messages.Sent.Count == 1, "Use can reveal at the entry deadline before the hidden packet arrives");
            Time.time = 994.125f;
            messages.Inject(0, leaving);
            ShiftAt(994.375f);
            CheckCloakMovement(.39814815f);
            Require(messages.Sent.Count == 1, "Shift cannot cloak during the final fraction of exit");
            Tick(994.5f);
            CheckCloakMovement(1f);
            Tick(995);
            CheckCloakMovement(1.5f);
            messages.Inject(0, visible);
            ShiftAt(995.0625f);
            CheckCloakMovement(1.5f);
            Require(messages.Sent.Count == 1 && AudioProbe.Matches(false),
                "the visible guest restores footsteps but cannot spend another cloak during cooldown");
            Tick(995.5f);
            CheckCloakMovement(1f);
        }, entering);

        // The observer can see the scout outline throughout. Suppression starts at full concealment
        // even before the hidden packet arrives and ends on the very first revealing frame.
        Time.time = 991;
        AsGuest(Fighter, messages =>
        {
            var music = new MusicPlayer();
            void CheckThreat(byte[] state, float now, bool silent)
            {
                Time.time = now;
                if (state != null)
                    messages.Inject(0, state);
                Draw();
                music.Update();
                var frame = Decode<Frame>(UiProbe.LocalFrame);
                Require(frame.Job == Job.Scout && frame.BoostUntil > now && music.DistanceToChef == 2f &&
                    music.RatMusic.Distance == (silent ? 1000f : 2f) && music.RatMusic.Seen == (silent ? 0f : 1f) &&
                    music.RatMusic.DistanceInstant == silent && music.RatMusic.SeenInstant == silent &&
                    music.OtherSound.Distance == 2f && music.OtherSound.Seen == 1f && music.Scare != silent &&
                    AudioProbe.Matches(silent),
                    "scanning changes neither the cloak audio window nor unrelated emitter parameters");
            }
            CheckThreat(enteringRat, 991, false);
            CheckThreat(enteringRat, 992.484375f, false);
            CheckThreat(null, 992.5f, true);
            CheckThreat(hiddenRat, 992.5625f, true);
            CheckThreat(leavingRat, 993, false);
            CheckThreat(leavingRat, 994.484375f, false);
            CheckThreat(null, 994.5f, false);
        }, enteringRat);

        AudioProbe.Clear();
        camera.transform.position = feet + Vector3.up * 6f;
        Time.time = 991.8125f;
        AsGuest(Fighter, messages =>
        {
            messages.Inject(0, enteringRat);
            Draw();
            Require(AudioProbe.Beats(1) && AudioProbe.Matches(false) && camera.Screenshake == 0,
                "a late distant recipient receives one beat without screen shake on duplicate frames");
            Time.time = 992.5625f;
            messages.Inject(0, hiddenRat);
            Draw();
            Require(AudioProbe.Beats(1) && UiProbe.CloakPhase == (int)CloakPhase.Hidden && AudioProbe.Matches(true),
                "the guest receives hidden state without a delayed entry chime");
            Chef.NetworkObjectId++;
            Require(AudioProbe.Matches(false), "a replacement chef cannot inherit the old body's audio suppression");
            Chef.NetworkObjectId--;
            camera.transform.position = feet + Vector3.up * 1.25f;
            Time.time = 993;
            messages.Inject(0, leavingRat);
            Draw();
            Draw();
            Require(AudioProbe.Beats(2) && AudioProbe.Matches(false) && camera.Screenshake == 0,
                "the nearby guest receives exactly one localized exit chime without extra shake");
            Game.CurrentGameState.Value = GameState.InLobby;
            Require(AudioProbe.Matches(false) && UiProbe.CloakPhase == 0,
                "leaving the world immediately removes the audio filter and releases the cloak view");
            Tick(993.625f);
            Draw();
            Require(AudioProbe.Beats(2) && camera.Screenshake == 0,
                "an unfinished sequence cannot play or shake the camera in the lobby");
        }, enteringRat);
        camera.transform.position = previousPosition;
        AudioProbe.Clear();
    }

    private static void CheckCloakLifetime()
    {
        SeatPlayers(4, 0);
        EnterLobby(1020);
        Chef.NetworkObjectId = 0;
        StartRound(1021, OpeningDrill, ChefStyle.Cloak);
        ShiftAt(1021.125f);
        Tick(1022.625f);
        Require(Last(Chef).Cloak == CloakPhase.Hidden && Last(Runner).CloakActor == 0 && AudioProbe.Matches(true),
            "a valid network object zero can cloak without being confused with an empty frame");
        Chef.NetworkObjectId = 501;
        CheckRestoredInteractions();
        Tick(1022.6875f);
        Require(Last(Chef).Actor == 501 && Last(Chef).Cloak == CloakPhase.None && Last(Runner).Cloak == CloakPhase.None &&
            AudioProbe.Matches(false), "reusing a controller with a new network ID clears the old cloak on both sides");

        ShiftAt(1022.75f);
        Require(Last(Chef).Cloak == CloakPhase.Entering, "the replacement chef can start a distinct cloak");
        Chef.IsSpawned = false;
        Tick(1022.875f);
        Draw();
        Require(Last(Runner).Cloak == CloakPhase.None && UiProbe.CloakPhase == 0 && UiProbe.Hud == null,
            "despawning the source mid-transition clears the recipients and local view");
        Chef.IsSpawned = true;
        Tick(1023.0625f);
        ShiftAt(1023.125f);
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
        PressCloak(4);
        var bodyFrame = Snapshot(Fighter);
        UiProbe.AllowSceneEffect = true;
        Fighter.PressTaunt();
        var ghost = Game.Ghosts.Single();
        var ghostFrame = Snapshot(ghost);
        Tick(1032.5f);
        var hidden = Snapshot(ghost);
        PressMedium(1);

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
            messages.Inject(0, breath);
            messages.Inject(0, ghostFrame);
            Draw();
            Require(UiProbe.Hud == null && UiProbe.CloakPhase == (int)CloakPhase.Entering && AudioProbe.Matches(false),
                "a delayed breath message cannot silence entering footsteps or music while changing bodies");
        }, bodyFrame);

        // Replay the opposite order, including a frame with no controlled character.
        Time.time = 1031;
        AudioProbe.Clear();
        AsGuest(Fighter, messages =>
        {
            Fighter.ControllingClientIdVar.Value = 999;
            Draw();
            Require(UiProbe.Hud == null && UiProbe.CloakPhase == (int)CloakPhase.Entering && AudioProbe.Beats(1),
                "relinquishing a body hides only the personal HUD");
            ghost.IsOwner = true;
            ghost.IsSpawned = true;
            ghost.ControllingClientIdVar.Value = Fighter.OwnerClientId;
            Game.Ghosts.Add(ghost);
            InputController.instance.taunt = true;
            Tick(1031.75f);
            Draw();
            Require(UiProbe.Hud == null && messages.Sent.Count == 0 && AudioProbe.Matches(false) && AudioProbe.Beats(2),
                "the new ghost hears the second chime with ordinary footsteps and cannot recall using the old body's frame");
            messages.Inject(0, ghostFrame);
            Draw();
            Require(UiProbe.Hud != null && AudioProbe.Beats(2) && AudioProbe.Matches(false),
                "receiving the ghost frame restores its HUD without repeating the chime");
            Time.time = 1032.5f;
            messages.Inject(0, hidden);
            Game.Ghosts.Remove(ghost);
            var revived = new RatController(Fighter.OwnerClientId) { IsOwner = true, NetworkObjectId = 881 };
            Game.RatControllers.Add(revived);
            Draw();
            Require(UiProbe.Hud == null && UiProbe.CloakPhase == (int)CloakPhase.Hidden && AudioProbe.Matches(true),
                "a revived rat has no proximity cue, steps, shake or scare while the chef is fully hidden");
            Tick(1034.25f);
            Draw();
            Require(UiProbe.Hud == null && UiProbe.CloakPhase == 0 && AudioProbe.Matches(false),
                "a stale shared frame cannot suppress the new rat's audio");
            Game.RatControllers.Remove(revived);
            Fighter.ControllingClientIdVar.Value = Fighter.OwnerClientId;
        }, bodyFrame);
    }
}
