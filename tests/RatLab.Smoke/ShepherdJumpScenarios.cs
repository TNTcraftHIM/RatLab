using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckShepherdJump()
    {
        bool floor = UiProbe.AllowSceneEffect;
        var camera = GameCamera.instance.Cam.transform;
        var angles = camera.eulerAngles;
        double offset = Net.ServerTime.Offset;
        try
        {
            UiProbe.AllowSceneEffect = true;
            camera.eulerAngles = default;
            Net.ServerTime.Offset = 9.5;
            CheckLocalShepherdJump();
            Net.ServerTime.Offset = 0;
            CheckJumpSelection();
            CheckJumpWindows();
            CheckShepherdCarry();
            CheckRemoteShepherdJump();
            CheckJumpExpiry();
        }
        finally
        {
            Net.ServerTime.Offset = offset;
            camera.eulerAngles = angles;
            UiProbe.AllowSceneEffect = floor;
            Physics.Wall = false;
            Physics.LandingObstacle = null;
            Physics.LandingZones = Array.Empty<Collider>();
        }
    }

    private static void PrepareJump(bool localChef = true)
    {
        ShepherdRound(3, localChef);
        Recruit(Runner);
        Chef.CharacterController.WorldExtents = new Vector3(.35f, .9f, .35f);
        Chef.CharacterController.transform.position = new Vector3(0, 0, -2);
        Runner.FirstPersonCameraPosition.position = Runner.CharacterController.transform.position = Vector3.zero;
        Fighter.CharacterController.transform.position = new Vector3(0, 0, 8);
        Scout.CharacterController.transform.position = new Vector3(0, 0, -5);
        Require(Last(Chef).BoostUntil == 0, "recruitment alone never opens a jump");
    }

    private static void PingForJump()
    {
        if (Runner.IsOwner)
        {
            InputController.instance.taunt = true;
            Draw();
        }
        else
            Bus.Inject(Runner.OwnerClientId, ReportPacket(new MoleView { Actor = Runner.NetworkObjectId, Fov = 60, Aspect = 1.5f }));
    }

    private static void CheckJumpPose(Vector3 point, Vector3 mark)
    {
        var body = Chef.CharacterController.transform;
        var facing = mark - point;
        facing.y = 0;
        Require(body.position == point && Chef.Visuals.position == point && body.rotation * Vector3.forward == facing.normalized &&
            Chef.LeftArmRigidbody.position == Chef.ArmTargets.Left && Chef.RightArmRigidbody.position == Chef.ArmTargets.Right,
            "the chef's body, visuals and hands land together facing the fixed ping");
    }

    private static void CheckLocalShepherdJump()
    {
        PrepareJump();
        var view = ReportPacket(new MoleView { Actor = Runner.NetworkObjectId, Fov = 60, Aspect = 1.5f });
        Bus.Inject(Fighter.OwnerClientId, view);
        Require(Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 0, "a teammate cannot report on behalf of the mole");
        Fighter.CharacterController.transform.position = new Vector3(0, 0, -3);
        int echoes = UiProbe.Echoes;
        PingForJump();
        PressShift();
        Require(Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 0 && UiProbe.Echoes == echoes && Chef.Teleports == 0,
            "an empty report leaves cooldown ready without enabling the chef's jump");

        // 报空不进冷却，转头看到目标即可立刻报点，不必等待 30 秒。
        Tick(Mathf.CeilToInt(Time.time));
        float start = Time.time;
        double until = Net.ServerTime.Time + 3;
        Fighter.CharacterController.transform.position = new Vector3(0, 0, 8);
        var mark = Scout.CharacterController.transform.position = new Vector3(5, 0, 8);
        var item = CarryForMove(Runner, 4714, sign: true);
        int sent = Bus.Sent.Count;
        PingForJump();
        Require(UiProbe.Echoes == echoes + 2 && UiProbe.EchoUntil == until && Last(Chef).BoostUntil == until &&
            Last(Runner).Wait == 30 && Game.RatControllers.All(rat => Last(rat).BoostUntil == 0) &&
            Effects(sent, EffectKind.MoleMark).All(e => e.Cast.Start == until && e.Id == Runner.OwnerClientId),
            "all pings cover the same three server seconds while only the chef gets the jump window");
        Chef.CharacterController.isGrounded = false;
        Tick(start + .5f);
        Require(UiProbe.NearestReport(Chef) == null, "a chef without a foothold has no safe suggested destination");
        int blocked = UiProbe.BlockedJumps;
        PressShift();
        Require(Chef.Teleports == 0 && UiProbe.BlockedJumps == blocked + 1 && Last(Chef).BoostUntil == until,
            "a missing foothold tells the local chef to retry without closing the window");
        Chef.CharacterController.isGrounded = true;
        Tick(start + 2.5f);
        PingForJump();
        Require(Last(Chef).BoostUntil == until && UiProbe.Echoes == echoes + 2,
            "a report retried during cooldown cannot refresh the stored points or deadline");

        // Fighter was nearest at report time. The chef moved and is now nearest Scout's former position.
        var home = Runner.CharacterController.transform.position = new Vector3(-6, 0, 2);
        item.transform.position = home + item.holdOffset;
        Chef.CharacterController.transform.position = new Vector3(11, 0, 8);
        Fighter.CharacterController.transform.position = new Vector3(10, 0, 8);
        Scout.CharacterController.transform.position = new Vector3(-20);
        Scout.NetworkObjectId += 900;
        var look = Chef.CameraPositionTransform.localRotation = Quaternion.Euler(18, 0, 0);
        Tick(start + 2.875f);
        Require(UiProbe.NearestReport(Chef) == mark, "the suggested destination follows the chef's distance to the old pings");
        int jumps = UiProbe.ShepherdJumps;
        PressShift();
        PressShift();
        Require(Chef.Teleports == 1 && UiProbe.ShepherdJumps == jumps + 1 && Chef.CameraPositionTransform.localRotation.Equals(look) &&
            Effects(sent, EffectKind.ShepherdJump).Length == 0, "a local jump preserves pitch, consumes one chance and sends no cast");
        CheckJumpPose(new Vector3(7.25f, 0, 8), mark);
        Require(Runner.Teleports == 0 && Runner.CharacterController.transform.position == home &&
            Runner.HeldObject == item && item.HeldBy == Runner && item.OwnerClientId == Runner.OwnerClientId &&
            item.Drops == 0 && item.Alignments == 0 && item.transform.position == home + item.holdOffset,
            "reporting and jumping preserve the mole's own position and held item");
        Require(Last(Chef) is { BoostUntil: 0, Wait: 0 } &&
            Last(Runner) is { Job: Job.Mole, Wait: 27.125f, Cooldown: 30 } && Runner.pickup.boxes == 0,
            "the jump clears only its window and preserves allegiance, the original report cooldown and cage score");
        Require(UiProbe.NearestReport(Chef) == null, "using the jump removes its target while old reports still exist");
    }

    private static void CheckJumpSelection()
    {
        PrepareJump();
        Fighter.CharacterController.transform.position = new Vector3(0, 1.2f, 6);
        var lower = Scout.CharacterController.transform.position = new Vector3(0, 0, 6.0625f);
        Chef.CharacterController.transform.position = Vector3.zero;
        PingForJump();
        Require(UiProbe.NearestReport(Chef) == lower, "the suggested target uses three-dimensional distance before jumping");
        PressShift();
        CheckJumpPose(new Vector3(0, 0, 3.8125f), lower);

        foreach (bool blocked in new[] { false, true })
        {
            PrepareJump();
            var first = Fighter.CharacterController.transform.position = new Vector3(-4, 0, 7);
            var second = Scout.CharacterController.transform.position = new Vector3(4, .75f, 7);
            var origin = Chef.CharacterController.transform.position = new Vector3(-4, 0, 0);
            if (!blocked)
            {
                second.y = 0;
                Scout.CharacterController.transform.position = second;
                Fighter.NetworkObjectId += 900;
                origin = Chef.CharacterController.transform.position = Vector3.zero;
            }
            PingForJump();
            if (blocked)
                Physics.LandingObstacle = new Bounds { center = first + Vector3.up, extents = new Vector3(3.2f, 1, 3.2f) };
            Require(UiProbe.NearestReport(Chef) == second, blocked ?
                "the suggestion skips a nearer point with both landing rings obstructed" :
                "the lower original body id also breaks ties for the suggested target");
            PressShift();
            Physics.LandingObstacle = null;
            var floor = new Vector3(second.x, 0, second.z);
            Require(Chef.Teleports == 1 && Last(Chef).BoostUntil == 0, blocked ?
                "a blocked nearest point falls back to a safe floor beside the more distant elevated ping" :
                "equal distances use the lower original body id regardless of report order");
            CheckJumpPose(floor + (origin - floor).normalized * 2.25f, second);
        }

        PrepareJump();
        var mark = Fighter.CharacterController.transform.position;
        PingForJump();
        var front = mark - Vector3.forward * 2.25f;
        Physics.LandingZones = new[] { new Collider { Parent = Scout, bounds = new Bounds { center = front + Vector3.up,
            extents = new Vector3(.2f, .25f, .2f) } } };
        PressShift();
        Physics.LandingZones = Array.Empty<Collider>();
        var landing = Chef.CharacterController.transform.position;
        Require(Chef.Teleports == 1 && landing != front && Almost(Vector3.Distance(landing, mark), 2.25f),
            "an occupied first foothold makes the chef use another angle outside grabbing distance");
        CheckJumpPose(landing, mark);
    }

    private static void CheckJumpWindows()
    {
        var input = InputController.instance;
        var move = input.Move;
        foreach (bool shortWindow in new[] { true, false })
        {
            OpenWithSkills(() => PrepareJump(), ("shepherd.swap", shortWindow ? 10 : 100),
                ("shepherd.boost", shortWindow ? 0 : 80));
            float start = Time.time;
            int sent = Bus.Sent.Count;
            PingForJump();
            Require(Last(Chef).BoostUntil == start + (shortWindow ? 1 : 10) &&
                UiProbe.EchoUntil == start + (shortWindow ? 3 : 10) &&
                Effects(sent, EffectKind.MoleMark).Single().Cast.Start == UiProbe.EchoUntil,
                "both markers last at least three seconds and cover longer jump windows");
            input.Move = new Vector3(0, 1);
            Chef.CharacterController.velocity = Vector3.forward * 2;
            Chef.PhysicsTick();
            Require(Almost(Chef.WalkDuringStep, Chef.Acceleration * (shortWindow ? 1 : 1.8f)),
                "the independent approach boost keeps its configured value");
            Tick(start + (shortWindow ? 1 : 9.9375f));
            Require(UiProbe.NearestReport(Chef).HasValue == !shortWindow,
                "the suggestion uses the jump deadline even when a short window leaves the report visible");
            PressShift();
            Require(Chef.Teleports == (shortWindow ? 0 : 1) && Runner.Teleports == 0 && Last(Chef).BoostUntil == 0,
                "the one-second window closes before its marker while a long window stays usable near ten seconds");
        }
        input.Move = move;

        foreach (bool miss in new[] { false, true })
        {
            OpenWithSkills(() => PrepareJump(), ("shepherd.swap", 100), (nameof(Tuning.ChefCd), 5));
            var first = Fighter.CharacterController.transform.position;
            PingForJump();
            double initial = Last(Chef).BoostUntil;
            Tick(Time.time + 5);
            var next = Fighter.CharacterController.transform.position = new Vector3(4, 0, miss ? -8 : 8);
            PingForJump();
            Require(Last(Chef).BoostUntil == (miss ? initial : Time.time + 10) &&
                Last(Runner).Wait == (miss ? 0 : 5),
                miss ? "an empty scan neither charges cooldown nor cancels an active jump window"
                     : "a fresh hit replaces the old grant");
            Require(UiProbe.NearestReport(Chef) == (miss ? first : next),
                miss ? "an empty scan keeps the earlier active report target"
                     : "a new round of reports cannot select an earlier point whose marker has not expired");
            PressShift();
            Require(Chef.Teleports == 1, "the active jump target remains usable");
            var expected = miss ? first : next;
            CheckJumpPose(expected + (new Vector3(0, 0, -2) - expected).normalized * 2.25f, expected);
        }
    }

    private static void CheckShepherdCarry()
    {
        foreach (bool armed in new[] { false, true })
        {
            PrepareJump();
            var item = armed ? new GunInteractable(4720).Pickup : new PickUpInteractable { NetworkObjectId = 4721 };
            item.holdOffset = new Vector3(.15f, .24f);
            item.PickupServerRpc(new(Chef), Chef.OwnerClientId);
            item.Update();
            item.FixedUpdate();
            int aligned = item.Alignments;
            var old = item.transform.position;
            var mark = Fighter.CharacterController.transform.position;
            PingForJump();
            double until = Last(Chef).BoostUntil;
            Require(until > Net.ServerTime.Time && item.HeldBy == Chef && Chef.HeldObject == item &&
                item.OwnerClientId == Chef.OwnerClientId && item.Pickups == 1, "a real held item and a live jump window");
            Physics.Wall = true;
            PressShift();
            Physics.Wall = false;
            Require(Last(Chef).BoostUntil == until && Chef.Teleports == 0 && item.transform.position == old &&
                item.Drops == 0, "a blocked landing does not move or release the shepherd's cargo");
            PressShift();
            PressShift();
            var point = mark + Vector3.back * 2.25f;
            Require(Chef.Teleports == 1 && Last(Chef).BoostUntil == 0 && Last(Runner).Wait > 0 &&
                Chef.HeldObject == item && item.HeldBy == Chef && item.OwnerClientId == Chef.OwnerClientId &&
                item.Drops == 0 && item.Alignments == aligned + 2 && item.transform.position == point + item.holdOffset &&
                (!armed || item.Gun && item.Gun.OwnerClientId == Chef.OwnerClientId),
                $"the host jumps once with the same {(armed ? "gun" : "item")} and retains ownership");
            CheckJumpPose(point, mark);
            item.Drop(Chef);
            Require(!item.HeldBy && !Chef.HeldObject && item.Drops == 1 && item.DroppedFrom == point,
                "the carried item can be dropped normally after the jump");
        }

        PrepareJump();
        PingForJump();
        int sent = Bus.Sent.Count;
        RecruitHeld(Fighter);
        Require(Chef.Teleports == 0 && Last(Chef).BoostUntil == 0 && Chef.HeldRat == Fighter &&
            Last(Fighter).Job == Job.Mole && Effects(sent, EffectKind.ShepherdJump).Length == 0,
            "holding an awake rat gives recruitment priority over the old report");
        ReleaseMole(Fighter);
        PressShift();
        Require(Chef.Teleports == 0, "a new mole cannot reuse the former mole's report");
    }

    private static void CheckRemoteShepherdJump()
    {
        PrepareJump(localChef: false);
        byte[] beforeReport = Snapshot(Chef);
        float start = Time.time;
        double until = Net.ServerTime.Time + 3;
        var mark = Fighter.CharacterController.transform.position;
        Chef.CharacterController.transform.position = new Vector3(-6, 0, 8);
        int sent = Bus.Sent.Count;
        PingForJump();
        var open = Snapshot(Chef);
        var echo = Effects(sent, EffectKind.Echo).Single();
        Require(echo.Id == Chef.OwnerClientId && echo.Cast.Start == until && Last(Chef).BoostUntil == until &&
            Last(Chef).MoleOwnerPlusOne == 1, "the guest chef receives one private jump window for the host mole's report");
        var meal = PickFood(Runner, 4718, .25f, instant: false);
        var item = meal.PickupInteractable;
        var home = Runner.CharacterController.transform.position;
        var actions = UiProbe.Interactables;
        var action = new EmergencyInteractable();
        action.IsActivatedVar.Value = true;
        UiProbe.Interactables = new Interactable[] { action, meal };
        RequestShepherd(Fighter.OwnerClientId);
        // A different awake captive now means a deliberate handoff. A stunned captive still blocks both actions.
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Fighter.Grab(Chef);
        RequestShepherd(Chef.OwnerClientId);
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        action.StartInteract(Chef);
        RequestShepherd(Chef.OwnerClientId);
        var cheese = Chef.HoldCheese(4716);
        RequestShepherd(Chef.OwnerClientId);
        Require(action.IsTimingVar.Value && Chef.HeldObject == cheese && cheese.HeldBy == Chef &&
            Effects(sent, EffectKind.ShepherdJump).Length == 0 && Last(Chef).BoostUntil == until,
            "other rats, stunned passengers and timed interactions still block a jump while the report stays open");
        action.StopInteract(Chef);
        cheese.OwnerClientId = Runner.OwnerClientId;
        RequestShepherd(Chef.OwnerClientId);
        Require(Effects(sent, EffectKind.ShepherdJump).Length == 0 && Last(Chef).BoostUntil == until &&
            cheese.Alignments == 0, "a guest cannot carry a stale item whose ownership already changed");
        cheese.OwnerClientId = Chef.OwnerClientId;

        byte[] Blocked(string reason)
        {
            int before = Bus.Sent.Count;
            RequestShepherd(Chef.OwnerClientId);
            var message = Effects(before, EffectKind.ShepherdJump).Single();
            Require(message.Id == Chef.OwnerClientId && message.Cast.Actor == Chef.NetworkObjectId &&
                message.Cast.Start == until && message.Cast.Yaw == -1 && message.Cast.X == 0 &&
                message.Cast.Y == 0 && message.Cast.Z == 0 && Decode<Frame>(Snapshot(Chef)).BoostUntil == until &&
                Chef.Teleports == 0 && Runner.Teleports == 0 && item.Drops == 0, reason);
            return message.Bytes;
        }

        UiProbe.AllowSceneEffect = false;
        var blocked = Blocked("missing ground sends a private failure without consuming the window");
        UiProbe.AllowSceneEffect = true;
        Physics.Wall = true;
        Blocked("a solid barrier blocks every sightline to the ping");
        Physics.Wall = false;
        Physics.LandingObstacle = new Bounds { center = mark + Vector3.up * 1.65f, extents = new Vector3(3.2f, .05f, 3.2f) };
        Blocked("a low ceiling over both rings leaves no standing room");
        Physics.LandingObstacle = null;
        foreach (var zone in new Component[] { new DeathZone(), new TeleportTube() })
        {
            Physics.LandingZones = new[] { new Collider { Parent = zone, isTrigger = true,
                bounds = new Bounds { center = mark + Vector3.up, extents = new Vector3(3.2f, 2, 3.2f) } } };
            Blocked("a " + zone.GetType().Name + " trigger prevents landing on both rings");
        }
        Physics.LandingZones = Array.Empty<Collider>();
        Tick(start + .5f);
        var point = new Vector3(-2.25f, 0, 8);
        meal.StartInteract(Runner);
        meal.Advance(.75f);
        sent = Bus.Sent.Count;
        RequestShepherd(Chef.OwnerClientId);
        var closed = Snapshot(Chef);
        RequestShepherd(Chef.OwnerClientId);
        var landing = Effects(sent, EffectKind.ShepherdJump).Single();
        Require(landing.Id == Chef.OwnerClientId && landing.Cast.Actor == Chef.NetworkObjectId && landing.Cast.Start == until &&
            new Vector3(landing.Cast.X, landing.Cast.Y, landing.Cast.Z) == point && landing.Cast.Yaw == 90 &&
            Chef.Teleports == 0 && Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 29.5f,
            "one successful retry targets the remote chef alone and closes the window on the host");
        Require(Runner.Teleports == 0 && Runner.CharacterController.transform.position == home &&
            item.HeldBy == Runner && Runner.HeldObject == item && item.Drops == 0 && meal.IsTimingVar.Value &&
            meal.InteractingPlayer == Runner && meal.FillAmountVar.Value == .5f,
            "a jump cannot move, interrupt or disarm the reporting mole during a meal");
        Require(Chef.HeldObject == cheese && cheese.HeldBy == Chef && cheese.Drops == 0 && cheese.Alignments == 0,
            "the server authorizes the carrying guest without moving its item locally");
        cheese.Drop(Chef);
        meal.StopInteract(Runner);
        UiProbe.Interactables = actions;

        AsGuest(Chef, messages =>
        {
            messages.Inject(Scout.OwnerClientId, open);
            messages.Inject(0, echo.Bytes);
            PressShift();
            Require(messages.Sent.Count == 0, "neither a peer frame nor a genuine marker grants a jump");
            Require(UiProbe.NearestReport(Chef) == null, "a marker alone cannot identify a guest jump target");
            messages.Inject(0, open);
            Require(UiProbe.NearestReport(Chef) == mark, "the host's grant enables the guest target at the matching marker");
            var held = Chef.HoldCheese(4717);
            held.holdOffset = new Vector3(.13f, .07f);
            held.transform.position = Chef.CharacterController.transform.position + held.holdOffset;
            var original = held.transform.position;
            PressShift();
            var request = messages.Sent.Single();
            Require(request.Id == 0 && request.Channel == TestProtocol.Channel &&
                Is<PressMessage>(request.Bytes) && Decode<PressMessage>(request.Bytes).Role == RoleKeys.Of(ChefStyle.Shepherd) &&
                Chef.Teleports == 0,
                "guest Shift sends only the usual action and cannot choose a destination");
            int failures = UiProbe.BlockedJumps, successes = UiProbe.ShepherdJumps;
            messages.Inject(0, blocked);
            Require(UiProbe.BlockedJumps == failures + 1 && Chef.Teleports == 0, "a blocked reply allows another attempt");
            PressShift();
            Require(messages.Sent.Count == 2, "the same window permits a retry after obstruction");
            messages.Inject(Scout.OwnerClientId, landing.Bytes);
            messages.Inject(0, landing.Bytes, TestProtocol.PreviousChannel);
            foreach (var (field, value) in new[] { (nameof(Cast.X), float.NaN), (nameof(Cast.Yaw), -1f), (nameof(Cast.Yaw), -2f),
                (nameof(Cast.Yaw), 360f), (nameof(Cast.Yaw), float.PositiveInfinity) })
            {
                var malformed = (byte[])landing.Bytes.Clone();
                BitConverter.GetBytes(value).CopyTo(malformed, At<Cast>(field));
                messages.Inject(0, malformed);
            }
            var stale = (byte[])landing.Bytes.Clone();
            BitConverter.GetBytes(until - 1).CopyTo(stale, At<Cast>(nameof(Cast.Start)));
            messages.Inject(0, stale);
            Chef.NetworkObjectId++;
            messages.Inject(0, landing.Bytes);
            Chef.NetworkObjectId--;
            Require(Chef.Teleports == 0 && UiProbe.BlockedJumps == failures + 1 && UiProbe.ShepherdJumps == successes,
                "a peer, old channel, invalid coordinates, bad yaw, stale window or different body cannot consume the jump");
            DropAsGuest(held, Chef);
            messages.Inject(0, landing.Bytes);
            CheckJumpPose(point, mark);
            Require(!Chef.HeldObject && !held.HeldBy && held.transform.position == original && held.Alignments == 0,
                "dropping the item before the approved landing leaves it at the old location");
            messages.Inject(0, landing.Bytes);
            messages.Inject(0, closed);
            messages.Inject(0, open);
            messages.Inject(0, landing.Bytes);
            PressShift();
            Require(Chef.Teleports == 1 && UiProbe.ShepherdJumps == successes + 1 &&
                Runner.Teleports == 0 && messages.Sent.Count == 2, "neither duplicate nor replayed messages can jump again");
            Require(UiProbe.NearestReport(Chef) == null, "replaying a spent grant cannot restore a guest target");
        }, beforeReport);

        AsGuest(Chef, messages =>
        {
            int previous = Chef.Teleports;
            messages.Inject(0, closed);
            messages.Inject(0, open);
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous, "a revoked window cannot be revived by replaying its grant and landing");
        }, open);
        AsGuest(Chef, messages =>
        {
            int previous = Chef.Teleports;
            PressShift();
            Require(messages.Sent.Count == 1, "the guest requested an empty-handed jump before catching the passenger");
            Fighter.Grab(Chef);
            messages.Inject(0, landing.Bytes);
            Require(Chef.HeldRat == Fighter && Fighter.IsHeldByChef && Chef.Teleports == previous,
                "the guest cannot transport a rat caught before the reply");
            Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous, "dropping the passenger cannot revive the discarded reply");
        }, open);
        foreach (bool armed in new[] { false, true })
        {
            AsGuest(Chef, messages =>
            {
                int previous = Chef.Teleports;
                Chef.CharacterController.transform.position = new Vector3(-6, 0, 8);
                // Reproduce native pickup replication. A guest cannot claim ownership by calling the server RPC locally.
                var gun = armed ? new GunInteractable(4722) : null;
                var held = armed ? gun.Pickup : Chef.HoldCheese(4719);
                if (armed)
                {
                    gun.SetOwner(Chef.OwnerClientId);
                    gun.BulletCountVar.Value = 2;
                    held.HeldByVar.Value = new(Chef);
                    Chef.HeldObject = held;
                }
                held.holdOffset = new Vector3(.13f, .07f);
                held.transform.position = Chef.CharacterController.transform.position + held.holdOffset;
                PressShift();
                var request = messages.Sent.Single();
                Require(request.Id == 0 && request.Channel == TestProtocol.Channel &&
                    Is<PressMessage>(request.Bytes) && Decode<PressMessage>(request.Bytes).Role == RoleKeys.Of(ChefStyle.Shepherd) &&
                    Chef.Teleports == previous && held.Alignments == 0, "held cargo still needs a server-approved landing");
                messages.Inject(0, landing.Bytes);
                messages.Inject(0, landing.Bytes);
                CheckJumpPose(point, mark);
                Require(Chef.Teleports == previous + 1 && Chef.HeldObject == held && held.HeldBy == Chef &&
                    held.OwnerClientId == Chef.OwnerClientId && held.Alignments == 2 && held.transform.position == point + held.holdOffset &&
                    held.Sends == 0 && held.Drops == 0 && (!armed || gun.OwnerClientId == Chef.OwnerClientId && gun.BulletCountVar.Value == 2),
                    $"the guest lands once with the same {(armed ? "gun" : "item")} aligned after the hands move");
                DropAsGuest(held, Chef);
            }, open);
        }
        AsGuest(Chef, messages =>
        {
            int previous = Chef.Teleports;
            PressShift();
            var fresh = Chef.HoldCheese(4724);
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous + 1 && Chef.HeldObject == fresh && fresh.HeldBy == Chef &&
                fresh.Alignments == 2 && fresh.transform.position == point + fresh.holdOffset && messages.Sent.Count == 1,
                "a valid pickup while the approval is in flight follows its current owner");
            DropAsGuest(fresh, Chef);
        }, open);
        AsGuest(Chef, messages =>
        {
            int previous = Chef.Teleports;
            PressShift();
            var stale = Chef.HoldCheese(4723);
            stale.HeldByVar.Value = default;
            messages.Inject(0, landing.Bytes);
            stale.HeldByVar.Value = new(Chef);
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous && stale.Alignments == 0 && messages.Sent.Count == 1,
                "a one-sided item link rejects the reply and repairing it cannot replay the landing");
            DropAsGuest(stale, Chef);
        }, open);
        AsGuest(Chef, messages =>
        {
            int previous = Chef.Teleports;
            PressShift();
            UiProbe.Interactables = new Interactable[] { action };
            action.StartInteract(Chef);
            Require(action.IsTimingVar.Value && action.InteractingPlayer == Chef, "a timed action began after the jump request");
            messages.Inject(0, landing.Bytes);
            action.StopInteract(Chef);
            UiProbe.Interactables = actions;
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous && messages.Sent.Count == 1,
                "a timed interaction at delivery blocks the jump even if the same reply arrives later");
        }, open);
        AsGuest(Chef, messages =>
        {
            int previous = Chef.Teleports;
            Chef.NetworkManager.ServerTime.Offset = 4;
            messages.Inject(0, landing.Bytes);
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous + 1, "a server-approved landing can arrive late exactly once");
        }, open);
    }

    private static void CheckJumpExpiry()
    {
        PrepareJump(localChef: false);
        PingForJump();
        byte[] open = Snapshot(Chef);
        int before = Bus.Sent.Count;
        Tick(Time.time + 3);
        RequestShepherd(Chef.OwnerClientId);
        Require(Effects(before, EffectKind.ShepherdJump).Length == 0 && Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 27,
            "the server rejects an input exactly three seconds after the report without refunding it");
        AsGuest(Chef, messages =>
        {
            PressShift();
            Require(messages.Sent.Count == 0 && Chef.Teleports == 0,
                "a newly received but already expired frame cannot reopen guest Shift");
        }, open);

        foreach (bool chef in new[] { true, false })
        {
            PrepareJump(localChef: false);
            PingForJump();
            int start = Bus.Sent.Count;
            PlayerController actor = chef ? Chef : Runner;
            actor.NetworkObjectId += 900;
            RequestShepherd(Chef.OwnerClientId);
            Tick(Time.time + .5f);
            Require(Last(Chef).BoostUntil == 0 && Runner.Teleports == 0 && Effects(start, EffectKind.ShepherdJump).Length == 0,
                "a replacement body cannot inherit a jump from the original " + actor.GetType().Name);
        }
        PrepareJump(localChef: false);
        PingForJump();
        int sent = Bus.Sent.Count;
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        RequestShepherd(Chef.OwnerClientId);
        Tick(Time.time + .125f);
        Recruit(Fighter);
        RequestShepherd(Chef.OwnerClientId);
        Require(Effects(sent, EffectKind.ShepherdJump).Length == 0 && Runner.Teleports == 0 && Fighter.Teleports == 0 &&
            Last(Chef).BoostUntil == 0 && Last(Fighter).Wait == 0,
            "confirmed death clears both the old jump and the replacement's report cooldown");
    }
}
