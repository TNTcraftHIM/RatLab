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
        var styles = JobDraw.Styles.ToDictionary(style => style, style => StyleOption(style).Value);
        var cooldown = Skill(nameof(Tuning.ChefCd));
        int saved = cooldown.Value;
        foreach (var style in JobDraw.Styles)
            StyleOption(style).Value = style == ChefStyle.Exile;
        cooldown.Value = 5;
        foreach (string version in new[] { null, "0.0.29", "0.0.30", "0.0.31", "0.0.32", "0.0.33", "0.0.34", "0.0.35" })
        {
            StartDuelRound(3, version: version);
            Require(Last(Chef).Style == ChefStyle.None, "missing and outdated peers cannot draw the challenge");
        }
        StartDuelRound(3, bot: true);
        Require(Last(Chef).Style == ChefStyle.None, "a bot cannot draw Exiler");
        CheckExileRope();
        CheckExileOrder();
        CheckExileSettings();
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

    private static ExileState Banish(ExileKind kind, int seed = 2, int seconds = 30)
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
                Bus.Inject(Chef.OwnerClientId, DuelPacket(Runner.NetworkObjectId));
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
            frame.Wait == 5 && frame.Cooldown == 5 && Last(Scout).Exile.Equals(state),
            "each accepted aim makes one equal two-way draw and publishes the same deadline and departure");
        return state;
    }

    private static void Progress(ExileState state, ExileEvent action, byte misses = 0, ulong? sender = null)
    {
        var report = new ExileReport { Rat = state.Rat, Until = state.Until, Event = action, Misses = misses };
        using var packet = new FastBufferWriter(22, Allocator.Temp);
        packet.WriteValueSafe(_epoch);
        packet.WriteValueSafe(in report);
        Bus.Inject(sender ?? Runner.OwnerClientId, packet.Data);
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
        var cheese = Chef.HoldCheese(8871);
        PressShift();
        cheese.Drop(Chef);
        Require(Last(Chef).Wait == 0 && Last(Runner).Exile.Empty && item.HeldBy == Runner && item.Drops == 0,
            "a wall, a caged rat or full hands cannot spend the skill or dislodge an item");

        var state = Banish(ExileKind.Rope);
        var entered = Snapshot(Runner);
        var spectator = Snapshot(Scout);
        float start = Time.time;
        RequireLeftBehind(item, Runner, RatHome);
        Require(Last(Runner).Exile.Equals(state) && UiProbe.ExileGhost == state.Rat && !UiProbe.ExileRoom &&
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
        Runner.HungerAmountVar.Value = .85f;
        Progress(state, ExileEvent.Fell, 3);
        var returned = Snapshot(Runner);
        Progress(state, ExileEvent.Fell, 3);
        Require(Last(Chef).Exile.Empty && !UiProbe.ExileGhost.HasValue && Almost(Runner.HungerAmountVar.Value, .25f) &&
            Scout.HungerAmountVar.Value == 1, "three cumulative hits subtract sixty percent once from the current amount");

        var witnessPosition = Scout.CharacterController.transform.position;
        AsGuest(Scout, messages =>
        {
            Require(UiProbe.ExileGhost == state.Rat && !UiProbe.ExileRoom && Scout.CanControlCharacter() &&
                Scout.CharacterController.transform.position == witnessPosition, "a witness sees only the departure ghost");
            NetworkManager.Singleton.Disconnect(0);
            Require(!UiProbe.ExileGhost.HasValue, "disconnect clears the witness ghost");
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
                !UiProbe.ExileGhost.HasValue && !UiProbe.ExileRoom && !Runner.InFirstPersonVar.Value &&
                Runner.FirstPersonCameraPosition.rotation.Equals(look), "return restores position, look and camera mode once");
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
            Require(!UiProbe.ExileRoom && !UiProbe.ExileGhost.HasValue && messages.Sent.Count == 1 &&
                Runner.CharacterController.transform.position == RatHome && !Runner.InFirstPersonVar.Value,
                "loss of the result and a late active packet cannot extend the room past the deadline");
        }, opening);
    }

    private static void CheckExileOrder()
    {
        StartDuelRound();
        var unconfirmed = Banish(ExileKind.Order);
        Progress(unconfirmed, ExileEvent.Entered, sender: Scout.OwnerClientId);
        Tick((float)unconfirmed.Until);
        Require(Last(Chef).Exile.Empty && Runner.HungerAmountVar.Value == 1,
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
        Require(Last(Chef).Exile.Empty && Almost(Runner.HungerAmountVar.Value, .60f),
            "one memory error and the timeout cost forty percent once and late answers cannot undo it");
        var rope = Banish(ExileKind.Rope);
        Progress(rope, ExileEvent.Entered);
        Tick(Time.time + 2.5f);
        Progress(rope, ExileEvent.Miss, 1);
        Net.Disconnect(Runner.OwnerClientId);
        Tick(Time.time + .125f);
        Require(Last(Chef).Exile.Empty && Almost(Runner.HungerAmountVar.Value, .60f) && !UiProbe.ExileGhost.HasValue,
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

    private static void CheckExileHostRat(bool memory, int errors)
    {
        StartDuelRound(3);
        Request(3, 0);
        Bus.Inject(3, DuelPacket(Scout.NetworkObjectId));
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
        for (int group = 0; group < 3 && !puzzle.Failed; group++)
        {
            if (memory)
                Answer(now = puzzle.Deadline + .05f, -1);
            foreach (int key in puzzle.Sequence)
            {
                Answer(now += .2f, key);
                Answer(now += .05f, -1);
            }
        }
        Require(puzzle.Errors == errors && (errors == 3 ? puzzle.Failed : puzzle.Won) &&
            Last(Chef).Exile.Empty && !UiProbe.ExileRoom && !UiProbe.ExileGhost.HasValue &&
            Runner.BodyMoves == 2 && Runner.CharacterController.transform.position == RatHome &&
            Runner.CanControlCharacter() && Almost(Runner.HungerAmountVar.Value, 1 - .20f * errors),
            $"the direction challenge returns the host rat and charges exactly {errors} mistakes (memory={memory})");
    }

    private static void CheckExileLanding()
    {
        StartDuelRound(3);
        Runner.HungerAmountVar.Value = .45f;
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
        Require(UiProbe.ExileRoom, "contact with the lower floor keeps the landing visible");
        Tick(Time.time + .5f);
        Draw();
        Require(Last(Chef).Exile.Empty && !UiProbe.ExileRoom && Runner.HungerAmountVar.Value == 0 &&
            Runner.BodyMoves == 2 && Runner.CharacterController.transform.position == RatHome,
            "the host rat reports its own third hit and returns with fullness clamped to zero");
    }
}
