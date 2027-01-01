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
        Registered(style.ToString())?.Enabled ?? (ConfigEntry<bool>)_advanced.Config.Items[("Chef", style.ToString())];

    private static void CheckDuel()
    {
        var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
        var roles = JobDraw.Roles.ToDictionary(job => job, job => JobSwitch(job).Value);
        var fill = MatchOption("FillRoles");
        bool oldFill = fill.Value;
        bool floor = UiProbe.AllowSceneEffect;
        UiProbe.AllowSceneEffect = true;
        // Use the lobby, the actual draw, the stock controls and network handlers. No assignment override.
        foreach (var style in JobDraw.Styles)
            StyleOption(style).Value = style == ChefStyle.Gunslinger;
        foreach (var job in JobDraw.Roles)
            JobSwitch(job).Value = job is Job.Fighter or Job.Shaman or Job.Scout;
        fill.Value = true;
        // 下面各局按三发写。默认几发由设置页那一组核对。
        var shots = Skill("gunslinger.shots");
        int oldShots = shots.Value;
        shots.Value = 3;
        S.Terms["interact_shoot"] = "Shoot [amount]";
        CheckDuelDraw();
        CheckGunRecall();
        CheckGunRecallGuards();
        CheckGunRecallFromGhost();
        CheckGunRecallGuest();
        CheckGunRecallRecovery();
        CheckGunBar();
        CheckDuelWarning();
        CheckLateDuelEffect();
        CheckChallengeAim();
        CheckDuelWin();
        CheckDuelLoss();
        CheckDuelLastShot();
        CheckDuelReward();
        CheckDuelSettings();
        CheckDuelCleanup();
        EnterLobby(Time.time + 1);
        GunInteractable.InScene = Array.Empty<GunInteractable>();
        GunRange.Objects = null;
        UiProbe.AllowSceneEffect = floor;
        fill.Value = oldFill;
        shots.Value = oldShots;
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
        float start = (float)Math.Ceiling(Time.time + 1);
        if (version != RatLab.API.Panel.Version)
        {
            StartRejectedRound(start);
            return gun;
        }
        StartSession(start, Phase.Match);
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
        // A registered role reads its key later in the same frame.
        Invoke(_advanced, "LateUpdate");
        InputController.instance.sprint = false;
    }

    // Keep the key down for as many frames as the scenario needs, then let go.
    private static void HoldShift()
    {
        InputController.instance.sprint = InputController.instance.sprintHeld = true;
        Invoke(_advanced, "LateUpdate");
    }

    private static void KeepHolding() => Invoke(_advanced, "LateUpdate");

    private static void ReleaseShift()
    {
        InputController.instance.sprintHeld = false;
        Invoke(_advanced, "LateUpdate");
    }

    private static void PressShift(float seconds)
    {
        Time.time = seconds;
        PressShift();
    }

    // Shift with empty hands is the same press without a rat.
    private static byte[] RecallPacket()
    {
        var lens = GameCamera.instance.Cam.transform;
        return PressPacket(RoleKeys.Of(ChefStyle.Gunslinger), NetworkManager.Singleton.ServerTime.Time, lens.position, lens.forward);
    }

    // The press locks the pair, and the arena opens when the ring has closed a quarter of a second later.
    private static void Challenge()
    {
        int marks = UiProbe.MarkHits;
        var chef = Chef.CharacterController.transform.position;
        var rat = Runner.CharacterController.transform.position;
        PressShift();
        Require(UiProbe.MarkHits == marks + 1, "the shooter sees one ring close, not another for the host's own check");
        Require(Last(Chef).Duel.Empty && Last(Chef).Wait == 0 &&
            Chef.CharacterController.transform.position == chef && Runner.CharacterController.transform.position == rat,
            "a press neither moves anyone nor spends the cooldown while the ring is still closing");
        Tick(Time.time + .25f);
    }

    private static void CheckDuelDraw()
    {
        foreach (string version in new[] { null, "0.0.26", "0.0.27", "0.0.29", "0.0.30", "0.0.31", "0.0.32", "0.0.33", "0.0.34", "0.0.35", "0.0.36", "0.0.37", "0.0.38" })
        {
            var skipped = StartDuelRound(3, version: version);
            Require(!Chef.HeldObject && skipped.Pickup.Pickups == 0,
                "a rejected role round leaves the restaurant gun alone");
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
            gun.Pickup.Pickups == 1 && gun.OwnerClientId == 3 && gun.BulletCountVar.Value == 2 &&
            Last(Chef).GunRecallUntil == 0,
            "confirmation grants the existing loaded gun exactly once without consuming ordinary ammunition");
        // Replay starts before confirmation, when the default Echo still has empty hands.
        gun.Pickup.Drop(Chef);
        CheckGuestChoice(opening, offer.Bytes, selected, ChefStyle.Gunslinger);
        StyleOption(ChefStyle.Listen).Value = false;

        StyleOption(ChefStyle.Exile).Value = true;
        gun = StartDuelRound(3);
        StyleOption(ChefStyle.Exile).Value = false;
        sent = Bus.Sent.Count;
        Request(3, 4);
        var until = Effects(sent, EffectKind.ChefChoice).Single().Cast.Start;
        Require(Decode<Frame>(Snapshot(Chef)).Style == ChefStyle.Gunslinger && !Chef.HeldObject,
            "the first choice is a provisional Gunslinger");
        PressChefSkill(3, ChefStyle.Gunslinger);
        Require(gun.Pickup.Pickups == 0, "recall cannot claim the gun during selection");
        // The first press after the deadline opens the role, which hands over the opening gun before it looks at the press.
        Time.time = (float)until;
        PressChefSkill(3, ChefStyle.Gunslinger);
        Tick(Time.time);
        Require(gun.Pickup.Pickups == 1 && Chef.HeldObject == gun.Pickup && Last(Chef).GunRecallUntil == 0,
            "choice timeout equips exactly once and spends no recall");
        gun.Pickup.Drop(Chef);
        Tick(Time.time + .5f);
        Require(!Chef.HeldObject && gun.Pickup.Pickups == 1, "the opening grant cannot repeat after a drop");

    }

    private static void CheckGunRecall()
    {
        var gun = StartDuelRound(bullets: 2);
        var pickup = gun.Pickup;
        gun.Update();
        pickup.Drop(Chef);
        gun.Update();
        gun.Body.position = gun.transform.position = new Vector3(150, -25, -80);
        Tick(Time.time + .5f);
        int misses = UiProbe.DuelMisses, smoke = UiProbe.WarpSmoke.Count;
        var lying = gun.transform.position;
        PressShift();
        var state = Last(Chef);
        Require(UiProbe.WarpSmoke.Count == smoke + 2 && UiProbe.WarpSmoke[smoke] == lying,
            "a recall puffs once where the gun was lying and once by the chef's hand");
        Require(state.GunRecallUntil == Net.ServerTime.Time + 90 && state.Wait == 0 && state.Duel.Empty &&
            Chef.HeldObject == pickup && pickup.HeldBy == Chef && pickup.Pickups == 2 && UiProbe.DuelMisses == misses,
            "empty-handed Shift recalls the original gun once without aiming, challenging or spending the duel cooldown");
        gun.Update();
        pickup.FixedUpdate();
        Require(GunInteractable.InScene.Single() == gun && gun.NetworkObjectId == 0 && gun.OwnerClientId == Chef.OwnerClientId &&
            gun.BulletCountVar.Value == 2 && gun.EquipAwards == 0 && gun.StockShots == 0 && gun.Reload.Loads == 0 &&
            gun.transform.position == ChefHome && Game.RatControllers.All(rat => Last(rat).GunRecallUntil == 0),
            "the same loaded gun follows the chef from below the floor without a manual award or a public deadline");

        var stale = new PickUpInteractable { NetworkObjectId = 9240 };
        pickup.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        pickup.DropServerRpc(new(Scout));
        stale.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        Runner.Grab(Chef);
        Require(pickup.Pickups == 2 && pickup.Drops == 1 && pickup.HeldBy == Chef && Chef.HeldObject == pickup &&
            !Scout.HeldObject && !stale.HeldBy && !Runner.IsHeldByChef && !Chef.HeldRat && gun.IsOwner,
            "stale grab, pickup and drop requests cannot displace the recalled gun or steal another object");
        pickup.Drop(Chef);
        gun.Update();
        stale.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        pickup.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        Require(Chef.HeldObject == stale && stale.HeldBy == Chef && !pickup.HeldBy && pickup.Pickups == 2,
            "normal pickup resumes after dropping the gun and an old gun request cannot overwrite it");
        stale.Drop(Chef);
        Runner.Grab(Chef);
        Require(Runner.IsHeldByChef && Chef.HeldRat == Runner, "the chef can grab again after dropping the gun");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        pickup.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        pickup.DropServerRpc(new(Chef));
        Require(Scout.HeldObject == pickup && pickup.HeldBy == Scout && gun.OwnerClientId == Scout.OwnerClientId &&
            pickup.Drops == 2 && gun.BulletCountVar.Value == 2, "a stale chef drop cannot release a rat's later pickup");
        pickup.Drop(Scout);
        PressShift();
        Require(!Chef.HeldObject && !pickup.HeldBy && pickup.Drops == 3 && Last(Chef).GunRecallUntil == state.GunRecallUntil,
            "a normal rat drop cannot bypass the chef's recall timer");
        Require(UiProbe.WarpSmoke.Count == smoke + 2, "a refused recall makes no smoke");
        pickup.CompleteInstantInteraction(Chef);
        gun.Update();
        Require(gun.EquipAwards == 1 && Chef.HeldObject == pickup, "manual gun pickup remains available during recall cooldown");
    }

    private static void CheckGunRecallGuards()
    {
        var gun = StartDuelRound(3, bullets: 2, taken: true);
        var pickup = gun.Pickup;
        void Reject(string reason)
        {
            int before = Bus.Sent.Count;
            PressChefSkill(3, ChefStyle.Gunslinger);
            Require(Bus.Sent.Count == before && Last(Chef).GunRecallUntil == 0 && Last(Chef).Wait == 0 &&
                pickup.Pickups == 1 && gun.BulletCountVar.Value == 2, reason);
        }
        Require(Last(Chef).GunRecallUntil == 0, "an unavailable opening gun consumes no recall cooldown");
        Reject("a rat holding the gun prevents recall");
        Require(pickup.HeldBy == Scout && Scout.HeldObject == pickup, "failed recall cannot force a drop");
        pickup.Drop(Scout);
        var item = Chef.HoldCheese(9241);
        Reject("a chef holding food cannot recall");
        item.Drop(Chef);
        Runner.Grab(Chef);
        Reject("a chef carrying a rat cannot recall");
        Runner.pickup.DropRatServerRpc(new(Runner), new(Chef));
        var previous = UiProbe.Interactables;
        var timer = new CageDoorInteractable();
        UiProbe.Interactables = new Interactable[] { timer };
        timer.StartTimedInteractionServerRpc(new(Chef));
        Require(timer.IsTimingVar.Value, "the host observes the chef's active interaction");
        Reject("recall cannot interrupt a native timed action");
        timer.StopInteract(Chef);
        UiProbe.Interactables = previous;
        GunInteractable.InScene = Array.Empty<GunInteractable>();
        Reject("recall cannot create a missing gun");
        var duplicate = new GunInteractable(9242);
        GunInteractable.InScene = new[] { gun, duplicate };
        Reject("two spawned guns cannot select an arbitrary candidate");
        Require(duplicate.Pickup.Pickups == 0, "neither duplicate is touched");
        GunInteractable.InScene = new[] { gun };
        gun.IsSpawned = false;
        Reject("a despawned gun cannot be recalled");
        gun.IsSpawned = true;
        gun.SetOwner(Scout.OwnerClientId);
        Reject("a gun awaiting ownership transfer stays put");
        gun.SetOwner(0);
        pickup.HoldableByChef = false;
        Reject("an ineligible gun cannot be picked up");
        pickup.HoldableByChef = true;
        pickup.IsOwner = false;
        Reject("a native pickup that is rejected cannot charge recall");
        pickup.IsOwner = true;
        PressChefSkill(Scout.OwnerClientId, ChefStyle.Gunslinger);
        Require(!pickup.HeldBy && pickup.Pickups == 1, "a rat cannot recall for the chef");
        PressChefSkill(3, ChefStyle.Gunslinger);
        Require(Last(Chef).GunRecallUntil == Net.ServerTime.Time + 90 && Chef.HeldObject == pickup &&
            pickup.HeldBy == Chef && pickup.Pickups == 2 && gun.OwnerClientId == 3,
            "a valid remote retry succeeds immediately after the original gun becomes available");
    }

    private static void CheckGunRecallFromGhost()
    {
        StyleOption(ChefStyle.Listen).Value = true;
        var gun = StartDuelRound(3, bullets: 2);
        StyleOption(ChefStyle.Listen).Value = false;
        var pickup = gun.Pickup;
        var ghost = DieAndSpawn(Scout);
        var from = RatHome + Vector3.up;

        // Replay the synchronized hand and ownership of the remote ghost before the chef chooses a style.
        void HoldGun()
        {
            gun.Body.position = gun.transform.position = from;
            gun.SetOwner(ghost.OwnerClientId);
            pickup.HeldByVar.Value = new(ghost);
            ghost.HeldObject = pickup;
        }
        HoldGun();
        int smoke = UiProbe.WarpSmoke.Count;
        Request(3, 4);
        Request(3, 2);
        Tick(Time.time + .5f);
        Require(Last(Chef).Style == ChefStyle.Gunslinger && !Chef.HeldObject && ghost.HeldObject == pickup &&
            pickup.HeldBy == ghost && pickup.Drops == 0 && gun.OwnerClientId == ghost.OwnerClientId &&
            Last(Chef).GunRecallUntil == 0, "the automatic opening grant cannot take a ghost's gun");
        var ready = Snapshot(Chef);
        gun.SetOwner(0);
        PressChefSkill(3, ChefStyle.Gunslinger);
        Require(!Chef.HeldObject && pickup.HeldBy == ghost && ghost.HeldObject == pickup && pickup.Drops == 0 &&
            Last(Chef).GunRecallUntil == 0 && gun.BulletCountVar.Value == 2 && UiProbe.WarpSmoke.Count == smoke,
            "unconfirmed ghost ownership blocks recall without a drop, smoke or cooldown");
        gun.SetOwner(ghost.OwnerClientId);
        PressChefSkill(3, ChefStyle.Gunslinger);
        Require(!ghost.HeldObject && pickup.Drops == 1 && pickup.Pickups == 1 && pickup.HeldBy == Chef &&
            Chef.HeldObject == pickup && gun.OwnerClientId == Chef.OwnerClientId && gun.BulletCountVar.Value == 2,
            "a remote Gunslinger can recall the same loaded gun from a remote ghost");
        Require(Last(Chef).GunRecallUntil == Net.ServerTime.Time + 90 && Last(Chef).Wait == 0 &&
            UiProbe.WarpSmoke.Count == smoke + 2 && UiProbe.WarpSmoke[smoke] == from,
            "taking the gun from a ghost starts only recall cooldown and puffs at the gun and chef");
        pickup.DropServerRpc(new(ghost));
        Require(pickup.Drops == 1 && pickup.HeldBy == Chef && Chef.HeldObject == pickup,
            "a late ghost drop cannot release the recalled gun");

        pickup.Drop(Chef);
        HoldGun();
        AsGuest(Chef, messages =>
        {
            Time.time += 2;
            messages.Inject(0, ready);
            UiProbe.Message = null;
            PressShift();
            Require(messages.Sent.Count == 1 && messages.Sent.Single().Bytes.SequenceEqual(RecallPacket()) &&
                UiProbe.Message == null && !Chef.HeldObject && pickup.HeldBy == ghost &&
                ghost.HeldObject == pickup && pickup.Sends == 0,
                "the guest requests recall from a ghost without a wait notice or a local drop");
        }, ready);
    }

    private static void CheckGunRecallGuest()
    {
        GunInteractable gun = null;
        OpenWithSkills(() => gun = StartDuelRound(3, bullets: 2), ("gunslinger.recall-cooldown", 180));
        var pickup = gun.Pickup;
        pickup.Drop(Chef);
        var ready = Snapshot(Chef);
        float start = Time.time;
        Tick(start + 2);
        PressChefSkill(3, ChefStyle.Gunslinger);
        var recalled = Snapshot(Chef);
        var state = Decode<Frame>(recalled);
        Require(state.GunRecallUntil == start + 182 && BitConverter.ToDouble(recalled, At<Frame>(nameof(Frame.GunRecallUntil))) == state.GunRecallUntil &&
            gun.OwnerClientId == 3 && Game.RatControllers.All(rat => Last(rat).GunRecallUntil == 0),
            "the recipient gets the opening 180-second setting and private deadline");
        pickup.Drop(Chef);
        int before = Bus.Sent.Count;
        PressChefSkill(3, ChefStyle.Gunslinger);
        Require(!pickup.HeldBy && Bus.Sent.Count == before, "the host refuses a repeated remote recall after an immediate drop");

        Time.time = start;
        AsGuest(Chef, messages =>
        {
            PressShift();
            Require(messages.Sent.Count == 0, "a guest cannot recall while waiting for the initial choice");
            Time.time = start + 2;
            messages.Inject(0, ready);
            Tick(Time.time);
            Chef.CurrentInteractable = new CageDoorInteractable();
            PressShift();
            Chef.CurrentInteractable = null;
            var item = Chef.HoldCheese(9243);
            PressShift();
            DropAsGuest(item, Chef);
            Chef.HeldRat = Runner;
            PressShift();
            Chef.HeldRat = null;
            Require(messages.Sent.Count == 0, "interaction, an item and a carried rat block guest input locally");
            PressShift();
            var request = messages.Sent.Single();
            Require(request.Id == 0 && request.Channel == TestProtocol.Channel &&
                request.Bytes.SequenceEqual(RecallPacket()) &&
                !Chef.HeldObject && pickup.Sends == 0, "the guest asks for the recall with one press that names no rat and waits for ownership");
            messages.Inject(0, recalled);
            PressShift();
            Require(messages.Sent.Count == 1, "the deadline blocks another request before native pickup replication");
            gun.SetOwner(3);
            pickup.HeldByVar.Value = new(Chef);
            Chef.HeldObject = pickup;
            gun.Update();
            AimAt(RatHome + Vector3.up * .12f);
            PressShift();
            Require(messages.Sent.Count == 2 && messages.Sent.Last().Bytes.SequenceEqual(DuelPacket(Runner.NetworkObjectId)) &&
                gun.EquipAwards == 0 && gun.BulletCountVar.Value == 2,
                "the held gun immediately uses the aimed request despite recall cooldown, without a manual pickup award");
            DropAsGuestGun();
            var clock = Chef.NetworkManager.ServerTime;
            var holder = Scout;
            gun.SetOwner(holder.OwnerClientId);
            pickup.HeldByVar.Value = new(holder);
            holder.HeldObject = pickup;
            UiProbe.Message = null;
            clock.Offset = state.GunRecallUntil - Time.time - .015625;
            PressShift();
            Require(messages.Sent.Count == 2 && UiProbe.Message == null,
                "cooldown takes precedence over a held-gun notice");
            clock.Offset = state.GunRecallUntil - Time.time;
            PressShift();
            var notice = Registered("Gunslinger").Words["gunslinger.recall-held"];
            Require(messages.Sent.Count == 3 && messages.Sent.Last().Bytes.SequenceEqual(RecallPacket()) &&
                UiProbe.Message == notice && pickup.HeldBy == holder && holder.HeldObject == pickup,
                "a confirmed holder explains the delay without changing the recall request or the gun");
            UiProbe.Message = null;
            gun.SetOwner(Chef.OwnerClientId);
            PressShift();
            Require(messages.Sent.Count == 4 && UiProbe.Message == null,
                "ownership in transit cannot identify another holder");
            gun.SetOwner(holder.OwnerClientId);
            pickup.HeldByVar.Value = default;
            PressShift();
            Require(messages.Sent.Count == 5 && UiProbe.Message == null,
                "a stale hand alone cannot identify another holder");
            holder.HeldObject = null;
            gun.SetOwner(0);
            PressShift();
            Require(messages.Sent.Count == 6 && messages.Sent.Last().Bytes.SequenceEqual(RecallPacket()) &&
                UiProbe.Message == null, "a loose gun can be recalled immediately without a stale hint");
        }, ready);

        Time.time = start;
        AsGuest(Chef, messages =>
        {
            Time.time = start + 2;
            messages.Inject(0, ready);
            Tick(Time.time);
            gun.SetOwner(3);
            pickup.HeldByVar.Value = new(Chef);
            Chef.HeldObject = pickup;
            GunRange.Objects = Array.Empty<Collider>();
            int misses = UiProbe.DuelMisses;
            PressShift();
            messages.Inject(0, recalled);
            Require(messages.Sent.Count == 0 && UiProbe.DuelMisses == misses + 1,
                "when hand replication arrives first, aiming at empty space cannot fall back to recall");
            DropAsGuestGun();
        }, ready);

        void DropAsGuestGun()
        {
            pickup.HeldByVar.Value = default;
            Chef.HeldObject = null;
            gun.SetOwner(0);
        }
    }

    private static void CheckGunRecallRecovery()
    {
        GunInteractable gun = null;
        OpenWithSkills(() => gun = StartDuelRound(bullets: 2), (nameof(Tuning.ChefCd), 120),
            ("gunslinger.time", 5), ("gunslinger.stun", 5), ("gunslinger.recall-cooldown", 30));
        Challenge();
        float start = Time.time;
        Require(Last(Chef).Duel.Phase == DuelPhase.Active && Last(Chef).GunRecallUntil == 0,
            "a duel never charges recall");
        PressShift();
        Require(gun.Pickup.Pickups == 1 && Last(Chef).GunRecallUntil == 0 && Last(Chef).Duel.Ammo == 3,
            "Shift during a duel cannot recall or spend a round");
        Tick(start + 5);
        PressShift();
        Require(Last(Chef).Duel.Phase == DuelPhase.Lost && !Chef.HeldObject && Last(Chef).GunRecallUntil == 0,
            "empty hands during a half-second stun cannot recall the dropped gun");
        Tick(start + 5.5f);
        PressShift();
        Require(Chef.HeldObject == gun.Pickup && gun.Pickup.Pickups == 2 && Last(Chef).Wait == 114.5f &&
            Last(Chef).GunRecallUntil == start + 35.5 && gun.BulletCountVar.Value == 2,
            "after the stun, recall has its own thirty-second clock even while the duel cools down");
        gun.Pickup.Drop(Chef);
        Tick(start + 35.484375f);
        PressShift();
        Require(!Chef.HeldObject && gun.Pickup.Pickups == 2, "recall cannot reopen a frame early");
        Tick(start + 35.5f);
        PressShift();
        Require(Chef.HeldObject == gun.Pickup && gun.Pickup.Pickups == 3 && Last(Chef).Wait == 84.5f &&
            Last(Chef).GunRecallUntil == start + 65.5, "recalling again at its deadline leaves the duel timer untouched");
        var next = StartDuelRound();
        Require(Last(Chef).GunRecallUntil == 0 && Last(Chef).Wait == 0 &&
            next.Pickup.Pickups == 1, "a new round clears both timers, restores the preset and grants the new map's gun once");
    }

    // One bar serves two cooldowns. What it says follows the hands, and it stays usable while either skill is.
    private static void CheckGunBar()
    {
        GunInteractable gun = null;
        OpenWithSkills(() => gun = StartDuelRound(bullets: 2), (nameof(Tuning.ChefCd), 60), ("gunslinger.recall-cooldown", 40));
        var words = Registered("Gunslinger").Words;
        string unavailable = new RatLab.API.TextTable(_advanced.GetType(), "hud")["blocked.unavailable"];
        void Bar(string reason, float wait, string status, string blocked, string hint, float? fill)
        {
            Draw();
            Require(UiProbe.Bar == (status, blocked, hint, fill) && Last(Chef).Wait == wait, reason);
        }
        string Wait(string key, int seconds) => words.Format("gunslinger." + key, seconds);
        Bar("a held gun offers a duel", 0, words["gunslinger.duel"], null, null, null);
        gun.Pickup.Drop(Chef);
        Tick(Time.time + .5f);
        Bar("empty hands offer the recall", 0, words["gunslinger.recall-action"], null, null, 1);
        PressShift();
        Bar("the recalled gun can duel at once", 0, words["gunslinger.duel"], null, null, null);
        gun.Pickup.Drop(Chef);
        Tick(Time.time + 10);
        Bar("a cooling recall counts down on its own forty seconds", 0, Wait("recall-wait", 30), "", null, .25f);
        var cheese = Chef.HoldCheese(9245);
        Tick(Time.time + .5f);
        Bar("another item allows neither skill", 0, unavailable, "gunslinger.equip", null, 0);
        cheese.Drop(Chef);
        gun.Pickup.CompleteInstantInteraction(Chef);
        Tick(Time.time + .5f);
        Challenge();
        float start = Time.time;
        Tick(start + 10);
        Bar("after a loss the bar is grey for both skills", 50, unavailable, "gunslinger.wait", null, 0);
        int chimes = UiProbe.Chimes;
        Tick(start + 12);
        Bar("empty hands never see the duel cooldown", 0, Wait("recall-wait", 17), "", null, .58125f);
        Require(Last(Chef).Cooldown == 60 && UiProbe.Chimes == chimes, "hiding the duel cooldown neither shortens it nor chimes");
        Tick(start + 29);
        Bar("the recall comes back while the duel still cools down", 0, words["gunslinger.recall-action"], null, null, 1);
        Require(UiProbe.Chimes == chimes + 1, "a finished recall chimes once");
        PressShift();
        Require(Chef.HeldObject == gun.Pickup, "the usable bar really recalls the gun");
        Bar("the gun in hand brings back the rest of the duel cooldown", 31, Wait("duel-wait", 31), null, null, null);
        Require(Last(Chef).Cooldown == 60, "the bar still measures the full duel cooldown");
        int denials = UiProbe.Denials, marks = UiProbe.MarkHits;
        PressShift();
        Require(UiProbe.Denials == denials + 1 && UiProbe.MarkHits == marks, "a cooling duel denies the press without closing a ring");
        Require(!UiProbe.SightOn, "the laser sight stays dark while the duel cools down");
        Tick(start + 60);
        Bar("the duel is ready again at its own deadline", 0, words["gunslinger.duel"], null, null, null);
        Require(!UiProbe.SightOn, "a ready gun shows no laser sight until the key is held");

        int sent = Bus.Sent.Count, pickups = gun.Pickup.Pickups;
        bool Quiet() => UiProbe.MarkHits == marks && UiProbe.Denials == denials + 1 && Bus.Sent.Count == sent &&
            gun.Pickup.Pickups == pickups && Last(Chef).Duel.Empty;
        HoldShift();
        KeepHolding();
        Require(UiProbe.SightOn && Quiet(), "holding the key only lights the laser sight");
        gun.Pickup.Drop(Chef);
        sent = Bus.Sent.Count;
        KeepHolding();
        Require(!UiProbe.SightOn, "dropping the gun puts the laser sight out");
        ReleaseShift();
        Require(Quiet(), "letting go after losing the gun neither challenges nor recalls");

        gun.Pickup.CompleteInstantInteraction(Chef);
        pickups = gun.Pickup.Pickups;
        sent = Bus.Sent.Count;
        HoldShift();
        var screen = GameCanvas.instance.CurrentScreen;
        GameCanvas.instance.CurrentScreen = null;
        KeepHolding();
        Require(!UiProbe.SightOn, "a menu puts the laser sight out");
        GameCanvas.instance.CurrentScreen = screen;
        KeepHolding();
        ReleaseShift();
        Require(!UiProbe.SightOn && Quiet(), "a held key needs a fresh press after the menu closes");

        HoldShift();
        ReleaseShift();
        Require(!UiProbe.SightOn && UiProbe.MarkHits == marks + 1, "letting go challenges the rat under the sight");
    }

    private static void CheckDuelWarning()
    {
        var settings = SharedGameSettings.Current;
        bool original = settings.ThunderEnabled;
        try
        {
            foreach (bool flash in new[] { true, false })
            {
                settings.ThunderEnabled = flash;
                StartDuelRound();
                int sent = Bus.Sent.Count, heard = UiProbe.DuelWarnings.Count;
                double until = Net.ServerTime.Time + .25;
                var opening = Snapshot(Runner);
                PressShift();
                var warning = Effects(sent, EffectKind.DuelWarning).Single();
                var cast = warning.Cast;
                Require(warning.Id == Runner.OwnerClientId && warning.Bytes.Length == 41 &&
                    cast.Actor == Runner.NetworkObjectId && cast.Start == until && cast.X == 0 && cast.Y == 0 &&
                    cast.Z == 0 && cast.Yaw == 0 && UiProbe.DuelWarnings.Count == heard && Last(Chef).Duel.Empty,
                    "the quarter-second lock warns only the target rat before either player moves");
                AsGuest(Runner, messages =>
                {
                    messages.Inject(Scout.OwnerClientId, warning.Bytes);
                    messages.Inject(0, ActionPacket(cast with { Actor = Scout.NetworkObjectId }));
                    messages.Inject(0, ActionPacket(cast with { Start = until - .25 }));
                    messages.Inject(0, ActionPacket(cast with { Start = until + 1 }));
                    messages.Inject(0, ActionPacket(cast with { X = 1 }));
                    Require(UiProbe.DuelWarnings.Count == heard, "invalid, stale or misdirected lock warnings stay silent");
                    messages.Inject(0, warning.Bytes);
                    messages.Inject(0, warning.Bytes);
                    Require(UiProbe.DuelWarnings.Count == heard + 1 &&
                        UiProbe.DuelWarnings.Last() == (Runner.NetworkObjectId, until, flash) && messages.Sent.Count == 0,
                        flash ? "the target requests one warning with a flash" : "disabling flashes preserves one sound request");
                }, opening);
            }
            StartDuelRound(3);
            int before = Bus.Sent.Count, warnings = UiProbe.DuelWarnings.Count;
            Bus.Inject(Chef.OwnerClientId, DuelPacket(Runner.NetworkObjectId));
            Require(Effects(before, EffectKind.DuelWarning).Length == 0 && UiProbe.DuelWarnings.Count == warnings + 1 &&
                UiProbe.DuelWarnings.Last() == (Runner.NetworkObjectId, Net.ServerTime.Time + .25, false),
                "a targeted host rat requests the sound locally without alerting the shooter or either teammate");
        }
        finally { settings.ThunderEnabled = original; }
    }

    // The host accepts the last shot just before expiry. Its effect reaches the shooter after local retreat.
    private static void CheckLateDuelEffect()
    {
        GunInteractable gun = null;
        OpenWithSkills(() => gun = StartDuelRound(3), ("gunslinger.shots", 1));
        var opening = Snapshot(Chef);
        Bus.Inject(3, DuelPacket(Runner.NetworkObjectId));
        Tick(Time.time + .25f);
        var duel = Last(Chef).Duel;
        Tick((float)duel.Until - .015625f);
        var active = Snapshot(Chef);
        var position = UiProbe.DuelRoom.position + new Vector3(0, .01f, -2);
        var target = GunTarget(Runner);
        Chef.CharacterController.transform.position = position;
        AimAt(target.bounds.center);
        GunRange.Objects = new[] { target };
        var shot = DuelPacket(duel.Gun, 1, duel.Until);
        Bus.Inject(3, shot);
        float firedAt = Time.time;
        var hit = Snapshot(Chef);
        var impact = gun.GunTrailRenderer.GetPosition(1);
        Require(Decode<Frame>(hit).Duel.Phase == DuelPhase.Hit && gun.Effects == 1,
            "the host accepts one winning shot before the guest's local timeout");
        FinishWinningShot(gun);
        var won = Snapshot(Chef);

        Time.time = firedAt;
        Chef.CharacterController.transform.position = ChefHome;
        AsGuest(Chef, messages =>
        {
            gun.SetOwner(3);
            messages.Inject(0, active);
            Chef.CharacterController.transform.position = position;
            AimAt(target.bounds.center);
            int sounds = AudioProbe.GunShots.Count;
            gun.CompleteInstantInteraction(Chef);
            Require(messages.Sent.Single().Bytes.SequenceEqual(shot) && AudioProbe.GunShots.Count == sounds + 1,
                "the guest hears the final shot on the trigger frame");
            Tick((float)duel.Until);
            Draw();
            Require(!UiProbe.DuelRoom && Chef.CharacterController.transform.position == ChefHome,
                "the guest returns on the local deadline before the effect and result arrive");
            int writes = gun.GunTrailRenderer.Writes;
            GameCamera.instance.Screenshake = 0;
            gun.GunEffectClientRpc(impact);
            Require(gun.Effects == 1 && AudioProbe.GunShots.Count == sounds + 1 &&
                gun.GunTrailRenderer.Writes == writes && GameCamera.instance.Screenshake == 0,
                "a final shot echoed after local timeout cannot replay sound, trail or shake");
            messages.Inject(0, hit);
            Draw();
            Require(!UiProbe.DuelRoom && Chef.Teleports == 2,
                "a delayed hit cannot repeat the entry after the guest's original timeout");
            Tick(firedAt + .3125f);
            messages.Inject(0, hit);
            Draw();
            Require(!UiProbe.DuelRoom && Chef.Teleports == 2 && Chef.CharacterController.transform.position == ChefHome,
                "an expired hit after local retreat cannot pull the guest back into the room");
            messages.Inject(0, won);
            Draw();
            Require(Decode<Frame>(UiProbe.LocalFrame).Duel.Phase == DuelPhase.Won && Chef.Teleports == 2,
                "the delayed win still arrives without a second return");
        }, opening);
    }

    private static void CheckChallengeAim()
    {
        var gun = StartDuelRound(3);
        Require(Last(Chef).Style == ChefStyle.Gunslinger, "the aim check uses the intended host-selected chef style");
        AsGuest(Chef, messages =>
        {
            gun.SetOwner(Chef.OwnerClientId);
            AimAt(ChefHome + new Vector3(0, 1.6f, 4));
            var eye = Chef.CameraPositionTransform.position;
            Collider At(RatController rat, float side, float depth)
            {
                rat.CharacterController.transform.position = eye + new Vector3(side, -.12f, depth);
                return GunTarget(rat);
            }
            void Aim(RatController expected, string reason, params Collider[] objects)
            {
                GunRange.Objects = objects;
                int sent = messages.Sent.Count;
                PressShift();
                Require(expected ? messages.Sent.Count == sent + 1 &&
                    messages.Sent.Last().Bytes.SequenceEqual(DuelPacket(expected.NetworkObjectId)) :
                    messages.Sent.Count == sent, reason);
            }

            // GunRange uses radius 0.1 m. The clear gap to the crosshair is measured from its surface.
            // Three 0.2 m bodies make an aim 0.3 m from center to edge, the same at any distance.
            foreach (float depth in new[] { 2f, 4f, 10f })
            {
                Aim(Runner, $"a 0.28 m gap at {depth} m is inside the aim", At(Runner, .38f, depth));
                Aim(null, $"a 0.32 m gap at {depth} m is outside the aim", At(Runner, .42f, depth));
            }
            Aim(Runner, "an exact center hit wins over a closer side target", At(Scout, .15f, 3), At(Runner, 0, 6));
            Aim(Scout, "the rat nearer the crosshair wins independently of scene order", At(Runner, .2f, 4), At(Scout, -.15f, 5));
            Aim(Scout, "equal gaps favor the nearer body over a lower id", At(Runner, .2f, 4), At(Scout, -.15f, 2));
            Aim(Runner, "equal gaps and distances break ties by body id", At(Scout, -.2f, 4), At(Runner, .2f, 4));
            Scout.caged = true;
            Aim(null, "an ineligible rat under the crosshair cannot be skipped", At(Runner, .2f, 4), At(Scout, 0, 2));
            Scout.caged = false;
            var wall = Obstruction(2);
            wall.bounds = new Bounds { center = eye + new Vector3(.06f, 0, 2), extents = new Vector3(.035f, .035f, .035f) };
            var target = At(Runner, .24f, 8);
            Aim(null, "the whole rat is behind a thin wall off the center line", wall, target);
            // Only the sphere sweep touches these unrelated triggers. Its last candidate still needs a clear ray.
            var trigger = Obstruction(2);
            trigger.gameObject.layer = 8;
            trigger.isTrigger = true;
            trigger.bounds = new Bounds { center = eye + new Vector3(-.2f, 0, 2), extents = new Vector3(.05f, .05f, .05f) };
            var crowded = Enumerable.Repeat(trigger, 300);
            Aim(null, "the edge ray still checks the thin wall after a crowded sweep",
                new[] { target }.Concat(crowded).Concat(new[] { wall }).ToArray());
            Aim(Runner, "a target beyond the initial sweep capacity remains selectable",
                crowded.Concat(new[] { target }).ToArray());

            Collider PartlyHidden(float x, float depth)
            {
                var body = At(Runner, x, depth);
                GunRange.Objects = new[] { wall, body };
                var hits = new RaycastHit[2];
                bool Clear(float side) => GunRange.Cast(eye, new Vector3(side, 0, depth), hits, 10f, -1,
                    QueryTriggerInteraction.Collide) == 1 && hits[0].collider == body;
                Require(!Clear(x - .099f) && Clear(x), "the wall hides the nearest edge but leaves the center visible");
                return body;
            }
            // At 7 m the covered 2 cm cap is all that overlaps the beam. At 4 m the center itself is inside.
            Aim(null, "a visible center outside the aim cannot rescue a covered edge", wall, PartlyHidden(.38f, 7));
            Aim(Runner, "a visible center inside the aim counts even when its nearest edge is covered", wall, PartlyHidden(.2f, 4));

            // At 4 m the post hides about 4.2 cm on either side of the axis. The rat extends 10 cm each way.
            var post = Obstruction(2);
            post.bounds = new Bounds { center = eye + Vector3.forward * 2, extents = Vector3.one * .021f };
            var behind = At(Runner, 0, 4);
            Aim(Runner, "both sides of a centered rat are visible past a narrow post", post, behind);
            Aim(Scout, "a clear 2 cm gap beats the exposed sides, despite the hidden center", post, behind, At(Scout, -.12f, 1.5f));
            Aim(Runner, "the exposed strip just past 4.2 cm beats a clear 6 cm gap", post, behind, At(Scout, -.16f, 1.5f));
            Aim(Runner, "the exposed sides beat a clear 16 cm gap on a closer rat", At(Scout, -.26f, 1.5f), behind, post);
        });

        // A host chef runs local selection and server validation against the very same scene.
        // At 2 m the gap includes x = .15 m, but the rat's center line at x = .16 m is blocked.
        StartDuelRound();
        AimAt(ChefHome + new Vector3(0, 1.6f, 4));
        var origin = Chef.CameraPositionTransform.position;
        Runner.CharacterController.transform.position = origin + new Vector3(.32f, -.12f, 4);
        var left = Obstruction(2);
        var right = Obstruction(2);
        left.bounds = new Bounds { center = origin + new Vector3(.09f, 0, 2), extents = Vector3.one * .05f };
        right.bounds = new Bounds { center = origin + new Vector3(.40f, 0, 2), extents = Vector3.one * .246f };
        GunRange.Objects = new[] { left, right, GunTarget(Runner) };
        Challenge();
        Require(Last(Chef).Duel.Phase == DuelPhase.Active && Last(Chef).Duel.Rat == Runner.NetworkObjectId,
            "widening the server tolerance preserves the hit through the gap");
    }

    // Sample on either side of 300 ms. The absolute deadlines are doubles while the simulated engine ticks in floats.
    private static void FinishWinningShot(GunInteractable gun, bool disconnectTarget = false)
    {
        float firedAt = Time.time;
        var hit = Last(Chef).Duel;
        var owner = Game.GetControlledPlayerController();
        var position = owner.CharacterController.transform.position;
        int bullets = gun.BulletCountVar.Value, effects = gun.Effects;
        Require(hit.Phase == DuelPhase.Hit && hit.InRoom && hit.Until == Net.ServerTime.Time + .3 &&
            Last(Runner).Duel.Equals(hit) && UiProbe.DuelRoom && !owner.CanControlCharacter() && gun.Reload.Loads == 1,
            "the hit locks the result, pays once and freezes the local participant in the room");
        if (owner == Chef)
        {
            gun.CompleteInstantInteraction(Chef);
            gun.ShootServerRpc(Vector3.zero, Vector3.forward, Chef.OwnerClientId);
            Chef.Velocity = new Vector3(.2f, 0, -.1f);
            Chef.PhysicsTick();
            Require(Chef.Velocity == Vector3.zero, "the winning chef loses all horizontal momentum");
        }
        if (disconnectTarget)
            Net.Disconnect(Runner.OwnerClientId);
        Tick(firedAt + .296875f);
        Draw();
        Require(Last(Chef).Duel.Equals(hit) && UiProbe.DuelRoom && !owner.CanControlCharacter() &&
            owner.CharacterController.transform.position == position && gun.StockShots == 0 && gun.Effects == effects &&
            gun.BulletCountVar.Value == bullets && gun.Reload.Loads == 1,
            "movement, another shot and the original timeout cannot disturb a hit during its final 300 ms");
        Tick(firedAt + .3125f);
        Draw();
        var won = Last(Chef).Duel;
        Require(won.Phase == DuelPhase.Won && won.Until == hit.Until + 1.25 && won.Ammo == hit.Ammo &&
            !UiProbe.DuelRoom && owner.CanControlCharacter() && gun.Reload.Loads == 1 && gun.BulletCountVar.Value == bullets,
            "the first tick after the hit deadline returns the players without paying twice or extending the result");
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
                item.HeldBy == Runner && item.Drops == 0 && !UiProbe.DuelRoom && UiProbe.AwaySigns.Count == 0, why);
        }
        gun.Pickup.Drop(Chef);
        gun.Update();
        Tick(Time.time + .125f);
        Miss("empty hands recall the gun instead of challenging the rat under the crosshair");
        Require(Chef.HeldObject == gun.Pickup && Last(Chef).GunRecallUntil == Net.ServerTime.Time + 90,
            "a live target cannot turn a recall into a duel on the same press");
        gun.Pickup.Drop(Chef);
        gun.Update();
        var cheese = Chef.HoldCheese(8890);
        Miss("any item other than the held gun is also rejected");
        cheese.Drop(Chef);
        gun.Pickup.CompleteInstantInteraction(Chef);
        gun.Update();
        Require(gun.EquipAwards == 1, "a deliberate stock pickup still reaches the normal award path");
        int misses = UiProbe.DuelMisses;
        AimAt(target.bounds.center + new Vector3(.45f));
        Miss("the aim cannot snap to a rat it does not touch");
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
        Runner.Teleport = new TeleportTube();
        Miss("a rat in a tube cannot enter even without a screen fade");
        Runner.Teleport = null;
        Runner.RatStateVar.Value = RatController.RatState.Dead;
        Miss("a dead body cannot be selected");
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        var door = new CageDoorInteractable();
        door.StartInteract(Runner);
        UiProbe.Interactables = new Interactable[] { door };
        Miss("an active rescue cannot be interrupted by a duel");
        door.StopInteract(Runner);
        UiProbe.Interactables = Array.Empty<Interactable>();

        AimAt(target.bounds.center + new Vector3(.20f));
        var trigger = Obstruction(.7f);
        trigger.isTrigger = true;
        GunRange.Objects = new[] { trigger, Obstruction(7), target };
        int drops = gun.Pickup.Drops;
        Runner.TeleporterFadeProgress = .25f;
        var leaving = WarpCheckpoint();
        int knocks = AudioProbe.Knocks.Count;
        var spectatorOpening = Snapshot(Scout);
        Challenge();
        Runner.TeleporterFadeProgress = 0;
        Draw();
        var state = Last(Chef).Duel;
        var entered = Snapshot(Runner);
        var spectator = Snapshot(Scout);
        Require(state.Phase == DuelPhase.Active && state.Chef == Chef.NetworkObjectId && state.Rat == Runner.NetworkObjectId &&
            state.Gun == 0 && state.Ammo == 3 && state.Until == Net.ServerTime.Time + 10 &&
            Last(Chef).Wait == Last(Chef).Cooldown && Last(Chef).Wait > 0 &&
            Game.RatControllers.All(rat => Last(rat).Duel.Equals(state)),
            "outside the tube the local fade cannot block the same ten seconds and three rounds on all recipients");
        RequireLeftBehind(item, Runner, RatHome);
        Require(UiProbe.AwaySigns.Count == 2 && UiProbe.AwaySigns.All(sign => sign.Icon == "style.gunslinger" && sign.Ring == 1 && !sign.Soon) &&
            Away(ChefHome) is { Chef: true } chefSign && chefSign.Yaw == state.ChefYaw &&
            Away(RatHome) is { Chef: false } ratSign && ratSign.Yaw == state.RatYaw,
            "a sign with the skill icon and a full clock stands where each duelist left");
        Require(AudioProbe.Knocks.Skip(knocks).OrderBy(at => at.x).SequenceEqual(new[] { ChefHome, RatHome }.OrderBy(at => at.x)),
            "each sign lands with one knock");
        CheckWarp(leaving, "the chef's own teleport and the remote rat's sign puff once each", ChefHome,
            Chef.CharacterController.transform.position, RatHome);
        Require(UiProbe.DuelRoom &&
            Vector3.Distance(Chef.CharacterController.transform.position, ChefHome) > 30 &&
            Runner.CharacterController.transform.position == RatHome && Chef.Teleports == 1 &&
            Chef.LeftArmRigidbody.position == Chef.ArmTargets.Left && Chef.CanControlCharacter(),
            "the chef owner moves with both arms without driving the remote rat");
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
        Runner.PressTaunt();
        var cupboard = new RatEnterable();
        cupboard.LetRatEnterServerRpc(new(Runner));
        PressShift();
        Require(Last(Runner).Wait == 0 && Last(Runner).BoostUntil == 0 && !Runner.EnteredObject &&
            Last(Chef).Duel.Equals(state) && Chef.Teleports == 1, "neither participant can cast or enter a hiding place");
        var teammate = Game.RatControllers.First(rat => rat != Runner && Last(rat).Job is Job.Fighter or Job.Scout);
        teammate.PressTaunt();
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
        var sensor = Obstruction(1);
        sensor.isTrigger = true;
        sensor.gameObject.layer = 8;
        var contacts = Enumerable.Repeat(sensor, 300);
        GunRange.Objects = new[] { target }.Concat(contacts).Concat(new[] { Obstruction(2) }).ToArray();
        int sounds = AudioProbe.GunShots.Count;
        gun.CompleteInstantInteraction(Chef);
        var remaining = Snapshot(Runner);
        Require(Last(Chef).Duel.Phase == DuelPhase.Active && Last(Chef).Duel.Ammo == 2 && gun.GetText(Chef) == "Shoot 2" &&
            gun.BulletCountVar.Value == 0 && Chef.Teleports == 1 && Runner.RatStateVar.Value == RatController.RatState.Normal,
            "cover returned after hundreds of triggers still stops the shot and costs exactly one duel round");
        GunRange.Objects = new[] { target };
        AimAt(target.bounds.center + new Vector3(.20f));
        gun.CompleteInstantInteraction(Chef);
        Require(Last(Chef).Duel.Phase == DuelPhase.Active && Last(Chef).Duel.Ammo == 1 && gun.BulletCountVar.Value == 0,
            "a gap wide enough for the duel press still misses the actual duel shot");
        AimAt(target.bounds.center);
        GunRange.Objects = contacts.Concat(new[] { target }).ToArray();
        gun.CompleteInstantInteraction(Chef);
        float firedAt = Time.time;
        var result = Last(Chef).Duel;
        var hit = Snapshot(Runner);
        Require(result.Phase == DuelPhase.Hit && result.Ammo == 0 && result.Until == Net.ServerTime.Time + .3 &&
            gun.StockShots == 0 && gun.Effects == 3 && AudioProbe.GunShots.Count == sounds + 3 &&
            gun.BulletCountVar.Value == 2 && gun.Reload.Loads == 1 &&
            Runner.RatStateVar.Value == RatController.RatState.Normal && Last(Runner).Duel.Equals(result),
            "the last round finds a target beyond the initial ray capacity without a lethal shot, loading two bullets once");
        Require(Chef.Teleports == 1 && UiProbe.AwaySigns.Count == 2, "the hit keeps both departure signs in place");
        FinishWinningShot(gun);
        var won = Snapshot(Runner);
        Require(!UiProbe.DuelRoom && UiProbe.AwaySigns.Count == 0 && Chef.Teleports == 2 &&
            Chef.CharacterController.transform.position == ChefHome && Chef.CanControlCharacter() &&
            gun.GetText(Chef) == "Shoot 2" && Chef.HeldObject == gun.Pickup && gun.Pickup.Drops == drops && gun.Sync.Teleports == 0,
            "the winning chef and the original gun return before the result expires");
        gun.CompleteInstantInteraction(Chef);
        Require(gun.StockShots == 1 && gun.BulletCountVar.Value == 1, "the next stock shot uses just one of the two rewards");
        Runner.CharacterController.transform.position = RatHome;
        Time.time = firedAt;
        CheckRatAndSpectator(entered, remaining, hit, won, spectatorOpening, spectator, Snapshot(Scout), gun);
    }

    private static void CheckRatAndSpectator(byte[] entered, byte[] remaining, byte[] hit, byte[] won, byte[] spectatorOpening,
        byte[] spectator, byte[] spectatorWon, GunInteractable gun)
    {
        var arenaImpact = gun.GunTrailRenderer.GetPosition(1);
        float walkFromRest = Runner.Movement.Acceleration * Runner.Movement.Drag;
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
            int effects = gun.Effects, sounds = AudioProbe.GunShots.Count;
            GameCamera.instance.Screenshake = 0;
            gun.GunEffectClientRpc(body.bounds.center);
            Require(gun.Effects == effects + 1 && AudioProbe.GunShots.Count == sounds + 1 &&
                GameCamera.instance.Screenshake == .3f && gun.GunTrailRenderer.GetPosition(1) == body.bounds.center,
                "the opposing rat still receives the server's shot at the authoritative impact");
            pending.FixedUpdate();
            Require(pending.Alignments == 0 && pending.FollowSteps == 0 && pending.transform.position == RatHome,
                "teleport and the next physics step cannot pull a stale item away from its departure point");
            pending.HeldByVar.Value = default;
            Runner.HeldObject = null;
            Runner.SimulateThrust = body.SimulateMovement = true;
            InputController.instance.Move = new Vector3(1);
            for (int step = 0; step < 10; step++)
                Runner.PhysicsTick();
            Require(Almost(body.AppliedStep.x / Time.fixedDeltaTime, 3f),
                "the rat owner reaches 3 m/s after the patched and stock movement step");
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
            float firedAt = Time.time;
            int moves = Runner.BodyMoves;
            messages.Inject(0, hit);
            messages.Inject(0, hit);
            Runner.Velocity.x = .1f;
            Runner.PhysicsTick();
            Tick(firedAt + .296875f);
            Draw();
            Require(Decode<Frame>(UiProbe.LocalFrame).Duel.Phase == DuelPhase.Hit && UiProbe.DuelRoom &&
                !Runner.CanControlCharacter() && Runner.BodyMoves == moves && Runner.MoveDuringStep == Vector3.zero &&
                body.transform.position.x == moved.x && body.transform.position.z == moved.z,
                "repeated hit frames freeze the dodging guest without replaying the entry or returning early");
            Tick(firedAt + .3125f);
            Draw();
            Require(!UiProbe.DuelRoom && Runner.BodyMoves == moves + 1 && body.transform.position == RatHome,
                "the guest returns at the hit deadline even if the won frame is late");
            messages.Inject(0, won);
            Draw();
            Require(body.transform.position == RatHome && Runner.FirstPersonCameraPosition.rotation.Equals(originalLook) &&
                Runner.BodyMoves == moves + 1 && !UiProbe.DuelRoom && UiProbe.AwaySigns.Count == 0 &&
                Runner.CanControlCharacter() && messages.Sent.Count == 0,
                "the delayed result preserves the restored rat and its view without a second return");
            body.transform.position += Vector3.forward;
            messages.Inject(0, won);
            Require(body.transform.position == RatHome + Vector3.forward, "repeating a result cannot drag the owner back twice");
            Runner.IsGroundedOrClimbing = true;
            Runner.IsSprinting = false;
            Runner.PhysicsTick();
            Require(Almost(body.AppliedStep.x / Time.fixedDeltaTime, walkFromRest),
                "the first walking step back in the restaurant uses the original thrust and drag");
            Runner.SimulateThrust = body.SimulateMovement = false;
        }, entered);
        AsGuest(Scout, messages =>
        {
            var origin = Scout.CharacterController.transform.position;
            gun.SetOwner(Chef.OwnerClientId);
            int effects = gun.Effects, sounds = AudioProbe.GunShots.Count, writes = gun.GunTrailRenderer.Writes;
            Require(!UiProbe.DuelRoom && Decode<Frame>(UiProbe.LocalFrame).Duel.Empty,
                "the spectator still has the restaurant frame when the gun effect arrives");
            GameCamera.instance.Screenshake = 0;
            gun.GunEffectClientRpc(arenaImpact);
            Require(gun.Effects == effects && AudioProbe.GunShots.Count == sounds &&
                gun.GunTrailRenderer.Writes == writes && GameCamera.instance.Screenshake == 0,
                "an arena shot arriving before the first duel frame stays silent for the spectator");
            gun.GunEffectClientRpc(RatHome);
            Require(gun.Effects == effects + 1 && AudioProbe.GunShots.Count == sounds + 1 &&
                gun.GunTrailRenderer.GetPosition(1) == RatHome && GameCamera.instance.Screenshake == .3f,
                "the same gun still plays a restaurant impact before the first duel frame");
            messages.Inject(0, spectator);
            GameCamera.instance.Screenshake = 0;
            gun.GunEffectClientRpc(UiProbe.DuelRoom.position);
            Require(UiProbe.DuelRoom && UiProbe.AwaySigns.Count == 2 && Scout.CanControlCharacter() &&
                Scout.CharacterController.transform.position == origin && gun.Effects == effects + 1 &&
                AudioProbe.GunShots.Count == sounds + 1 && GameCamera.instance.Screenshake == 0,
                "a third player builds the room but receives neither transport nor the gun's camera shake");
            NetworkManager.Singleton.Disconnect(0);
            Require(!UiProbe.DuelRoom && UiProbe.AwaySigns.Count == 0, "a disconnect clears the observer's scene");
        }, spectatorOpening);
        var watching = WarpCheckpoint();
        AsGuest(Scout, messages =>
        {
            CheckWarp(watching, "a bystander sees one puff at each empty spot", ChefHome, RatHome);
            messages.Inject(0, spectator);
            CheckWarp(watching, "repeating the frame neither moves the signs nor puffs again", ChefHome, RatHome);
            float until = (float)Decode<Frame>(spectator).Duel.Until;
            Tick(until - 2.5f);
            Draw();
            Require(UiProbe.AwaySigns.Count == 2 && UiProbe.AwaySigns.All(sign => Almost(sign.Ring.Value, .25f) && !sign.Soon),
                "the ring shows the remaining share of the ten seconds");
            Tick(until - 1.5f);
            Draw();
            Require(UiProbe.AwaySigns.All(sign => Almost(sign.Ring.Value, .15f) && sign.Soon), "the last two seconds warn everyone nearby");
            watching = WarpCheckpoint();
            messages.Inject(0, spectatorWon);
            Draw();
            Require(UiProbe.AwaySigns.Count == 0, "an early result takes both signs away at once");
            CheckWarp(watching, "one puff covers each early return", ChefHome, RatHome);
        }, spectator);
        AsGuest(Runner, messages =>
        {
            NetworkManager.Singleton.Disconnect(0);
            Require(Runner.CharacterController.transform.position == RatHome && Runner.ControllerEnabled &&
                !UiProbe.DuelRoom && UiProbe.AwaySigns.Count == 0, "the owner retreats even after losing the connection");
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

    // The owner has carried the same physical gun into the arena. Give its rigidbody residual motion.
    private static void GunInArena(GunInteractable gun)
    {
        gun.Body.position = gun.transform.position = Chef.CharacterController.transform.position + Vector3.up;
        gun.Body.linearVelocity = new Vector3(2, -1, 4);
        gun.Body.angularVelocity = new Vector3(.25f, .5f, -1);
    }

    private static void CheckDroppedGun(GunInteractable gun, Vector3 offset, float yaw = 0)
    {
        var pickup = gun.Pickup;
        Require(gun.IsSpawned && pickup.IsSpawned && GunInteractable.InScene.Single() == gun &&
            pickup.Pickups == 1 && pickup.Drops == 1 && !pickup.HeldBy && !Chef.HeldObject &&
            pickup.OwnerClientId == NetworkManager.ServerClientId && pickup.IsOwner && gun.IsOwner &&
            gun.StockShots == 0 && gun.Reload.Loads == 0 && gun.BulletCountVar.Value == 2,
            "the server reclaims the original loaded gun once and preserves both live rounds");
        var point = ChefHome + Vector3.up * .22f + offset;
        Require(gun.transform.position == point && gun.Body.position == point && gun.Sync.Teleports == 1 &&
            gun.Body.rotation.Equals(Quaternion.Euler(0, yaw, 90)) && gun.Body.rotation.Equals(gun.transform.rotation) &&
            gun.Body.linearVelocity == Vector3.zero &&
            gun.Body.angularVelocity == Vector3.zero, "the gun and rigidbody settle beside the departure point and sync once");
    }

    private static void CheckDuelLastShot()
    {
        foreach (bool late in new[] { false, true })
        {
            var gun = StartDuelRound(bullets: 2);
            Runner.CharacterController.transform.position = ChefHome + new Vector3(4);
            AimAt(Runner.CharacterController.bounds.center);
            Chef.CharacterController.transform.eulerAngles = new Vector3(0, 90);
            GunRange.Objects = new[] { GunTarget(Runner) };
            Challenge();
            float start = Time.time;
            Runner.CharacterController.transform.position = Chef.CharacterController.transform.position + Vector3.forward * 4;
            AimAt(Runner.CharacterController.bounds.center);
            GunRange.Objects = new[] { GunTarget(Runner) };
            GunInArena(gun);
            Tick(start + 9.984375f);
            // The deadline can arrive between Update and the stock left-click callback.
            // A wall beside the departure point blocks the first landing candidate on the +X axis.
            float wall = Physics.CameraWallX;
            Physics.CameraWallX = ChefHome.x + .3f;
            if (late)
                Time.time = start + 10;
            gun.CompleteInstantInteraction(Chef);
            Physics.CameraWallX = wall;
            var result = Last(Chef).Duel;
            if (!late)
            {
                Require(result.Phase == DuelPhase.Hit && result.Until == Net.ServerTime.Time + .3 &&
                    gun.BulletCountVar.Value == 4 && gun.Reload.Loads == 1 && gun.Pickup.Drops == 0 &&
                    !Chef.CanControlCharacter() && Chef.HeldObject == gun.Pickup && gun.Pickup.HeldBy == Chef,
                    "a hit just before ten seconds keeps the loaded gun and adds two real rounds");
                Require(Last(Chef).Wait == (Last(Chef).Cooldown - 9.984375f) / 2 && Last(Chef).GunRecallUntil == 0,
                    "winning halves the rest of the duel cooldown and leaves recall alone");
                FinishWinningShot(gun, disconnectTarget: true);
            }
            else
            {
                Require(result.Phase == DuelPhase.Lost && result.Until == Net.ServerTime.Time + 1.5 &&
                    result.Ammo == 3 && gun.Effects == 0 && !Chef.CanControlCharacter() &&
                    Last(Chef).Wait == Last(Chef).Cooldown - 10,
                    "the same crosshair at the exact deadline cannot spend a shot or turn a timeout into a win");
                CheckDroppedGun(gun, Vector3.forward * -.55f, 90);
            }
        }
    }

    private static void CheckDuelReward()
    {
        var bullets = BulletInteractable.Spawned;
        Require(bullets.Count == 0, "wins with a usable gun, misses and timeouts have left no loose ammunition");
        var gun = StartDuelRound(3, bullets: 2);
        Bus.Inject(3, DuelPacket(Runner.NetworkObjectId));
        Tick(Time.time + .25f);
        var duel = Last(Chef).Duel;
        Chef.CharacterController.transform.position = UiProbe.DuelRoom.position + new Vector3(0, .01f, -2);
        // The bullet passes about 5 cm from the body. Restaurant shots would miss, duel shots forgive 8 cm.
        AimAt(Runner.CharacterController.bounds.center + new Vector3(.15f));
        GunRange.Objects = new[] { GunTarget(Runner) };
        var shot = DuelPacket(duel.Gun, duel.Ammo, duel.Until);
        Bus.Inject(3, shot);
        Bus.Inject(3, shot);
        Require(Last(Chef).Duel.Phase == DuelPhase.Hit && gun.BulletCountVar.Value == 4 && gun.Reload.Loads == 1 &&
            gun.Effects == 1 && bullets.Count == 0 && Runner.CharacterController.transform.position != RatHome,
            "the server rewards a repeated winning shot once while both players stay in the room");
        FinishWinningShot(gun);
        Require(Runner.CharacterController.transform.position == RatHome && Runner.BodyMoves == 2,
            "the host rat returns to its departure point once");

        // Exercise the same production settlement after changes to the gun between adjudication and reward.
        var reward = _advanced.GetType().Assembly.GetType("RatLab.Advanced.DuelSupply", throwOnError: true)
            .GetMethod("Reward", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
        void Award(int loose, int held)
        {
            int before = bullets.Count;
            Chef.CharacterController.transform.position = ChefHome + Vector3.up * 50;
            reward.Invoke(null, new object[] { Chef, ChefHome });
            var created = bullets.Skip(before).ToArray();
            Require(created.Length == loose && created.Distinct().Count() == loose &&
                created.All(b => b.IsSpawned && b.transform.position.x == ChefHome.x && b.transform.position.z == ChefHome.z) &&
                created.Select(b => b.transform.position).Distinct().Count() == loose &&
                created.Count(b => b.GetComponent<PickUpInteractable>().HeldBy == Chef) == held &&
                created.All(b => b.transform.position.y is >= .2f and <= .31f),
                "only the unfilled part of the two-round reward appears at distinct restaurant positions");
        }
        foreach (var (ammo, loaded) in new[] { (int.MaxValue - 1, 1), (int.MaxValue, 0) })
        {
            gun = StartDuelRound(bullets: ammo);
            Award(2 - loaded, 0);
            Require(gun.BulletCountVar.Value == int.MaxValue && gun.Reload.Loads == loaded && Chef.HeldObject == gun.Pickup,
                "a nearly full gun cannot overflow and makes one load sound only if it gained a round");
        }
        gun = StartDuelRound(bullets: 1);
        gun.Reload.IsSpawned = false;
        Award(2, 0);
        Require(gun.BulletCountVar.Value == 1 && gun.Reload.Loads == 0 && Chef.HeldObject == gun.Pickup,
            "losing the reload component preserves the old ammunition and leaves both rewards on the floor");
        gun.Pickup.Drop(Chef);
        var food = Chef.HoldCheese(9244);
        Award(2, 0);
        Require(Chef.HeldObject == food && food.Drops == 0, "settlement cannot replace a new item with a bullet");
        food.Drop(Chef);
        Award(2, 1);
        Require(Chef.HeldObject == bullets[bullets.Count - 2].GetComponent<PickUpInteractable>() &&
            !bullets.Last().GetComponent<PickUpInteractable>().HeldBy, "an empty-handed chef receives one bullet and leaves one loose");
        bullets.Clear();
    }

    private static void CheckDuelLoss()
    {
        var gun = StartDuelRound(3, bullets: 2);
        AimAt(RatHome + new Vector3(.2f, .12f));
        var opening = Snapshot(Chef);
        var start = DuelPacket(Runner.NetworkObjectId);
        int before = Bus.Sent.Count;
        Bus.Inject(3, start, TestProtocol.PreviousChannel);
        Bus.Inject(1, start);
        Bus.Inject(3, DuelPacket(Scout.NetworkObjectId));
        var falseEye = (byte[])start.Clone();
        BitConverter.GetBytes(88f).CopyTo(falseEye, At<PressMessage>(nameof(PressMessage.X)));
        Bus.Inject(3, falseEye);
        var changedTarget = GunTarget(Scout);
        changedTarget.bounds = Obstruction(2).bounds;
        GunRange.Objects = new[] { GunTarget(Runner), changedTarget };
        Bus.Inject(3, start);
        GunRange.Objects = new[] { GunTarget(Runner), Obstruction(1.25f) };
        Bus.Inject(3, start);
        Require(Refusals(before) > 0 && !UiProbe.DuelRoom && Last(Chef).Wait == 0,
            "the host rejects old, wrong-owner, retargeted, displaced and obstructed requests for free");
        GunRange.Objects = new[] { GunTarget(Runner) };
        Bus.Inject(3, start);
        Runner.caged = true;
        Tick(Time.time + .25f);
        Require(Last(Chef).Duel.Empty && Last(Chef).Wait == 0 && !UiProbe.DuelRoom,
            "a rat caged while the beam is lit cancels the pull for free");
        Runner.caged = false;
        // The rat has run on during the trip. The host still accepts the one the guest hit, but not a rat that is long gone.
        Runner.CharacterController.transform.position = RatHome + new Vector3(1.4f);
        GunRange.Objects = new[] { GunTarget(Runner) };
        before = Bus.Sent.Count;
        Bus.Inject(3, start);
        Require(Refusals(before) == 1, "the host refuses a rat more than half a meter outside the aim and says so");
        Runner.CharacterController.transform.position = RatHome + new Vector3(-.5f);
        GunRange.Objects = new[] { GunTarget(Runner) };
        Bus.Inject(3, start);
        Require(Bus.Sent.Count > before, "the host accepts a rat that ran less than half a meter past the edge");
        Runner.CharacterController.transform.position = RatHome;
        GunRange.Objects = new[] { GunTarget(Runner) };
        Tick(Time.time + .25f);
        var active = Snapshot(Chef);
        var state = Decode<Frame>(active).Duel;
        Require(state.Phase == DuelPhase.Active && Last(Runner).Duel.Equals(state) &&
            Runner.CharacterController.transform.position != RatHome && Chef.Teleports == 0,
            "a valid guest challenge moves only the rat owned by the host");
        var remote = UiProbe.DuelRoom.position + new Vector3(0, .01f, -2);
        Chef.CharacterController.transform.position = remote;
        GunInArena(gun);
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
        var facing = Chef.CameraPositionTransform.forward;
        Chef.CameraPositionTransform.forward = Vector3.back;
        Bus.Inject(3, first);
        Chef.CameraPositionTransform.forward = facing;
        Require(Bus.Sent.Count == before && gun.Effects == 0 && Last(Chef).Duel.Ammo == 3,
            "a shot arriving before the guest's matching view cannot spend ammunition or broadcast an effect");
        Bus.Inject(3, first);
        var next = Snapshot(Chef);
        Bus.Inject(3, first);
        Require(Last(Chef).Duel.Ammo == 2 && gun.Effects == 1 && gun.BulletCountVar.Value == 2,
            "a duplicated guest shot spends exactly one duel round and no live ammunition");
        var second = DuelPacket(state.Gun, 2, state.Until);
        Bus.Inject(3, second);
        var oneLeft = Snapshot(Chef);
        var last = DuelPacket(state.Gun, 1, state.Until);
        Bus.Inject(3, last);
        var lost = Snapshot(Chef);
        var result = Decode<Frame>(lost).Duel;
        Bus.Inject(3, last);
        gun.ShootServerRpc(Vector3.zero, Vector3.forward, 3);
        Require(result.Phase == DuelPhase.Lost && result.Ammo == 0 && result.Until == Net.ServerTime.Time + 1.5 &&
            Runner.CharacterController.transform.position == RatHome && Runner.CanControlCharacter() &&
            !UiProbe.DuelRoom && gun.StockShots == 0 && gun.Effects == 3 && gun.BulletCountVar.Value == 2,
            "emptying the chamber sends both players home, protects live ammunition and only stuns the chef");
        gun.Pickup.PickupServerRpc(new(Chef), 3);
        CheckDroppedGun(gun, Vector3.forward * .55f);
        var landing = gun.transform.position;
        gun.Pickup.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        gun.Pickup.DropServerRpc(new(Chef));
        Require(gun.Pickup.HeldBy == Scout && Scout.HeldObject == gun.Pickup && gun.Pickup.Drops == 1 &&
            gun.OwnerClientId == Scout.OwnerClientId && gun.BulletCountVar.Value == 2,
            "a third player can take the loaded gun and a late chef drop cannot clear the new holder");
        gun.Pickup.Drop(Scout);

        Chef.CharacterController.transform.position = ChefHome;
        AimAt(RatHome + new Vector3(.2f, .12f));
        GunRange.Objects = new[] { GunTarget(Runner) };
        AsGuest(Chef, messages =>
        {
            // Replay the guest before the server's disarm reaches its local pickup and ownership variables.
            gun.SetOwner(3);
            gun.Pickup.HeldByVar.Value = new(Chef);
            Chef.HeldObject = gun.Pickup;
            gun.Update();
            PressShift();
            var packet = messages.Sent.Single();
            Require(packet.Id == 0 && packet.Channel == TestProtocol.Channel && packet.Bytes.SequenceEqual(DuelPacket(Runner.NetworkObjectId)) &&
                packet.Delivery == NetworkDelivery.ReliableSequenced && Chef.Teleports == 0 && gun.EquipAwards == 0,
                "one guest Shift sends exactly the host-tested eye ray and waits for the server before moving");
            messages.Inject(0, active);
            messages.Inject(0, active);
            Require(Chef.Teleports == 1 && Chef.CanControlCharacter() && gun.GetText(Chef) == "Shoot 3",
                "one authoritative entry lets the guest shoot without spending a real bullet");
            Chef.CharacterController.transform.position = remote;
            AimAt(remote + Vector3.forward * 4);
            var eye = Chef.CameraPositionTransform;
            gun.GunFront.position = eye.position + new Vector3(.25f, -.25f, .5f);
            // The fixture models the obstruction as a sphere of radius .2. The trail must end at its near surface.
            GunRange.Objects = new[] { Obstruction(2.5f) };
            var impact = eye.position + eye.forward * 2.3f;
            int effects = gun.Effects;
            void Trigger(byte[] expected, int ammo, bool flash = true)
            {
                Tick(Time.time + .015625f);
                int sent = messages.Sent.Count, sounds = AudioProbe.GunShots.Count, writes = gun.GunTrailRenderer.Writes;
                GameCamera.instance.Screenshake = 0;
                gun.Fade();
                gun.CompleteInstantInteraction(Chef);
                Require(messages.Sent.Count == sent + 1 && messages.Sent.Last().Bytes.SequenceEqual(expected) &&
                    gun.GetText(Chef) == $"Shoot {ammo}" && gun.StockShots == 0 && gun.BulletCountVar.Value == 2,
                    "the guest sends the host-tested ray and authoritative round number without predicting ammunition");
                Require(gun.Effects == effects && AudioProbe.GunShots.Count == sounds + (flash ? 1 : 0) &&
                    gun.GunTrailRenderer.Writes == writes + (flash ? 2 : 0) &&
                    gun.TrailAlpha == (flash ? 1f : 0f) && gun.MuzzleTime == (flash ? .05f : 0f) &&
                    gun.MuzzleflashTransform.localScale == (flash ? Vector3.one : Vector3.zero) &&
                    gun.MuzzleflashLight.intensity == (flash ? 30f : 0f) &&
                    GameCamera.instance.Screenshake == (flash ? .3f : 0f),
                    flash ? "the guest sees and hears this shot on the trigger frame, before any reply"
                        : "another click on the same unconfirmed round cannot play a second shot");
                if (flash)
                    Require(AudioProbe.GunShots.Last() == gun.GunFront.position &&
                        gun.GunTrailRenderer.GetPosition(0) == gun.GunFront.position &&
                        Vector3.Distance(gun.GunTrailRenderer.GetPosition(1), impact) < .001f,
                        "the immediate sound and trail originate at the muzzle and stop at the first wall");
            }
            void Echo()
            {
                int sounds = AudioProbe.GunShots.Count, writes = gun.GunTrailRenderer.Writes;
                GameCamera.instance.Screenshake = 0;
                gun.GunEffectClientRpc(impact);
                Require(gun.Effects == effects && AudioProbe.GunShots.Count == sounds &&
                    gun.GunTrailRenderer.Writes == writes && GameCamera.instance.Screenshake == 0,
                    "an arena effect returned to its shooter cannot repeat sound, trail or camera shake");
            }

            Trigger(first, 3);
            Trigger(first, 3, flash: false);
            messages.Inject(0, active); // The rejected view left three rounds, so the shooter can retry.
            Trigger(first, 3);
            Echo();
            messages.Inject(0, next);
            Require(gun.GetText(Chef) == "Shoot 2" && Chef.Teleports == 1,
                "the second state updates the shot prompt without a second teleport");
            Trigger(second, 2);
            messages.Inject(0, oneLeft);
            Echo();
            Trigger(last, 1);
            gun.transform.position = landing;
            int alignments = gun.Pickup.Alignments;
            int follow = gun.Pickup.FollowSteps;
            messages.Inject(0, lost);
            messages.Inject(0, lost);
            Echo();
            gun.Pickup.FixedUpdate();
            Require(Chef.Teleports == 2 && Chef.CharacterController.transform.position == ChefHome &&
                !Chef.CanControlCharacter() && !UiProbe.DuelRoom && UiProbe.AwaySigns.Count == 0 &&
                gun.Pickup.Alignments == alignments && gun.Pickup.FollowSteps == follow && gun.transform.position == landing,
                "a repeated result returns the guest once without pulling the dropped gun back into stale hands");
            gun.SetOwner(0);
            gun.Pickup.HeldByVar.Value = default;
            Chef.HeldObject = null;
            Tick((float)result.Until - .015625f);
            Draw();
            Chef.PossibleInteractables.Add(gun.Pickup);
            Chef.Interact();
            gun.Pickup.PickupServerRpc(new(Chef), 3);
            Require(!Chef.CanControlCharacter() && Chef.PossibleInteractables.Count == 0 && gun.Pickup.Sends == 0,
                "a stale guest snapshot cannot shorten the 1.5-second stun or send an early pickup");
            Tick((float)result.Until);
            gun.Pickup.PickupServerRpc(new(Chef), 3);
            Require(Chef.CanControlCharacter() && gun.Pickup.Sends == 1,
                "at exactly 1.5 seconds the guest can move and request pickup without another snapshot");
            gun.GunEffectClientRpc(RatHome);
            Require(gun.Effects == effects + 1 && GameCamera.instance.Screenshake == .3f,
                "normal restaurant effects on the same gun still play after the duel");
        }, opening);
    }

    private static void CheckDuelSettings()
    {
        foreach (bool longDuel in new[] { false, true })
        {
            int shots = longDuel ? 6 : 1;
            int seconds = longDuel ? 30 : 5;
            GunInteractable gun = null;
            OpenWithSkills(() => gun = StartDuelRound(bullets: 2),
                ("gunslinger.shots", shots), ("gunslinger.time", seconds),
                ("gunslinger.stun", longDuel ? 100 : 5));
            Challenge();
            float start = Time.time;
            var active = Snapshot(Scout);
            Require(Last(Chef).Duel.Ammo == shots && Last(Chef).Duel.Until == start + seconds &&
                gun.GetText(Chef) == $"Shoot {shots}", "the live gun and arena use the host's opening shot count and time");
            GunInArena(gun);
            Tick(start + seconds - .015625f);
            Require(Last(Chef).Duel.Phase == DuelPhase.Active, "the configured duel cannot end early");
            if (longDuel)
            {
                AimAt(Chef.CharacterController.transform.position + Vector3.forward * 4);
                GunRange.Objects = Array.Empty<Collider>();
                for (int left = shots; left > 0; left--)
                {
                    gun.CompleteInstantInteraction(Chef);
                    Require(Last(Chef).Duel.Ammo == left - 1 && gun.BulletCountVar.Value == 2,
                        "each custom duel shot consumes only one arena round");
                }
            }
            else
                Tick(start + seconds);
            var lost = Last(Chef).Duel;
            Require(lost.Phase == DuelPhase.Lost && lost.Until == Time.time + (longDuel ? 10 : .5) &&
                !Chef.CanControlCharacter() && gun.Pickup.Drops == 1 && gun.BulletCountVar.Value == 2,
                "a loss uses the opening stun setting and drops the loaded gun once");
            Tick((float)lost.Until - .015625f);
            Require(!Chef.CanControlCharacter(), "the custom stun lasts until its server deadline");
            Tick((float)lost.Until);
            Require(Last(Chef).Duel.Empty && Chef.CanControlCharacter(), "the stun ends at its configured boundary");

            Time.time = start;
            AsGuest(Scout, messages =>
            {
                var frame = Decode<Frame>(UiProbe.LocalFrame);
                Require(UiProbe.DuelRoom && frame.Duel.Ammo == shots,
                    "a spectator joining mid-duel accepts the shot limit from its first frame");
            }, active);
        }
    }

    private static void CheckDuelCleanup()
    {
        Net.ServerTime.Offset = 1.5;
        var gun = StartDuelRound(0, bullets: 2);
        Challenge();
        float start = Time.time;
        GunInArena(gun);
        Require(Last(Chef).Duel.Until == start + 11.5, "the duel uses synchronized server time");
        Tick(start + 9.875f);
        Require(Last(Chef).Duel.Phase == DuelPhase.Active && Chef.Teleports == 1,
            "the room remains active until the full ten seconds elapse");
        UiProbe.AllowSceneEffect = false;
        Tick(start + 10);
        UiProbe.AllowSceneEffect = true;
        var loss = Last(Chef).Duel;
        Require(loss.Phase == DuelPhase.Lost && loss.Ammo == 3 && !Chef.CanControlCharacter() &&
            Chef.CharacterController.transform.position == ChefHome && loss.Until == start + 13,
            "timing out without firing returns the chef and starts the stun on the server clock");
        CheckDroppedGun(gun, Vector3.zero);
        Tick(start + 11.25f);
        gun.Pickup.PickupServerRpc(new(Chef), 0);
        Require(Last(Chef).Duel.Equals(loss) && !Chef.CanControlCharacter() && !gun.Pickup.HeldBy,
            "the 1.25-second win and cancellation cutoff cannot clear a loss");
        Tick(start + 11.484375f);
        gun.Pickup.PickupServerRpc(new(Chef), 0);
        CheckDroppedGun(gun, Vector3.zero);
        Require(Last(Chef).Duel.Equals(loss) && !Chef.CanControlCharacter(),
            "the loss retains its original deadline until the last tick before 1.5 seconds");
        Tick(start + 11.5f);
        Require(Last(Chef).Duel.Empty && Chef.CanControlCharacter() && !UiProbe.DuelRoom && !Chef.HeldObject,
            "at 1.5 seconds the chef can act again without an automatic re-equip");
        gun.Pickup.CompleteInstantInteraction(Chef);
        Require(Chef.HeldObject == gun.Pickup && gun.Pickup.HeldBy == Chef && gun.BulletCountVar.Value == 2,
            "the original gun and old rounds can be recovered manually at the exact deadline");
        AimAt(RatHome + Vector3.up * .12f);
        PressShift();
        Require(Last(Chef).Duel.Empty && Last(Chef).Wait > 0, "the ordinary main skill cooldown outlasts the stun");
        Tick(start + Last(Chef).Cooldown);
        Challenge();
        Require(Last(Chef).Duel.Phase == DuelPhase.Active && Last(Chef).Duel.Ammo == 3 && gun.Pickup.Pickups == 2 &&
            gun.BulletCountVar.Value == 2, "the recovered gun gets three fresh duel rounds without another grant");
        Game.CurrentGameState.Value = GameState.InLobby;
        Require(Chef.CharacterController.transform.position == ChefHome && !UiProbe.DuelRoom && UiProbe.AwaySigns.Count == 0,
            "the lobby transition returns a still-active chef without a result");
        Net.ServerTime.Offset = 0;
        gun = StartDuelRound(bullets: 2);
        Challenge();
        Net.Disconnect(Runner.OwnerClientId);
        Tick(Time.time + .125f);
        Require(Last(Chef).Duel.Phase == DuelPhase.Cancelled && Chef.CanControlCharacter() &&
            !UiProbe.DuelRoom && UiProbe.AwaySigns.Count == 0 && Chef.CharacterController.transform.position == ChefHome &&
            Last(Chef).Duel.Until == Net.ServerTime.Time + 1.25 && Chef.HeldObject == gun.Pickup && gun.Pickup.HeldBy == Chef &&
            gun.Pickup.Drops == 0 && gun.BulletCountVar.Value == 2 && gun.Reload.Loads == 0 &&
            BulletInteractable.Spawned.Count == 0, "a disconnect cancels without stun, drop or reward");

        StartDuelRound();
        Challenge();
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
            UiProbe.AwaySigns.Count == 0 && Chef.CharacterController.transform.position == ChefHome,
            "a restaurant victory ends the room immediately without waiting for a shot or a timeout");
        Game.CheckResults = false;
        Game.CurrentGameResult.Value = GameResult.None;
        Game.RestaurantRatingVar.Value = rating;
    }
}
