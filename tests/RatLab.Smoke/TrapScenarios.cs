using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckTrapPlate(Mousetrap trap)
    {
        // Read the actual oriented box submitted by the patched IsHittingAnything call.
        var root = trap.transform.position;
        var box = trap.CheckCollider;
        var turn = Quaternion.Euler(0, 37, 0);
        box.transform.SetPositionAndRotation(root + turn * new Vector3(0, 0, -.0573f), turn);
        box.transform.localScale = Vector3.one * 2;
        box.center = new Vector3(.0047f, .072194f) * .5f;
        box.size = new Vector3(.0395f, .01f, .0465f);
        trap.Press();
        var plate = Physics.PressureBox;
        Require(plate.Center == root + Vector3.up * .072194f && plate.Rotation == turn &&
            plate.Half == new Vector3(.1f, .01f, .117f),
            "the pressure box follows the board center and keeps the trigger's orientation and vertical span");
        bool Covers(float x, float z, float y = .072194f)
        {
            var point = root + turn * new Vector3(x, y, z);
            var local = Quaternion.Inverse(plate.Rotation) * (point - plate.Center);
            return Math.Abs(local.x) <= plate.Half.x && Math.Abs(local.y) <= plate.Half.y && Math.Abs(local.z) <= plate.Half.z;
        }
        Require(Covers(0, 0) && Covers(0, 0, .082f) && !Covers(0, 0, .0824f) && !Covers(0, 0, .12f),
            "the plate catches contact at the center but a jump clearing the original top passes over it");
        foreach (int side in new[] { -1, 1 })
        {
            Require(Covers(side * .0999f, .116739f) && Covers(side * .0999f, -.116739f) &&
                Covers(side * .0999f, 0) && !Covers(side * .1001f, 0) &&
                Covers(0, side * .1169f) && !Covers(0, side * .1171f),
                $"board corners and both axes stop at the rotated edges on side {side}");
        }
        var original = box.size;
        box.size = new Vector3(.2f, .01f, .15f);
        trap.Press();
        Require(Physics.PressureBox.Half == new Vector3(.2047f, .01f, .2073f),
            "recentering preserves both far edges of a larger offset trigger");
        box.size = original;
    }

    private static void CheckEnhancedTraps()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var trap = new Mousetrap { NetworkObjectId = 4700, DelayOwnerUpdate = true };
        trap.transform.position = new Vector3(.25f, .125f, .375f);
        CheckTrapPlate(trap);
        static Collider Touch(PickUpInteractable item) => new() { Parent = item, attachedRigidbody = item };
        var cheese = new PickUpInteractable { Food = new RatEatable { FoodAmount = 1 } };
        var crumb = new PickUpInteractable { Food = new RatEatable { FoodAmount = .5f, InstantlyEat = true } };
        var cigarette = new PickUpInteractable { Food = new RatEatable { FoodAmount = -.1f } };
        var tool = new PickUpInteractable();
        int before = Bus.Sent.Count;
        trap.Press(Touch(cheese), Touch(crumb));
        Require(!trap.HasTriggeredVar.Value && Effects(before, EffectKind.Trap).Length == 0,
            "loose food leaves the trap armed and silent");
        Fighter.HeldObject = tool;
        tool.HeldByVar.Value = new(Fighter);
        trap.Press(Touch(tool));
        Require(!trap.HasTriggeredVar.Value && tool.HeldBy == Fighter && Effects(before, EffectKind.Trap).Length == 0,
            "a carried non-food item cannot set off the trap on its own");
        tool.Drop(Fighter);
        foreach (var bait in new[] { tool, cigarette })
        {
            var decoy = new Mousetrap { NetworkObjectId = 4701 };
            before = Bus.Sent.Count;
            decoy.Press(Touch(cheese), Touch(bait));
            Require(decoy.HasTriggeredVar.Value && Effects(before, EffectKind.Trap)
                .Any(m => m.Cast.Actor == decoy.NetworkObjectId && m.Cast.Yaw == -1),
                "a loose non-food item can still trigger a false alert");
        }
        Fighter.HeldObject = cheese;
        cheese.HeldByVar.Value = new(Fighter);
        before = Bus.Sent.Count;
        int marks = UiProbe.TrapMarks.Count;
        trap.Press(Touch(cheese), Touch(tool), new Collider { Parent = Fighter });
        Require(trap.StunTarget == Fighter && Fighter.HeldObject == cheese && cheese.HeldBy == Fighter,
            "a carried item cannot mask a real rat or change hands");
        cheese.Drop(Fighter);
        Tick(Time.time + .5f);
        var hit = Effects(before, EffectKind.Trap);
        var help = Fighter.Revive;
        Require(hit.Select(m => m.Id).OrderBy(id => id).SequenceEqual(Net.ConnectedClientsIds
            .Where(id => id != Net.LocalClientId).OrderBy(id => id)) && hit.All(m => m.Cast.Yaw == -1 &&
                m.Cast.Actor == trap.NetworkObjectId && new Vector3(m.Cast.X, m.Cast.Y, m.Cast.Z) == trap.transform.position) &&
            UiProbe.TrapMarks.Count == marks + 1 && UiProbe.TrapMarks.Last() == (trap.NetworkObjectId, trap.transform.position) &&
            trap.HasTriggeredVar.Value && UiProbe.Locked(trap) && !UiProbe.Held(Fighter) &&
            Last(Fighter).TrapMeters == 0 && !help.CanBeInteractedBy(Runner),
            "a trigger marks only the trap until its target's owner confirms the stun");
        before = Bus.Sent.Count;
        trap.ConfirmStun();
        Tick(Time.time + .5f);
        var notice = KitchenCast(before, EffectKind.Trap, Fighter);
        Require(Decode<Cast>(notice) is { Yaw: 12, Y: TrapSignal.Stunned, Z: 0 } &&
            help.GetText(Runner) == "解救队友（4 秒）" && help.InteractionTime == 4 && UiProbe.Held(Fighter) &&
            help.CanBeInteractedBy(Runner) && !help.CanBeInteractedBy(Fighter),
            "one confirmed hit offers four-second disarming only to a teammate");
        before = Bus.Sent.Count;
        Require(Last(Fighter).TrapMeters == 12 && Last(Runner).TrapMeters == 0 && Last(Chef).TrapMeters == 0,
            "only the injured rat receives its own injury state");
        var snapshot = Snapshot(Runner);
        trap.Pickup.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        trap.Placeable.StartTimedInteractionServerRpc(new(Chef));
        Require(UiProbe.Locked(trap) && !trap.Pickup.CanBeInteractedBy(Chef) && trap.Pickup.Pickups == 0 &&
            !trap.Pickup.HeldBy && !trap.Placeable.CanBeInteractedBy(Chef) && trap.Resets == 0,
            "the occupied trap rejects stale pickup and reset requests even without live pressure");
        Tick(Time.time + 1);
        Require(!Effects(before, EffectKind.Trap).Any(), "an unchanged injury stays quiet between refreshes");
        Tick(Time.time + 7);
        var repeated = KitchenCast(before, EffectKind.Trap, Fighter);
        Require(notice.SequenceEqual(repeated) && UiProbe.TrapMarks.Count == marks + 1,
            "the owner's stun and the repeated injury packet neither restart the injury nor mark the trap again");
        before = Bus.Sent.Count;
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        double expires = Time.time + 30d;
        Tick(Time.time + .125f);
        Require(Decode<Frame>(Snapshot(Fighter)).TrapMeters == 12 && UiProbe.Held(Fighter) && !UiProbe.CanTreatSelf(Fighter),
            "natural wake starts the escape challenge without freeing or treating the rat");
        var seen = new bool[5];
        for (int step = 0; step < 4; step++)
        {
            var prompt = Effects(before, EffectKind.SnarePrompt).Single();
            var q = prompt.Cast;
            Require(prompt.Id == Fighter.OwnerClientId && q.Actor == Fighter.NetworkObjectId && q.Start == expires &&
                q.X > 0 && q.Z == step && q.Y is >= 1 and <= 4 && !seen[(int)q.Y],
                $"only the captive receives a distinct direction for step {step}");
            seen[(int)q.Y] = true;
            var answer = new SnareRequest { Actor = q.Actor, Turn = (uint)q.X, Direction = (byte)q.Y };
            before = Bus.Sent.Count;
            Bus.Inject(Runner.OwnerClientId, ActionPacket(answer));
            var wrong = answer;
            wrong.Direction = (byte)(1 + answer.Direction % 4);
            Bus.Inject(Fighter.OwnerClientId, ActionPacket(wrong));
            Require(UiProbe.Held(Fighter) && !Effects(before, EffectKind.SnarePrompt).Any(),
                "another seat and a wrong direction cannot advance the challenge");
            Bus.Inject(Fighter.OwnerClientId, ActionPacket(answer));
            Bus.Inject(Fighter.OwnerClientId, ActionPacket(answer));
        }
        var closed = Effects(before, EffectKind.SnarePrompt).Single();
        Require(closed.Id == Fighter.OwnerClientId && closed.Cast.Start == expires &&
            closed.Cast is { X: 0, Y: 0, Z: 0 } && !UiProbe.Held(Fighter) && !UiProbe.Locked(trap) &&
            UiProbe.CanTreatSelf(Fighter) && UiProbe.TrapRemaining(Fighter) == 12,
            "four different answers clear only the hold and its private prompt");
        var freed = Effects(before, EffectKind.Trap).Single(m => m.Id == Runner.OwnerClientId && m.Cast.Yaw == 12);
        CheckResetTrap(trap, crumb);
        before = Bus.Sent.Count;
        for (int step = 0; step < 24; step++)
        {
            Fighter.CharacterController.transform.position.x += .5f;
            Tick(Time.time + .125f);
        }
        Require(Decode<Frame>(Snapshot(Fighter)).TrapMeters == 12 &&
            !Effects(before, EffectKind.Trap).Any(m => m.Cast.Yaw == 0), "walking twelve meters cannot replace treatment");
        Runner.CharacterController.transform.position = Fighter.CharacterController.transform.position;
        help.StartInteract(Runner);
        CareStep(help, 4);
        Tick(Time.time + .5f);
        var released = Effects(before, EffectKind.Trap).Single(m => m.Id == Runner.OwnerClientId && m.Cast.Yaw == 0);
        Require(Last(Fighter).TrapMeters == 0 && released.Cast.Actor == Fighter.NetworkObjectId &&
            !help.CanBeInteractedBy(Runner), "four-second treatment retires the help prompt");

        Runner.CharacterController.transform.position = Fighter.CharacterController.transform.position;
        AsGuest(Runner, messages =>
        {
            Require(!help.CanBeInteractedBy(Runner), "a teammate cannot infer another rat's trap from a private frame");
            messages.Inject(Fighter.OwnerClientId, repeated);
            Require(!help.CanBeInteractedBy(Runner), "a peer cannot invent a trap to enable a help interaction");
            messages.Inject(0, repeated);
            Require(help.CanBeInteractedBy(Runner) && help.GetText(Runner) == "解救队友（4 秒）" && UiProbe.TrapMarks.Count == 0,
                "a guest who missed the first alert can help after the repeated notice");
            messages.Inject(0, freed.Bytes);
            Require(help.GetText(Runner) == "治疗队友（4 秒）" && help.CanBeInteractedBy(Runner),
                "escape changes the guest action to treatment without removing the injury");
            messages.Inject(0, released.Bytes);
            Require(!help.CanBeInteractedBy(Runner) && help.GetText(Runner) == "Revive",
                "a host release restores the original awake interaction");
        }, snapshot);
        CheckCarryReset();
        CheckTrapHelp();
        CheckTrapTimeout();
        CheckDisarmTiming();
        CheckNativeInjuries();
        CheckPoisonedTrap();
    }

    private static (ulong Id, byte[] Bytes, Cast Cast)[] Doses(int start) =>
        Effects(start, EffectKind.Trap).Where(m => m.Cast.Yaw == TrapSignal.Poison).ToArray();

    private static void CheckPoisonedTrap()
    {
        void Open()
        {
            EnterLobby(Time.time + 1);
            SeatPlayers(3, 0);
            StartRound((float)Math.Ceiling(Time.time + 1), new Job[3], ChefStyle.Listen);
        }
        // The host notices the owner's stun on its next tick, which is when the countdown starts.
        static float Confirm(Mousetrap trap)
        {
            trap.ConfirmStun();
            Tick(Time.time + .25f);
            return Time.time;
        }
        static Mousetrap Coated(ulong id)
        {
            UiProbe.CoatNextTrap = true;
            return new Mousetrap { NetworkObjectId = id, DelayOwnerUpdate = true };
        }
        ulong[] guests = { 1, 2, 3 };

        var limit = HostTimer("PoisonSeconds");
        int seconds = limit.Value;
        Open();
        var scrap = new PickUpInteractable();
        var trap = Coated(4720);
        int before = Bus.Sent.Count;
        trap.Press(new Collider { Parent = scrap, attachedRigidbody = scrap });
        trap.HasTriggeredVar.Value = false;
        trap.Hit(Scout);
        Confirm(trap);
        Require(!UiProbe.CoatNextTrap && UiProbe.Held(Scout) && !UiProbe.Poisoned(Scout) && Doses(before).Length == 0,
            "scrap springing a coated trap wastes the coat, so the next rat is only injured");

        trap = Coated(4721);
        before = Bus.Sent.Count;
        trap.Hit(Fighter);
        Tick(Time.time + .5f);
        Require(!UiProbe.Poisoned(Fighter) && Doses(before).Length == 0, "contact alone does not poison");
        float caught = Confirm(trap);
        var news = Effects(before, EffectKind.Trap).Where(m => m.Cast.Actor == Fighter.NetworkObjectId).ToArray();
        Require(guests.All(id => news.Where(m => m.Id == id).Select(m => m.Cast.Yaw).SequenceEqual(new[] { TrapSignal.Injury, TrapSignal.Poison })) &&
            news.All(m => m.Cast.Start == caught) && Doses(before).All(m => m.Cast.X == seconds && m.Cast.Y == 0 && m.Cast.Z == seconds) &&
            UiProbe.Poisoned(Fighter) && UiProbe.PoisonLeft(Fighter) == seconds && !UiProbe.Poisoned(Scout),
            "the confirmed stun injures the rat and starts one running countdown for everyone");
        var firstInjury = news.Single(m => m.Id == Runner.OwnerClientId && m.Cast.Yaw == TrapSignal.Injury);
        var firstDose = news.Single(m => m.Id == Runner.OwnerClientId && m.Cast.Yaw == TrapSignal.Poison);
        before = Bus.Sent.Count;
        Tick(caught + 8);
        var refresh = Effects(before, EffectKind.Trap)
            .Where(m => m.Id == Runner.OwnerClientId && m.Cast.Actor == Fighter.NetworkObjectId).ToArray();
        Require(guests.All(id => Doses(before).Single(m => m.Id == id).Cast is { Y: 0 } cast && cast.Start == caught &&
            cast.X == seconds - 8 && cast.Z == seconds), "the eight-second refresh repeats the time left, not a new countdown");

        // Freeing and waking leave the poison alone. Only a teammate's treatment ends it.
        var opening = Snapshot(Runner);
        var help = Fighter.Revive;
        Runner.CharacterController.transform.position = Fighter.CharacterController.transform.position;
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        before = Bus.Sent.Count;
        help.StartInteract(Runner);
        CareStep(help, 4);
        var injured = Effects(before, EffectKind.Trap).Last(m => m.Id == Runner.OwnerClientId && m.Cast.Yaw == TrapSignal.Injury);
        var dose = Doses(before).Last(m => m.Id == Runner.OwnerClientId);
        foreach (byte action in new[] { CareRequest.StartAction, CareRequest.Hold })
            Bus.Inject(Fighter.OwnerClientId, ActionPacket(new CareRequest
            {
                Actor = Fighter.NetworkObjectId,
                Target = Fighter.NetworkObjectId,
                Start = caught,
                Action = action
            }));
        Tick(Time.time + .25f);
        Require(!UiProbe.Held(Fighter) && UiProbe.Poisoned(Fighter) && !UiProbe.CanTreatSelf(Fighter) &&
            UiProbe.CareProgress(Fighter) == 0 && help.GetText(Runner) == "解毒并治伤（4 秒）",
            "a freed rat is still poisoned, cannot bandage itself and asks a teammate for the cure");

        trap = Coated(4722);
        trap.Hit(Fighter);
        Confirm(trap);
        float left = UiProbe.PoisonLeft(Fighter);
        Require(UiProbe.Held(Fighter) && !UiProbe.CoatNextTrap && left == seconds - 12.5f, "a second coated trap does not restart the clock");
        help.StartInteract(Runner);
        CareStep(help, 4);
        Require(!UiProbe.Held(Fighter) && !Fighter.IsStunnedOrDead() && UiProbe.PoisonLeft(Fighter) == left - 4, "waking a teammate does not cure it");
        before = Bus.Sent.Count;
        help.StartInteract(Runner);
        CareStep(help, 4);
        var cured = Effects(before, EffectKind.Trap).Single(m => m.Id == Runner.OwnerClientId && m.Cast.Yaw == 0);
        Require(!UiProbe.Poisoned(Fighter), "the cure takes effect at once, before another stun could carry the old countdown over");
        before = Bus.Sent.Count;
        Tick(caught + seconds + 1);
        Require(!UiProbe.Poisoned(Fighter) && UiProbe.TrapRemaining(Fighter) == 0 && !Fighter.IsStunnedOrDead() && Doses(before).Length == 0,
            "one treatment cures both poison and injury, and the rat outlives the old deadline");

        AsGuest(Runner, messages =>
        {
            messages.Inject(0, firstDose.Bytes);
            Require(!UiProbe.Poisoned(Fighter), "a countdown without its injury is ignored");
            messages.Inject(0, firstInjury.Bytes);
            messages.Inject(Fighter.OwnerClientId, firstDose.Bytes);
            Require(!UiProbe.Poisoned(Fighter), "a peer cannot poison a teammate");
            messages.Inject(0, firstDose.Bytes);
            Tick(Time.time + 9);
            foreach (var update in refresh)
                messages.Inject(0, update.Bytes);
            Require(UiProbe.PoisonLeft(Fighter) == seconds - 9,
                "a refresh sent after eight seconds and delivered after nine cannot extend the countdown");
            messages.Inject(0, injured.Bytes);
            messages.Inject(0, dose.Bytes);
            Tick(Time.time + 2);
            Require(UiProbe.PoisonLeft(Fighter) == dose.Cast.X - 2 && Almost(Fighter.GetPoisonAmount(), 1 - (dose.Cast.X - 2) / seconds) &&
                help.GetText(Runner) == "解毒并治伤（4 秒）", "a guest counts down by itself between refreshes");
            var paused = (byte[])dose.Bytes.Clone();
            BitConverter.GetBytes(1f).CopyTo(paused, At<Cast>(nameof(Cast.Y)));
            messages.Inject(0, paused);
            Tick(Time.time + 2);
            Require(UiProbe.PoisonLeft(Fighter) == dose.Cast.X, "a stopped clock stays put on guests");
            messages.Inject(0, dose.Bytes);
            Runner.NetworkManager.ServerTime.Offset += 1;
            Require(UiProbe.PoisonLeft(Fighter) == dose.Cast.X - 1, "the countdown resumes from the host's frozen remainder");
            messages.Inject(0, cured.Bytes);
            Require(!UiProbe.Poisoned(Fighter) && Fighter.GetPoisonAmount() == 0, "the cure clears the guest's countdown and screen tint");
        }, opening);

        const int shorter = 20;
        limit.Value = shorter;
        Open();
        limit.Value = seconds;
        var cheese = CarryForMove(Fighter, 4723);
        trap = Coated(4724);
        trap.Hit(Fighter);
        caught = Confirm(trap);
        Tick(caught + shorter - .5f);
        Require(Fighter.RatStateVar.Value == RatController.RatState.Stunned && UiProbe.PoisonLeft(Fighter) == .5f && cheese.HeldBy == Fighter,
            "the host's own limit keeps the rat alive until its last half second");
        before = Bus.Sent.Count;
        Tick(caught + shorter);
        Require(Fighter.RatStateVar.Value == RatController.RatState.Dead && !cheese.HeldBy && !UiProbe.Poisoned(Fighter) &&
            guests.All(id => Effects(before, EffectKind.Trap).Single(m => m.Id == id).Cast.Yaw == 0),
            "an untreated rat drops its item and dies on the deadline, which ends the injury for everyone");
    }

    private static void CheckResetTrap(Mousetrap trap, PickUpInteractable food)
    {
        var place = trap.Placeable;
        Physics.Pressure = new[] { new Collider { Parent = Fighter } };
        Require(!place.CanBeInteractedBy(Chef), "a rat pressing the trap blocks a quick reset");
        place.StartTimedInteractionServerRpc(new(Chef));
        Physics.Pressure = Array.Empty<Collider>();
        Physics.Wall = true;
        place.StartTimedInteractionServerRpc(new(Chef));
        Physics.Wall = false;
        Chef.CameraPositionTransform.position.x = 10;
        place.StartTimedInteractionServerRpc(new(Chef));
        Chef.CameraPositionTransform.position = default;
        place.StartTimedInteractionServerRpc(new(Scout));
        Require(trap.Resets == 0 && !place.IsTimingVar.Value && trap.HasTriggeredVar.Value,
            "the host rechecks pressure, walls, distance and the caller before resetting");
        Physics.Pressure = new[] { new Collider { Parent = food, attachedRigidbody = food } };
        Require(place.CanBeInteractedBy(Chef) && place.GetText(Chef) == "原地复位鼠夹",
            "the same loose food also permits an in-place reset");
        // The reticle may hit the trap's own mesh before reaching the center of its trigger.
        Physics.FirstHit = new Collider { Parent = trap };
        place.CompleteInstantInteraction(Chef);
        Physics.FirstHit = null;
        Physics.Pressure = Array.Empty<Collider>();
        place.StartTimedInteractionServerRpc(new(Chef));
        Require(trap.Resets == 1 && !trap.HasTriggeredVar.Value && trap.PlacedBy == Chef &&
            place.Placements == 0 && !place.CanBeInteractedBy(Chef), "only one reset occurs without native movement or a duplicate timer");
        trap.Pickup.PickupServerRpc(new(Chef), Chef.OwnerClientId);
        place.CompleteInstantInteraction(Chef);
        Require(place.Placements == 1 && !Chef.HeldObject, "a carried trap still uses the native placement action");
    }

    private static void CheckCarryReset()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var trap = new Mousetrap { NetworkObjectId = 4702 };
        var place = trap.Placeable;
        var targets = Chef.PossibleInteractables;
        trap.Hit(Fighter);
        var food = Chef.HoldCheese(4703);
        Require(!place.CanBeInteractedBy(Chef), "holding an item never offers a reset");
        place.StartTimedInteractionServerRpc(new(Chef));
        Require(food.HeldBy == Chef && trap.Resets == 0, "the host rechecks held objects");
        food.Drop(Chef);
        Fighter.Grab(Chef);
        // UpdateNearestTrigger first tests the aimed object, then fills the held rat's actions.
        Require(!place.CanBeInteractedBy(Chef) && Chef.HeldRat == Fighter, "the trap leaves native target selection intact");
        targets.Add(Game.RatCage);
        Chef.Interact();
        Require(targets.Single() == Game.RatCage, "a native cage delivery takes priority over the trap");
        targets.Clear();
        place.CanBeInteractedBy(Chef);
        Tick(Time.time + .5f);
        Chef.Interact();
        Require(targets.Count == 0, "looking away loses the previous frame's reset");
        Fighter.pickup.CanDropVar.Value = false;
        place.CanBeInteractedBy(Chef);
        Chef.Interact();
        Require(targets.Count == 1 && targets[0] == place && trap.Resets == 0,
            "aiming during drop lock only offers the reset");
        targets.Clear();
        Fighter.pickup.CanDropVar.Value = true;
        place.CanBeInteractedBy(Chef);
        if (Fighter.pickup.CanBeInteractedBy(Chef))
            targets.Add(Fighter.pickup);
        Chef.Interact();
        Require(targets.Count == 2 && targets[0] == Fighter.pickup && targets[1] == place &&
            targets[0].InteractionKey == InteractionKey.Use && targets[1].InteractionKey == InteractionKey.RightMouseButton &&
            place.GetText(Chef) == "原地复位鼠夹",
            "the reset uses the native placement key alongside the unchanged drop action");
        Physics.Pressure = new[] { new Collider { Parent = Runner } };
        place.CompleteInstantInteraction(Chef);
        Require(trap.Resets == 0 && trap.HasTriggeredVar.Value, "a rescuer stepping in after aim still blocks the reset");
        Physics.Pressure = Array.Empty<Collider>();
        place.CompleteInstantInteraction(Chef);
        place.StartTimedInteractionServerRpc(new(Chef));
        Require(trap.Resets == 1 && !trap.HasTriggeredVar.Value && trap.PlacedBy == Chef && place.Placements == 0 &&
            Chef.HeldRat == Fighter && Fighter.IsHeldByChef && Fighter.pickup.drops == 0 && Last(Fighter).TrapMeters == 12,
            "one reset keeps the injured rat in the same grip without moving the trap or curing the injury");
        trap.Hit(Runner);
        Require(Runner.IsStunnedOrDead() && Chef.HeldRat == Fighter, "the same trap can catch a second rescuer");

        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        trap = new Mousetrap { NetworkObjectId = 4704 };
        place = trap.Placeable;
        trap.Hit(Runner);
        Runner.Grab(Chef);
        AsGuest(Chef, _ =>
        {
            place.CanBeInteractedBy(Chef);
            Chef.PossibleInteractables.Add(Runner.pickup);
            Chef.Interact();
            Require(Chef.PossibleInteractables.SequenceEqual(new Interactable[] { Runner.pickup, place }),
                "the remote chef's own opening frame enables the same two actions");
        });
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        MatchOption("Traps").Value = false;
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        MatchOption("Traps").Value = true;
        trap = new Mousetrap { NetworkObjectId = 4705 };
        place = trap.Placeable;
        trap.Hit(Runner);
        Runner.Grab(Chef);
        place.CanBeInteractedBy(Chef);
        Chef.Interact();
        place.StartTimedInteractionServerRpc(new(Chef));
        Require(Chef.PossibleInteractables.Count == 0 && trap.Resets == 0 && trap.HasTriggeredVar.Value,
            "disabled traps keep stock behavior for both local aim and host requests");
        int before = Bus.Sent.Count;
        Scout.RatStateVar.Value = RatController.RatState.Stunned;
        Tick(Time.time + .5f);
        Require(Scout.Revive.CanBeInteractedBy(Fighter) && Scout.Revive.GetText(Fighter) == "Revive" &&
            Last(Scout).TrapMeters == -1, "traps off preserves the stock stun prompt despite an enabled lobby preset");
        Scout.Revive.StartInteract(Fighter);
        Scout.Revive.Advance(1);
        Tick(Time.time + .5f);
        Require(Scout.Revive.Revives == 1 && !Scout.IsStunnedOrDead() && !Scout.Revive.CanBeInteractedBy(Fighter) &&
            Effects(before, EffectKind.Trap).Length == 0, "stock revival neither creates nor clears a mod injury");
    }

    private static void CheckTrapTimeout()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new[] { Job.Fighter, Job.None, Job.None }, ChefStyle.Listen);
        var stale = new Mousetrap { NetworkObjectId = 4708, DelayOwnerUpdate = true };
        stale.Hit(Fighter);
        Require(UiProbe.Locked(stale) && !UiProbe.Held(Fighter), "an unconfirmed contact reserves only its trap");
        Tick(Time.time + 2);
        stale.ConfirmStun();
        Tick(Time.time + .25f);
        Require(!UiProbe.Locked(stale) && !UiProbe.Held(Fighter) && Fighter.Revive.InteractionTime == 1 &&
            Last(Fighter).TrapMeters == 12, "a late stun after two seconds is an ordinary injury");
        var trap = new Mousetrap { NetworkObjectId = 4709 };
        trap.Hit(Runner);
        Tick(Time.time + .5f);
        Require(UiProbe.Locked(trap) && UiProbe.Held(Runner) && Runner.Revive.InteractionTime == 4,
            "the local captive cannot leave the original trap while stunned");
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        float start = Time.time;
        Tick(start + 29.5f);
        var help = Runner.Revive;
        help.StartInteract(Scout);
        CareStep(help, .25f);
        Require(UiProbe.Held(Runner) && help.IsTimingVar.Value && Almost(help.FillAmountVar.Value, .0625f),
            "a rescue can start late without spending its time on treatment");
        Tick(start + 30);
        Require(!UiProbe.Locked(trap) && !UiProbe.Held(Runner) && !help.IsTimingVar.Value &&
            UiProbe.CareProgress(Runner) == 0 && Last(Runner).TrapMeters == 12,
            "thirty seconds after waking release cancels the native rescue without healing");
        trap = new Mousetrap { NetworkObjectId = 4710 };
        trap.Hit(Runner);
        Tick(Time.time + .25f);
        Runner.RatStateVar.Value = RatController.RatState.Normal;
        Require(UiProbe.Held(Runner), "a fresh hit can hold the same injured body again");
        Runner.PressTaunt();
        Require(Last(Runner) is { Job: Job.Fighter, BoostUntil: 0, Wait: 0, Struggle: 0 },
            "a Brawler waking in a trap cannot trigger a burst or spend cooldown");
        for (int i = 0; i < 4; i++)
        {
            Draw();
            Require(UiProbe.BreakIndex == i && UiProbe.BreakDirection is >= 0 and < 4,
                "the local escape view exposes only the current step");
            UiProbe.BreakInput = UiProbe.BreakDirection;
            Draw();
        }
        Require(!UiProbe.Held(Runner) && !UiProbe.Locked(trap) && UiProbe.TrapRemaining(Runner) == 12,
            "a local four-direction escape also leaves the injury for treatment");
        Tick(Time.time + .125f);
        Runner.PressTaunt();
        Require(Last(Runner).BoostUntil > Time.time && Last(Runner).TrapMeters == 12,
            "the injured Brawler can burst again once free");
    }

    private static void CheckDisarmTiming()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var trap = new Mousetrap { NetworkObjectId = 4713 };
        var help = Fighter.Revive;
        Fighter.CharacterController.transform.position = new Vector3(.25f, 0, .125f);
        trap.Hit(Fighter);
        Tick(Time.time + .5f);
        double injury = UiProbe.InjuryStart(Fighter);
        AudioProbe.Clear();
        int calls = UiProbe.TimingCalls;
        int before = Bus.Sent.Count;
        void Submit(byte action, byte detail = 0) =>
            UiProbe.RequestCare(Runner.NetworkObjectId, Fighter.NetworkObjectId, injury, action, detail);
        bool OnlyPatient(int count) => AudioProbe.Cries.Count == count &&
            AudioProbe.Cries.All(c => c.Rat == Fighter && c.Point == Fighter.CharacterController.transform.position);
        void Release()
        {
            Runner.CurrentInteractable = null;
            Draw();
        }

        // Only replace the physical timing button. The actual CareCheck selects the action and submits its request.
        Runner.CurrentInteractable = help;
        help.StartInteract(Runner);
        CareStep(help, 1.5f);
        Draw();
        Submit(CareRequest.UntrapCue);
        Require(help.InteractionTime == 4 && Almost(help.FillAmountVar.Value, .375f) &&
            UiProbe.TimingCalls == calls && !UiProbe.UntrapDone(Fighter) && !UiProbe.CueDone(Fighter) && OnlyPatient(0),
            "neither the local cue nor a premature disarm packet can resolve before forty percent");
        CareStep(help, .5f);
        Submit(CareRequest.Cue);
        UiProbe.RequestCare(Scout.NetworkObjectId, Fighter.NetworkObjectId, injury, CareRequest.UntrapCue, 0);
        Require(OnlyPatient(0) && !UiProbe.UntrapDone(Fighter) && !UiProbe.CueDone(Fighter),
            "wrong action and wrong disarmer cannot answer");
        UiProbe.TimingResult = false;
        Draw();
        Require(UiProbe.TimingCalls == calls + 1 && UiProbe.TimingResult == null && OnlyPatient(1) &&
            UiProbe.UntrapDone(Fighter) && !UiProbe.CueDone(Fighter) && UiProbe.CareProgress(Fighter) == 0 && help.IsTimingVar.Value &&
            help.InteractingPlayer == Runner && Almost(help.FillAmountVar.Value, .5f) &&
            UiProbe.Held(Fighter) && Fighter.IsStunnedOrDead() && help.Revives == 0,
            "a missed disarm cue makes only the trapped rat cry and keeps the unfinished four-second hold");
        Submit(CareRequest.UntrapCue);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        CareStep(help, .25f);
        Draw();
        Require(help.IsTimingVar.Value && Almost(help.FillAmountVar.Value, .5625f) &&
            UiProbe.TimingCalls == calls + 1 && OnlyPatient(1), "waking and duplicate answers do not repeat a disarm cue");
        CareStep(help, 1.75f);
        Release();
        Require(!UiProbe.Held(Fighter) && !UiProbe.Locked(trap) && !help.IsTimingVar.Value && help.Revives == 0 &&
            !UiProbe.UntrapDone(Fighter) && UiProbe.TrapRemaining(Fighter) == 12 && UiProbe.CareProgress(Fighter) == 0 && OnlyPatient(1),
            "the original hold finishes on time and leaves all four treatment seconds unpaid");

        Runner.CurrentInteractable = help;
        help.StartInteract(Runner);
        CareStep(help, 2);
        Submit(CareRequest.UntrapCue);
        Require(!UiProbe.CueDone(Fighter) && OnlyPatient(1), "late disarm results cannot consume the treatment check");
        UiProbe.TimingResult = false;
        Draw();
        Submit(CareRequest.Cue);
        Require(UiProbe.TimingCalls == calls + 2 && UiProbe.CueDone(Fighter) && OnlyPatient(2) &&
            help.IsTimingVar.Value && Almost(help.FillAmountVar.Value, .5f) && Almost(UiProbe.CareProgress(Fighter), .5f),
            "a later treatment has its own cue and a second single cry on the same injury");
        CareStep(help, 2);
        Release();
        var cries = Effects(before, EffectKind.Trap).Where(m => m.Cast.Yaw == TrapSignal.Cry).ToArray();
        Require(cries.Length == 6 && cries.GroupBy(m => m.Id).Count(g => g.Count() == 2) == 3 &&
            cries.All(m => m.Cast.Actor == Fighter.NetworkObjectId && m.Cast.Start == injury) &&
            UiProbe.TrapRemaining(Fighter) == 0 && !help.IsTimingVar.Value && OnlyPatient(2),
            "each peer gets one injury sound per failed stage and the second hold still heals");

        // Keep an armed response through two unrelated native actions so a spurious prompt cannot pass unnoticed.
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = RatController.RatState.Stunned;
        Tick(Time.time + .5f);
        injury = UiProbe.InjuryStart(Fighter);
        UiProbe.TimingResult = false;
        Runner.CurrentInteractable = help;
        help.StartInteract(Runner);
        CareStep(help, .5f);
        Draw();
        Submit(CareRequest.UntrapCue);
        Submit(CareRequest.Cue);
        Require(help.InteractionTime == 1 && help.IsTimingVar.Value && UiProbe.TimingCalls == calls + 2 &&
            UiProbe.TimingResult == false && OnlyPatient(2), "a plain one-second wake offers no timing check");
        CareStep(help, .5f);
        Release();
        var meal = new RatEatable { FoodAmount = .25f };
        meal.PickupInteractable.Food = meal;
        meal.PickupInteractable.StartInteract(Runner);
        Runner.CurrentInteractable = meal;
        meal.StartInteract(Runner);
        float dt = Time.deltaTime;
        try
        {
            Time.deltaTime = .75f;
            meal.LateUpdate();
            Draw();
            Require(meal.IsTimingVar.Value && meal.InteractingPlayer == Runner && Almost(meal.FillAmountVar.Value, .5f) &&
                UiProbe.TimingCalls == calls + 2 && UiProbe.TimingResult == false && OnlyPatient(2),
                "a real held meal at half progress offers no care or disarm check");
            meal.LateUpdate();
        }
        finally
        {
            UiProbe.TimingResult = null;
            Time.deltaTime = dt;
            Release();
        }
        Require(meal.Meals == 1 && !Runner.HeldObject && !meal.IsTimingVar.Value && help.Revives == 1 &&
            UiProbe.TrapRemaining(Fighter) == 12 && OnlyPatient(2), "eating and waking finish without extra cries or healing");

        var fresh = new Mousetrap { NetworkObjectId = 4714 };
        fresh.Hit(Fighter);
        Tick(Time.time + .25f);
        Runner.CurrentInteractable = help;
        help.StartInteract(Runner);
        CareStep(help, 2);
        UiProbe.TimingResult = true;
        Draw();
        Require(UiProbe.UntrapDone(Fighter) && UiProbe.TimingCalls == calls + 3 && OnlyPatient(2) &&
            help.IsTimingVar.Value && Almost(help.FillAmountVar.Value, .5f), "a hit neither accelerates disarming nor causes a cry");
        help.StopInteract(Runner);
        Release();
        help.StartInteract(Scout);
        CareStep(help, 2);
        Bus.Inject(Scout.OwnerClientId, ActionPacket(new CareRequest
        {
            Actor = Scout.NetworkObjectId,
            Target = Fighter.NetworkObjectId,
            Action = CareRequest.UntrapCue,
            Start = injury
        }));
        Require(UiProbe.UntrapDone(Fighter) && OnlyPatient(2) && UiProbe.Locked(fresh) &&
            help.IsTimingVar.Value && Almost(help.FillAmountVar.Value, .5f), "changing helpers cannot replay the same trap's cue");
        CareStep(help, 2);
        Require(!UiProbe.Locked(fresh) && help.Revives == 2 && !Fighter.IsStunnedOrDead() && OnlyPatient(2) &&
            UiProbe.TrapRemaining(Fighter) == 12, "the next helper finishes a new four-second hold without a second check");
    }

    private static void CheckTrapHelp()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var help = Fighter.Revive;
        var trap = new Mousetrap { NetworkObjectId = 4711 };
        trap.Hit(Fighter);
        Tick(Time.time + .5f);
        SokLoc.instance.CurrentLanguage = "English";
        Require(help.GetText(Runner) == "Free teammate (4s)" && help.GetStatusBarText() == "Disarming trap..." &&
            help.InteractionTime == 4 && UiProbe.Held(Fighter), "the stunned captive offers disarming in English");
        help.StartInteract(Runner);
        CareStep(help, 1);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Require(help.GetText(Runner) == "Free teammate (4s)" && help.IsTimingVar.Value &&
            Almost(help.FillAmountVar.Value, .25f) && !help.CanBeInteractedBy(Scout),
            "the same disarming hold crosses natural wake and stays exclusive");
        CareStep(help, 3);
        Require(!UiProbe.Held(Fighter) && !UiProbe.Locked(trap) && !help.IsTimingVar.Value && help.Revives == 0 &&
            help.GetText(Runner) == "Heal teammate (4s)" && help.GetStatusBarText() == "Treating injury..." &&
            UiProbe.CareProgress(Fighter) == 0 && UiProbe.TrapRemaining(Fighter) == 12,
            "freeing an awake rat leaves a separate treatment with no rescue credit");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        help.StartInteract(Runner);
        CareStep(help, .5f);
        Require(!help.CanBeInteractedBy(Scout) && help.IsTimingVar.Value, "a second helper cannot take an active timer");
        Physics.Wall = true;
        CareStep(help, 3.5f);
        Physics.Wall = false;
        Require(!help.IsTimingVar.Value && help.CanBeInteractedBy(Runner) && help.Revives == 0,
            "a blocked finish costs no trap and never revives an awake teammate");
        help.StartInteract(Runner);
        Require(Almost(help.FillAmountVar.Value, .125f), "the blocked portion of a treatment is not credited");
        CareStep(help, 3.5f);
        Tick(Time.time + .5f);
        Require(help.Revives == 0 && !help.IsTimingVar.Value && Last(Fighter).TrapMeters == 0,
            "a successful awake release never invokes the native revive");
        trap = new Mousetrap { NetworkObjectId = 4712 };
        trap.Hit(Fighter);
        Tick(Time.time + .5f);
        help.StartInteract(Runner);
        CareStep(help, 2);
        int before = Bus.Sent.Count;
        new Mousetrap { NetworkObjectId = 4706 }.Hit(Fighter);
        Tick(Time.time + .5f);
        var second = Effects(before, EffectKind.Trap);
        Require(second.Length != 0 && second.All(m => m.Cast.Yaw == -1 && m.Cast.Actor == 4706) &&
            help.IsTimingVar.Value && help.FillAmountVar.Value == .5f,
            "triggering another trap while still stunned marks that trap but keeps the existing rescue");
        CareStep(help, 2);
        Tick(Time.time + .5f);
        Require(help.Revives == 1 && !Fighter.IsStunnedOrDead() && Last(Fighter).TrapMeters == 12 &&
            !UiProbe.Held(Fighter) && !UiProbe.Locked(trap) && UiProbe.CareProgress(Fighter) == 0,
            "finishing the disarm wakes the stunned teammate once and preserves the injury");
        new Mousetrap().Hit(Fighter);
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        help.StartInteract(Runner);
        help.Advance(.5f);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        help.Advance(1);
        Require(!help.IsTimingVar.Value && help.Revives == 1 && !help.CanBeInteractedBy(Runner) && Last(Fighter).TrapMeters == 0,
            "an immediate restart discards the old help timer and attachment");
        new Mousetrap().Hit(Fighter);
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .5f);
        Require(!help.CanBeInteractedBy(Runner) && Last(Fighter).TrapMeters == 0, "a revival cannot restore a dead body's old trap");
    }
}
