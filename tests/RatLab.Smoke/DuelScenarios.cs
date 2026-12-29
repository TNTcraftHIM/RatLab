using System;
using System.Linq;
using BepInEx.Configuration;
using RatLab.Advanced;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static readonly Vector3 ChefHome = new(3, 0, 4);
    private static readonly Vector3 RatHome = new(3, 0, 8);

    private static ConfigEntry<bool> StyleOption(ChefStyle style) =>
        (ConfigEntry<bool>)_advanced.Config.Items[("Chef", style.ToString())];

    private static void CheckDuel()
    {
        var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
        var roles = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        var slots = (ConfigEntry<int>)_advanced.Config.Items[("Match", "SkillSlots")];
        int oldSlots = slots.Value;
        // Use the lobby, the actual draw, the stock controls and network handlers. No assignment override.
        foreach (var style in JobDraw.Styles)
            StyleOption(style).Value = style == ChefStyle.Gunslinger;
        foreach (var job in JobDraw.Roles)
            JobSwitch(job).Value = job is Job.Fighter or Job.Shaman or Job.Scout;
        slots.Value = 3;
        S.Terms["interact_shoot"] = "Shoot [amount]";
        CheckDuelDraw();
        CheckDuelWin();
        CheckDuelLoss();
        CheckDuelCleanup();
        EnterLobby(Time.time + 1);
        GunInteractable.InScene = Array.Empty<GunInteractable>();
        GunRange.Objects = null;
        slots.Value = oldSlots;
        foreach (var pair in styles)
            StyleOption(pair.Key).Value = pair.Value;
        foreach (var pair in roles)
            JobSwitch(pair.Key).Value = pair.Value;
    }

    private static GunInteractable StartDuelRound(ulong chefId = 0, int bullets = 0,
        string version = RatLab.API.Panel.Version, bool bot = false, bool taken = false)
    {
        SeatPlayers(3, chefId);
        ReportTaskVersions(version);
        Chef.IsBotVar.Value = bot;
        Chef.CharacterController.WorldExtents = new Vector3(.3f, .9f, .3f);
        Chef.CharacterController.transform.position = ChefHome;
        Chef.LeftArmTransform.position = ChefHome + new Vector3(-.25f, 1f);
        Chef.RightArmTransform.position = ChefHome + new Vector3(.25f, 1f);
        Chef.BodyTargetTransform.position = ChefHome + Vector3.up;
        Runner.CharacterController.transform.position = RatHome;
        var gun = new GunInteractable(0);
        gun.BulletCountVar.Value = bullets;
        GunInteractable.InScene = new[] { gun };
        if (taken)
            gun.Pickup.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        StartRound((float)Math.Ceiling(Time.time + 1));
        AimAt(RatHome + Vector3.up * .12f);
        GunRange.Objects = new[] { GunTarget(Runner) };
        return gun;
    }

    private static void AimAt(Vector3 point)
    {
        var eye = Chef.CameraPositionTransform;
        var cam = GameCamera.instance.Cam.transform;
        cam.position = eye.position = Chef.CharacterController.transform.position + Vector3.up * 1.6f;
        cam.forward = eye.forward = (point - eye.position).normalized;
        Chef.CharacterController.transform.forward = new Vector3(eye.forward.x, 0, eye.forward.z).normalized;
    }

    private static Collider GunTarget(RatController rat) => new()
    {
        Parent = rat,
        Tag = "GunHitbox",
        isTrigger = true,
        gameObject = new GameObject { layer = 8 },
        bounds = rat.CharacterController.bounds
    };

    private static Collider Obstruction(float distance) => new()
    {
        bounds = new Bounds
        {
            center = Chef.CameraPositionTransform.position + Chef.CameraPositionTransform.forward * distance,
            extents = new Vector3(.2f, .2f, .2f)
        }
    };

    private static void PressShift()
    {
        InputController.instance.sprint = true;
        Tick(Time.time);
        InputController.instance.sprint = false;
    }

    private static void CheckDuelDraw()
    {
        foreach (string version in new[] { null, "0.0.26", "0.0.27" })
        {
            var skipped = StartDuelRound(3, version: version);
            Require(Last(Chef).Style == ChefStyle.None && !Chef.HeldObject && skipped.Pickup.Pickups == 0,
                "a missing or outdated manifest removes the only enabled style and leaves the restaurant gun alone");
        }
        var gun = StartDuelRound(3, bot: true);
        Require(Last(Chef).Style == ChefStyle.None && gun.Pickup.Pickups == 0, "a bot cannot draw Gunslinger");
        gun = StartDuelRound(3, taken: true);
        Require(Last(Chef).Style == ChefStyle.Gunslinger && !Chef.HeldObject && gun.Pickup.HeldBy == Scout,
            "the initial grant cannot take a gun from another player");
        gun.Pickup.Drop(Scout);
        Tick(Time.time + .5f);
        Require(!Chef.HeldObject && gun.Pickup.Pickups == 1, "a failed initial grant cannot claim a later drop");

        StyleOption(ChefStyle.Listen).Value = true;
        gun = StartDuelRound(3, bullets: 2);
        var opening = Snapshot(Chef);
        int sent = Bus.Sent.Count;
        Request(3, 4);
        var offer = Effects(sent, EffectKind.ChefChoice).Single();
        Require(!Chef.HeldObject && offer.Cast.X == (int)ChefStyle.Listen && offer.Cast.Y == (int)ChefStyle.Gunslinger &&
            offer.Cast.Z == (int)ChefStyle.None, "the empty third slot and the new second choice have different codes");
        Request(3, 2);
        var selected = Snapshot(Chef);
        Request(3, 2);
        Tick(Time.time + .5f);
        Require(Last(Chef).Style == ChefStyle.Gunslinger && Chef.HeldObject == gun.Pickup && gun.Pickup.HeldBy == Chef &&
            gun.Pickup.Pickups == 1 && gun.OwnerClientId == 3 && gun.BulletCountVar.Value == 2,
            "confirmation grants the existing loaded gun exactly once without consuming ordinary ammunition");
        // Replay starts before confirmation, when the default Echo still has empty hands.
        gun.Pickup.Drop(Chef);
        CheckGuestChoice(opening, offer.Bytes, selected, ChefStyle.Gunslinger);
        StyleOption(ChefStyle.Listen).Value = false;
    }

    private static void CheckDuelWin()
    {
        var gun = StartDuelRound();
        gun.Update();
        Require(Last(Chef).Style == ChefStyle.Gunslinger && Last(Runner).Job is Job.Fighter or Job.Shaman or Job.Scout &&
            gun.Pickup.HeldBy == Chef && gun.EquipAwards == 0 && gun.GetText(Chef) == "Shoot 0",
            "the empty stock gun is equipped once without its manual pickup award");
        var item = CarryForMove(Runner, 8123);
        var target = GunTarget(Runner);
        void Miss(string why)
        {
            PressShift();
            Require(Last(Chef).Wait == 0 && Last(Runner).Duel.Empty && Chef.Teleports == 0 &&
                item.HeldBy == Runner && item.Drops == 0 && !UiProbe.DuelRoom && !UiProbe.DuelGhosts.HasValue, why);
        }
        gun.Pickup.Drop(Chef);
        gun.Update();
        Miss("empty hands cannot challenge even with the crosshair on a live rat");
        var cheese = Chef.HoldCheese(8890);
        Miss("any item other than the held gun is also rejected");
        cheese.Drop(Chef);
        gun.Pickup.CompleteInstantInteraction(Chef);
        gun.Update();
        Require(gun.EquipAwards == 1, "a deliberate stock pickup still reaches the normal award path");
        int misses = UiProbe.DuelMisses;
        AimAt(target.bounds.center + new Vector3(.24f));
        Miss("the crosshair cannot snap sideways to a nearby rat");
        Require(UiProbe.DuelMisses == misses + 1, "an actual aim miss reaches the free retry hint once");
        AimAt(target.bounds.center);
        GunRange.Objects = new[] { target, Obstruction(1) };
        Miss("a solid in front wins even if the hit buffer lists the rat first");
        var nearer = GunTarget(Scout);
        nearer.bounds = Obstruction(2).bounds;
        Scout.caged = true;
        GunRange.Objects = new[] { target, nearer };
        Miss("an ineligible nearer body cannot be skipped to challenge someone behind it");
        Scout.caged = false;
        GunRange.Objects = new[] { target };
        Runner.caged = true;
        Miss("a caged rat cannot enter");
        Runner.caged = false;
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Miss("a dead body cannot be selected");
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        var door = new CageDoorInteractable();
        door.StartInteract(Runner);
        UiProbe.Interactables = new Interactable[] { door };
        Miss("an active rescue cannot be interrupted by a duel");
        door.StopInteract(Runner);
        UiProbe.Interactables = Array.Empty<Interactable>();

        var trigger = Obstruction(.7f);
        trigger.isTrigger = true;
        GunRange.Objects = new[] { trigger, Obstruction(7), target };
        PressShift();
        var state = Last(Chef).Duel;
        var entered = Snapshot(Runner);
        var spectator = Snapshot(Scout);
        Require(state.Phase == DuelPhase.Active && state.Chef == Chef.NetworkObjectId && state.Rat == Runner.NetworkObjectId &&
            state.Gun == 0 && state.Ammo == 3 && state.Until == Net.ServerTime.Time + 10 &&
            Last(Chef).Wait == Last(Chef).Cooldown && Last(Chef).Wait > 0 &&
            Game.RatControllers.All(rat => Last(rat).Duel.Equals(state)),
            "one Shift commits ten seconds and three rounds immediately, with the same endpoints on all recipients");
        RequireLeftBehind(item, Runner, RatHome);
        Require(UiProbe.DuelRoom && UiProbe.DuelGhosts == (state.Chef, state.Rat) &&
            Vector3.Distance(Chef.CharacterController.transform.position, ChefHome) > 30 &&
            Runner.CharacterController.transform.position == RatHome && Chef.Teleports == 1 &&
            Chef.LeftArmRigidbody.position == Chef.ArmTargets.Left && Chef.CanControlCharacter(),
            "the chef owner moves with both arms and requests both silhouettes without driving the remote rat");
        var spare = new PickUpInteractable { NetworkObjectId = 8831 };
        Chef.PossibleInteractables.AddRange(new Interactable[] { gun.Pickup, gun, gun.Reload, spare, Runner.pickup });
        Chef.Interact();
        Runner.Grab(Chef);
        int thunders = GameCamera.instance.Thunders;
        GameCamera.instance.DoThunder();
        Require(Chef.PossibleInteractables.Single() == gun && !Runner.IsHeldByChef &&
            GameCamera.instance.Thunders == thunders, "only the stock fire action survives, with no grab or thunder shake");
        gun.Pickup.Drop(Chef);
        gun.Pickup.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        gun.Reload.LoadGunServerRpc(new(spare));
        gun.ShootServerRpc(Vector3.zero, Vector3.forward, Chef.OwnerClientId);
        Require(gun.GetText(Chef) == "Shoot 3" && gun.BulletCountVar.Value == 0 && gun.Pickup.HeldBy == Chef &&
            spare.IsSpawned && gun.StockShots == 0 && gun.Reload.Loads == 0,
            "the original gun reports duel ammunition and rejects stale drop, pickup, reload and lethal requests");
        Runner.TauntServerRpc();
        var cupboard = new RatEnterable();
        cupboard.LetRatEnterServerRpc(new(Runner));
        PressShift();
        Require(Last(Runner).Wait == 0 && Last(Runner).BoostUntil == 0 && !Runner.EnteredObject &&
            Last(Chef).Duel.Equals(state) && Chef.Teleports == 1, "neither participant can cast or enter a hiding place");
        var teammate = Game.RatControllers.First(rat => rat != Runner && Last(rat).Job is Job.Fighter or Job.Scout);
        teammate.TauntServerRpc();
        Require(Last(teammate).BoostUntil > Net.ServerTime.Time && Last(Chef).Duel.Equals(state),
            "a nonparticipant's ability remains available during the duel");
        item.PickupServerRpc(new(teammate), teammate.OwnerClientId);
        item.DropServerRpc(new(Runner));
        Require(item.HeldBy == teammate && item.Drops == 1,
            "a late drop from the participant cannot remove the item from its next holder");
        item.Drop(teammate);

        // The remote owner has replicated a position in the room. The host aim must still hit its collider.
        Runner.CharacterController.transform.position = Chef.CharacterController.transform.position + Vector3.forward * 4;
        target = GunTarget(Runner);
        AimAt(target.bounds.center);
        GunRange.Objects = new[] { target, Obstruction(2) };
        gun.CompleteInstantInteraction(Chef);
        var remaining = Snapshot(Runner);
        Require(Last(Chef).Duel.Ammo == 2 && gun.GetText(Chef) == "Shoot 2" && gun.BulletCountVar.Value == 0 &&
            Chef.Teleports == 1, "shooting cover spends one duel round without moving the owner again");
        GunRange.Objects = new[] { target };
        AimAt(target.bounds.center + new Vector3(.5f));
        gun.CompleteInstantInteraction(Chef);
        Require(Last(Chef).Duel.Ammo == 1 && gun.BulletCountVar.Value == 0, "a second aimed miss spends one more");
        AimAt(target.bounds.center);
        gun.CompleteInstantInteraction(Chef);
        var result = Last(Chef).Duel;
        var won = Snapshot(Runner);
        Require(result.Phase == DuelPhase.Won && result.Ammo == 0 && result.Until == Net.ServerTime.Time + 1.25 &&
            gun.StockShots == 0 && gun.Effects == 3 && gun.BulletCountVar.Value == 1 && gun.Reload.Loads == 1 &&
            Runner.RatStateVar.Value == RatController.RatState.Normal && Last(Runner).Duel.Equals(result),
            "a last-round hit wins once without a lethal shot or loss and loads one ordinary bullet");
        Require(!UiProbe.DuelRoom && !UiProbe.DuelGhosts.HasValue && Chef.Teleports == 2 &&
            Chef.CharacterController.transform.position == ChefHome && Chef.CanControlCharacter() &&
            gun.GetText(Chef) == "Shoot 1" && Chef.HeldObject == gun.Pickup,
            "the winning chef and the original gun return before the result expires");
        gun.CompleteInstantInteraction(Chef);
        Require(gun.StockShots == 1 && gun.BulletCountVar.Value == 0, "the next restaurant shot is a stock shot again");
        Runner.CharacterController.transform.position = RatHome;
        CheckRatAndSpectator(entered, remaining, won, spectator, gun);
    }

    private static void CheckRatAndSpectator(byte[] entered, byte[] remaining, byte[] won, byte[] spectator, GunInteractable gun)
    {
        var originalLook = Quaternion.Euler(10, 25, 0);
        Runner.FirstPersonCameraPosition.rotation = originalLook;
        // Replay the client's stale item links before delivery of the host's drop.
        var pending = new PickUpInteractable { NetworkObjectId = 8123, OwnerClientId = Runner.OwnerClientId };
        pending.transform.position = RatHome;
        pending.HeldByVar.Value = new(Runner);
        Runner.HeldObject = pending;
        AsGuest(Runner, messages =>
        {
            var body = Runner.CharacterController;
            Require(UiProbe.DuelRoom && Vector3.Distance(body.transform.position, RatHome) > 30 &&
                Runner.CanControlCharacter() && Game.GetControlledPlayerController() == Runner,
                "a guest receiving the active phase first keeps its own body and controls");
            pending.FixedUpdate();
            Require(pending.Alignments == 0 && pending.FollowSteps == 0 && pending.transform.position == RatHome,
                "teleport and the next physics step cannot pull a stale item away from its departure point");
            pending.HeldByVar.Value = default;
            Runner.HeldObject = null;
            Runner.SimulateThrust = body.SimulateMovement = true;
            InputController.instance.Move = new Vector3(1);
            for (int step = 0; step < 10; step++)
                Runner.PhysicsTick();
            Require(Almost(body.AppliedStep.x / Time.fixedDeltaTime, 3.8f),
                "the owner accelerates through the patched and stock movement step");
            InputController.instance.Move = Vector3.zero;
            for (int step = 0; step < 10; step++)
                Runner.PhysicsTick();
            Require(Almost(body.AppliedStep.x, 0), "releasing movement stops the dodging rat");
            Runner.TapJump();
            Runner.PhysicsTick();
            InputController.instance.Move = new Vector3(1);
            var moved = body.transform.position;
            messages.Inject(0, entered);
            messages.Inject(0, remaining);
            Draw();
            Require(Runner.NativeJumps == 1 && body.AppliedStep.y > 0 && body.transform.position == moved &&
                Decode<Frame>(UiProbe.LocalFrame).Duel.Ammo == 2,
                "jump and movement survive repeated active snapshots and ammunition changes");
            messages.Inject(0, won);
            Draw();
            Require(body.transform.position == RatHome && Runner.FirstPersonCameraPosition.rotation.Equals(originalLook) &&
                !UiProbe.DuelRoom && !UiProbe.DuelGhosts.HasValue && Runner.CanControlCharacter() && messages.Sent.Count == 0,
                "the result returns the rat and its view immediately with no local skill or control transfer");
            body.transform.position += Vector3.forward;
            messages.Inject(0, won);
            Require(body.transform.position == RatHome + Vector3.forward, "repeating a result cannot drag the owner back twice");
            Runner.SimulateThrust = body.SimulateMovement = false;
        }, entered);
        AsGuest(Scout, messages =>
        {
            var origin = Scout.CharacterController.transform.position;
            int effects = gun.Effects;
            gun.GunEffectClientRpc(Vector3.forward);
            Require(UiProbe.DuelRoom && UiProbe.DuelGhosts.HasValue && Scout.CanControlCharacter() &&
                Scout.CharacterController.transform.position == origin && gun.Effects == effects,
                "a third player builds the room but receives neither transport nor the gun's camera shake");
            NetworkManager.Singleton.Disconnect(0);
            Require(!UiProbe.DuelRoom && !UiProbe.DuelGhosts.HasValue, "a disconnect clears the observer's scene");
        }, spectator);
        AsGuest(Runner, messages =>
        {
            NetworkManager.Singleton.Disconnect(0);
            Require(Runner.CharacterController.transform.position == RatHome && Runner.ControllerEnabled &&
                !UiProbe.DuelRoom && !UiProbe.DuelGhosts.HasValue, "the owner retreats even after losing the connection");
        }, entered);
        AsGuest(Runner, messages =>
        {
            var until = (float)Decode<Frame>(entered).Duel.Until;
            Tick(until - .125f);
            Draw();
            Require(UiProbe.DuelRoom && Runner.CharacterController.transform.position != RatHome,
                "a short snapshot gap cannot remove the floor before expiry");
            Tick(until);
            Draw();
            messages.Inject(0, entered);
            Require(!UiProbe.DuelRoom && Runner.CharacterController.transform.position == RatHome,
                "missing results and a late active frame cannot strand the rat beyond the deadline");
        }, entered);
    }

    private static byte[] DuelPacket(ulong target, byte shot = 0, double until = 0)
    {
        var lens = GameCamera.instance.Cam.transform;
        var request = new DuelRequest
        {
            Target = target,
            X = lens.position.x,
            Y = lens.position.y,
            Z = lens.position.z,
            Dx = lens.forward.x,
            Dy = lens.forward.y,
            Dz = lens.forward.z,
            Shot = shot,
            Until = until
        };
        using var packet = new FastBufferWriter(45, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in request);
        return packet.Data;
    }

    private static void CheckDuelLoss()
    {
        var gun = StartDuelRound(3, bullets: 2);
        var opening = Snapshot(Chef);
        var start = DuelPacket(Runner.NetworkObjectId);
        int before = Bus.Sent.Count;
        Bus.Inject(3, start, TestProtocol.PreviousChannel);
        Bus.Inject(1, start);
        Bus.Inject(3, start.Take(37).ToArray());
        Bus.Inject(3, DuelPacket(Scout.NetworkObjectId));
        var falseEye = (byte[])start.Clone();
        BitConverter.GetBytes(88f).CopyTo(falseEye, sizeof(uint) + sizeof(ulong));
        Bus.Inject(3, falseEye);
        var changedTarget = GunTarget(Scout);
        changedTarget.bounds = Obstruction(2).bounds;
        GunRange.Objects = new[] { GunTarget(Runner), changedTarget };
        Bus.Inject(3, start);
        GunRange.Objects = new[] { GunTarget(Runner), Obstruction(1.25f) };
        Bus.Inject(3, start);
        Require(Bus.Sent.Count == before && !UiProbe.DuelRoom && Last(Chef).Wait == 0,
            "the host rejects old, wrong-owner, truncated, retargeted, displaced and obstructed requests for free");
        GunRange.Objects = new[] { GunTarget(Runner) };
        Bus.Inject(3, start);
        var active = Snapshot(Chef);
        var state = Decode<Frame>(active).Duel;
        Require(state.Phase == DuelPhase.Active && Last(Runner).Duel.Equals(state) &&
            Runner.CharacterController.transform.position != RatHome && Chef.Teleports == 0,
            "a valid guest challenge moves only the rat owned by the host");
        var remote = UiProbe.DuelRoom.position + new Vector3(0, .01f, -2);
        Chef.CharacterController.transform.position = remote;
        AimAt(remote + Vector3.forward * 4);
        GunRange.Objects = Array.Empty<Collider>();
        var first = DuelPacket(state.Gun, 3, state.Until);
        before = Bus.Sent.Count;
        Bus.Inject(1, first);
        Bus.Inject(3, DuelPacket(state.Gun + 1, 3, state.Until));
        Bus.Inject(3, DuelPacket(state.Gun, 3, state.Until - .25));
        Bus.Inject(3, DuelPacket(state.Gun, 2, state.Until));
        Bus.Inject(3, start);
        Require(Bus.Sent.Count == before && gun.Effects == 0, "other shooters, guns, duels and out-of-order shots cost nothing");
        Bus.Inject(3, first);
        var next = Snapshot(Chef);
        Bus.Inject(3, first);
        Require(Last(Chef).Duel.Ammo == 2 && gun.Effects == 1 && gun.BulletCountVar.Value == 2,
            "a duplicated guest shot spends exactly one duel round and no live ammunition");
        Bus.Inject(3, DuelPacket(state.Gun, 2, state.Until));
        Bus.Inject(3, DuelPacket(state.Gun, 1, state.Until));
        var lost = Snapshot(Chef);
        var result = Decode<Frame>(lost).Duel;
        gun.ShootServerRpc(Vector3.zero, Vector3.forward, 3);
        Require(result.Phase == DuelPhase.Lost && result.Ammo == 0 && result.Until == Net.ServerTime.Time + 1.25 &&
            Runner.CharacterController.transform.position == RatHome && Runner.CanControlCharacter() &&
            !UiProbe.DuelRoom && gun.StockShots == 0 && gun.Effects == 3 && gun.BulletCountVar.Value == 2,
            "emptying the chamber sends both players home, protects live ammunition and only stuns the chef");

        Chef.CharacterController.transform.position = ChefHome;
        AimAt(RatHome + Vector3.up * .12f);
        GunRange.Objects = new[] { GunTarget(Runner) };
        AsGuest(Chef, messages =>
        {
            gun.SetOwner(3);
            gun.Update();
            PressShift();
            var packet = messages.Sent.Single();
            Require(packet.Id == 0 && packet.Channel == TestProtocol.Channel && packet.Bytes.SequenceEqual(start) &&
                packet.Delivery == NetworkDelivery.ReliableSequenced && Chef.Teleports == 0 && gun.EquipAwards == 0,
                "one guest Shift sends exactly the host-tested eye ray and waits for the server before moving");
            messages.Inject(0, active);
            messages.Inject(0, active);
            Require(Chef.Teleports == 1 && Chef.CanControlCharacter() && gun.GetText(Chef) == "Shoot 3",
                "one authoritative entry lets the guest shoot without spending a real bullet");
            Chef.CharacterController.transform.position = remote;
            AimAt(remote + Vector3.forward * 4);
            gun.CompleteInstantInteraction(Chef);
            Require(messages.Sent.Count == 2 && messages.Sent.Last().Bytes.SequenceEqual(first) &&
                gun.GetText(Chef) == "Shoot 3" && gun.StockShots == 0,
                "the guest sends gun, remaining rounds and deadline and waits for confirmation before counting down");
            messages.Inject(0, next);
            Require(gun.GetText(Chef) == "Shoot 2" && Chef.Teleports == 1,
                "the second state updates the shot prompt without a second teleport");
            messages.Inject(0, lost);
            Require(Chef.Teleports == 2 && Chef.CharacterController.transform.position == ChefHome &&
                !Chef.CanControlCharacter() && !UiProbe.DuelRoom && !UiProbe.DuelGhosts.HasValue,
                "the remote losing chef returns while the result is still visible");
            Tick((float)result.Until - .125f);
            Require(!Chef.CanControlCharacter(), "the stun lasts through the last fraction");
            Tick((float)result.Until);
            Require(Chef.CanControlCharacter(), "the guest can move at exactly 1.25 seconds without another snapshot");
        }, opening);
    }

    private static void CheckDuelCleanup()
    {
        Net.ServerTime.Offset = 1.5;
        var gun = StartDuelRound(0, bullets: 2);
        PressShift();
        float start = Time.time;
        Require(Last(Chef).Duel.Until == start + 11.5, "the duel uses synchronized server time");
        Tick(start + 9.875f);
        Require(Last(Chef).Duel.Phase == DuelPhase.Active && Chef.Teleports == 1,
            "the room remains active until the full ten seconds elapse");
        Tick(start + 10);
        Require(Last(Chef).Duel.Phase == DuelPhase.Lost && Last(Chef).Duel.Ammo == 3 && !Chef.CanControlCharacter() &&
            Chef.CharacterController.transform.position == ChefHome && gun.BulletCountVar.Value == 2,
            "timing out without firing returns the chef and stuns without changing the stock gun");
        Tick(start + 11.25f);
        Require(Last(Chef).Duel.Empty && Chef.CanControlCharacter() && !UiProbe.DuelRoom,
            "the exact stun deadline clears the entire state");
        AimAt(RatHome + Vector3.up * .12f);
        PressShift();
        Require(Last(Chef).Duel.Empty && Last(Chef).Wait > 0, "the ordinary main skill cooldown outlasts the stun");
        Tick(start + Last(Chef).Cooldown);
        PressShift();
        Require(Last(Chef).Duel.Phase == DuelPhase.Active && Last(Chef).Duel.Ammo == 3 && gun.Pickup.Pickups == 1 &&
            gun.BulletCountVar.Value == 2, "the same loaded gun gets three fresh duel rounds without a second grant");
        Game.CurrentGameState.Value = GameState.InLobby;
        Require(Chef.CharacterController.transform.position == ChefHome && !UiProbe.DuelRoom && !UiProbe.DuelGhosts.HasValue,
            "the lobby transition returns a still-active chef without a result");
        Net.ServerTime.Offset = 0;
        gun = StartDuelRound();
        PressShift();
        Net.Disconnect(Runner.OwnerClientId);
        Tick(Time.time + .125f);
        Require(Last(Chef).Duel.Phase == DuelPhase.Cancelled && Chef.CanControlCharacter() &&
            !UiProbe.DuelRoom && !UiProbe.DuelGhosts.HasValue && Chef.CharacterController.transform.position == ChefHome &&
            gun.BulletCountVar.Value == 0, "a disconnected opponent cancels without stun or reward");

        StartDuelRound();
        PressShift();
        int rating = Game.RestaurantRatingVar.Value;
        Game.CheckResults = true;
        Game.RestaurantRatingVar.Value = 1;
        Fighter.caged = Scout.caged = true;
        Game.SettleGoals();
        Require(Game.CurrentGameState.Value == GameState.InGame && Game.AllCaught == 0 &&
            Last(Chef).Duel.Phase == DuelPhase.Active, "the rat in the room still counts as free for victory checks");
        Game.RestaurantRatingVar.Value = 0;
        Game.SettleGoals();
        Require(Game.CurrentGameResult.Value == GameResult.RatsCompletedGoals && !UiProbe.DuelRoom &&
            !UiProbe.DuelGhosts.HasValue && Chef.CharacterController.transform.position == ChefHome,
            "a restaurant victory ends the room immediately without waiting for a shot or a timeout");
        Game.CheckResults = false;
        Game.CurrentGameResult.Value = GameResult.None;
        Game.RestaurantRatingVar.Value = rating;
    }
}
