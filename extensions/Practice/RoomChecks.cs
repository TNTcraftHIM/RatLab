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
        if (!Room.HasArg("-ratlab-preview"))
            return;
        // 后台窗口的交换链可能全黑，向 HDRP 请求一帧独立画面，只包含游戏。
        var cam = GameCamera.instance.Cam;
        var ui = GameCanvas.instance.MyCanvas;
        var mode = ui.renderMode;
        var previousCamera = ui.worldCamera;
        var distance = ui.planeDistance;
        int layers = cam.cullingMask;
        var saved = RenderTexture.active;
        var target = RenderTexture.GetTemporary(1600, 900, 24);
        var tex = new Texture2D(1600, 900, TextureFormat.RGBA32, false);
        try
        {
            ui.renderMode = RenderMode.ScreenSpaceCamera;
            ui.worldCamera = cam;
            // 第三人称视野较窄。过近的离屏画布会把距离场字体画成矩形。
            ui.planeDistance = Mathf.Max(cam.fieldOfView < 65f ? .34f : .06f, cam.nearClipPlane + .04f);
            cam.cullingMask |= 1 << 5;
            GameCanvas.instance.GetScreen<GameScreen>().TodoText.gameObject.SetActive(false);
            Canvas.ForceUpdateCanvases();
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam,
                new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            File.WriteAllBytes(Path.Combine(Paths.GameRootPath, "hud-" + name + ".png"), tex.EncodeToPNG());
        }
        finally
        {
            cam.cullingMask = layers;
            ui.renderMode = mode;
            ui.worldCamera = previousCamera;
            ui.planeDistance = distance;
            RenderTexture.active = saved;
            RenderTexture.ReleaseTemporary(target);
            Object.Destroy(tex);
        }
    }

    private static int _failed;
    private static bool OutlineCovers(PlayerController actor)
    {
        var image = ScoutVision.Image;
        if (!image || !image.isActiveAndEnabled || image.canvasRenderer.cull)
            return false;
        var mask = (RenderTexture)image.texture;
        var saved = RenderTexture.active;
        RenderTexture.active = mask;
        var tex = new Texture2D(mask.width, mask.height, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
        RenderTexture.active = saved;
        var point = GameCamera.instance.Cam.WorldToViewportPoint(actor.CharacterController.transform.position);
        // 倒地的鼠比厨师小，碰撞中心可能落在脚边。检查投影位置周围而非按厨师的全身面积要求。
        int count = tex.GetPixels32().Count(c => c.a > 128);
        bool center = tex.GetPixelBilinear(point.x, point.y).a > .5f;
        if (actor is RatController)
        {
            int x = Mathf.Clamp((int)(point.x * mask.width) - 8, 0, mask.width - 16);
            int y = Mathf.Clamp((int)(point.y * mask.height) - 8, 0, mask.height - 16);
            center = tex.GetPixels(x, y, 16, 16).Count(pixel => pixel.a > .5f) >= 8;
        }
        bool visible = point.z > 0 && point.x is > 0 and < 1 && point.y is > 0 and < 1 &&
            center && count > (actor is RatController ? 20 : 500);
        Room.Trace($"Mask {actor.GetType().Name}: pixels={count} center={center} viewport={point}");
        Object.Destroy(tex);
        return visible;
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
        bool SkillDisplays(string text) => GameCanvas.instance.GetScreen<GameScreen>()
            .GetComponentsInChildren<TMPro.TextMeshProUGUI>().Any(label => label.text == text);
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
        yield return Delay(.3f);
        Snapshot("menu");
        PracticeHud.Preview = false;
        Room.Trace($"Pilot at {rat.CharacterController.transform.position}, chef {chef.CharacterController.transform.position}");
        rat.IsSprinting = true;
        rat.TauntServerRpc();
        yield return Delay(.12f);
        Check("trickster starts personal cooldown", Jobs.State(rat).Wait is > 29 and <= 30);
        var echo = Object.FindAnyObjectByType<FieldEffects>();
        Check("decoy is visual only", echo && !echo.GetComponentInChildren<PlayerController>() &&
            !echo.GetComponentInChildren<Unity.Netcode.NetworkObject>() && !echo.GetComponentInChildren<Collider>() &&
            echo.GetComponentInChildren<Animator>() && game.RatControllers.Count == 4);
        var begin = echo ? echo.transform.position : Vector3.zero;
        yield return Delay(.47f);
        Check("decoy runs away", echo && Vector3.Distance(begin, echo.transform.position) > .45f);
        Snapshot("decoy");
        yield return Delay(.5f);
        Check("boost still active after one second", Jobs.State(rat).BoostUntil > game.NetworkManager.ServerTime.Time);
        yield return Delay(1.25f);
        Check("decoy expires", !echo);
        Snapshot("cooldown");
        yield return Delay(.15f);
        Room.Select(Course.Sprint);
        Exercises.Wall();
        yield return Delay(.5f);
        rat.TauntServerRpc();
        yield return Delay(.07f);
        var againstWall = Object.FindAnyObjectByType<FieldEffects>();
        Check("decoy started facing bookcase", againstWall);
        yield return Delay(1.45f);
        Check("bookcase stops decoy before timeout", !againstWall && Jobs.State(rat).BoostUntil > game.NetworkManager.ServerTime.Time);
        Room.Select(Course.Escape);
        yield return Delay(.18f);
        Check("fighter waits for the original grip release window", SkillDisplays("稍等"));
        rat.TauntServerRpc();
        Check("early taps do not count", Jobs.State(rat).Struggle == 0 && Jobs.State(rat).Wait == 0);
        yield return Delay(.62f);
        Check("Fighter held", rat.IsHeldByChef);
        for (int tap = 1; tap <= 3; tap++)
        {
            rat.TauntServerRpc();
            yield return Delay(.2f);
            Check($"struggle progress {tap}/4", Jobs.State(rat).Struggle == tap && rat.IsHeldByChef);
        }
        yield return Delay(.13f);
        Snapshot("struggle");
        rat.TauntServerRpc();
        yield return Delay(.15f);
        Check("Fighter escaped", !rat.IsHeldByChef && Capture.BlockSecondsLeft(chef.OwnerClientId) > 0);
        Check("fighter cooldown and chef immunity", Jobs.State(rat).Wait is > 59 and <= 60 &&
            Jobs.State(chef).EscapeLock is > 9 and <= 10);
        Room.Select(Course.Escape);
        yield return Delay(.75f);
        Exercises.Assist(Course.Escape);
        yield return Delay(.35f);
        rat.TauntServerRpc();
        Check("near fighter interrupts a grab", !rat.IsHeldByChef && Jobs.State(rat).Wait > 29 &&
            Capture.BlockSecondsLeft(chef.OwnerClientId) > 0);
        var teammate = Exercises.Mice[1];
        var grab = teammate.GetComponentInChildren<RatPickupInteractable>();
        grab.PickUpRatServerRpc(new(teammate), new(chef));
        yield return Delay(.2f);
        Check("intercept protects a teammate", !chef.HeldRat && !teammate.IsHeldByChef &&
            SkillDisplays("截击命中  ·  厨师暂时不能抓鼠"));
        Snapshot("intercept");
        yield return Delay(Balance.GrabLockSeconds);
        grab.PickUpRatServerRpc(new(teammate), new(chef));
        Check("chef can grab the teammate when intercept ends", chef.HeldRat == teammate && teammate.IsHeldByChef);
        Room.Select(Course.Rescue);
        Exercises.Wall();
        yield return Delay(.7f);
        var camera = GameCamera.instance.Cam;
        Check("solid bookcase obstructs view", Physics.Linecast(camera.transform.position,
            chef.CharacterController.transform.position, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore));
        Snapshot("wall-before");
        rat.TauntServerRpc();
        yield return Delay(.38f);
        Check("rendered silhouette behind wall", OutlineCovers(chef));
        Snapshot("wall-after");
        rat.TauntServerRpc();
        yield return Delay(.18f);
        Check("outline clears on release", !ScoutVision.Image);
        Room.Select(Course.Rescue);
        yield return Delay(.85f);
        Room.Trace($"Cage count={Exercises.Trapped}, outside={rat.CharacterController.transform.position}, interact={string.Join(",", rat.PossibleInteractables.ConvertAll(x => x.GetType().Name))}");
        Check("two held and outsider free", Exercises.Trapped == 2 && !rat.IsInCage());
        Check("ready to open with E", rat.PossibleInteractables.Exists(x => x is CageDoorInteractable));
        rat.TauntServerRpc();
        yield return Delay(.12f);
        Check("scout active", Jobs.State(rat).BoostUntil > rat.NetworkManager.ServerTime.Time);
        Snapshot("scout");
        rat.SprintAmountVar.Value = 0;
        rat.IsSprinting = true;
        yield return Delay(.22f);
        Check("scout sprints with empty stamina", rat.IsSprinting && rat.SprintAmountVar.Value == 0);
        rat.IsSprinting = false;
        rat.TauntServerRpc();
        yield return Delay(.16f);
        Check("scout released", Jobs.State(rat).BoostUntil == 0 && Jobs.State(rat).Energy <= 2.51f);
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
        Exercises.Assist(Course.Sudoku);
        yield return Delay(.3f);
        Check("solved with empty cage", Exercises.Board.IsCompletedVar.Value && !door.IsOpenVar.Value);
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
        Exercises.Board.CompleteSudokuClientRpc();
        yield return Delay(.25f);
        Check("empty cage puzzle cannot bank a rescue", !door.IsOpenVar.Value && Exercises.Trapped > 0);
        Room.Select(Course.Sudoku);
        yield return Delay(.75f);
        Check("last cell unlocked", !Exercises.Board.GetLocked(4, 4) && !Exercises.Board.IsSolved() && rat.IsInCage());
        var cell = System.Array.Find(Exercises.Board.GetComponentsInChildren<SudokuNumberInteractable>(), x => x.GridX == 4 && x.GridY == 4);
        Room.Trace($"Sudoku target: eye={rat.FirstPersonCameraPosition.position}, cell={cell.transform.position}, distance={Vector3.Distance(cell.transform.position, rat.FirstPersonCameraPosition.position)}, hit={string.Join(",", rat.PossibleInteractables.ConvertAll(x => x.GetType().Name))}");
        Check("center cell targeted", rat.PossibleInteractables.Contains(cell));
        cell.CompleteInstantInteraction(rat);
        yield return Delay();
        Check("sudoku opens cage", Exercises.Board.IsSolved() && door.IsOpenVar.Value);
        door.CloseCageServerRpc();
        Exercises.Board.CompleteSudokuClientRpc();
        yield return Delay(.2f);
        Check("closed cage ignores repeat sudoku event", !door.IsOpenVar.Value);
        Room.Select(Course.Sudoku);
        yield return Delay(.4f);
        Exercises.Assist(Course.Sudoku);
        yield return Delay(.4f);
        Check("a new puzzle can open the cage next round", door.IsOpenVar.Value);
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
        Session.Style = ChefStyle.Scarecrow;
        Room.Select(Course.Listening);
        yield return Delay(.75f);
        Check("double starts without a scan", Room.TryListen() && FieldEffects.ChefDouble &&
            Jobs.State(chef).Cue == Cue.None && Mathf.Abs(Jobs.State(chef).Wait - 30) < .001f);
        var home = chef.CharacterController.transform.position;
        chef.TeleportTo(home + Vector3.right * 2f, Quaternion.LookRotation(Vector3.left));
        yield return Delay(.4f);
        Check("dummy stays behind and has no gameplay body", FieldEffects.ChefDouble &&
            Vector3.Distance(home, FieldEffects.ChefDouble.position) < .01f &&
            !FieldEffects.ChefDouble.GetComponentInChildren<PlayerController>() && game.ChefControllers.Count == 1);
        Snapshot("double");
        Exercises.ToCage();
        yield return Delay(.5f);
        Check("cage ends the illusion", !FieldEffects.ChefDouble);
        var oldCage = game.RatCage.transform.position;
        var oldLocation = game.RatCage.LocationVar.Value;
        door.IsTimingVar.Value = true;
        Check("moving cage refuses active rescue", !CageMove.TryMove(chef));
        door.IsTimingVar.Value = false;
        Check("move empty cage", CageMove.TryMove(chef));
        yield return Delay(.45f);
        Check("same cage and sudoku at new site", game.RatCage.LocationVar.Value != oldLocation &&
            Vector3.Distance(oldCage, game.RatCage.transform.position) > 2 &&
            Vector3.Distance(Exercises.Board.transform.position, game.RatCage.transform.position) < 1.2f &&
            CageMove.Remaining > 59);
        Session.Style = ChefStyle.Listen;
        Room.Select(Course.Listening);
        yield return Delay(.5f);
        Exercises.GiveCheese();
        var foodBait = chef.HeldObject;
        Check("cheese starts a single trap", Bait.TryPlace(chef) && Bait.IsMarked(foodBait, Jobs.State(chef)) && !chef.IsHoldingItem);
        foodBait.StartInteract(rat);
        Check("cheese alarm preserves the item and expires", Bait.Tick() && !Bait.Tick() && rat.HeldObject == foodBait && Jobs.State(chef).BaitWait > 44);
        // 原版 AlertMessageElement 在下一帧 Start 才登记到 GameScreen。
        yield return null;
        Check("native cheese alert reached chef", GameCanvas.instance.GetScreen<GameScreen>().GetAlertWithId("ratlab_bait"));
        foodBait.Drop(rat);
        Session.Style = ChefStyle.Hunt;
        Room.Select(Course.Listening);
        Exercises.Assist(Course.Listening);
        yield return Delay(.7f);
        Check("hunter needs a real target", Room.TryListen() && Jobs.State(chef).HuntPhase == 1);
        yield return Delay(.9f);
        Check("hunter tracks one mouse", Jobs.State(chef).HuntTarget == rat.NetworkObjectId && Jobs.State(chef).HuntPhase == 2);
        Check("only target warned", Jobs.State(rat).HuntPhase == 2 && Jobs.State(Exercises.Mice[1]).HuntPhase == 0);
        Check("hunter sees mouse silhouette", ScoutVision.Image && ScoutVision.Image.isActiveAndEnabled);
        var farSide = new Vector3(-3.65f, .115f, -2.7f);
        rat.TeleportTo(farSide, Quaternion.identity);
        chef.TeleportTo(new Vector3(-8.3f, 1.23f, -2.7f), Quaternion.LookRotation(Vector3.right));
        chef.CameraPositionTransform.LookAt(farSide);
        yield return Delay(.55f);
        Check("quarry tracked after breaking sight", Physics.Linecast(chef.CameraPositionTransform.position,
            rat.CharacterController.transform.position, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore) &&
            Jobs.State(chef).HuntPhase == 2 && ScoutVision.Image);
        Snapshot("hunter");
        Exercises.ToCage();
        yield return Delay(.4f);
        Check("returning to the cage ends hunt", Jobs.State(chef).HuntPhase == 3);
        Session.Style = ChefStyle.Listen;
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
        yield return Delay(.75f);
        var heldByCook = chef.HeldRat;
        Check("thunder exercise has a real held rat", heldByCook && heldByCook.IsHeldByChef);
        Snapshot("storm-before");
        rat.TauntServerRpc();
        yield return Delay(.2f);
        Check("thunder window and cooldown", Jobs.State(rat).StormUntil > rat.NetworkManager.ServerTime.Time && Jobs.State(rat).Wait is > 89 and <= 90);
        Check("thunder drops the rat without a stun", heldByCook && !heldByCook.IsHeldByChef && !chef.HeldRat &&
            Capture.BlockSecondsLeft(chef.OwnerClientId) == 0);
        Snapshot("thunder");
        heldByCook.GetComponentInChildren<RatPickupInteractable>().PickUpRatServerRpc(new(heldByCook), new(chef));
        yield return Delay(.25f);
        rat.TauntServerRpc();
        Check("immediate regrab survives the rest of the same storm", heldByCook.IsHeldByChef && chef.HeldRat == heldByCook);
        Exercises.HoldCheese = true;
        Room.Select(Course.Thunder);
        yield return Delay(.65f);
        var cheese = chef.HeldObject;
        Check("thunder exercise holds cheese", cheese && cheese.ItemId == "cheese" && cheese.HeldBy == chef);
        rat.TauntServerRpc();
        yield return Delay(.4f);
        Check("thunder drops the actual item", cheese && !cheese.HeldBy && !chef.HeldObject);
        Exercises.HoldCheese = false;
        Room.Select(Course.Spirit);
        yield return Delay(.65f);
        door.StartInteract(rat);
        rat.TauntServerRpc();
        Check("holding a timed interaction blocks projection", door.IsTimingVar.Value && !Projection.Active &&
            Jobs.State(rat).Energy == Balance.SpiritSeconds);
        door.StopInteract(rat);
        yield return Delay(.25f);
        Snapshot("medium");
        yield return Delay(.1f);
        rat.IsSprinting = true;
        rat.TauntServerRpc();
        yield return Delay(.5f);
        var ghost = Projection.Spirit;
        Check("the parked body stops sprinting", !rat.IsSprinting);
        Check("body plays dead but is alive", rat.RatAnimation.Animator.GetBool("IsDead") && !rat.IsStunnedOrDead());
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
            Check("chef can carry the apparently dead rat", !rat.RatAnimation.Animator.GetBool("IsDead") && rat.RatAnimation.Animator.GetBool("IsHeld"));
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
            yield return Delay(.2f);
            Check("returned body stands up", !rat.RatAnimation.Animator.GetBool("IsDead"));
        }
        Room.Select(Course.Spirit);
        Exercises.Wall();
        yield return Delay(.6f);
        var oldBody = rat.CharacterController.transform.position;
        rat.TauntServerRpc();
        yield return Delay(.45f);
        var roaming = Projection.Spirit;
        double end = Jobs.State(roaming).BoostUntil;
        Exercises.TradeBody();
        yield return Delay(.4f);
        var newBody = rat.CharacterController.transform.position;
        MoveGhost(roaming, oldBody);
        var eye = roaming.FirstPersonCameraPosition;
        eye.LookAt(newBody);
        GameCamera.instance.HardsetPosition();
        yield return Delay(.35f);
        Check("trade moves body, not spirit or its clock", Vector3.Distance(oldBody, newBody) > 3 &&
            Mathf.Abs((float)(end - Jobs.State(roaming).BoostUntil)) < .3f &&
            Vector3.Distance(oldBody, roaming.CharacterController.transform.position) < 1);
        Check("cannot return at previous position", !Jobs.Return(rat.OwnerClientId));
        Check("only the spirit sees its body behind a solid wall", Physics.Linecast(eye.position, newBody,
            LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore) && OutlineCovers(rat));
        Snapshot("body");
        MoveGhost(roaming, newBody);
        Check("can return to moved body", Jobs.Return(rat.OwnerClientId));
        yield return Delay(.3f);
        Check("body silhouette removed after return", !ScoutVision.Image);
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
        Exercises.SwapScene = 0;
        Room.Select(Course.Swap);
        yield return Delay(.7f);
        Check("magician is an independent selectable job", Jobs.State(rat).Job == Job.Magician && SkillDisplays("魔术师"));
        Check("swapper starts as the only prisoner", rat.IsInCage() && Exercises.Trapped == 1 && !door.IsOpenVar.Value);
        Snapshot("magician");
        rat.HungerAmountVar.Value = .1f;
        rat.TauntServerRpc();
        yield return Delay(.15f);
        Check("low hunger costs no cooldown", Jobs.State(rat).Wait == 0 && rat.IsInCage());
        Check("magician HUD flags insufficient hunger", SkillDisplays("饱食不足"));
        rat.HungerAmountVar.Value = 1;
        rat.TauntServerRpc();
        yield return Delay(.3f);
        Check("swapper exchanges cell without opening door", !rat.IsInCage() && Exercises.Trapped == 1 && !door.IsOpenVar.Value);
        Check("swapper pays 15 percent and cools down", Mathf.Abs(rat.HungerAmountVar.Value - .85f) < .001f && Jobs.State(rat).Wait > 19);
        var swappedIn = Exercises.Mice.Single(m => m.IsInCage());
        Check("twenty seconds is the only personal cooldown", Jobs.State(rat).Cooldown == 20);
        Check("no second charge on repeat", !Jobs.Use(rat) && swappedIn.IsInCage() &&
            Mathf.Abs(rat.HungerAmountVar.Value - .85f) < .001f);
        Snapshot("swap");
        for (int scene = 1; scene <= 2; scene++)
        {
            Exercises.SwapScene = scene;
            Room.Select(Course.Swap);
            yield return Delay(.8f);
            bool fromHand = scene == 2;
            var original = chef.HeldRat;
            Check($"swap {scene} starting seats", original && original.IsHeldByChef && (original == rat) == fromHand &&
                Exercises.Trapped == 3 && !door.IsOpenVar.Value);
            rat.TauntServerRpc();
            yield return Delay(.45f);
            Check($"swap {scene} exchanges both hand references", chef.HeldRat && chef.HeldRat != original &&
                chef.HeldRat.IsHeldByChef && original.IsInCage() && !original.IsHeldByChef && rat.IsHeldByChef != fromHand);
            Check($"swap {scene} preserves prisoners and closes no door", Exercises.Trapped == 3 &&
                !door.IsOpenVar.Value && Mathf.Abs(rat.HungerAmountVar.Value - .85f) < .001f);
            Snapshot(fromHand ? "from-hand" : "into-hand");
            var current = chef.HeldRat;
            game.RatCage.CompleteInstantInteraction(chef);
            yield return Delay(.4f);
            Check($"swap {scene} new passenger reaches cage", current && !chef.HeldRat && current.IsInCage() &&
                !current.IsHeldByChef && Exercises.Trapped == 4);
        }
        Exercises.SwapScene = 0;
        foreach (bool alternate in new[] { false, true })
        {
            Exercises.OtherApproach = alternate;
            Room.Select(Course.RescueRelay);
            var helper = Exercises.Mice[3];
            string lane = alternate ? "right" : "left";
            yield return Delay(.6f);
            Check($"relay {lane} three inside", Exercises.Trapped == 3 && rat.IsInCage() &&
                !helper.IsInCage() && !door.IsOpenVar.Value);
            var start = helper.CharacterController.transform.position;
            if (!alternate)
                Snapshot("relay-start");
            yield return Delay(1.85f);
            Check($"relay {lane} helper moves", Vector3.Distance(start, helper.CharacterController.transform.position) > .5f);
            rat.TauntServerRpc();
            yield return Delay(.3f);
            Check($"relay {lane} trade keeps cage closed", Exercises.Relay.Traded && !Exercises.Relay.Won &&
                !rat.IsInCage() && helper.IsInCage() && Exercises.Trapped == 3 && !door.IsOpenVar.Value);
            var aim = door.GetComponent<Collider>().bounds.center;
            rat.FirstPersonCameraPosition.LookAt(aim);
            GameCamera.instance.HardsetPosition();
            yield return Delay(.3f);
            bool reachable = rat.PossibleInteractables.Contains(door) && door.CanBeInteractedBy(rat);
            Check($"relay {lane} can reach lock after well-timed trade", reachable);
            Room.Trace($"Relay {lane} reached {rat.CharacterController.transform.position}, door {aim}");
            if (reachable)
                door.StartInteract(rat);
            yield return Delay(1f);
            Check($"relay {lane} trade alone does not win", !Exercises.Relay.Won && !door.IsOpenVar.Value);
            if (!alternate)
                Snapshot("relay-door");
            yield return Delay(4.5f);
            Check($"relay {lane} rescue requires helper crossing", Exercises.Relay.Won && !helper.IsInCage());
            if (!alternate)
                Snapshot("relay-won");
        }
        Exercises.OtherApproach = false;
        Room.Select(Course.RescueRelay);
        yield return Delay(RescueRelay.Seconds + .3f);
        Check("relay timeout is a loss", Exercises.Relay.Finished && !Exercises.Relay.Won);
        Room.Select(Course.Layout);
        yield return Delay(.65f);
        int firstPlan = Restaurant.Layout;
        int altar = Seating.Site(firstPlan, 0);
        var pentagram = Object.FindAnyObjectByType<Pentagram>();
        Check("ritual and all five lights moved together", altar != 1 &&
            Vector3.Distance(pentagram.transform.position, Restaurant.Place(altar)) < .1f &&
            pentagram.GetComponentsInChildren<WaxineInteractable>().Count(x =>
                Vector3.Distance(x.transform.position, pentagram.transform.position) < .8f) == 5 &&
            pentagram.UsesLeftVar.Value == 3);
        Snapshot("ritual");
        for (int i = 0; i < Restaurant.Goals.Length; i++)
        {
            Exercises.NextTable();
            yield return Delay(.38f);
            int site = Seating.Site(firstPlan, i + 1);
            var goal = Restaurant.Goals[i];
            Check("map label " + goal, goal.GetGoalLocation() == Restaurant.Room(site));
            Snapshot("station-" + i);
        }
        Room.Select(Course.Layout);
        yield return Delay(.4f);
        Check("reshuffle changes altar", Seating.Site(Restaurant.Layout, 0) != altar);
        yield return CheckStations();
        Room.Select(Course.Sprint);
        yield return Delay(.7f);
        Check("original locations restored", Restaurant.Layout == 0 && GameGoal.PrankCall.GetGoalLocation() == Location.Hearth);
        Check("reset", Jobs.State(rat).Wait == 0 && !rat.IsHeldByChef && !rat.IsInCage() && rat.IsControlled);
        Room.Trace($"CHECKS FINISHED failures={_failed}");
        Application.Quit();
    }

    private static IEnumerator CheckStations()
    {
        // 六个循环排列，让每一套机关在每一张桌上真正生成一次。
        var altar = Object.FindAnyObjectByType<Pentagram>();
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        var computer = Object.FindAnyObjectByType<Computer>();
        var ring = GameObject.Find("RingInteractable");
        var mouse = Exercises.Mice[0];
        var lighter = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .First(p => p.ItemId == "lighter" && !p.HeldBy);
        for (int n = 0; n < Seating.Sites; n++)
        {
            int plan = 0;
            for (int i = 0; i < Seating.Objects; i++)
                plan |= (1 + (n + i) % Seating.Sites) << (3 * i);
            Restaurant.Apply(plan);
            Restaurant.PlaceRing();
            yield return Delay(.32f);
            Vector3 Table(int station) => Restaurant.Place(Seating.Site(plan, station));
            Check($"layout {n} ritual and lights", Vector3.Distance(altar.transform.position, Table(0)) < .02f &&
                altar.GetComponentsInChildren<WaxineInteractable>().Count(x => Vector3.Distance(x.transform.position, Table(0)) < .75f) == 5);
            Check($"layout {n} bell and sound", Vector3.Distance(bell.transform.position, Table(1)) < .02f &&
                Vector3.Distance(bell.AlertTransform.position, Table(1)) < .5f);
            Check($"layout {n} phone and controls", phone.GetComponentsInChildren<PhoneButtonInteractable>()
                .Count(key => Vector3.Distance(key.transform.position, Table(2)) < .52f) >= 10);
            Check($"layout {n} ring stays in box", Vector3.Distance(ring.transform.position, Table(3)) < .21f);
            Check($"layout {n} computer and keys", Vector3.Distance(computer.transform.position, Table(4)) < .25f &&
                computer.GetComponentsInChildren<Interactable>().Count(x => Vector3.Distance(x.transform.position, Table(4)) < 1) >= 10);
            Check($"layout {n} devices remain visible", new Component[] { altar, phone, bell, computer }
                .All(device => device.GetComponentsInChildren<MeshRenderer>().All(r => !r.forceRenderingOff)));
            // 近距离采用游戏实际选择出的目标，不以场景中存在 Collider 代替可操作性。
            var candles = altar.GetComponentsInChildren<WaxineInteractable>();
            lighter.StartInteract(mouse);
            yield return CanReach(n, 0, candles[0], Table(0));
            lighter.Drop(mouse);
            yield return CanReach(n, 1, bell, Table(1));
            yield return CanReach(n, 2, phone.GetComponentsInChildren<PhoneButtonInteractable>()[0], Table(2));
            yield return CanReach(n, 3, ring.GetComponent<StealInteractable>(), Table(3));
            yield return CanReach(n, 4, computer.GetComponentsInChildren<NumpadInteractable>()[0], Table(4));
        }
    }

    private static IEnumerator CanReach(int row, int station, Interactable control, Vector3 top)
    {
        var mouse = Exercises.Mice[0];
        var collider = control.GetComponentInChildren<Collider>();
        Vector3 target = collider ? collider.bounds.center : control.transform.position;
        var axis = Restaurant.Rotation(Seating.Site(Restaurant.Layout, station));
        foreach (var direction in new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back })
        {
            var point = target + axis * direction * .17f;
            point.y = top.y + .14f;
            mouse.TeleportTo(point, Quaternion.identity);
            yield return Delay(.12f);
            mouse.FirstPersonCameraPosition.LookAt(target);
            yield return Delay(.09f);
            if (mouse.PossibleInteractables.Any(x => x.GetType() == control.GetType()))
            {
                Check($"layout {row} usable {control.GetType().Name}", true);
                yield break;
            }
        }
        Room.Trace($"Site {Seating.Site(Restaurant.Layout, station)} target={target} eye={mouse.FirstPersonCameraPosition.position} accepts={control.CanBeInteractedBy(mouse)} held={mouse.HeldObject?.ItemId}");
        Check($"layout {row} usable {control.GetType().Name}", false);
    }

    private static void MoveGhost(GhostController ghost, Vector3 point) =>
        ghost.TeleportTo(point, ghost.FirstPersonCameraPosition.rotation);
}
