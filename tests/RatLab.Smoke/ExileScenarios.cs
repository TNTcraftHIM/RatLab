using System;
using System.Linq;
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
        CheckChallengeAim(ChefStyle.Exile);
        CheckExileRope();
        CheckExileOrder();
        CheckExileSettings();
        CheckExileCooldown();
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
                PressShift();
            else
                Bus.Inject(Chef.OwnerClientId, DuelPacket(Runner.NetworkObjectId, style: ChefStyle.Exile));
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
            frame.Wait == cooldown && frame.Cooldown == cooldown && Last(Scout).Exile.Equals(state),
            "each accepted aim makes one equal two-way draw and publishes the same deadline and departure");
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
        var target = GunTarget(Runner);
        GunRange.Objects = new[] { target, Obstruction(1) };
        PressShift();
        GunRange.Objects = new[] { target };
        Runner.caged = true;
        PressShift();
        Runner.caged = false;
        item.OwnerClientId = Scout.OwnerClientId;
        PressShift();
        Require(Last(Chef).Wait == 0 && Last(Runner).Exile.Empty && item.HeldBy == Runner && item.Drops == 0,
            "a clear exile target with mismatched item ownership cannot spend the skill or drop the item");
        item.OwnerClientId = Runner.OwnerClientId;
        var cheese = Chef.HoldCheese(8871);
        PressShift();
        cheese.Drop(Chef);
        Require(Last(Chef).Wait == 0 && Last(Runner).Exile.Empty && item.HeldBy == Runner && item.Drops == 0,
            "a wall, a caged rat or full hands cannot spend the skill or dislodge an item");

        AimAt(target.bounds.center + new Vector3(.20f));
        int sent = Bus.Sent.Count;
        int failures = UiProbe.ExileFailures.Count;
        var state = Banish(ExileKind.Rope);
        var entered = Snapshot(Runner);
        var spectator = Snapshot(Scout);
        float start = Time.time;
        RequireLeftBehind(item, Runner, RatHome);
        Draw();
        Require(UiProbe.AwaySigns.Single() is { Chef: false, Icon: "style.exile", Ring: null, Soon: false } sign && sign.At == RatHome &&
            sign.Yaw == state.RatYaw, "the chef sees where the rat left, but not how long it has left");
        Require(Last(Runner).Exile.Equals(state) && !UiProbe.ExileRoom &&
            Chef.Teleports == 0 && Chef.CharacterController.transform.position == ChefHome && Chef.CanControlCharacter() &&
            Runner.CharacterController.transform.position == RatHome,
            "the host chef stays in the restaurant and never transports the remote rat");
        Chef.PossibleInteractables.AddRange(new Interactable[] { Runner.pickup, Scout.pickup });
        Chef.Interact();
        Runner.Grab(Chef);
        Runner.TauntServerRpc();
        new RatEnterable().LetRatEnterServerRpc(new(Runner));
        Require(Chef.PossibleInteractables.Single() == Scout.pickup && !Runner.IsHeldByChef && !Runner.EnteredObject &&
            Last(Runner).Wait == 0 && Last(Runner).BoostUntil == 0, "only the banished rat loses grabs, hiding and abilities");
        item.PickupServerRpc(new(Scout), Scout.OwnerClientId);
        item.DropServerRpc(new(Runner));
        Require(item.HeldBy == Scout && item.Drops == 1, "a stale drop cannot take the released item from another rat");
        item.Drop(Scout);

        Progress(state, ExileEvent.Entered);
        Tick(start + 2.25f);
        Progress(state, ExileEvent.Miss, 1);
        Progress(state, ExileEvent.Miss, 1);
        Tick(start + 6.5f);
        PressShift();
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
            Draw();
            Require(!UiProbe.ExileRoom && Runner.BodyMoves == 0 && messages.Sent.Count == 0,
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
            Runner.InFirstPersonVar.Value = false;
            Runner.Update();
            Runner.TapJump();
            Runner.PhysicsTick();
            messages.Inject(0, entered);
            Draw();
            Require(Runner.InFirstPersonVar.Value && Runner.MoveDuringStep == Vector3.zero && Runner.NativeJumps == 1 &&
                messages.Sent.Count == 1 && Runner.BodyMoves == 1, "rope preserves jump without replaying the entry");
            messages.Inject(0, returned);
            messages.Inject(0, returned);
            Require(Runner.BodyMoves == 2 && Runner.CharacterController.transform.position == RatHome &&
                UiProbe.AwaySigns.Count == 0 && !UiProbe.ExileRoom && !Runner.InFirstPersonVar.Value &&
                Runner.FirstPersonCameraPosition.rotation.Equals(look) && Runner.CanControlCharacter() && !Runner.IsStunnedOrDead(),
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
        OpenWithSkills(() => StartDuelRound(), (nameof(Tuning.ExileSeconds), 25), (nameof(Tuning.ExileMissCost), 0));
        var rope = Banish(ExileKind.Rope, seconds: 25);
        Progress(rope, ExileEvent.Entered);
        Tick(Time.time + 6.5f);
        Progress(rope, ExileEvent.Fell, 3);
        Require(Last(Chef).Exile.Empty && Runner.HungerAmountVar.Value == 1,
            "a third miss still ends the short challenge with zero hunger cost");

        OpenWithSkills(() => StartDuelRound(), (nameof(Tuning.ExileSeconds), 60), (nameof(Tuning.ExileMissCost), 33));
        var order = Banish(ExileKind.Order, seconds: 60);
        Progress(order, ExileEvent.Entered);
        Tick(Time.time + 2.5f);
        Progress(order, ExileEvent.Miss, 1);
        Tick(Time.time + 4);
        Progress(order, ExileEvent.Miss, 2);
        Tick((float)order.Until - .125f);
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
        var request = DuelPacket(Runner.NetworkObjectId, style: ChefStyle.Exile);
        var replacement = GunTarget(Scout);
        replacement.bounds = Runner.CharacterController.bounds;
        GunRange.Objects = new[] { replacement };
        Bus.Inject(Chef.OwnerClientId, request);
        GunRange.Objects = new[] { GunTarget(Runner), Obstruction(1) };
        Bus.Inject(Chef.OwnerClientId, request);
        Require(Last(Chef).Wait == 0 && Last(Chef).Exile.Empty && Bus.Sent.Count == sent,
            "the host rejects a substitute body and a wall even after the guest chose the original target");
        GunRange.Objects = new[] { GunTarget(Runner) };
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
        AimAt(RatHome + new Vector3(.20f, .12f));
        int sent = Bus.Sent.Count;
        int failures = UiProbe.ExileFailures.Count;
        Request(3, 0);
        Bus.Inject(3, DuelPacket(Scout.NetworkObjectId, style: ChefStyle.Exile));
        Require(Last(Chef).Wait == 0 && Last(Chef).Exile.Empty, "neither an unaimed command nor a mismatched body can start exile");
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
