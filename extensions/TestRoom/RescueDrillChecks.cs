using System.Collections.Generic;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class TestRoomChecks
{
    private static IEnumerable<object> CheckCapture(bool retry)
    {
        var game = GameManager.instance;
        var chef = Exercises.Chef;
        var mouse = Exercises.Mice[0];
        var helper = Exercises.Mice[1];
        var cage = game.RatCage;
        var door = Exercises.Door;
        yield return new WaitForSeconds(.7f);
        var grip = mouse.GetComponentInChildren<RatPickupInteractable>();
        Require(Room.Current == Course.Capture && chef.IsControlled && chef.CanControlCharacter() &&
            game.GetControlledPlayerController() == chef && !helper.IsControlled && !chef.IsHoldingItem &&
            !door.IsOpenVar.Value && !door.IsTimingVar.Value && door.FillAmountVar.Value == 0 &&
            Exercises.Trapped == 0 && !RescueDrill.CanSwitch && RatStatus.CanLocate(mouse) &&
            grip && grip.CanBeInteractedBy(chef) && chef.PossibleInteractables.Contains(grip),
            retry ? "R restores the chef, a free rat and an empty closed cage" : "the chef can grab the live rat on the floor");
        if (retry)
            yield break;

        grip.StartInteract(chef);
        yield return new WaitForSeconds(.8f);
        Require(chef.HeldRat == mouse && mouse.IsHeldByChef && !RescueDrill.CanSwitch,
            "the chef is carrying the same rat and cannot switch to rescue yet");
        // 自检只借练习房摆到笼前，不代替送笼和开门的原版交互。
        Exercises.ToCage();
        yield return new WaitForSeconds(.6f);
        Require(chef.HeldRat == mouse && cage.CanBeInteractedBy(chef) && chef.PossibleInteractables.Contains(cage),
            "the carried rat reaches the cage and the chef can deliver it");
        cage.StartInteract(chef);
        yield return new WaitForSeconds(.5f);
        Require(!chef.HeldRat && !mouse.IsHeldByChef && mouse.IsInCage() && Exercises.Trapped == 1 &&
            !door.IsOpenVar.Value && RescueDrill.CanSwitch, "delivery leaves one captive behind a closed door");

        Room.Assist(Key.V);
        yield return new WaitForSeconds(.6f);
        Require(game.GetControlledPlayerController() == helper && helper.IsControlled && !chef.IsControlled &&
            Jobs.State(helper).Job == Job.None && !helper.IsInCage() && mouse.IsInCage() &&
            door.CanBeInteractedBy(helper) && helper.PossibleInteractables.Contains(door),
            "V gives the ordinary teammate control at the same cage door");
        door.StartInteract(helper);
        yield return new WaitForSeconds(.25f);
        Require(door.IsTimingVar.Value && door.InteractingPlayer == helper && door.FillAmountVar.Value is > 0 and < 1 &&
            !door.IsOpenVar.Value && mouse.IsInCage(), "the teammate must finish the native unlock timer");
        Room.Assist(Key.V);
        yield return null;
        Require(chef.IsControlled && !door.IsTimingVar.Value && !door.IsOpenVar.Value && mouse.IsInCage(),
            "switching back interrupts the teammate's unfinished unlock");
        Room.Assist(Key.V);
        yield return new WaitForSeconds(.6f);
        Require(helper.IsControlled && helper.PossibleInteractables.Contains(door) && door.CanBeInteractedBy(helper),
            "the same teammate can start a fresh unlock");
        door.StartInteract(helper);
        float deadline = Time.realtimeSinceStartup + door.InteractionTime + 1f;
        bool prompted = false, reported = false;
        while (!door.IsOpenVar.Value && Time.realtimeSinceStartup < deadline)
        {
            // 不按提示键，确认四成时出题、超时后房主收到结果，原版读条仍然走完。
            if (helper.GetCurrentInteractable() == door && TimingCheckHud.Visible &&
                door.FillAmountVar.Value >= TimingWindow.Trigger)
            {
                prompted |= !CageCheck.Reported;
                reported |= prompted && CageCheck.Reported;
            }
            yield return null;
        }
        Require(prompted && reported, "the cage timing prompt appears and the host accepts its result before the door opens");
        Require(door.IsOpenVar.Value && !door.IsTimingVar.Value, "finishing the timer opens the original cage door");
        deadline = Time.realtimeSinceStartup + 3f;
        while (mouse.IsInCage() && Time.realtimeSinceStartup < deadline)
            yield return null;
        Require(Exercises.Trapped == 0 && RatStatus.CanLocate(mouse) && helper.IsControlled && !chef.HeldRat,
            "the captured rat walks out while the teammate retains control");
    }
}
