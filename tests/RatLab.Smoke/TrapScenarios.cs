using System;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

internal static partial class Scenarios
{
    private static void CheckEnhancedTraps()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 0);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var trap = new Mousetrap { NetworkObjectId = 4700 };
        static Collider Touch(PickUpInteractable item) => new() { Parent = item, attachedRigidbody = item };
        var cheese = new PickUpInteractable { Food = new RatEatable { FoodAmount = 1 } };
        var crumb = new PickUpInteractable { Food = new RatEatable { FoodAmount = .5f, InstantlyEat = true } };
        var cigarette = new PickUpInteractable { Food = new RatEatable { FoodAmount = -.1f } };
        var tool = new PickUpInteractable();
        int before = Bus.Sent.Count;
        trap.Press(Touch(cheese), Touch(crumb));
        Require(!trap.HasTriggeredVar.Value && Effects(before, EffectKind.Trap).Length == 0,
            "loose food leaves the trap armed and silent");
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
        float hitAt = Time.time;
        trap.Press(Touch(cheese), Touch(tool), new Collider { Parent = Fighter });
        Require(Fighter.HeldObject == cheese && cheese.HeldBy == Fighter,
            "a carried item cannot mask a real rat or change hands");
        cheese.Drop(Fighter);
        var notice = KitchenCast(before, EffectKind.Trap, Fighter);
        var help = Fighter.Revive;
        Require(Decode<Cast>(notice).Yaw == 12 && Fighter.IsStunnedOrDead() && trap.HasTriggeredVar.Value &&
            help.GetText(Runner) == "扶起队友并处理夹伤" && help.CanBeInteractedBy(Runner) && !help.CanBeInteractedBy(Fighter),
            "one native hit stuns the rat and offers revive plus release only to a teammate");
        Tick(hitAt + .5f);
        Require(Last(Fighter).TrapMeters == 12 && Last(Runner).TrapMeters == 0 && Last(Chef).TrapMeters == 0,
            "only the trapped body receives its walking distance");
        var snapshot = Snapshot(Runner);
        CheckResetTrap(trap, crumb);

        before = Bus.Sent.Count;
        Fighter.CharacterController.transform.position = new Vector3(3);
        Tick(hitAt + 1);
        var repeated = KitchenCast(before, EffectKind.Trap, Fighter);
        Require(notice.SequenceEqual(repeated), "the repeat keeps the original alert timestamp for a missed first packet");
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Fighter.CharacterController.transform.position = new Vector3(5);
        Tick(hitAt + 1.125f);
        Require(Decode<Frame>(Snapshot(Fighter)).TrapMeters == 12, "movement while stunned never counts toward release");
        before = Bus.Sent.Count;
        for (int step = 0; step < 23; step++)
        {
            Fighter.CharacterController.transform.position.x += .5f;
            Tick(Time.time + .125f);
        }
        Require(Decode<Frame>(Snapshot(Fighter)).TrapMeters is > 0 and < 3 &&
            !Effects(before, EffectKind.Trap).Any(m => m.Cast.Yaw == 0), "walking eleven and a half units cannot release a trap");
        Fighter.CharacterController.transform.position.x += .5f;
        Tick(Time.time + .125f);
        var released = Effects(before, EffectKind.Trap).Single(m => m.Id == Runner.OwnerClientId && m.Cast.Yaw == 0);
        Require(Last(Fighter).TrapMeters == 0 && released.Cast.Actor == Fighter.NetworkObjectId &&
            !help.CanBeInteractedBy(Runner), "twelve units release the drag and retire the help prompt");

        Runner.CharacterController.transform.position = Fighter.CharacterController.transform.position;
        AsGuest(Runner, messages =>
        {
            Require(!help.CanBeInteractedBy(Runner), "a teammate cannot infer another rat's trap from a private frame");
            messages.Inject(Fighter.OwnerClientId, repeated);
            Require(!help.CanBeInteractedBy(Runner), "a peer cannot invent a trap to enable a help interaction");
            messages.Inject(0, repeated);
            Require(help.CanBeInteractedBy(Runner) && help.GetText(Runner) == "处理夹伤",
                "a guest who missed the first alert can help after the repeated notice");
            messages.Inject(0, released.Bytes);
            Require(!help.CanBeInteractedBy(Runner) && help.GetText(Runner) == "Revive",
                "a host release restores the original awake interaction");
        }, snapshot);
        CheckTrapHelp();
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

    private static void CheckTrapHelp()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var help = Fighter.Revive;
        var ordinary = Scout.Revive;
        Require(!ordinary.CanBeInteractedBy(Runner), "a healthy teammate has no rescue action");
        Scout.RatStateVar.Value = RatController.RatState.Dead;
        Require(!ordinary.CanBeInteractedBy(Runner), "a corpse has no teammate rescue action");
        Scout.RatStateVar.Value = RatController.RatState.Stunned;
        Require(ordinary.CanBeInteractedBy(Runner) && !ordinary.CanBeInteractedBy(Scout) && ordinary.InteractionTime == 1,
            "ordinary stun rescue remains a one-second action for another rat");
        ordinary.StartInteract(Runner);
        ordinary.Advance(.5f);
        Require(ordinary.IsTimingVar.Value && ordinary.Revives == 0, "an ordinary rescue waits for the complete bar");
        ordinary.Advance(.5f);
        Require(ordinary.Revives == 1 && !Scout.IsStunnedOrDead() && !ordinary.IsTimingVar.Value,
            "an ordinary rescue revives the original target once");
        new Mousetrap().Hit(Fighter);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        SokLoc.instance.CurrentLanguage = "English";
        Require(help.GetText(Runner) == "Treat injury" && help.GetStatusBarText() == "Treating injury",
            "the native help action translates without reopening the round");
        SokLoc.instance.CurrentLanguage = "Chinese (Simplified)";
        help.StartInteract(Runner);
        help.Advance(.5f);
        Require(!help.CanBeInteractedBy(Scout) && help.IsTimingVar.Value, "a second helper cannot take an active timer");
        Physics.Wall = true;
        help.Advance(.5f);
        Physics.Wall = false;
        Require(!help.IsTimingVar.Value && help.CanBeInteractedBy(Runner) && help.Revives == 0,
            "a blocked finish costs no trap and never revives an awake teammate");
        help.StartInteract(Runner);
        help.Advance(1);
        Tick(Time.time + .5f);
        Require(help.Revives == 0 && !help.IsTimingVar.Value && Last(Fighter).TrapMeters == 0,
            "a successful awake release never invokes the native revive");
        new Mousetrap().Hit(Fighter);
        help.StartInteract(Runner);
        help.Advance(.5f);
        new Mousetrap().Hit(Fighter);
        Require(!help.IsTimingVar.Value, "a second hit cancels the first trap's unfinished rescue");
        help.StartInteract(Runner);
        help.Advance(1);
        Tick(Time.time + .5f);
        Require(help.Revives == 1 && !Fighter.IsStunnedOrDead() && Last(Fighter).TrapMeters == 0,
            "helping a stunned teammate removes the trap and revives exactly once");
        new Mousetrap().Hit(Fighter);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        help.StartInteract(Runner);
        help.Advance(.5f);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        help.Advance(1);
        Require(!help.IsTimingVar.Value && help.Revives == 1 && !help.CanBeInteractedBy(Runner) && Last(Fighter).TrapMeters == 0,
            "an immediate restart discards the old help timer and attachment");
        new Mousetrap().Hit(Fighter);
        Fighter.RatStateVar.Value = RatController.RatState.Dead;
        Tick(Time.time + .5f);
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Tick(Time.time + .5f);
        Require(!help.CanBeInteractedBy(Runner) && Last(Fighter).TrapMeters == 0, "a revival cannot restore a dead body's old trap");
    }
}
