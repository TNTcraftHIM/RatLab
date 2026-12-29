using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckShepherdSwap()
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
            CheckLocalShepherdSwap();
            Net.ServerTime.Offset = 0;
            CheckRemoteShepherdSwap();
            CheckShepherdSwapExpiry();
            CheckShepherdSwapSettings();
        }
        finally
        {
            Net.ServerTime.Offset = offset;
            camera.eulerAngles = angles;
            UiProbe.AllowSceneEffect = floor;
            Physics.LandingObstacle = null;
            Physics.LandingZones = Array.Empty<Collider>();
        }
    }

    private static void PrepareShepherdSwap(bool localChef = false)
    {
        ShepherdRound(3, localChef);
        Recruit(Runner);
        Chef.CharacterController.WorldExtents = new Vector3(.35f, .9f, .35f);
        Chef.CharacterController.transform.position = new Vector3(-5, 0, -2);
        Runner.FirstPersonCameraPosition.position = Runner.CharacterController.transform.position = new Vector3(2, 0, 1);
        Fighter.CharacterController.transform.position = new Vector3(2, 0, 7);
        Scout.CharacterController.transform.position = new Vector3(3, 0, 7);
        Require(Last(Chef).BoostUntil == 0, "recruiting a mole alone never opens a swap");
    }

    private static void CheckLocalShepherdSwap()
    {
        PrepareShepherdSwap(localChef: true);
        var view = ReportPacket(new MoleView { Actor = Runner.NetworkObjectId, Fov = 60, Aspect = 1.5f });
        Bus.Inject(Fighter.OwnerClientId, view);
        Require(Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 0,
            "another rat cannot report for the mole or open the local chef's swap");
        Fighter.CharacterController.transform.position = Scout.CharacterController.transform.position = new Vector3(2, 0, -3);
        int echoes = UiProbe.Echoes;
        Bus.Inject(Runner.OwnerClientId, view);
        Require(Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 30 && UiProbe.Echoes == echoes,
            "an empty scan spends the normal report cooldown without unlocking a swap");
        InputController.instance.sprint = true;
        Tick(Time.time + .125f);
        Require(Chef.Teleports == 0 && Runner.Teleports == 0, "Shift cannot use an empty scan");

        Fighter.CharacterController.transform.position = new Vector3(2, 0, 7);
        Tick(Mathf.CeilToInt(Time.time) + 30);
        float start = Time.time;
        double now = Net.ServerTime.Time;
        Bus.Inject(Runner.OwnerClientId, view);
        Require(UiProbe.Echoes == echoes + 1 && UiProbe.EchoUntil == now + 1.5 && Last(Chef).BoostUntil == now + 3 &&
            Last(Runner).Wait == 30 && Game.RatControllers.All(rat => Last(rat).BoostUntil == 0),
            "one hit opens only the chef's three server seconds and leaves the original marker at 1.5 seconds");
        Chef.CharacterController.isGrounded = false;
        InputController.instance.sprint = true;
        Tick(start + .5f);
        Require(Chef.Teleports == 0 && Runner.Teleports == 0 && Last(Chef).BoostUntil == now + 3,
            "the local chef can retry after getting back on the ground");
        Chef.CharacterController.isGrounded = true;
        Tick(start + 2.5f);
        Bus.Inject(Runner.OwnerClientId, view);
        Require(Last(Chef).BoostUntil == now + 3 && UiProbe.Echoes == echoes + 1,
            "a report retried during cooldown cannot refresh either deadline");
        var chefPoint = Chef.CharacterController.transform.position = new Vector3(-4, 0, 1);
        var molePoint = Runner.CharacterController.transform.position = new Vector3(4, 0, 2);
        var sign = CarryForMove(Runner, 4714, sign: true);
        int sent = Bus.Sent.Count;
        InputController.instance.sprint = true;
        Tick(start + 2.875f);
        Require(Chef.Teleports == 1 && Runner.Teleports == 1 && Chef.CharacterController.transform.position == molePoint &&
            Runner.CharacterController.transform.position == chefPoint && Effects(sent, EffectKind.ShepherdSwap).Length == 0,
            "local Shift after the marker fades swaps the current bodies once without sending anyone the chef's landing");
        RequireLeftBehind(sign, Runner, molePoint);
        Require(Last(Chef).BoostUntil == 0 && Last(Chef).Wait == 0 && Last(Chef).Cooldown == 0 &&
            Last(Runner).Job == Job.Mole && Last(Runner).Wait == 27.125f && Last(Runner).Cooldown == 30 && Runner.pickup.boxes == 0,
            "success consumes only the swap and preserves allegiance, report cooldown and cage deliveries");
    }

    private static void CheckShepherdSwapSettings()
    {
        var input = InputController.instance;
        var move = input.Move;
        foreach (bool shortWindow in new[] { true, false })
        {
            OpenWithSkills(() => PrepareShepherdSwap(localChef: true),
                (nameof(Tuning.MoleSwapTenths), shortWindow ? 10 : 100),
                (nameof(Tuning.MoleBoost), shortWindow ? 0 : 80));
            Chef.CharacterController.transform.position = new Vector3(2, 0, -2);
            float start = Time.time;
            var view = ReportPacket(new MoleView { Actor = Runner.NetworkObjectId, Fov = 60, Aspect = 1.5f });
            Bus.Inject(Runner.OwnerClientId, view);
            Require(Last(Chef).BoostUntil == start + (shortWindow ? 1 : 10) && UiProbe.EchoUntil == start + 1.5,
                "the custom swap window is independent of the report marker");
            input.Move = new Vector3(0, 1);
            Chef.CharacterController.velocity = Vector3.forward * 2;
            Chef.PhysicsTick();
            Require(Almost(Chef.WalkDuringStep, Chef.Acceleration * (shortWindow ? 1 : 1.8f)),
                "the opening report acceleration applies once even with two nearby markers");
            Tick(start + (shortWindow ? 1 : 9.9375f));
            PressShift();
            int expected = shortWindow ? 0 : 1;
            Require(Chef.Teleports == expected && Runner.Teleports == expected && Last(Chef).BoostUntil == 0,
                "a one-second swap expires at its boundary while a ten-second swap survives beyond the marker");
        }
        input.Move = move;
    }

    private static void CheckRemoteShepherdSwap()
    {
        PrepareShepherdSwap();
        byte[] beforeReport = Snapshot(Chef);
        int sent = Bus.Sent.Count;
        InputController.instance.taunt = true;
        Draw();
        var echoes = Effects(sent, EffectKind.Echo);
        double until = Net.ServerTime.Time + 3;
        Require(echoes.Length == 2 && echoes.All(e => e.Id == Chef.OwnerClientId && e.Cast.Start == until - 1.5) &&
            Last(Chef).BoostUntil == until && Last(Chef).MoleOwnerPlusOne == 1 && Last(Runner).Wait == 30,
            "two host-mole hits still open just one private window for the guest shepherd");
        byte[] open = Snapshot(Chef);
        var chefPoint = Chef.CharacterController.transform.position;
        var molePoint = Runner.CharacterController.transform.position;
        var meal = PickFood(Runner, 4718, .25f, instant: false);
        var cargo = meal.PickupInteractable;
        cargo.holdOffset = new Vector3(1);
        cargo.transform.position = molePoint + cargo.holdOffset;
        void Reject(string reason)
        {
            Request(Chef.OwnerClientId, 0);
            Require(Chef.Teleports == 0 && Runner.Teleports == 0 && Last(Chef).BoostUntil == until &&
                Effects(sent, EffectKind.ShepherdSwap).Length == 0 && cargo.Drops == 0 && Runner.HeldObject == cargo &&
                cargo.transform.position == molePoint + cargo.holdOffset && cargo.Alignments == 0, reason);
        }

        Request(Fighter.OwnerClientId, 0);
        var cheese = Chef.HoldCheese(4716);
        Reject("neither an uninvolved rat nor a chef carrying food may start a swap");
        Require(Chef.HeldObject == cheese && cheese.HeldBy == Chef && cheese.Drops == 0,
            "an occupied shepherd keeps the original item after rejection");
        cheese.Drop(Chef);
        Fighter.Grab(Chef);
        Reject("a captured rat prevents a swap");
        Require(Chef.HeldRat == Fighter && Fighter.pickup.drops == 0, "a rejected swap never frees the passenger");
        Fighter.pickup.DropRatServerRpc(new(Fighter), new(Chef));
        Runner.caged = true;
        Reject("a caged mole cannot swap");
        Runner.caged = false;
        Runner.HeldByVar.Value = new(Chef);
        Reject("an incomplete release does not make a held mole free");
        Runner.HeldByVar.Value = default;
        Runner.RatStateVar.Value = RatController.RatState.Stunned;
        Reject("a stunned mole cannot swap");
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        Runner.Teleport = new Component();
        Reject("a mole inside a tube cannot swap");
        Runner.Teleport = null;
        Runner.EnteredObject = new Component();
        Reject("a hidden mole cannot swap");
        Runner.EnteredObject = null;
        cargo.HeldByVar.Value = new(Scout);
        Reject("a one-sided mole grip cannot spend the hit or release the item");
        Require(cargo.HeldBy == Scout, "a failed swap leaves the other holder intact");
        cargo.HeldByVar.Value = new(Runner);
        cargo.OwnerClientId = Scout.OwnerClientId;
        Reject("the host refuses a mole's mismatched item owner before consuming the window");
        cargo.OwnerClientId = Runner.OwnerClientId;
        var previous = UiProbe.Interactables;
        var action = new EmergencyInteractable();
        action.IsActivatedVar.Value = true;
        UiProbe.Interactables = new Interactable[] { action, meal };
        Require(action.CanBeInteractedBy(Chef), "the empty-handed chef can deactivate a triggered alarm");
        action.StartInteract(Chef);
        action.Advance(2.5f);
        Reject("a timed chef interaction prevents swapping");
        Require(action.IsTimingVar.Value && action.InteractingPlayer == Chef && action.FillAmountVar.Value == .25f,
            "the chef's active alarm interaction continues");
        action.StopInteract(Chef);
        meal.StartInteract(Runner);
        meal.Advance(.75f);
        Reject("a mole eating the carried item cannot swap");
        Require(meal.IsTimingVar.Value && meal.InteractingPlayer == Runner && meal.FillAmountVar.Value == .5f,
            "a rejected swap does not interrupt eating");
        meal.StopInteract(Runner);
        UiProbe.Interactables = previous;
        Runner.IsGroundedVar.Value = false;
        Reject("an airborne mole cannot trade places");
        Runner.IsGroundedVar.Value = true;
        Runner.CharacterController.transform.position = chefPoint;
        Reject("overlapping destinations cannot consume the report");
        Runner.CharacterController.transform.position = molePoint;
        UiProbe.AllowSceneEffect = false;
        Reject("a missing floor cancels both landings");
        UiProbe.AllowSceneEffect = true;
        Physics.LandingObstacle = new Bounds { center = molePoint + Vector3.up, extents = new Vector3(2, .1f, 2) };
        Reject("a low ceiling over a rat does not fit the chef's standing capsule");
        Physics.LandingObstacle = new Bounds { center = chefPoint + new Vector3(0, .12f), extents = new Vector3(2, .1f, 2) };
        Reject("a wall at the mole's destination also cancels the chef's teleport");
        Physics.LandingObstacle = null;
        foreach (var zone in new Component[] { new DeathZone(), new TeleportTube() })
        {
            Physics.LandingZones = new[]
            {
                new Collider
                {
                    Parent = zone, isTrigger = true, bounds = new Bounds { center = molePoint, extents = new Vector3(2, 2, 2) }
                }
            };
            Reject("a landing in " + zone.GetType().Name + " cannot consume the window");
        }
        Physics.LandingZones = Array.Empty<Collider>();
        Tick(Time.time + .5f);
        Require(Last(Chef).BoostUntil == until && Last(Runner).Wait == 29.5f &&
            Runner.HeldObject == cargo && cargo.HeldBy == Runner && cargo.OwnerClientId == Runner.OwnerClientId,
            "a fresh personal frame retains both the deadline and the original cargo after rejected attempts");
        // This wall only blocks the old extended grip, not the mole's capsule.
        Physics.LandingObstacle = new Bounds { center = chefPoint + new Vector3(.8f), extents = new Vector3(.05f, .05f, .05f) };
        Request(Chef.OwnerClientId, 0);
        Physics.LandingObstacle = null;
        byte[] closed = Snapshot(Chef);
        Request(Chef.OwnerClientId, 0);
        RequireLeftBehind(cargo, Runner, molePoint);
        Require(meal.Meals == 0 && meal.IsSpawned, "the dropped food remains edible without a report discount");
        var landing = Effects(sent, EffectKind.ShepherdSwap).Single();
        Require(landing.Id == Chef.OwnerClientId && landing.Cast.Actor == Chef.NetworkObjectId && landing.Cast.Start == until &&
            new Vector3(landing.Cast.X, landing.Cast.Y, landing.Cast.Z) == molePoint && Chef.Teleports == 0 &&
            Runner.Teleports == 1 && Runner.CharacterController.transform.position == chefPoint &&
            Last(Chef).BoostUntil == 0 && Last(Runner).Wait == 29.5f,
            "one retry after clearing the landing sends only the chef's owner one cast and moves the host mole once");

        AsGuest(Chef, messages =>
        {
            void Press()
            {
                InputController.instance.sprint = true;
                Tick(Time.time + .0625f);
            }
            messages.Inject(Scout.OwnerClientId, open);
            messages.Inject(0, echoes[0].Bytes);
            Press();
            Require(messages.Sent.Count == 0, "a peer frame and a real marker cannot authorize guest Shift");
            messages.Inject(0, open);
            var held = Chef.HoldCheese(4717);
            Press();
            DropAsGuest(held, Chef);
            Require(messages.Sent.Count == 0, "a guest cannot request a swap while carrying an item");
            Press();
            var request = messages.Sent.Single();
            Require(request.Id == 0 && request.Channel == TestProtocol.Channel &&
                request.Bytes.SequenceEqual(BitConverter.GetBytes(_epoch).Concat(new byte[] { 0 })) && Chef.Teleports == 0,
                "empty-handed guest Shift sends only the primary action and waits for the server");
            messages.Inject(Scout.OwnerClientId, landing.Bytes);
            Require(Chef.Teleports == 0, "a peer cannot teleport the guest chef");
            var invalid = (byte[])landing.Bytes.Clone();
            BitConverter.GetBytes(float.NaN).CopyTo(invalid, sizeof(uint) + sizeof(int) + sizeof(ulong) + sizeof(double));
            messages.Inject(0, invalid);
            Require(Chef.Teleports == 0, "a nonfinite landing cannot consume the pending cast");
            Chef.NetworkObjectId++;
            messages.Inject(0, landing.Bytes);
            Chef.NetworkObjectId--;
            Require(Chef.Teleports == 0, "a cast for a different chef body cannot move the local controller");
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == 1 && Chef.CharacterController.transform.position == molePoint,
                "the guest chef lands at the mole's original position on the server's cast");
            messages.Inject(0, landing.Bytes);
            messages.Inject(0, closed);
            messages.Inject(0, open);
            messages.Inject(0, landing.Bytes);
            Press();
            Require(Chef.Teleports == 1 && Runner.Teleports == 1 && messages.Sent.Count == 1,
                "replayed landings before and after closure and repeated Shift cannot spend the same hit twice");
            var input = InputController.instance;
            var move = input.Move;
            input.Move = new Vector3(0, 1);
            Chef.CharacterController.velocity = Vector3.forward * 2;
            Chef.PhysicsTick();
            Require(Almost(Chef.WalkDuringStep, Chef.Acceleration * 1.25f),
                "spending the swap does not clear acceleration toward a live report");
            Tick((float)echoes[0].Cast.Start);
            Chef.CharacterController.velocity = Vector3.forward * 2;
            Chef.PhysicsTick();
            Require(Chef.WalkDuringStep == Chef.Acceleration, "swapping cannot extend acceleration beyond the marker");
            input.Move = move;
        }, beforeReport);

        AsGuest(Chef, messages =>
        {
            int previous = Chef.Teleports;
            messages.Inject(0, closed);
            messages.Inject(0, open);
            messages.Inject(0, landing.Bytes);
            Require(Chef.Teleports == previous, "a withdrawn window cannot be revived by replaying its grant and landing");
        }, open);
    }

    private static void CheckShepherdSwapExpiry()
    {
        PrepareShepherdSwap();
        InputController.instance.taunt = true;
        Draw();
        byte[] open = Snapshot(Chef);
        var cargo = CarryForMove(Runner, 4719);
        int before = Bus.Sent.Count;
        Tick(Time.time + 3);
        Request(Chef.OwnerClientId, 0);
        Require(Effects(before, EffectKind.ShepherdSwap).Length == 0 && Runner.Teleports == 0 &&
            Last(Chef).BoostUntil <= Net.ServerTime.Time && Last(Runner).Wait == 27 &&
            Runner.HeldObject == cargo && cargo.HeldBy == Runner && cargo.Drops == 0,
            "the server refuses the exact three-second boundary and preserves the report clock and mole's cargo");
        AsGuest(Chef, messages =>
        {
            InputController.instance.sprint = true;
            Tick(Time.time);
            Require(messages.Sent.Count == 0 && Chef.Teleports == 0,
                "a newly received but already expired frame cannot reopen guest Shift");
        }, open);

        foreach (bool chef in new[] { true, false })
        {
            PrepareShepherdSwap();
            InputController.instance.taunt = true;
            Draw();
            int start = Bus.Sent.Count;
            PlayerController actor = chef ? Chef : Runner;
            actor.NetworkObjectId += 900;
            Request(Chef.OwnerClientId, 0);
            Tick(Time.time + .5f);
            Require(Last(Chef).BoostUntil == 0 && Runner.Teleports == 0 && Effects(start, EffectKind.ShepherdSwap).Length == 0,
                "a new network identity cannot inherit a swap for the original " + actor.GetType().Name);
        }

        PrepareShepherdSwap();
        InputController.instance.taunt = true;
        Draw();
        Require(Last(Chef).BoostUntil == Net.ServerTime.Time + 3, "another round can open its own swap");
        int sent = Bus.Sent.Count;
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Request(Chef.OwnerClientId, 0);
        Tick(Time.time + .125f);
        Recruit(Fighter);
        Request(Chef.OwnerClientId, 0);
        Require(Effects(sent, EffectKind.ShepherdSwap).Length == 0 && Runner.Teleports == 0 && Fighter.Teleports == 0 &&
            Last(Chef).BoostUntil == 0 && Last(Fighter).Wait == 29.875f,
            "a dead mole and its replacement cannot spend the old hit, while the replacement inherits report cooldown");
    }
}
