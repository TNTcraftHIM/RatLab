using System.Collections;
using System.Linq;
using System.IO;
using BepInEx;
using RatLab.API;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static class RoomChecks
{
    private static void Snapshot(string name)
    {
        if (Room.HasArg("-ratlab-preview"))
            ScreenCapture.CaptureScreenshot(Path.Combine(Paths.GameRootPath, "hud-" + name + ".png"));
    }

    private static int _failed;
    private static bool _outlined;

    // The game clears and rebuilds its render list in Update. Inspect it after the real HUD's LateUpdate.
    internal static void ObserveOutline()
    {
        var meshes = Exercises.Chef.Visuals.GetComponentsInChildren<SkinnedMeshRenderer>();
        var targets = GameCamera.instance.SmellovisionPass.GetComponent<SmellovisionUpdater>().CustomPass.HighlightRenderers;
        _outlined = meshes.Any(x => targets.Contains(x));
    }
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
        FMODUnity.RuntimeManager.CoreSystem.getOutput(out var output);
        FMODUnity.RuntimeManager.GetBus("bus:/").getMute(out bool muted);
        var displays = new System.Collections.Generic.List<DisplayInfo>();
        Screen.GetDisplayLayout(displays);
        int display = displays.IndexOf(Screen.mainWindowDisplayInfo) + 1;
        Room.Trace($"Test display #{display}  FMOD={output} muted={muted}  Unity={AudioListener.volume} paused={AudioListener.pause}  master={GameSettings.Current.MasterVolume}");
        Check("FMOD output disabled", muted && output == FMOD.OUTPUTTYPE.NOSOUND);
        Check("game and Unity muted", GameSettings.Current.MasterVolume == 0 && (Room.HasArg("-noaudio") || AudioListener.volume == 0 || AudioListener.pause));
        Check("secondary monitor", display > 1);
        Check("local solo, 4 rats + 1 chef", Round.Active && game.RatControllers.Count == 4 && game.ChefControllers.Count == 1);
        Snapshot("sprint");
        yield return Delay(.2f);
        PracticeHud.Preview = true;
        Snapshot("menu");
        yield return Delay(.3f);
        PracticeHud.Preview = false;
        Room.Trace($"Pilot at {rat.CharacterController.transform.position}, chef {chef.CharacterController.transform.position}");
        rat.IsSprinting = true;
        rat.TauntServerRpc();
        yield return Delay(.12f);
        Check("trickster starts personal cooldown", Jobs.State(rat).Wait is > 29 and <= 30);
        yield return Delay(1f);
        Snapshot("cooldown");
        yield return Delay(.15f);
        Room.Select(Course.Escape);
        yield return Delay(.8f);
        Check("Fighter held", rat.IsHeldByChef);
        rat.TauntServerRpc();
        yield return Delay(.15f);
        Check("Fighter escaped", !rat.IsHeldByChef && Capture.BlockSecondsLeft(chef.OwnerClientId) > 0);
        Check("fighter cooldown and chef immunity", Jobs.State(rat).Wait is > 59 and <= 60 &&
            Jobs.State(chef).EscapeLock is > 9 and <= 10);
        Room.Select(Course.Rescue);
        yield return Delay(.85f);
        Room.Trace($"Cage count={Exercises.Trapped}, outside={rat.CharacterController.transform.position}, interact={string.Join(",", rat.PossibleInteractables.ConvertAll(x => x.GetType().Name))}");
        Check("two held and outsider free", Exercises.Trapped == 2 && !rat.IsInCage());
        Check("ready to open with E", rat.PossibleInteractables.Exists(x => x is CageDoorInteractable));
        rat.TauntServerRpc();
        yield return Delay(.12f);
        Check("scout active", Jobs.State(rat).BoostUntil > rat.NetworkManager.ServerTime.Time);
        Check("scout uses native renderer list", _outlined);
        Snapshot("scout");
        rat.SprintAmountVar.Value = 0;
        rat.IsSprinting = true;
        yield return Delay(.22f);
        Check("scout sprints with empty stamina", rat.IsSprinting && rat.SprintAmountVar.Value == 0);
        rat.IsSprinting = false;
        rat.TauntServerRpc();
        yield return Delay(.16f);
        Check("scout released", Jobs.State(rat).BoostUntil == 0 && Jobs.State(rat).Energy <= 2.51f);
        Check("outline clears on release", !_outlined);
        door.IsTimingVar.Value = true;
        Check("faster rescue", Mathf.Abs(door.InteractionTime - 3f) < .01f);
        door.IsTimingVar.Value = false;
        Exercises.Assist(Course.Rescue);
        yield return Delay(.25f);
        Check("manual rescue opens door", door.IsOpenVar.Value);
        Snapshot("rescue");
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
        Room.Select(Course.Listening);
        yield return Delay(.7f);
        Check("chef rings once", Room.TryListen() && !Room.TryListen());
        yield return Delay(.35f);
        Snapshot("listen");
        Check("chef warning", Jobs.State(chef).Cue == Cue.Windup);
        Check("rat warning", Jobs.State(rat).Cue == Cue.Windup);
        yield return Delay(1.05f);
        Check("moving target detected", Jobs.State(chef).Cue == Cue.Heard);
        Check("rat feedback", Jobs.State(rat).Cue == Cue.Detected);
        Snapshot("found");
        Check("shared listen cooldown", Jobs.State(chef).Wait is > 28 and <= 30);
        yield return Delay(.25f);
        Room.Select(Course.Listening);
        Exercises.Assist(Course.Listening);
        yield return Delay(.9f);
        Check("probe stationary", Room.TryListen());
        yield return Delay(1.35f);
        Check("no moving rat", Jobs.State(chef).Cue == Cue.Miss && Jobs.State(chef).Wait > 0);
        chef.MovementStateVar.Value = ChefMovementState.Prone;
        yield return Delay(.85f);
        Check("prone breath starts", Jobs.State(chef).HiddenUntil > chef.NetworkManager.ServerTime.Time);
        Snapshot("breath");
        yield return Delay(.1f);
        chef.MovementStateVar.Value = ChefMovementState.Default;
        yield return Delay(.25f);
        Check("standing breaks stealth", Jobs.State(chef).HiddenUntil == 0 && Jobs.State(chef).BreathWait > 19);
        Room.Select(Course.Dodge);
        yield return Delay(3.35f);
        Snapshot("warn");
        Check("counterplay warning", Jobs.State(rat).Cue == Cue.Windup);
        yield return Delay(1.1f);
        Check("staying still beats pulse", Jobs.State(rat).Cue == Cue.Quiet);
        Room.Select(Course.ClosingTime);
        yield return Delay(.8f);
        Snapshot("challenge");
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
        Room.Select(Course.Flight);
        yield return Delay(.45f);
        Check("flight role", Jobs.State(rat).Job == Job.Glider);
        Room.Select(Course.Thunder);
        yield return Delay(.4f);
        rat.TauntServerRpc();
        yield return Delay(.2f);
        Check("thunder window and cooldown", Jobs.State(rat).StormUntil > rat.NetworkManager.ServerTime.Time && Jobs.State(rat).Wait is > 39 and <= 40);
        Snapshot("thunder");
        yield return Delay(.1f);
        Room.Select(Course.Spirit);
        yield return Delay(.65f);
        Snapshot("medium");
        yield return Delay(.1f);
        rat.TauntServerRpc();
        yield return Delay(.5f);
        var ghost = Projection.Spirit;
        Check("native ghost took control", Projection.Active && ghost && ghost.IsControlled && !rat.IsControlled);
        if (ghost)
        {
            var food = Exercises.Snack;
            // 像玩家一样先靠近再瞄准。物品落地后可能滚离出生点。
            MoveGhost(ghost, food.transform.position + new Vector3(-.2f, .05f, 0));
            ghost.FirstPersonCameraPosition.LookAt(food.transform.position);
            yield return Delay(.3f);
            Check("cheese in native interaction list", ghost.PossibleInteractables.Contains(food));
            Check("spirit can use sudoku", cell && cell.CanBeInteractedBy(ghost));
            Snapshot("spirit");
            yield return Delay(.1f);
            food.StartInteract(ghost);
            Check("spirit can hold native food", food && food.HeldBy == ghost && ghost.HeldObject == food);
            yield return Delay(.2f);
            Snapshot("carry");
            yield return Delay(.1f);
            food.StartInteract(ghost);
            Check("spirit can put down native food", !food.HeldBy && !ghost.HeldObject);
            food.StartInteract(ghost);
            int count = game.RatControllers.Count;
            game.ReviveGhostRatServerRpc(new Unity.Netcode.NetworkBehaviourReference(ghost));
            Check("temporary ghost cannot create new rat", game.RatControllers.Count == count && ghost && ghost.IsControlled);
            if (!ghost || !ghost.IsControlled)
            {
                Room.Trace("Unexpected ghost state. Ending verification.");
                Application.Quit();
                yield break;
            }
            var pos = rat.CharacterController.transform.position;
            MoveGhost(ghost, pos + Vector3.up * 1.35f);
            Check("too far to return", !Jobs.Return(rat.OwnerClientId));
            MoveGhost(ghost, pos);
            Exercises.Assist(Course.Spirit);
            yield return Delay(.75f);
            MoveGhost(ghost, rat.CharacterController.transform.position);
            Check("cannot return while carried", rat.IsHeldByChef && !Jobs.Return(rat.OwnerClientId));
            Snapshot("held");
            yield return Delay(.1f);
            Exercises.Assist(Course.Spirit);
            yield return Delay(.7f);
            MoveGhost(ghost, rat.CharacterController.transform.position);
            Check("returned to original body", Jobs.Return(rat.OwnerClientId) && rat.IsControlled);
            Check("return releases item without transferring", food && !food.HeldBy && !rat.HeldObject);
            Check("minimum price and cooldown", Jobs.State(rat).Energy <= 7f && Jobs.State(rat).Wait >= 12f);
            rat.TauntServerRpc();
            Check("no rapid reentry", !Projection.Active);
        }
        Room.Select(Course.Spirit);
        yield return Delay(.6f);
        rat.TauntServerRpc();
        yield return Delay(.5f);
        var last = Projection.Spirit;
        yield return Delay(7.6f);
        Snapshot("danger");
        yield return Delay(5.8f);
        Check("timeout kills body", rat.RatStateVar.Value == RatController.RatState.Dead && !Projection.Active);
        Check("timeout preserves native ghost", last && last.IsControlled && game.GetControlledPlayerController() == last);
        Check("no duplicate after death", game.AllPlayerControllers.Count(x => x is GhostController && x.IsSpawned) == 1);
        Check("ordinary ghost restored", last && !Projection.BodyOf(last));
        Room.Select(Course.Sprint);
        yield return Delay(.7f);
        Check("reset", Jobs.State(rat).Wait == 0 && !rat.IsHeldByChef && !rat.IsInCage() && rat.IsControlled);
        Room.Trace($"CHECKS FINISHED failures={_failed}");
        Application.Quit();
    }

    private static void MoveGhost(GhostController ghost, Vector3 point) =>
        ghost.TeleportTo(point, ghost.FirstPersonCameraPosition.rotation);
}
