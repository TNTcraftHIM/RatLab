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
        var trap = new Mousetrap { NetworkObjectId = 4700, DelayOwnerUpdate = true };
        trap.transform.position = new Vector3(.25f, .125f, .375f);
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
            trap.HasTriggeredVar.Value && Last(Fighter).TrapMeters == 0 && !help.CanBeInteractedBy(Runner),
            "a trigger marks only the trap until its target's owner confirms the stun");
        before = Bus.Sent.Count;
        trap.ConfirmStun();
        Tick(Time.time + .5f);
        var notice = KitchenCast(before, EffectKind.Trap, Fighter);
        Require(Decode<Cast>(notice).Yaw == 12 && help.GetText(Runner) == "叫醒并治疗队友" &&
            help.CanBeInteractedBy(Runner) && !help.CanBeInteractedBy(Fighter),
            "one native hit stuns the rat and offers revive plus release only to a teammate");
        before = Bus.Sent.Count;
        Require(Last(Fighter).TrapMeters == 12 && Last(Runner).TrapMeters == 0 && Last(Chef).TrapMeters == 0,
            "only the trapped body receives its walking distance");
        var snapshot = Snapshot(Runner);
        CheckResetTrap(trap, crumb);

        Fighter.CharacterController.transform.position = new Vector3(3);
        Tick(Time.time + 1);
        var repeated = KitchenCast(before, EffectKind.Trap, Fighter);
        Require(notice.SequenceEqual(repeated) && UiProbe.TrapMarks.Count == marks + 1,
            "the owner's stun and the repeated injury packet neither restart the injury nor mark the trap again");
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
        Fighter.CharacterController.transform.position = new Vector3(5);
        Tick(Time.time + .125f);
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
            Require(help.CanBeInteractedBy(Runner) && help.GetText(Runner) == "治疗队友" && UiProbe.TrapMarks.Count == 0,
                "a guest who missed the first alert can help after the repeated notice");
            messages.Inject(0, released.Bytes);
            Require(!help.CanBeInteractedBy(Runner) && help.GetText(Runner) == "Revive",
                "a host release restores the original awake interaction");
        }, snapshot);
        CheckCarryReset();
        CheckTrapHelp();
        CheckNativeInjuries();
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

    private static void CheckTrapHelp()
    {
        EnterLobby(Time.time + 1);
        SeatPlayers(3, 3);
        StartRound(Time.time + 1, new Job[3], ChefStyle.Listen);
        var help = Fighter.Revive;
        new Mousetrap().Hit(Fighter);
        Tick(Time.time + .5f);
        SokLoc.instance.CurrentLanguage = "English";
        Require(help.GetText(Runner) == "Wake and treat teammate" && help.GetStatusBarText() == "Waking and treating teammate",
            "the stunned target offers both actions in English");
        Fighter.RatStateVar.Value = RatController.RatState.Normal;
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
        Tick(Time.time + .5f);
        help.StartInteract(Runner);
        help.Advance(.5f);
        int before = Bus.Sent.Count;
        new Mousetrap { NetworkObjectId = 4706 }.Hit(Fighter);
        Tick(Time.time + .5f);
        var second = Effects(before, EffectKind.Trap);
        Require(second.Length != 0 && second.All(m => m.Cast.Yaw == -1 && m.Cast.Actor == 4706) &&
            help.IsTimingVar.Value && help.FillAmountVar.Value == .5f,
            "triggering another trap while still stunned marks that trap but keeps the existing rescue");
        help.Advance(.5f);
        Tick(Time.time + .5f);
        Require(help.Revives == 1 && !Fighter.IsStunnedOrDead() && Last(Fighter).TrapMeters == 0,
            "one hold heals and revives the stunned teammate exactly once");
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
