using System;
using System.Linq;
using System.Reflection;
using RatLab.Advanced;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckExile()
    {
        CheckCageExileClearance();
        var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
        var cooldown = Skill(nameof(Tuning.ChefCd));
        int saved = cooldown.Value;
        foreach (var style in JobDraw.Styles)
            StyleOption(style).Value = style == ChefStyle.Exile;
        cooldown.Value = 5;
        foreach (string version in new[] { null, "0.0.29", "0.0.30", "0.0.31", "0.0.32", "0.0.33", "0.0.34", "0.0.35", "0.0.36", "0.0.37", "0.0.38" })
        {
            StartDuelRound(3, version: version);
            Require(!UiProbe.ExileRoom && UiProbe.LocalFrame == null,
                "missing and outdated peers cannot enter the challenge");
        }
        StartDuelRound(3, bot: true);
        Require(Last(Chef).Style == ChefStyle.None, "a bot cannot draw Exiler");
        CheckExileAim();
        CheckExileRing();
        CheckExilePoison();
        CheckExileRope();
        CheckExileOrder();
        CheckExileSettings();
        CheckExileCooldown();
        CheckCageDuringExileReturn();
        CheckExileFailureDelivery();
        foreach (bool memory in new[] { true, false })
            foreach (int errors in new[] { 0, 1, 3 })
                CheckExileHostRat(memory, errors);
        CheckExileLanding();
        EnterLobby(Time.time + 1);
        GunInteractable.InScene = Array.Empty<GunInteractable>();
        GunRange.Objects = null;
        cooldown.Value = saved;
        foreach (var pair in styles)
            StyleOption(pair.Key).Value = pair.Value;
    }

    private static Vector3 ExileRoom()
    {
        var stage = _advanced.GetType().Assembly.GetType("RatLab.Advanced.ExileStage", throwOnError: true);
        return (Vector3)stage.GetField("Spawn", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
    }

    private static void CheckCageDuringExileReturn()
    {
        var room = ExileRoom();
        var site = CageSpawn.Spots[0].transform;
        var other = CageSpawn.Spots[1].transform.position;
        var saved = (Game.RatCage, site.position);
        try
        {
            site.position = RatHome;
            foreach (bool otherFree in new[] { false, true })
            {
                var cage = Game.RatCage = new TrapRatInteractable();
                cage.transform.position = ChefHome;
                StartDuelRound(chefId: 0);
                var state = Banish(ExileKind.Rope);
                var body = Runner.CharacterController.transform;
                body.position = room;
                Progress(state, ExileEvent.Entered);
                if (!otherFree)
                    Scout.CharacterController.transform.position = other;
                Tick(Time.time + 6);
                var door = cage.CageDoorInteractable;
                Require(!Runner.IsOwner && door.CanBeInteractedBy(Chef), "the host chef can move an empty cage during a guest's trial");
                door.StartInteract(Chef);
                Tick(Time.time + .8125f);
                // The report reaches the host before the guest's return teleport does.
                Progress(state, ExileEvent.Fell, 3);
                Require(Last(Chef).Exile.Empty && body.position == room, "the guest has finished but its body is still away");
                door.Advance(.8f);
                if (otherFree)
                {
                    Require(cage.transform.position == other, "a returning guest leaves the other cage site available");
                    continue;
                }
                Require(cage.transform.position == ChefHome && door.CanBeInteractedBy(Chef) && CageReason() == "cage.no-site",
                    "the guest's return point cannot take the cage before its body arrives");
                body.position = RatHome;
                Tick(Time.time + .125f);
                body.position = RatHome + Vector3.forward * 3;
                door.StartInteract(Chef);
                Tick(Time.time + .8125f);
                door.Advance(.8f);
                Require(cage.transform.position == RatHome, "the guest's site reopens after it returns and walks away");
            }
        }
        finally
        {
            (Game.RatCage, site.position) = saved;
        }
    }

    private static void CheckCageExileClearance()
    {
        const double now = 100;
        var active = new ExileState
        {
            Kind = ExileKind.Rope,
            Seed = 19,
            Chef = 11,
            Rat = 22,
            Until = 130,
            RatX = 4,
            RatY = 1,
            RatZ = -3
        };
        Require(CageMoveRules.ExileReturnBlocks(4, 1, -3, active, now),
            "an active exile return point blocks the cage site at its center");
        Require(CageMoveRules.ExileReturnBlocks(5.79f, 1, -3, active, now),
            "the return clearance is measured against every candidate site");
        Require(!CageMoveRules.ExileReturnBlocks(5.8f, 1, -3, active, now),
            "a site exactly at the 1.8 meter boundary remains eligible");
        Require(!CageMoveRules.ExileReturnBlocks(4, 2.8f, -3, active, now),
            "vertical separation is included in the clearance distance");
        Require(!CageMoveRules.ExileReturnBlocks(4, 1, -3, active, active.Until),
            "an expired exile state does not remove cage sites");
        Require(!CageMoveRules.ExileReturnBlocks(4, 1, -3, default, now),
            "an empty exile state does not remove cage sites");
        Require(!CageMoveRules.ExileReturnBlocks(4, 1, -3, active with { Kind = ExileKind.None }, now),
            "a cleared state does not remove cage sites");
        Require(!CageMoveRules.ExileReturnBlocks(4, 1, -3, active with { Until = double.NaN }, now),
            "a malformed deadline does not remove cage sites");
    }

    private static void PressExile()
    {
        InputController.instance.sprint = true;
        Tick(Time.time);
        Invoke(_advanced, "LateUpdate");
        InputController.instance.sprint = false;
    }

    // The guest only reports where it looks. The host finds the spot and decides who touches the ring.
    private static void CheckExileAim()
    {
        bool floor = UiProbe.AllowSceneEffect;
        UiProbe.AllowSceneEffect = true;
        StartDuelRound(3);
        Require(Last(Chef).Style == ChefStyle.Exile, "the aim check uses the intended host-selected chef style");
        AsGuest(Chef, messages =>
        {
            AimAt(ChefHome + new Vector3(0, 1.6f, 4));
            void Aim(bool lands, string reason, params Collider[] objects)
            {
                GunRange.Objects = objects;
                int sent = messages.Sent.Count;
                HoldShift();
                Require(UiProbe.RingAimed && messages.Sent.Count == sent, "holding the key only previews the ring");
                ReleaseShift();
                Require(!UiProbe.RingAimed, "the preview goes when the key is released");
                Require(messages.Sent.Count == sent + (lands ? 1 : 0) &&
                    (!lands || messages.Sent.Last().Bytes.SequenceEqual(DuelPacket(0, style: ChefStyle.Exile))), reason);
            }

            // Obstruction is a 0.2 m sphere, so the crosshair meets it that much sooner.
            Aim(true, "a surface just inside twelve meters takes the ring", Obstruction(12.1f));
            Aim(false, "nothing within twelve meters leaves nowhere to put the ring", Obstruction(12.3f));
            Aim(true, "a wall in front of the crosshair drops the ring at its foot", Obstruction(2));
            UiProbe.AllowSceneEffect = false;
            Aim(false, "a wall without floor below it cannot take the ring", Obstruction(2));
            UiProbe.AllowSceneEffect = true;
        });
        UiProbe.AllowSceneEffect = floor;
    }

    private static void CheckExileRing()
    {
        bool floor = UiProbe.AllowSceneEffect;
        UiProbe.AllowSceneEffect = true;
        const int cooldown = 45;
        void Physics60() => Invoke(_advanced, "FixedUpdate");
        // The wall two meters ahead of a level crosshair puts the ring on open floor, away from every rat.
        Vector3 Drop(out int sent)
        {
            AimAt(ChefHome + new Vector3(0, 1.6f, 4));
            GunRange.Objects = new[] { Obstruction(2) };
            sent = Bus.Sent.Count;
            Bus.Inject(Chef.OwnerClientId, DuelPacket(0, style: ChefStyle.Exile));
            var lit = Effects(sent, EffectKind.ExileRing);
            double until = Net.ServerTime.Time + Skill("exile.stay").DefaultValue / 10d;
            Require(lit.Select(m => m.Id).OrderBy(id => id).SequenceEqual(Net.ConnectedClientsIds.Where(id => id != Net.LocalClientId).OrderBy(id => id)) &&
                lit.All(m => m.Cast.Actor == Chef.NetworkObjectId && m.Cast.Yaw == ExileRingSignal.Lit && m.Cast.Start == until) &&
                Last(Chef).Exile.Empty && Last(Chef).Wait == cooldown, "an empty ring lights up for everyone and starts the cooldown at once");
            var at = new Vector3(lit[0].Cast.X, lit[0].Cast.Y, lit[0].Cast.Z);
            Require(at.x == ChefHome.x && at.y == 0 && at.z > ChefHome.z + 1.5f && at.z < ChefHome.z + 2 &&
                UiProbe.ExileRings.Last() == (Chef.NetworkObjectId, until, at, ExileRingSignal.Lit),
                "the ring lies on the floor in front of the wall and the host draws the same one");
            return at;
        }
        void Open() => OpenWithSkills(() => StartDuelRound(3), (nameof(Tuning.ChefCd), cooldown));

        Open();
        GunRange.Objects = Array.Empty<Collider>();
        int before = Bus.Sent.Count;
        Bus.Inject(Chef.OwnerClientId, DuelPacket(0, style: ChefStyle.Exile));
        Require(Bus.Sent.Count == before && Last(Chef).Wait == 0, "no surface in range costs nothing");

        // A ring is exile.ring rat widths across and one touched edge is enough, so a rat reaches it from 1.5 widths away.
        const float body = .1f;
        float reach = (Skill("exile.ring").DefaultValue / 10f + 1) * body;
        var spot = Drop(out int sent);
        var witness = Effects(sent, EffectKind.ExileRing).Single(m => m.Id == Fighter.OwnerClientId).Bytes;
        var opening = Snapshot(Fighter);
        Tick(Time.time + .25f);
        void Step(string reason)
        {
            Physics60();
            Require(Last(Chef).Exile.Empty && Effects(sent, EffectKind.ExileRing).All(m => m.Cast.Yaw == ExileRingSignal.Lit), reason);
        }
        var walker = Runner.CharacterController.transform;
        walker.position = spot + new Vector3(reach + .01f);
        Step("a rat just outside the ring stays");
        walker.position = spot + new Vector3(reach - .01f);
        Runner.caged = true;
        Step("a caged rat stays");
        Runner.caged = false;
        Physics.Wall = true;
        Step("a rat behind a wall stays");
        Physics.Wall = false;
        var item = CarryForMove(Runner, 8874);
        item.OwnerClientId = Scout.OwnerClientId;
        Step("a rat whose item still belongs to someone else stays");
        Require(item.HeldBy == Runner && item.Drops == 0, "and it keeps the item");
        item.OwnerClientId = Runner.OwnerClientId;
        // A rat in the middle of a hold is taken as well, and the hold must not finish without it.
        var interactables = UiProbe.Interactables;
        var door = new CageDoorInteractable();
        UiProbe.Interactables = new Interactable[] { door };
        door.StartTimedInteractionServerRpc(new(Runner));
        Require(door.IsTimingVar.Value, "the host sees the rat holding a door");
        Physics60();
        Require(!door.IsTimingVar.Value, "the ring stops the hold of the rat it takes");
        UiProbe.Interactables = interactables;
        var taken = Effects(sent, EffectKind.ExileRing).Where(m => m.Cast.Yaw == ExileRingSignal.Taken).ToArray();
        var state = Last(Chef).Exile;
        Require(taken.Length == Net.ConnectedClientsIds.Count - 1 && taken.All(m => m.Cast.Start == Net.ServerTime.Time) &&
            state.Rat == Runner.NetworkObjectId && new Vector3(state.RatX, state.RatY, state.RatZ) == walker.position &&
            item.HeldBy != Runner && Last(Chef).Wait == cooldown - .25f, "the first rat to touch the edge is taken from where it stands at full cooldown");
        int settled = Bus.Sent.Count;
        Tick(Time.time + .25f);
        Physics60();
        Require(Effects(settled, EffectKind.ExileRing).Length == 0, "a ring that took a rat never reports itself empty");

        AsGuest(Fighter, messages =>
        {
            int rings = UiProbe.ExileRings.Count;
            messages.Inject(Scout.OwnerClientId, witness);
            foreach (var (field, bytes) in new[] { (nameof(Cast.Start), BitConverter.GetBytes(double.NaN)),
                (nameof(Cast.X), BitConverter.GetBytes(float.NaN)), (nameof(Cast.Yaw), BitConverter.GetBytes(3f)) })
            {
                var bad = (byte[])witness.Clone();
                bytes.CopyTo(bad, At<Cast>(field));
                messages.Inject(0, bad);
            }
            Require(UiProbe.ExileRings.Count == rings, "peer and malformed rings never reach the scene");
            messages.Inject(0, witness);
            Require(UiProbe.ExileRings.Count == rings + 1 && UiProbe.ExileRings.Last().Point == spot, "the other rats see the ring where the host put it");
        }, opening);

        Open();
        spot = Drop(out sent);
        float stay = Skill("exile.stay").DefaultValue / 10f;
        Tick(Time.time + stay);
        Runner.CharacterController.transform.position = spot;
        Physics60();
        Physics60();
        var empty = Effects(sent, EffectKind.ExileRing).Where(m => m.Cast.Yaw != ExileRingSignal.Lit).ToArray();
        Require(empty.Length == 1 && empty[0].Id == Chef.OwnerClientId && empty[0].Cast.Yaw == ExileRingSignal.Empty && Last(Chef).Exile.Empty &&
            Last(Chef).Wait == (cooldown - stay) / 2,
            "a ring nobody touched in time tells only the chef and halves the remaining cooldown once");

        // Nearest first, but never the same seat twice in a row while another rat is free.
        Open();
        ulong[] Take(params (RatController Rat, float Offset)[] inside)
        {
            Tick(Time.time + cooldown);
            var seats = inside.Select(entry => entry.Rat.OwnerClientId).ToArray();
            AimAt(ChefHome + new Vector3(0, 1.6f, 4));
            foreach (var (rat, offset) in inside)
                rat.CharacterController.transform.position = new Vector3(ChefHome.x + offset, 0, ChefHome.z + 1.75f);
            GunRange.Objects = new[] { Obstruction(2) };
            Bus.Inject(Chef.OwnerClientId, DuelPacket(0, style: ChefStyle.Exile));
            var trial = Last(Chef).Exile;
            Require(!trial.Empty, "a rat already touching the ring is taken on the press");
            var picked = inside.Single(entry => entry.Rat.NetworkObjectId == trial.Rat).Rat;
            Progress(trial, ExileEvent.Entered, sender: picked.OwnerClientId);
            Progress(trial, ExileEvent.Cancelled, sender: picked.OwnerClientId);
            Require(Last(Chef).Exile.Empty, "a cancelled trial frees the next ring");
            return new[] { picked.OwnerClientId };
        }
        Require(Take((Fighter, .2f), (Scout, .1f)).Single() == Scout.OwnerClientId, "the rat nearest the center is taken");
        Require(Take((Fighter, .2f), (Scout, .1f)).Single() == Fighter.OwnerClientId, "the last banished rat is passed over for a free one");
        // The last banished rat alone in the ring is passed over, and the chef hears why.
        Tick(Time.time + cooldown);
        Scout.CharacterController.transform.position = RatHome;
        spot = Drop(out sent);
        Fighter.CharacterController.transform.position = spot;
        Physics60();
        Tick(Time.time + stay);
        int refused = Bus.Sent.Count;
        Physics60();
        Require(Effects(sent, EffectKind.ExileRing).All(m => m.Cast.Yaw == ExileRingSignal.Lit) && Last(Chef).Exile.Empty &&
            Bus.Sent.Skip(refused).Count(m => m.Id == Chef.OwnerClientId && m.Bytes[4] == (byte)Message.Refuse) == 1,
            "a ring that only held the last banished rat names that reason instead of calling itself empty");
        Runner.caged = Scout.caged = true;
        Require(Take((Fighter, .2f)).Single() == Fighter.OwnerClientId, "with no other rat free the same one can go again");

        OpenWithSkills(() => StartDuelRound(3), (nameof(Tuning.ChefCd), cooldown), ("exile.stay", 0));
        AimAt(ChefHome + new Vector3(0, 1.6f, 4));
        GunRange.Objects = new[] { Obstruction(2) };
        sent = Bus.Sent.Count;
        Bus.Inject(Chef.OwnerClientId, DuelPacket(0, style: ChefStyle.Exile));
        Require(Effects(sent, EffectKind.ExileRing).Length == 0, "a ring set to linger for zero seconds never lights up");
        Physics60();
        Require(Effects(sent, EffectKind.ExileRing).Single() is { Cast: { Yaw: ExileRingSignal.Empty } } missed && missed.Id == Chef.OwnerClientId &&
            Last(Chef).Wait == cooldown / 2f, "and settles as empty on the next physics step");
        GunRange.Objects = null;
        UiProbe.AllowSceneEffect = floor;
    }

    // Teammates cannot reach a banished rat, so its trap poison waits until it is back.
    private static void CheckExilePoison()
    {
        StartDuelRound();
        UiProbe.CoatNextTrap = true;
        new Mousetrap { NetworkObjectId = 8880 }.Hit(Runner);
        Tick(Time.time + .5f);
        var medic = Scout.CharacterController.transform;
        var home = medic.position;
        medic.position = RatHome;
        Runner.Revive.StartInteract(Scout);
        CareStep(Runner.Revive, 4);
        medic.position = home;
        float left = HostTimer("PoisonSeconds").Value - 4;
        Require(UiProbe.ShowPoisonMarker(Runner), "teammates can locate the poisoned rat in the restaurant");
        int before = Bus.Sent.Count;
        var state = Banish(ExileKind.Rope);
        Progress(state, ExileEvent.Entered);
        Tick(Time.time + .5f);
        Require(UiProbe.PoisonLeft(Runner) == left && Doses(before).Length == Net.ConnectedClientsIds.Count - 1 &&
            Doses(before).All(m => m.Cast.X == left && m.Cast.Y == 1), "banishing a poisoned rat stops its clock for everyone");
        Tick(Time.time + 10);
        Require(UiProbe.PoisonLeft(Runner) == left && UiProbe.Poisoned(Runner) && !UiProbe.ShowPoisonMarker(Runner),
            "poison is paused off site without pointing teammates toward the trial room");
        Progress(state, ExileEvent.Cancelled);
        before = Bus.Sent.Count;
        Tick(Time.time + .5f);
        Require(Doses(before).All(m => m.Cast.X == left && m.Cast.Y == 0) && Doses(before).Length != 0 &&
            UiProbe.ShowPoisonMarker(Runner), "the marker returns when the clock resumes");
        var body = Runner.CharacterController.transform;
        var returned = body.position;
        body.position = ExileRoom();
        Require(!UiProbe.ShowPoisonMarker(Runner), "a late position update cannot point medics at the trial room");
        body.position = returned;
        Require(UiProbe.ShowPoisonMarker(Runner), "the marker needs no second packet after the body returns");
        Tick(Time.time + left);
        Require(Runner.RatStateVar.Value == RatController.RatState.Dead, "and still kills an untreated rat");
    }

    private static ExileState Banish(ExileKind kind, int seed = 2, int seconds = 30, int cooldown = 5)
    {
        int decisions = 0;
        var original = UnityEngine.Random.Pick;
        UnityEngine.Random.Pick = (low, high) =>
        {
            if (low == 1 && high == int.MaxValue)
                return seed;
            if (low != 0 || high != 2)
                return original?.Invoke(low, high);
            decisions++;
            return kind == ExileKind.Rope ? 0 : 1;
        };
        try
        {
            if (Chef.IsOwner)
                PressExile();
            else
                Bus.Inject(Chef.OwnerClientId, DuelPacket(0, style: ChefStyle.Exile));
        }
        finally
        {
            UnityEngine.Random.Pick = original;
        }
        var frame = Last(Chef);
        var state = frame.Exile;
        Require(decisions == 1 && state.Kind == kind && state.Seed == seed && frame.Duel.Empty &&
            state.Chef == Chef.NetworkObjectId && state.Rat == Runner.NetworkObjectId &&
            state.Until == Net.ServerTime.Time + seconds && new Vector3(state.RatX, state.RatY, state.RatZ) == RatHome &&
            frame.Wait == cooldown && frame.Cooldown == cooldown && DecodeSnapshot(Snapshot(Scout)).Exile.Equals(state),
            "a ring that lands on a rat makes one equal two-way draw and publishes the same deadline and departure");
        return state;
    }

    private static void Progress(ExileState state, ExileEvent action, byte misses = 0, ulong? sender = null)
    {
        var report = new ExileReport { Rat = state.Rat, Until = state.Until, Event = action, Misses = misses };
        Bus.Inject(sender ?? Runner.OwnerClientId, ActionPacket(report));
    }

    private static void CheckExileRope()
    {
        var gun = StartDuelRound();
        var opening = Snapshot(Runner);
        Require(Last(Chef).Style == ChefStyle.Exile && !Chef.HeldObject && gun.Pickup.Pickups == 0,
            "drawing Exiler leaves the original gun alone");
        var item = CarryForMove(Runner, 8870);
        var cheese = Chef.HoldCheese(8871);
        PressExile();
        cheese.Drop(Chef);
        Require(Last(Chef).Wait == 0 && Last(Runner).Exile.Empty && item.HeldBy == Runner && item.Drops == 0,
            "full hands cannot spend the skill or dislodge an item");

        int sent = Bus.Sent.Count;
        int failures = UiProbe.ExileFailures.Count;
        var state = Banish(ExileKind.Rope);
        var entered = Snapshot(Runner);
        var spectator = Snapshot(Scout);
        float start = Time.time;
        RequireLeftBehind(item, Runner, RatHome);
        Draw();
        var sign = UiProbe.AwaySigns.Single();
        Require(!sign.Chef && sign.Icon == "style.exile" && sign.At == RatHome && sign.Yaw == state.RatYaw &&
            sign.Ring is float full && Almost(full, 1f) && !sign.Soon,
            "the chef sees the same full countdown ring at the rat's departure point");
        Require(Last(Runner).Exile.Equals(state) && !UiProbe.ExileRoom &&
            Chef.Teleports == 0 && Chef.CharacterController.transform.position == ChefHome && Chef.CanControlCharacter() &&
            Runner.CharacterController.transform.position == RatHome,
            "the host chef stays in the restaurant and never transports the remote rat");
        Chef.PossibleInteractables.AddRange(new Interactable[] { Runner.pickup, Scout.pickup });
        Chef.Interact();
        Runner.Grab(Chef);
        Runner.PressTaunt();
        new RatEnterable().LetRatEnterServerRpc(new(Runner));
        Require(Chef.PossibleInteractables.Single() == Scout.pickup && !Runner.IsHeldByChef && !Runner.EnteredObject &&
            Last(Runner).Wait == 0 && Last(Runner).BoostUntil == 0, "only the banished rat loses grabs, hiding and abilities");
        item.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        item.DropServerRpc(new(Runner));
        Require(item.HeldBy == Scout && item.Drops == 1, "a stale drop cannot take the released item from another rat");
        item.Drop(Scout);

        Progress(state, ExileEvent.Entered);
        Tick(start + 2.25f);
        Draw();
        Require(sign.Ring is float left && Almost(left, (float)(state.Until - Net.ServerTime.Time) / 30f) && !sign.Soon,
            "the chef's ring follows the shared deadline while the chef moves freely");
        Progress(state, ExileEvent.Miss, 1);
        Progress(state, ExileEvent.Miss, 1);
        Tick(start + 6.5f);
        PressExile();
        Progress(state, ExileEvent.Fell, 3, Scout.OwnerClientId);
        Progress(state with { Until = state.Until + 1 }, ExileEvent.Fell, 3);
        Progress(state with { Rat = Scout.NetworkObjectId }, ExileEvent.Fell, 3);
        Require(Last(Chef).Wait == 0 && Last(Chef).Exile.Equals(state) && Runner.HungerAmountVar.Value == 1,
            "cooldown expiry, duplicate progress and wrong senders, bodies or deadlines cannot replace or settle a challenge");
        Progress(state, ExileEvent.Miss, 3);
        Require(Last(Chef).Exile.Equals(state) && UiProbe.ExileFailures.Count == failures &&
            Effects(sent, EffectKind.ExileFailed).Length == 0, "a third collision is not yet a completed fall");
        Runner.HungerAmountVar.Value = .85f;
        Runner.CharacterController.transform.position = RatHome + Vector3.forward * 30;
        Progress(state, ExileEvent.Fell, 3);
        var returned = Snapshot(Runner);
        Progress(state, ExileEvent.Fell, 3);
        Require(UiProbe.ExileFailures.Count == failures + 1 && UiProbe.ExileFailures.Last() ==
            (Chef.NetworkObjectId, Net.ServerTime.Time, RatHome) && Effects(sent, EffectKind.ExileFailed).Length == 0 &&
            !Runner.IsStunnedOrDead() && Runner.ControllingClientIdVar.Value == Runner.OwnerClientId,
            "the host chef alone receives one settlement at the original point without stunning or taking over the rat");
        Runner.CharacterController.transform.position = RatHome;
        Require(Last(Chef).Exile.Empty && Last(Chef).Wait == 0 && UiProbe.AwaySigns.Count == 0 && Almost(Runner.HungerAmountVar.Value, .25f) &&
            Scout.HungerAmountVar.Value == 1, "three cumulative hits subtract sixty percent once from the current amount");

        var witnessPosition = Scout.CharacterController.transform.position;
        AsGuest(Scout, messages =>
        {
            var mark = Away(RatHome);
            UiProbe.Message = null;
            Draw();
            Require(UiProbe.Message == null, "only the banished rat reads the entry notice");
            Require(UiProbe.AwaySigns.Count == 1 && !mark.Chef && !UiProbe.ExileRoom &&
                Scout.CanControlCharacter() && Scout.CharacterController.transform.position == witnessPosition,
                "a witness sees only the sign at the departure point");
            Tick((float)state.Until - 3);
            Draw();
            Require(Almost(mark.Ring.Value, .1f) && !mark.Soon, "teammates read the remaining time off the ring");
            Tick((float)state.Until - 1);
            Draw();
            Require(mark.Soon, "the sign wobbles just before the latest return");
            NetworkManager.Singleton.Disconnect(0);
            Require(UiProbe.AwaySigns.Count == 0, "disconnect clears the witness's sign");
        }, spectator);
        AsGuest(Runner, messages =>
        {
            var look = Quaternion.Euler(10, 25, 0);
            Runner.FirstPersonCameraPosition.rotation = look;
            Runner.InFirstPersonVar.Value = false;
            var pending = new PickUpInteractable { NetworkObjectId = 8870, OwnerClientId = Runner.OwnerClientId };
            pending.HeldByVar.Value = new(Runner);
            Runner.HeldObject = pending;
            messages.Inject(0, entered);
            UiProbe.Message = null;
            Draw();
            Require(!UiProbe.ExileRoom && Runner.BodyMoves == 0 && messages.Sent.Count == 0 && UiProbe.Message == null,
                "the owner waits for the replicated release before entering");
            pending.HeldByVar.Value = default;
            Runner.HeldObject = null;
            Draw();
            var reply = Decode<ExileReport>(messages.Sent.Single().Bytes);
#if RATLAB_PRACTICE
            const float minimumDistance = 30;
#else
            const float minimumDistance = 100;
#endif
            Require(reply.Event == ExileEvent.Entered && reply.Rat == state.Rat && reply.Until == state.Until &&
                UiProbe.ExileRoom && UiProbe.ExileGap && Runner.BodyMoves == 1 && Runner.InFirstPersonVar.Value &&
                Vector3.Distance(Runner.CharacterController.transform.position, RatHome) > minimumDistance,
                "entry moves only the owner once and acknowledges the original deadline");
            Require(UiProbe.Message == "放逐者把你送来闯关", "the banished rat reads which chef sent it here on entry");
            UiProbe.Message = null;
            Runner.InFirstPersonVar.Value = false;
            Runner.Update();
            Runner.TapJump();
            Runner.PhysicsTick();
            messages.Inject(0, entered);
            Draw();
            Require(Runner.InFirstPersonVar.Value && Runner.MoveDuringStep == Vector3.zero && Runner.NativeJumps == 1 &&
                messages.Sent.Count == 1 && Runner.BodyMoves == 1 && UiProbe.Message == null,
                "rope preserves jump without replaying the entry or its notice");
            messages.Inject(0, returned);
            messages.Inject(0, returned);
            Require(Runner.BodyMoves == 2 && Runner.CharacterController.transform.position == RatHome &&
                UiProbe.AwaySigns.Count == 0 && !UiProbe.ExileRoom && !Runner.InFirstPersonVar.Value &&
                Runner.FirstPersonCameraPosition.rotation.Equals(look) && Runner.CanControlCharacter() && !Runner.IsStunnedOrDead() &&
                UiProbe.Message == null,
                "return restores the owner's controls, position, look and camera mode once without a stun");
        }, opening);
        AsGuest(Runner, messages =>
        {
            messages.Inject(0, entered);
            Draw();
            Require(UiProbe.ExileRoom && messages.Sent.Count == 1, "a late entry can still use the remaining time");
            Tick((float)state.Until);
            Draw();
            messages.Inject(0, entered);
            Draw();
            Require(!UiProbe.ExileRoom && UiProbe.AwaySigns.Count == 0 && messages.Sent.Count == 1 &&
                Runner.CharacterController.transform.position == RatHome && !Runner.InFirstPersonVar.Value,
                "loss of the result and a late active packet cannot extend the room past the deadline");
        }, opening);
    }

    private static void CheckExileOrder()
    {
        StartDuelRound();
        // The same rat may be taken again only while no other rat is free.
        Fighter.caged = Scout.caged = true;
        int failures = UiProbe.ExileFailures.Count;
        int sent = Bus.Sent.Count;
        var unconfirmed = Banish(ExileKind.Order);
        Progress(unconfirmed, ExileEvent.Entered, sender: Scout.OwnerClientId);
        Tick((float)unconfirmed.Until);
        Require(Last(Chef).Exile.Empty && Runner.HungerAmountVar.Value == 1 && UiProbe.ExileFailures.Count == failures,
            "another rat cannot acknowledge entry or cause a penalty for an owner who never entered");
        var order = Banish(ExileKind.Order);
        Progress(order, ExileEvent.Entered);
        Tick(Time.time + 2.5f);
        Progress(order, ExileEvent.Miss, 1);
        Progress(order, ExileEvent.Miss, 1);
        Tick((float)order.Until - .125f);
        Progress(order, ExileEvent.Fell, 3);
        Require(Last(Chef).Exile.Equals(order) && Runner.HungerAmountVar.Value == 1,
            "a duplicate first mistake and a skipped second mistake cannot end the memory task");
        Tick((float)order.Until);
        Progress(order, ExileEvent.Won, 1);
        Tick(Time.time + .5f);
        Require(Last(Chef).Exile.Empty && Almost(Runner.HungerAmountVar.Value, .60f) &&
            UiProbe.ExileFailures.Count == failures + 1 && UiProbe.ExileFailures.Last() == (Chef.NetworkObjectId, order.Until, RatHome),
            "one memory error and timeout cost forty percent and send just one alert despite a late answer");
        Require(Effects(sent, EffectKind.ExileFine).Single() is var fine && fine.Id == Runner.OwnerClientId &&
            fine.Cast.Actor == Runner.NetworkObjectId && Almost(fine.Cast.Yaw, 40), "only the returned rat is told what its mistakes cost");
        var rope = Banish(ExileKind.Rope);
        Progress(rope, ExileEvent.Entered);
        Tick(Time.time + 2.5f);
        Progress(rope, ExileEvent.Miss, 1);
        Net.Disconnect(Runner.OwnerClientId);
        Tick(Time.time + .125f);
        Require(Last(Chef).Exile.Empty && Last(Chef).Wait == 2.375f && Almost(Runner.HungerAmountVar.Value, .60f) && UiProbe.AwaySigns.Count == 0 &&
            UiProbe.ExileFailures.Count == failures + 1 && Effects(sent, EffectKind.ExileFailed).Length == 0,
            "the next activation draws again and a disconnect cancels its pending penalty");
    }

    private static void CheckExileSettings()
    {
        OpenWithSkills(() => StartDuelRound(), ("exile.time", 25), ("exile.cost", 0));
        var rope = Banish(ExileKind.Rope, seconds: 25);
        Progress(rope, ExileEvent.Entered);
        Tick(Time.time + 6.5f);
        Progress(rope, ExileEvent.Fell, 3);
        Require(Last(Chef).Exile.Empty && Runner.HungerAmountVar.Value == 1,
            "a third miss still ends the short challenge with zero hunger cost");

        OpenWithSkills(() => StartDuelRound(), ("exile.time", 60), ("exile.cost", 33));
        var order = Banish(ExileKind.Order, seconds: 60);
        Progress(order, ExileEvent.Entered);
        Tick(Time.time + 2.5f);
        Progress(order, ExileEvent.Miss, 1);
        Tick(Time.time + 4);
        Progress(order, ExileEvent.Miss, 2);
        Tick((float)order.Until - .125f);
        Draw();
        Require(UiProbe.AwaySigns.Single() is { Soon: true, Ring: float remaining } && Almost(remaining, .125f / 60),
            "the chef sees the final warning and the correct fraction of a custom one-minute countdown");
        Require(Last(Chef).Exile.Equals(order) && Runner.HungerAmountVar.Value == 1,
            "a one-minute order retains the first two early misses without charging at thirty seconds");
        Tick((float)order.Until);
        Progress(order, ExileEvent.Fell, 3);
        Require(Last(Chef).Exile.Empty && Almost(Runner.HungerAmountVar.Value, .01f),
            "two mistakes and timeout charge exactly 99 percentage points despite a late third miss");
    }

    private static void CheckExileCooldown()
    {
        // Keep the opening cooldown longer than the challenge so both reductions remain observable.
        foreach (var (result, entered, elapsed, remaining) in new[]
        {
            (ExileEvent.Fell, true, 6.5f, 19.25f),
            (ExileEvent.None, true, 30f, 7.5f),
            (ExileEvent.None, false, 30f, 15f),
            (ExileEvent.Cancelled, true, 6.5f, 38.5f),
            (ExileEvent.Won, true, 21.25f, 23.75f)
        })
        {
            OpenWithSkills(() => StartDuelRound(), (nameof(Tuning.ChefCd), 45));
            int failed = UiProbe.ExileFailures.Count, returned = UiProbe.ExileReturns.Count, sent = Bus.Sent.Count;
            var trial = Banish(ExileKind.Rope, cooldown: 45);
            if (entered)
                Progress(trial, ExileEvent.Entered);
            Tick(Time.time + elapsed);
            if (result != ExileEvent.None)
                Progress(trial, result, result == ExileEvent.Fell ? (byte)3 : (byte)0);
            Progress(trial, ExileEvent.Fell, 3);
            bool penalized = entered && result is ExileEvent.Fell or ExileEvent.None;
            Require(Last(Chef) is { Wait: var wait, Cooldown: 45 } && wait == remaining && Last(Chef).Exile.Empty &&
                UiProbe.ExileFailures.Count == failed + (penalized ? 1 : 0) &&
                UiProbe.ExileReturns.Count == returned + (result == ExileEvent.Won ? 1 : 0) &&
                Effects(sent, EffectKind.ExileFailed).Length == 0 && Effects(sent, EffectKind.ExileReturned).Length == 0,
                $"local Exiler resolves {result} (entered={entered}) once and retains {remaining}s on the original cooldown");
        }
    }

    private static void CheckExileFailureDelivery()
    {
        StartDuelRound();
        int sent = Bus.Sent.Count;
        int failures = UiProbe.ExileFailures.Count;
        var cancelled = Banish(ExileKind.Rope);
        Progress(cancelled, ExileEvent.Entered);
        Progress(cancelled, ExileEvent.Cancelled);
        Require(Last(Chef).Exile.Empty && Effects(sent, EffectKind.ExileFailed).Length == 0 &&
            UiProbe.ExileFailures.Count == failures, "an accepted cancellation cannot produce a failure notice");

        StartDuelRound(3);
        sent = Bus.Sent.Count;
        var request = DuelPacket(0, style: ChefStyle.Exile);
        var falseEye = (byte[])request.Clone();
        BitConverter.GetBytes(88f).CopyTo(falseEye, At<PressMessage>(nameof(PressMessage.X)));
        Bus.Inject(Chef.OwnerClientId, falseEye);
        Bus.Inject(Scout.OwnerClientId, request);
        Require(Last(Chef).Wait == 0 && Last(Chef).Exile.Empty && Bus.Sent.Count == sent,
            "the host rejects a displaced eye and another player's request even while a rat stands in the aimed spot");
        Banish(ExileKind.Rope);
        Draw();
        Require(UiProbe.ExileRoom, "the rat enters before the chef body changes");
        Chef.NetworkObjectId++;
        Tick(Time.time + .5f);
        Require(Last(Runner).Exile.Empty && Last(Chef).Wait == 4.5f && Effects(sent, EffectKind.ExileFailed).Length == 0 &&
            Effects(sent, EffectKind.ExileReturned).Length == 0 &&
            UiProbe.ExileFailures.Count == failures, "a replacement chef cannot inherit a pending failure notice");

        StartDuelRound(3);
        sent = Bus.Sent.Count;
        var timed = Banish(ExileKind.Rope);
        Draw();
        Require(UiProbe.ExileRoom, "the host rat enters before the zero-miss timeout");
        Tick((float)timed.Until - .125f);
        Require(Effects(sent, EffectKind.ExileFailed).Length == 0, "an in-progress trial cannot ping its return point");
        Tick((float)timed.Until);
        var failure = Effects(sent, EffectKind.ExileFailed).Single();
        Require(failure.Id == Chef.OwnerClientId && failure.Cast.Actor == timed.Chef && failure.Cast.Start == timed.Until &&
            new Vector3(failure.Cast.X, failure.Cast.Y, failure.Cast.Z) == RatHome && failure.Cast.Yaw == 0 &&
            UiProbe.ExileFailures.Count == failures && Runner.HungerAmountVar.Value == 1 &&
            Runner.CanControlCharacter() && !Runner.IsStunnedOrDead(),
            "even a zero-miss timeout pings only the original remote chef and leaves the host rat active at full hunger");
        Tick(Time.time + .5f);
        Require(Effects(sent, EffectKind.ExileFailed).Length == 1, "periodic snapshots cannot replay the failure");
        AsGuest(Chef, messages =>
        {
            messages.Inject(Scout.OwnerClientId, failure.Bytes);
            foreach (var (field, bytes) in new[] { (nameof(Cast.Start), BitConverter.GetBytes(double.NaN)),
                (nameof(Cast.X), BitConverter.GetBytes(float.NaN)), (nameof(Cast.Yaw), BitConverter.GetBytes(1f)) })
            {
                var malformed = (byte[])failure.Bytes.Clone();
                bytes.CopyTo(malformed, At<Cast>(field));
                messages.Inject(0, malformed);
            }
            Require(UiProbe.ExileFailures.Count == failures, "peer and malformed failure messages cannot reach the scene");
            messages.Inject(0, failure.Bytes);
            Require(UiProbe.ExileFailures.Count == failures + 1 &&
                UiProbe.ExileFailures.Last() == (timed.Chef, timed.Until, RatHome) && messages.Sent.Count == 0,
                "a genuine server message reaches the chef with the original timestamp and return location");
        });
    }

    private static void CheckExileHostRat(bool memory, int errors)
    {
        StartDuelRound(3);
        int sent = Bus.Sent.Count;
        int failures = UiProbe.ExileFailures.Count;
        Request(3, 0);
        Require(Last(Chef).Wait == 0 && Last(Chef).Exile.Empty, "an unaimed command cannot start exile");
        var order = Banish(ExileKind.Order, memory ? 2 : 1);
        Draw();
        Runner.TapJump();
        Runner.PhysicsTick();
        Require(order.Memory == memory && UiProbe.ExileRoom && !UiProbe.ExileGap &&
            Runner.BodyMoves == 1 && !Runner.CanControlCharacter() && Runner.NativeJumps == 0 &&
            Runner.MoveDuringStep == Vector3.zero, "neither direction challenge can move or jump the host rat");
        var puzzle = new OrdersRound(memory, unchecked((int)order.Seed), 0);
        float start = Time.time;
        float now = 0;
        void Answer(float when, int key)
        {
            UiProbe.OrderDirection = key;
            Tick(start + when);
            Draw();
            puzzle.Tick(when, key, key != -1);
        }
        if (!memory)
            Answer(now = .05f, -1);
        for (int error = 1; error <= errors; error++)
        {
            if (memory)
                Answer(now = puzzle.Deadline + .05f, -1);
            Answer(now += .2f, (puzzle.Sequence[0] + 1) % 4);
            Answer(now += .05f, -1);
            if (error < 3)
            {
                Require(Last(Chef).Exile.Equals(order) && Runner.HungerAmountVar.Value == 1,
                    "direction mistakes stay pending until return");
                Answer(now = puzzle.Deadline + .05f, -1);
            }
        }
        // A clean run alternates press and release each frame at 100 Hz. The host must accept the early finish.
        float step = errors == 0 ? .01f : .05f;
        for (int group = 0; group < 3 && !puzzle.Failed; group++)
        {
            if (memory)
                Answer(now = puzzle.Deadline + .05f, -1);
            foreach (int key in puzzle.Sequence)
            {
                Answer(now += step, key);
                Answer(now += step, -1);
            }
        }
        Require(puzzle.Errors == errors && (errors == 3 ? puzzle.Failed : puzzle.Won) &&
            Last(Chef).Exile.Empty && !UiProbe.ExileRoom && UiProbe.AwaySigns.Count == 0 &&
            Runner.BodyMoves == 2 && Runner.CharacterController.transform.position == RatHome &&
            Runner.CanControlCharacter() && Almost(Runner.HungerAmountVar.Value, 1 - .20f * errors),
            $"the direction challenge returns the host rat and charges exactly {errors} mistakes (memory={memory})");
        var notices = Effects(sent, EffectKind.ExileFailed);
        var returned = Effects(sent, EffectKind.ExileReturned);
        Require(UiProbe.ExileFailures.Count == failures && !Runner.IsStunnedOrDead() &&
            (errors < 3 ? notices.Length == 0 : notices.Length == 1 && notices[0].Id == Chef.OwnerClientId &&
                notices[0].Cast.Actor == order.Chef && new Vector3(notices[0].Cast.X, notices[0].Cast.Y, notices[0].Cast.Z) == RatHome),
            "both direction games alert the chef only on failure, never on a win with earlier mistakes");
        Require(errors == 3 ? returned.Length == 0 : returned.Length == 1 && returned[0].Id == Chef.OwnerClientId &&
            returned[0].Cast.Actor == order.Chef && returned[0].Cast.Start >= start &&
            returned[0].Cast is { X: 0, Y: 0, Z: 0, Yaw: 0 },
            "a win sends only the original chef a return notice without a position");
        if (errors == 0)
            AsGuest(Chef, messages =>
            {
                int seen = UiProbe.ExileReturns.Count;
                var notice = returned.Single();
                messages.Inject(Scout.OwnerClientId, notice.Bytes);
                messages.Inject(0, notice.Bytes, TestProtocol.PreviousChannel);
                foreach (string field in new[] { nameof(Cast.X), nameof(Cast.Y), nameof(Cast.Z), nameof(Cast.Yaw) })
                {
                    var bad = (byte[])notice.Bytes.Clone();
                    BitConverter.GetBytes(1f).CopyTo(bad, At<Cast>(field));
                    messages.Inject(0, bad);
                }
                Require(UiProbe.ExileReturns.Count == seen, "peer and coordinate-bearing win notices cannot reach the HUD");
                messages.Inject(0, notice.Bytes);
                Require(UiProbe.ExileReturns.Count == seen + 1 && UiProbe.ExileReturns.Last() == (order.Chef, notice.Cast.Start) &&
                    UiProbe.ExileFailures.Count == failures, "the valid return is delivered without a failure marker");
            });
    }

    private static void CheckExileLanding()
    {
        StartDuelRound(3);
        Runner.HungerAmountVar.Value = .45f;
        int sent = Bus.Sent.Count;
        var rope = Banish(ExileKind.Rope);
        Draw();
        Tick(Time.time + .125f);
        Draw();
        // Standing still intersects the lower edge of each gap. The fixture supplies the final floor contact.
        Tick((float)rope.Until - 5);
        Draw();
        Require(Last(Chef).Exile.Equals(rope) && Runner.HungerAmountVar.Value == .45f && UiProbe.ExileRoom && UiProbe.ExileGap,
            "three hits wait for the fall before charging or returning");
        Runner.CharacterController.transform.position -= Vector3.up * .32f;
        Tick(Time.time + .125f);
        Draw();
        Require(UiProbe.ExileRoom && Effects(sent, EffectKind.ExileFailed).Length == 0,
            "contact with the lower floor keeps the landing visible without an early failure alert");
        Tick(Time.time + .5f);
        Draw();
        Require(Last(Chef).Exile.Empty && !UiProbe.ExileRoom && Runner.HungerAmountVar.Value == 0 &&
            Runner.BodyMoves == 2 && Runner.CharacterController.transform.position == RatHome &&
            Runner.CanControlCharacter() && !Runner.IsStunnedOrDead(),
            "the host rat reports its own third hit and returns with fullness clamped to zero");
        var alert = Effects(sent, EffectKind.ExileFailed).Single();
        Require(alert.Id == Chef.OwnerClientId && alert.Cast.Actor == rope.Chef && alert.Cast.Start == Net.ServerTime.Time &&
            new Vector3(alert.Cast.X, alert.Cast.Y, alert.Cast.Z) == RatHome,
            "a completed fall marks the original return point once at settlement time for the remote chef");
    }
}
