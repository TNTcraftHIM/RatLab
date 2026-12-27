using System.Collections;
using RatLab.API;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static class RoomChecks
{
    private static int _failed;
    private static void Check(string what, bool ok)
    {
        if (!ok)
            _failed++;
        Room.Trace("CHECK " + (ok ? "PASS " : "FAIL ") + what);
    }

    private static WaitForSeconds Delay(float seconds = .45f) => new(seconds);

    public static IEnumerator Run()
    {
        yield return Delay(.8f);
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var door = Exercises.Door;
        Check("local solo, 4 rats + 1 chef", Round.Active && game.RatControllers.Count == 4 && game.ChefControllers.Count == 1);
        Room.Trace($"Pilot at {rat.CharacterController.transform.position}, chef {chef.CharacterController.transform.position}");
        rat.IsSprinting = true;
        rat.TauntServerRpc();
        yield return Delay(.12f);
        Check("Trick charge", Jobs.State(rat).Charges == 1);
        Room.Select(Course.Escape);
        yield return Delay(.8f);
        Check("Fighter held", rat.IsHeldByChef);
        rat.TauntServerRpc();
        yield return Delay(.15f);
        Check("Fighter escaped", !rat.IsHeldByChef && Capture.BlockSecondsLeft(chef.OwnerClientId) > 0);
        Room.Select(Course.Rescue);
        yield return Delay(.85f);
        Room.Trace($"Cage count={Exercises.Trapped}, outside={rat.CharacterController.transform.position}, interact={string.Join(",", rat.PossibleInteractables.ConvertAll(x => x.GetType().Name))}");
        Check("two held and outsider free", Exercises.Trapped == 2 && !rat.IsInCage());
        Check("ready to open with E", rat.PossibleInteractables.Exists(x => x is CageDoorInteractable));
        rat.TauntServerRpc();
        yield return Delay(.12f);
        Check("scout snapshot", Jobs.State(rat).Guards >= 0);
        door.IsTimingVar.Value = true;
        Check("faster rescue", Mathf.Abs(door.InteractionTime - 3f) < .01f);
        door.IsTimingVar.Value = false;
        Exercises.Assist(Course.Rescue);
        yield return Delay(.25f);
        Check("rescue and blackout", door.IsOpenVar.Value && Exercises.LightOut);
        yield return Delay(2.1f);
        Room.Trace($"Evacuation count={Exercises.Trapped} positions={Exercises.Mice[1].CharacterController.transform.position} / {Exercises.Mice[2].CharacterController.transform.position}");
        Check("escapees exited", Exercises.Trapped == 0);
        Room.Select(Course.Capture);
        yield return Delay(.7f);
        Room.Trace($"Catch chef={chef.CharacterController.transform.position}, rat={rat.CharacterController.transform.position}, interact={string.Join(",", chef.PossibleInteractables.ConvertAll(x => x.GetType().Name))}");
        Room.Trace($"eye={chef.CameraPositionTransform.position} look={chef.CameraPositionTransform.forward} reach={chef.MaxGrabDistance}, target distance={Vector3.Distance(chef.CameraPositionTransform.position, rat.CharacterController.transform.position)}");
        Check("initial chef aim", chef.PossibleInteractables.Exists(x => x is RatPickupInteractable));
        Exercises.Assist(Course.Capture);
        yield return Delay(.8f);
        Check("chef grabbed", chef && chef.IsControlled && chef.HeldRat);
        Exercises.ToCage();
        yield return Delay(.6f);
        Room.Trace("Delivery target: " + string.Join(",", chef.PossibleInteractables.ConvertAll(x => x.GetType().Name)));
        Check("ready to deliver with E", chef.PossibleInteractables.Exists(x => x is TrapRatInteractable));
        Exercises.Assist(Course.Capture);
        yield return Delay();
        Check("chef delivered", !chef.HeldRat && Exercises.Trapped > 0);
        Room.Select(Course.Sudoku);
        yield return Delay(.75f);
        Check("last cell unlocked", !Exercises.Board.GetLocked(4, 4) && !Exercises.Board.IsSolved() && rat.IsInCage());
        var cell = System.Array.Find(Exercises.Board.GetComponentsInChildren<SudokuNumberInteractable>(), x => x.GridX == 4 && x.GridY == 4);
        Room.Trace($"Sudoku target: eye={rat.FirstPersonCameraPosition.position}, cell={cell.transform.position}, distance={Vector3.Distance(cell.transform.position, rat.FirstPersonCameraPosition.position)}, hit={string.Join(",", rat.PossibleInteractables.ConvertAll(x => x.GetType().Name))}");
        Check("center cell targeted", rat.PossibleInteractables.Contains(cell));
        cell.CompleteInstantInteraction(rat);
        yield return Delay();
        Check("sudoku opens cage", Exercises.Board.IsSolved() && door.IsOpenVar.Value);
        Room.Select(Course.Computer);
        yield return Delay(.6f);
        chef.MovementStateVar.Value = ChefMovementState.Crouching;
        chef.FlashlightOnVar.Value = false;
        Room.Trace($"Computer distance {Vector3.Distance(chef.CharacterController.transform.position, Exercises.Computer.transform.position)}");
        yield return Delay(2.9f);
        Check("computer rewind", ComputerCounter.Progress < 0 && Exercises.Computer.CurrentPuzzleIndexVar.Value == 0);
        Room.Select(Course.ClosingTime);
        yield return Delay(.8f);
        Room.Trace("Challenge locations: " + string.Join(" / ", game.RatControllers.ConvertAll(x => x.CharacterController.transform.position.ToString())) + " cook " + chef.CharacterController.transform.position);
        Check("challenge on kitchen floor", game.RatControllers.TrueForAll(x => Mathf.Abs(x.CharacterController.transform.position.y) < .28f));
        Check("challenge first mouse in reach", chef.PossibleInteractables.Exists(x => x is RatPickupInteractable));
        var clock = new ClosingTime();
        clock.Tick(59f, 2);
        clock.Tick(.5f, 3);
        clock.Tick(1, 1);
        Check("challenge score locks on success", clock.Won && clock.Elapsed == 59.5f && clock.Secured == 3);
        clock = new ClosingTime();
        clock.Tick(60f, 2);
        clock.Tick(.1f, 3);
        Check("timeout blocks late score", clock.Finished && !clock.Won && clock.Secured == 2);
        Check("challenge starts", chef.IsControlled && Exercises.Trapped == 0 && Exercises.ChallengeText.Length > 0);
        Room.Select(Course.Sprint);
        yield return Delay(.7f);
        Check("reset", Jobs.State(rat).Charges == 2 && !rat.IsHeldByChef && !rat.IsInCage() && rat.IsControlled);
        Room.Trace($"CHECKS FINISHED failures={_failed}");
        Application.Quit();
    }
}
