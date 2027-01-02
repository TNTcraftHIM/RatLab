using System;
using System.Linq;
using System.Reflection;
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
            CheckStunnedShepherdJump();
            CheckRemoteShepherdJump(empty: false);
            CheckRemoteShepherdJump(empty: true);
            CheckDelayedJumpReceipts();
            CheckJumpReceipts();
            CheckMoleDisconnectBeforeTick();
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

    private static void PrepareJump(bool localChef = true, Job second = Job.None)
    {
        ShepherdRound(3, localChef, second: second);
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

    private static byte[] JumpReceipt(double until) =>
        BitConverter.GetBytes(_epoch).Concat(new[] { (byte)Message.Send })
            .Concat(BitConverter.GetBytes(RoleKeys.Of(ChefStyle.Shepherd)))
            .Concat(new byte[] { 1 }).Concat(BitConverter.GetBytes(until)).ToArray();

    private static byte[] CheckJumpRoute(int start, Vector3 from, Vector3 to)
    {
        var role = RoleKeys.Of(ChefStyle.Shepherd);
        var expected = BitConverter.GetBytes(_epoch).Concat(new[] { (byte)Message.Signal })
            .Concat(BitConverter.GetBytes(role)).Concat(BitConverter.GetBytes(Chef.OwnerClientId))
            .Concat(new byte[] { 2 }).Concat(new[] { from.x, from.y, from.z, to.x, to.y, to.z }
                .SelectMany(value => BitConverter.GetBytes(value))).ToArray();
        var packets = Bus.Sent.Skip(start).Where(m => m.Channel == TestProtocol.Channel &&
            m.Bytes[4] == (byte)Message.Signal && BitConverter.ToUInt64(m.Bytes, Head) == role).ToArray();
        Require(packets.Select(m => m.Id).OrderBy(id => id).SequenceEqual(
            Net.ConnectedClientsIds.Where(id => id != Net.LocalClientId).OrderBy(id => id)) &&
            packets.All(m => m.Bytes.SequenceEqual(expected)),
            "each peer gets one shepherd route with the departure and landing in that order");
        return packets[0].Bytes;
    }

    private static void CheckLocalShepherdJump()
    {
        PrepareJump();
        var view = ReportPacket(new MoleView { Actor = Runner.NetworkObjectId, Fov = 60, Aspect = 1.5f });
        Bus.Inject(Fighter.OwnerClientId, view);
        Require(Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 0, "a teammate cannot report on behalf of the mole");
        Fighter.CharacterController.transform.position = new Vector3(0, 0, -3);
        var self = Runner.CharacterController.transform.position = new Vector3(0, 0, 8);
        Runner.HungerAmountVar.Value = .5f;
        int echoes = UiProbe.Echoes;
        PingForJump();
        Runner.CharacterController.transform.position = new Vector3(7, 0, -3);
        Require(UiProbe.Echoes == echoes + 1 && UiProbe.NearestReport(Chef) == self &&
            Last(Chef).BoostUntil == Net.ServerTime.Time + 3 && Last(Runner).Wait == 45 && Runner.HungerAmountVar.Value == 0,
            "an empty report spends half a bar and offers the original mole position even after the mole moves");
        PressShift();
        Require(Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 45 && Chef.Teleports == 1 &&
            Runner.HungerAmountVar.Value == 0, "the chef can use an empty report after it spends the mole's last food");
        CheckJumpPose(new Vector3(0, 0, 5.75f), self);

        PrepareJump();
        echoes = UiProbe.Echoes;
        Tick(Mathf.CeilToInt(Time.time));
        float start = Time.time;
        double until = Net.ServerTime.Time + 3;
        Fighter.CharacterController.transform.position = new Vector3(0, 0, 8);
        var mark = Scout.CharacterController.transform.position = new Vector3(5, 0, 8);
        var item = CarryForMove(Runner, 4714, sign: true);
        int sent = Bus.Sent.Count;
        Runner.HungerAmountVar.Value = .75f;
        PingForJump();
        Require(Runner.HungerAmountVar.Value == .25f && Last(Chef).BoostUntil == until,
            "one report pays once for all visible targets before the chef attempts a jump");
        Require(UiProbe.Echoes == echoes + 2 && UiProbe.EchoUntil == until && Last(Chef).BoostUntil == until &&
            Last(Runner).Wait == 45 && Game.RatControllers.All(rat => Last(rat).BoostUntil == 0) &&
            Effects(sent, EffectKind.MoleMark).All(e => e.Cast.Start == until && e.Id == Runner.OwnerClientId),
            "all pings cover the same three server seconds while only the chef gets the jump window");
        Chef.CharacterController.isGrounded = false;
        Tick(start + .5f);
        Require(UiProbe.NearestReport(Chef) == null, "a chef without a foothold has no safe suggested destination");
        int blocked = UiProbe.BlockedJumps;
        PressShift();
        Require(Chef.Teleports == 0 && UiProbe.BlockedJumps == blocked + 1 && Last(Chef).BoostUntil == until &&
            Runner.HungerAmountVar.Value == .25f,
            "a missing foothold allows a retry without refunding the report");
        Chef.CharacterController.isGrounded = true;
        Tick(start + 2.5f);
        PingForJump();
        Require(Last(Chef).BoostUntil == until && UiProbe.Echoes == echoes + 2,
            "a report retried during cooldown cannot refresh the stored points or deadline");

        // Fighter was nearest at report time. The chef moved and is now nearest Scout's former position.
        var home = Runner.CharacterController.transform.position = new Vector3(-6, 0, 2);
        item.transform.position = home + item.holdOffset;
        var from = Chef.CharacterController.transform.position = new Vector3(11, 0, 8);
        Fighter.CharacterController.transform.position = new Vector3(10, 0, 8);
        Scout.CharacterController.transform.position = new Vector3(-20);
        Scout.NetworkObjectId += 900;
        var look = Chef.CameraPositionTransform.localRotation = Quaternion.Euler(18, 0, 0);
        Tick(start + 2.875f);
        Require(UiProbe.NearestReport(Chef) == mark, "the suggested destination follows the chef's distance to the old pings");
        int jumps = UiProbe.ShepherdJumps;
        var warp = WarpCheckpoint();
        PressShift();
        PressShift();
        Require(Chef.Teleports == 1 && UiProbe.ShepherdJumps == jumps + 1 && Chef.CameraPositionTransform.localRotation.Equals(look) &&
            Effects(sent, EffectKind.ShepherdJump).Length == 0 && Runner.HungerAmountVar.Value == .25f,
            "one local jump needs no further food or private cast");
        var landing = new Vector3(7.25f, 0, 8);
        CheckJumpPose(landing, mark);
        CheckJumpRoute(sent, from, landing);
        CheckWarp(warp, "the host chef plays the two endpoints once despite the broadcast", from, landing);
        Require(Runner.Teleports == 0 && Runner.CharacterController.transform.position == home &&
            Runner.HeldObject == item && item.HeldBy == Runner && item.OwnerClientId == Runner.OwnerClientId &&
            item.Drops == 0 && item.Alignments == 0 && item.transform.position == home + item.holdOffset,
            "reporting and jumping preserve the mole's own position and held item");
        Require(Last(Chef) is { BoostUntil: 0, Wait: 0 } &&
            Last(Runner) is { Job: Job.Mole, Wait: 42.125f, Cooldown: 45 } && Runner.pickup.boxes == 0,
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
            int eyes = UiProbe.MoleEyes.Count;
            PingForJump();
            Require(Last(Chef).BoostUntil == start + (shortWindow ? 1 : 10) &&
                UiProbe.EchoUntil == start + (shortWindow ? 3 : 10) &&
                Effects(sent, EffectKind.MoleMark).Single().Cast.Start == UiProbe.EchoUntil,
                "both markers last at least three seconds and cover longer jump windows");
            CheckMoleEyes(sent, eyes, Runner, Last(Chef).BoostUntil);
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
            OpenWithSkills(() => PrepareJump(), ("shepherd.swap", 100), ("shepherd.report-cd", 5));
            var first = Fighter.CharacterController.transform.position;
            PingForJump();
            double initial = Last(Chef).BoostUntil;
            Tick(Time.time + 5);
            var next = Fighter.CharacterController.transform.position = new Vector3(4, 0, miss ? -8 : 8);
            Runner.CharacterController.transform.position = new Vector3(4, 0, 9);
            Runner.HungerAmountVar.Value = .49f;
            PingForJump();
            Require(Last(Chef).BoostUntil == initial && UiProbe.NearestReport(Chef) == first &&
                Last(Runner).Wait == 0 && Runner.HungerAmountVar.Value == .49f,
                "a rejected report preserves the earlier jump and does not restart the timer");
            Runner.HungerAmountVar.Value = .5f;
            PingForJump();
            Require(Last(Chef).BoostUntil == Time.time + 10 && Last(Runner).Wait == 5 && Runner.HungerAmountVar.Value == 0,
                "a valid second report replaces the grant and spends the remaining food");
            var expected = miss ? Runner.CharacterController.transform.position : next;
            Require(UiProbe.NearestReport(Chef) == expected,
                "a fresh report, including an empty one, replaces the earlier unexpired marker for jumping");
            PressShift();
            Require(Chef.Teleports == 1, "the active jump target remains usable");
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
        Fighter.Grab(Chef);
        PressShift();
        Require(Chef.Teleports == 0 && Last(Chef).BoostUntil > Net.ServerTime.Time && Chef.HeldRat == Fighter &&
            Last(Runner).Job == Job.Mole && Last(Fighter).Job != Job.Mole && Effects(sent, EffectKind.ShepherdJump).Length == 0,
            "holding another awake rat blocks jumping and cannot replace the living mole");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        PressShift();
        Require(Chef.Teleports == 1, "the chef can still jump after releasing the captive");
    }

    private static void CheckStunnedShepherdJump()
    {
        PrepareJump(localChef: false, second: Job.Shaman);
        PingForJump();
        double until = Last(Chef).BoostUntil;
        var item = Chef.HoldCheese(4725);
        var request = ShepherdPacket();
        Tick(Time.time + .125f);
        int sent = Bus.Sent.Count;
        Fighter.PressTaunt();
        Require(!Chef.HeldObject && !item.HeldBy && Effects(sent, EffectKind.ThunderDrop).Single().Id == Chef.OwnerClientId,
            "the shaman disarms and stuns the remote chef while the jump request is in flight");
        Bus.Inject(Chef.OwnerClientId, request);
        Require(!Effects(sent, EffectKind.ShepherdJump).Any() && Last(Chef).BoostUntil == until &&
            Runner.HungerAmountVar.Value == .5f, "a stunned chef cannot spend the jump or change the report cost");
        Tick(Time.time + 1f);
        RequestShepherd(Chef.OwnerClientId);
        var grant = Effects(sent, EffectKind.ShepherdJump).Single().Cast;
        Require(grant.Start == until && grant.Yaw >= 0, "the same report is still usable after the stun");
    }

    private static void CheckRemoteShepherdJump(bool empty)
    {
        PrepareJump(localChef: false);
        byte[] beforeReport = Snapshot(Chef);
        float start = Time.time;
        double until = Net.ServerTime.Time + 3;
        var mark = Fighter.CharacterController.transform.position;
        if (empty)
        {
            Runner.CharacterController.transform.position = mark;
            Fighter.CharacterController.transform.position = new Vector3(0, 0, -3);
        }
        var from = Chef.CharacterController.transform.position = new Vector3(-6, 0, 8);
        int sent = Bus.Sent.Count;
        PingForJump();
        Runner.CharacterController.transform.position = Vector3.zero;
        var open = Snapshot(Chef);
        var echo = Effects(sent, EffectKind.Echo).Single();
        Require(echo.Id == Chef.OwnerClientId && echo.Cast.Start == until && Last(Chef).BoostUntil == until &&
            Last(Chef).MoleOwnerPlusOne == 1 && Runner.HungerAmountVar.Value == .5f,
            "the guest chef receives one private jump window for the host mole's paid report");
        var meal = PickFood(Runner, 4718, .25f, instant: false);
        var item = meal.PickupInteractable;
        var home = Runner.CharacterController.transform.position;
        var actions = UiProbe.Interactables;
        var action = new EmergencyInteractable();
        action.IsActivatedVar.Value = true;
        UiProbe.Interactables = new Interactable[] { action, meal };
        RequestShepherd(Fighter.OwnerClientId);
        // A stunned passenger blocks both actions.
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
                Chef.Teleports == 0 && Runner.Teleports == 0 && item.Drops == 0 && Runner.HungerAmountVar.Value == .5f, reason);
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
        var warp = WarpCheckpoint();
        RequestShepherd(Chef.OwnerClientId);
        var closed = Snapshot(Chef);
        RequestShepherd(Chef.OwnerClientId);
        var landing = Effects(sent, EffectKind.ShepherdJump).Single();
        Require(landing.Id == Chef.OwnerClientId && landing.Cast.Actor == Chef.NetworkObjectId && landing.Cast.Start == until &&
            new Vector3(landing.Cast.X, landing.Cast.Y, landing.Cast.Z) == point && landing.Cast.Yaw == 90 &&
            Chef.Teleports == 0 && Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 44.5f && Runner.HungerAmountVar.Value == .5f,
            "one successful retry targets the remote chef alone and closes the window on the host");
        Require(Runner.Teleports == 0 && Runner.CharacterController.transform.position == home &&
            item.HeldBy == Runner && Runner.HeldObject == item && item.Drops == 0 && meal.IsTimingVar.Value &&
            meal.InteractingPlayer == Runner && meal.FillAmountVar.Value == .5f,
            "a jump cannot move, interrupt or disarm the reporting mole during a meal");
        Require(Chef.HeldObject == cheese && cheese.HeldBy == Chef && cheese.Drops == 0 && cheese.Alignments == 0,
            "the server authorizes the carrying guest without moving its item locally");

        // Switching this fixture to a guest closes the host. Compare its actual receipt to these exact bytes below.
        var receipt = JumpReceipt(until);
        Bus.Inject(Fighter.OwnerClientId, receipt);
        Bus.Inject(Chef.OwnerClientId, JumpReceipt(until - 1));
        Bus.Inject(Chef.OwnerClientId, receipt.Take(receipt.Length - 1).ToArray());
        Require(Runner.HungerAmountVar.Value == .5f, "approval and unrelated, stale or incomplete receipts cost nothing");
        CheckWarp(warp, "the waiting host sees no early jump effects");
        Bus.Inject(Chef.OwnerClientId, receipt);
        Bus.Inject(Chef.OwnerClientId, receipt);
        Require(Runner.HungerAmountVar.Value == .5f && meal.IsTimingVar.Value && meal.InteractingPlayer == Runner,
            "confirming a landing twice cannot charge again or stop the reporting mole's meal");
        var route = CheckJumpRoute(sent, from, point);
        CheckWarp(warp, "the host mole sees the remote jump at both endpoints once", from, point);
        var witness = Snapshot(Fighter);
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
            Runner.HungerAmountVar.Value = 0;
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
            var local = WarpCheckpoint();
            messages.Inject(0, landing.Bytes);
            CheckJumpPose(point, mark);
            Require(!Chef.HeldObject && !held.HeldBy && held.transform.position == original && held.Alignments == 0,
                "dropping the item before the approved landing leaves it at the old location");
            messages.Inject(0, landing.Bytes);
            messages.Inject(0, route);
            messages.Inject(0, closed);
            messages.Inject(0, open);
            messages.Inject(0, landing.Bytes);
            PressShift();
            Require(Chef.Teleports == 1 && UiProbe.ShepherdJumps == successes + 1 && Runner.Teleports == 0 &&
                messages.Sent.Count == 3 && messages.Sent[2].Id == 0 && messages.Sent[2].Channel == TestProtocol.Channel &&
                messages.Sent[2].Bytes.SequenceEqual(receipt) && Runner.HungerAmountVar.Value == 0,
                "two requests and one actual landing send exactly one receipt to the host, without a local debit");
            CheckWarp(local, "the chef ignores the route echo after its own landing", from, point);
            Require(UiProbe.NearestReport(Chef) == null, "replaying a spent grant cannot restore a guest target");
        }, beforeReport);

        AsGuest(Fighter, messages =>
        {
            var nearby = WarpCheckpoint();
            messages.Inject(Scout.OwnerClientId, route);
            CheckWarp(nearby, "a bystander cannot announce a jump");
            messages.Inject(0, route);
            CheckWarp(nearby, "the rat near the ping sees and hears both endpoints", from, point);
            Require(messages.Sent.Count == 0 && Fighter.Teleports == 0, "watching the jump neither moves nor acknowledges");
        }, witness);

        // Each replay starts at the departure. Standing at the destination is independently a no-op.
        void Replay(Action<Unity.Netcode.CustomMessagingManager> play)
        {
            Chef.CharacterController.transform.position = from;
            AsGuest(Chef, play, open);
        }
        Replay(messages =>
        {
            int previous = Chef.Teleports;
            messages.Inject(0, closed);
            messages.Inject(0, open);
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous && messages.Sent.Count == 0,
                "a revoked window cannot be revived by replaying its grant and landing");
        });
        Replay(messages =>
        {
            int previous = Chef.Teleports;
            Chef.CharacterController.transform.position = point;
            var quiet = WarpCheckpoint();
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous && messages.Sent.Count == 0,
                "an approval that moves nobody cannot generate a receipt");
            CheckWarp(quiet, "a no-op landing has no smoke or sound");
        });
        Replay(messages =>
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
            Require(Chef.Teleports == previous && messages.Sent.Count == 1,
                "dropping the passenger cannot revive or acknowledge the discarded reply");
        });
        foreach (bool armed in new[] { false, true })
        {
            Replay(messages =>
            {
                int previous = Chef.Teleports;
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
                Require(Chef.Teleports == previous + 1 && messages.Sent.Count == 2 && messages.Sent[1].Bytes.SequenceEqual(receipt) &&
                    Chef.HeldObject == held && held.HeldBy == Chef &&
                    held.OwnerClientId == Chef.OwnerClientId && held.Alignments == 2 && held.transform.position == point + held.holdOffset &&
                    held.Sends == 0 && held.Drops == 0 && (!armed || gun.OwnerClientId == Chef.OwnerClientId && gun.BulletCountVar.Value == 2),
                    $"the guest lands once with the same {(armed ? "gun" : "item")} aligned after the hands move");
                DropAsGuest(held, Chef);
            });
        }
        Replay(messages =>
        {
            int previous = Chef.Teleports;
            PressShift();
            var fresh = Chef.HoldCheese(4724);
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous + 1 && Chef.HeldObject == fresh && fresh.HeldBy == Chef &&
                fresh.Alignments == 2 && fresh.transform.position == point + fresh.holdOffset &&
                messages.Sent.Count == 2 && messages.Sent[1].Bytes.SequenceEqual(receipt),
                "a valid pickup while the approval is in flight follows its current owner");
            DropAsGuest(fresh, Chef);
        });
        Replay(messages =>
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
        });
        Replay(messages =>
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
        });
        Replay(messages =>
        {
            int previous = Chef.Teleports;
            PressShift();
            messages.Inject(0, ActionPacket(new Cast
            {
                Kind = EffectKind.FighterStun,
                Actor = Chef.NetworkObjectId,
                Start = Chef.NetworkManager.ServerTime.Time
            }));
            Require(!Chef.CanControlCharacter(), "the guest learns of the fighter stun before the jump approval");
            var quiet = WarpCheckpoint();
            messages.Inject(0, landing.Bytes);
            Chef.NetworkManager.ServerTime.Offset = 1;
            messages.Inject(0, landing.Bytes);
            Require(Chef.CanControlCharacter() && Chef.Teleports == previous && messages.Sent.Count == 1,
                "an approval discarded during a stun cannot move the chef or yield a receipt after recovery");
            CheckWarp(quiet, "a stunned guest has no landing effects");
        });
        Replay(messages =>
        {
            int previous = Chef.Teleports;
            Chef.NetworkManager.ServerTime.Offset = 4;
            var local = WarpCheckpoint();
            messages.Inject(0, landing.Bytes);
            messages.Inject(0, landing.Bytes);
            messages.Inject(0, route);
            Require(Chef.Teleports == previous + 1 && messages.Sent.Single().Bytes.SequenceEqual(receipt),
                "a late approved landing acknowledges the original window exactly once");
            CheckWarp(local, "the delayed guest plays both endpoints once despite the route echo", from, point);
        });
    }

    private static void CheckDelayedJumpReceipts()
    {
        foreach (string change in new[] { "four-second delay", "new report", "expired report", "new approval" })
        {
            if (change == "four-second delay")
                PrepareJump(localChef: false);
            else
                OpenWithSkills(() => PrepareJump(localChef: false), ("shepherd.swap", 100), ("shepherd.report-cd", 5));

            var owner = Chef.OwnerClientId;
            var from = Chef.CharacterController.transform.position;
            Cast Approve()
            {
                int before = Bus.Sent.Count;
                double until = Last(Chef).BoostUntil;
                float hunger = Runner.HungerAmountVar.Value;
                RequestShepherd(owner);
                var cast = Effects(before, EffectKind.ShepherdJump).Single().Cast;
                Require(cast.Start == until && cast.Yaw >= 0 && Last(Chef).BoostUntil == 0 &&
                    Runner.HungerAmountVar.Value == hunger, $"approval closes the window without charging the mole ({change})");
                return cast;
            }

            PingForJump();
            int sent = Bus.Sent.Count;
            var grant = Approve();
            if (change == "four-second delay")
                Tick(Time.time + 4f);
            else
            {
                // A five-second cooldown makes the new report independent of the old ten-second receipt timeout.
                Tick(Time.time + 5f);
                Fighter.CharacterController.transform.position = new Vector3(4, 0, 8);
                PingForJump();
                Require(Last(Chef).BoostUntil > grant.Start, "the next report opens before the first receipt arrives");
                if (change == "expired report")
                {
                    Tick(Time.time + 10f);
                    Require(Last(Chef).BoostUntil == 0, "the second report expires unused");
                }
            }

            var warp = WarpCheckpoint();
            if (change == "new approval")
            {
                var next = Approve();
                Bus.Inject(owner, JumpReceipt(grant.Start));
                Require(next.X != grant.X && Runner.HungerAmountVar.Value == 0,
                    "a second approved jump replaces the unacknowledged first landing");
                CheckWarp(warp, "the superseded receipt cannot play effects");
                grant = next;
            }

            var point = Chef.CharacterController.transform.position = new Vector3(grant.X, grant.Y, grant.Z);
            var receipt = JumpReceipt(grant.Start);
            Bus.Inject(owner, receipt);
            Bus.Inject(owner, receipt);
            Require(Runner.HungerAmountVar.Value == (change == "four-second delay" ? .5f : 0),
                $"only the accepted reports cost food, even with a duplicate receipt ({change})");
            CheckJumpRoute(sent, from, point);
            CheckWarp(warp, $"the receipt plays both original endpoints exactly once ({change})", from, point);
            if (change == "new report")
            {
                Require(Last(Chef).BoostUntil > grant.Start && Approve().X != grant.X && Runner.HungerAmountVar.Value == 0,
                    "the older receipt leaves the newer jump usable even with no food remaining");
            }
        }
    }

    private static void CheckJumpReceipts()
    {
        foreach (string change in new[] { "late", "disconnect", "death", "handoff" })
        {
            PrepareJump(localChef: false);
            Runner.HungerAmountVar.Value = .75f;
            PingForJump();
            var owner = Chef.OwnerClientId;
            double until = Last(Chef).BoostUntil;
            Tick(Time.time + 2.75f);
            int sent = Bus.Sent.Count;
            RequestShepherd(owner);
            var grant = Effects(sent, EffectKind.ShepherdJump).Single().Cast;
            Require(grant.Start == until && grant.Yaw >= 0 && Runner.HungerAmountVar.Value == .25f,
                $"authorizing a guest near the original deadline costs no extra food ({change})");
            if (change == "disconnect")
                Net.Disconnect(owner);
            else if (change == "death")
                Runner.RatStateVar.Value = RatController.RatState.Dead;
            else if (change == "handoff")
            {
                Runner.RatStateVar.Value = RatController.RatState.Dead;
                Recruit(Fighter);
            }
            else if (change == "late")
                Runner.HungerAmountVar.Value = .24f; // natural decay between authorization and arrival
            Tick(Time.time + .5f);
            var warp = WarpCheckpoint();
            Bus.Inject(owner, JumpReceipt(until));
            if (change == "late")
            {
                Require(Runner.HungerAmountVar.Value == .24f, "a late arrival preserves intervening hunger changes");
                CheckWarp(warp, "the late arrival still has both effects", Chef.CharacterController.transform.position,
                    new Vector3(grant.X, grant.Y, grant.Z));
            }
            else
            {
                Require(Runner.HungerAmountVar.Value == .25f && Fighter.HungerAmountVar.Value == 1 &&
                    !Bus.Sent.Skip(sent).Any(m => m.Channel == TestProtocol.Channel && m.Bytes[4] == (byte)Message.Signal &&
                        BitConverter.ToUInt64(m.Bytes, Head) == RoleKeys.Of(ChefStyle.Shepherd)),
                    $"a receipt after {change} charges neither mole and sends no jump route");
                CheckWarp(warp, $"the host ignores a receipt after {change}");
            }
        }
    }

    private static void CheckMoleDisconnectBeforeTick()
    {
        ShepherdRound(3, localChef: false);
        Recruit(Fighter);
        Chef.CharacterController.WorldExtents = new Vector3(.35f, .9f, .35f);
        Chef.CharacterController.transform.position = new Vector3(0, 0, -2);
        Fighter.FirstPersonCameraPosition.position = Fighter.CharacterController.transform.position = Vector3.zero;
        Runner.CharacterController.transform.position = new Vector3(0, 0, 8);
        Bus.Inject(Fighter.OwnerClientId, ReportPacket(new MoleView { Actor = Fighter.NetworkObjectId, Fov = 60, Aspect = 1.5f }));
        var open = Snapshot(Chef);
        Require(DecodeSnapshot(open).BoostUntil > Net.ServerTime.Time && Last(Chef).Cue == Cue.None,
            "the guest chef has a live jump before the remote mole disconnects");

        // 另一项操作可在断线与下一次职业 Tick 之间立即广播。走完整的 Jobs.StateFor 和 Session.Send。
        Net.Disconnect(Fighter.OwnerClientId);
        const BindingFlags hidden = BindingFlags.Static | BindingFlags.NonPublic;
        var plugin = _advanced.GetType();
        var until = plugin.Assembly.GetType("RatLab.Advanced.ShepherdJump").GetMethod("Until", hidden);
        Require(Fighter.IsSpawned && !Net.ConnectedClients.ContainsKey(Fighter.OwnerClientId) &&
            (double)until.Invoke(null, new object[] { Chef }) == 0,
            "the host already rejects the disconnected mole's jump while its original body is still spawned");
        var state = plugin.Assembly.GetType("RatLab.Advanced.Jobs").GetMethod("State").Invoke(null, new object[] { Chef });
        var cue = (Cue)Convert.ToByte(state.GetType().GetField(nameof(Frame.Cue)).GetValue(state));
        double boost = (double)state.GetType().GetField(nameof(Frame.BoostUntil)).GetValue(state);
        Require(cue == Cue.MoleDown && boost == 0,
            $"the chef frame must close the jump as soon as the mole disconnects (cue={cue}, boost={boost})");
        plugin.GetMethod("Refresh", hidden).Invoke(null, null);
        var closed = Snapshot(Chef);
        var frame = DecodeSnapshot(closed);
        Require(closed != open && frame.Cue == Cue.MoleDown && frame.BoostUntil == 0,
            "the first broadcast after a mole disconnect reaches the guest chef with the jump closed before the next tick");
        int sent = Bus.Sent.Count;
        RequestShepherd(Chef.OwnerClientId);
        Require(Effects(sent, EffectKind.ShepherdJump).Length == 0,
            "the host rejects a jump already in flight when the mole disconnects");
        AsGuest(Chef, messages =>
        {
            messages.Inject(0, closed);
            PressShift();
            Require(messages.Sent.Count == 0 && Chef.Teleports == 0,
                "the guest cannot request the old jump after receiving the vacancy");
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
        Require(Effects(before, EffectKind.ShepherdJump).Length == 0 && Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 42 &&
            Runner.HungerAmountVar.Value == .5f,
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
            Last(Chef).BoostUntil == 0 && Last(Fighter).Wait == 44.875f,
            "confirmed death clears the old jump while the replacement inherits the remaining report cooldown");
    }
}
