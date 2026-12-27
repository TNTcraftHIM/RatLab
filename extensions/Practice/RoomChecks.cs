using System.Collections;
using System.IO;
using System.Linq;
using BepInEx;
using HarmonyLib;
using RatLab.API;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static Color32[] Snapshot(string name, bool measure = false)
    {
        if (!measure && !Room.HasArg("-ratlab-preview"))
            return null;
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
            if (name != null && Room.HasArg("-ratlab-preview"))
                File.WriteAllBytes(Path.Combine(Paths.GameRootPath, "hud-" + name + ".png"), tex.EncodeToPNG());
            return measure ? tex.GetPixels32() : null;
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

    private static void CheckScoutTarget(RatController rat, GameScreen screen)
    {
        var game = GameManager.instance;
        var targets = AccessTools.FieldRefAccess<GameManager, System.Collections.Generic.Dictionary<GameGoal, IGameGoalObject>>(
            game, "goalToObject");
        var origin = rat.CharacterController.transform.position;
        // GetCurrentGoals 只含本局已揭晓且未完成的任务。距离相同则沿用原版任务顺序。
        var candidates = game.GetCurrentGoals().ToArray()
            .Where(goal => targets.TryGetValue(goal, out var item) && item is MonoBehaviour obj && obj)
            .Select(goal => (Goal: goal, Point: ((MonoBehaviour)targets[goal]).transform.position))
            .OrderBy(item => (origin - item.Point).sqrMagnitude).ToArray();
        Check("scout has revealed objectives to compare", candidates.Length > 0);
        if (candidates.Length == 0)
            return;
        var nearest = candidates[0];
        var pin = screen.GetAlertWithId("ratlab-goal-" + nearest.Goal);
        Check($"scout marks only nearest objective {nearest.Goal}", pin && pin.isActiveAndEnabled &&
            Vector3.Distance(pin.WorldPos, nearest.Point) < .01f &&
            screen.AlertMessageElements.Count(IsObjectivePin) == 1);
    }

    private static bool IsObjectivePin(AlertMessageElement pin) =>
        pin && pin.Id != null && pin.Id.StartsWith("ratlab-goal-", System.StringComparison.Ordinal);

    // 仅完整自检提供输入。运动、瞄准、取消和计时仍由原版与正式补丁结算。
    [HarmonyPatch]
    private static class DrillInput
    {
        internal static Vector2? Move;
        internal static bool HoldJump;
        internal static bool PressDoor;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && !Room.HasArg("-ratlab-kitchen-check");

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetMove))]
        private static void Direction(ref Vector2 __result)
        {
            if (Move.HasValue)
                __result = Move.Value;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Movement), "JumpHeld")]
        private static void Jump(ref bool __result)
        {
            if (Room.Current == Course.Flight)
                __result = HoldJump;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionStartTriggered))]
        private static void Use(InteractionKey key, ref bool __result)
        {
            if (!PressDoor || Room.Current != Course.Listening || key != InteractionKey.Use ||
                !Exercises.Chef.PossibleInteractables.Contains(Exercises.Door))
                return;
            PressDoor = false;
            __result = true;
        }
    }

    private static IEnumerator CheckCageMove(ChefController chef, CageDoorInteractable door, GameScreen screen)
    {
        var cage = GameManager.instance.RatCage;
        var oldCage = cage.transform.position;
        var oldLocation = cage.LocationVar.Value;
        bool Unmoved() => cage.transform.position == oldCage && !door.IsOpenVar.Value &&
            CageMove.Remaining(chef.OwnerClientId) == 0;
        bool Aimed() => chef.PossibleInteractables.Contains(door) && door.CanBeInteractedBy(chef);
        var eye = chef.CameraPositionTransform;
        var point = door.GetComponent<Collider>().bounds.center;
        Room.Trace($"Cage eye={eye.position} forward={eye.forward} door={point} distance={Vector3.Distance(eye.position, point):F2} reach={chef.MaxGrabDistance} options={string.Join(",", chef.PossibleInteractables.ConvertAll(i => i.GetType().Name))}");
        bool moving = Exercises.Moving;
        Exercises.Assist(Course.Listening);
        Check("G only toggles the runner at the cage", moving != Exercises.Moving && Unmoved());
        Check("T aims at the closed empty door", LocalView.CanMoveCage(chef) && Aimed() && door.InteractionKey == InteractionKey.Use &&
            door.InteractionType == InteractionType.Status_RequireInteraction && Jobs.State(chef).MoveWait == 0);
        string hold = "Hold " + InputController.instance.GetActionDisplayString(door.InteractionKey);
        var prompt = screen.InteractElements.FirstOrDefault(e => e && e.isActiveAndEnabled && e.Enable &&
            e.ControlText.text == hold && e.InteractText.text == "搬空笼");
        Check("native Hold prompt uses the current binding", door.GetText(chef) == "搬空笼" && prompt);
        var canvas = (RectTransform)GameCanvas.instance.MyCanvas.transform;
        var hint = prompt ? prompt.InteractText.rectTransform : null;
        var corner = hint ? Rect.PointToNormalized(canvas.rect,
            canvas.InverseTransformPoint(hint.TransformPoint(hint.rect.center))) : Vector2.zero;
        Room.Trace($"Cage prompt binding={hold} corner={corner} text={door.GetText(chef)}");
        var center = screen.transform.Find("Skill feedback");
        Check("bottom-right action hint without central callout", hint && corner.x > .5f && corner.y < .5f &&
            prompt.InteractText.fontSize < canvas.rect.height * .1f && (!center || !center.gameObject.activeInHierarchy));
        if (!Aimed())
        {
            Snapshot("cage-hold");
            yield break;
        }

        door.StartInteract(chef);
        yield return Delay(.2f);
        Check("chef starts 0.8 second door interaction", door.InteractingPlayer == chef && door.IsTimingVar.Value &&
            Mathf.Abs(door.InteractionTime - .8f) < .001f && door.FillAmountVar.Value is > 0 and < 1);
        door.StopInteract(chef);
        yield return Delay(.15f);
        Check("releasing the key cancels without cooldown", !door.IsTimingVar.Value && Unmoved());

        // 经原版 PerformInteractions 登记本次按键，转头后必须由它调用 StopInteract。
        DrillInput.PressDoor = true;
        yield return Delay(.2f);
        DrillInput.PressDoor = false;
        Check("door enters the native held interaction list", chef.LastInteractedInteractables.Contains(door) &&
            chef.GetCurrentInteractable() == door);
        eye.rotation = Quaternion.LookRotation(-Vector3.ProjectOnPlane(eye.forward, Vector3.up));
        yield return Delay(.25f);
        Check("looking away cancels the move", !chef.PossibleInteractables.Contains(door) &&
            !chef.LastInteractedInteractables.Contains(door) && !door.IsTimingVar.Value && Unmoved());
        Exercises.ToCage();
        yield return Delay(.5f);
        Check("door can be targeted again", Aimed());
        DrillInput.PressDoor = true;
        yield return Delay(.34f);
        DrillInput.PressDoor = false;
        Check("native cage progress bar advances from zero", Unmoved() && chef.GetCurrentInteractable() == door &&
            door.GetStatusBarText() == "正在搬笼" && screen.StatusBarText.text == "正在搬笼" &&
            screen.StatusBar.isActiveAndEnabled && screen.StatusBar.transform.parent.localScale.x > .5f &&
            screen.StatusBar.fillAmount is > .1f and < .85f);
        Snapshot("cage-hold");
        float deadline = Time.time + 1.2f;
        while (door.IsTimingVar.Value && Time.time < deadline)
            yield return null;
        yield return Delay(.45f);
        Check("holding moves the closed cage with the sudoku", !door.IsTimingVar.Value && !door.IsOpenVar.Value &&
            cage.LocationVar.Value != oldLocation && Vector3.Distance(oldCage, cage.transform.position) > 2 &&
            Vector3.Distance(Exercises.Board.transform.position, cage.transform.position) < 1.2f &&
            CageMove.Remaining(chef.OwnerClientId) > 59);
        var cagePin = screen.GetAlertWithId("ratlab-cage");
        Check("native marker points at the moved cage", cagePin && cagePin.isActiveAndEnabled &&
            Vector3.Distance(cagePin.WorldPos, cage.transform.position) < .01f);
        Snapshot("cage-moved");
        Exercises.ToCage();
        yield return Delay(.45f);
        Check("T follows the moved cage, cooldown prevents a new hold",
            CageMove.Distance(chef) <= Balance.CageMoveReach && Jobs.State(chef).MoveWait > 0 &&
            !door.CanBeInteractedBy(chef) && !chef.PossibleInteractables.Contains(door));
    }

    private static IEnumerator CheckMirror(RatController rat)
    {
        var game = GameManager.instance;
        var body = rat.AllVisuals;
        var step = new WaitForFixedUpdate();
        // 同地、静止起步，对比施法前后第一个冲刺物理步，排除后续摩擦与限速影响。
        rat.IsSprinting = true;
        DrillInput.Move = Vector2.up;
        yield return step;
        float normal = Vector3.ProjectOnPlane(rat.Velocity, Vector3.up).magnitude;
        DrillInput.Move = Vector2.zero;
        rat.Velocity = Vector3.zero;
        yield return Delay(.16f);
        var start = body.position;
        float yaw = body.eulerAngles.y;
        var forward = Vector3.ProjectOnPlane(body.forward, Vector3.up).normalized;
        var right = Vector3.Cross(Vector3.up, forward);
        double cast = game.NetworkManager.ServerTime.Time;
        rat.TauntServerRpc();
        var state = Jobs.State(rat);
        Check("trickster starts personal cooldown", state.Wait is > 29 and <= 30 &&
            System.Math.Abs(state.BoostUntil - cast - 2) < .05);
        var echo = Object.FindAnyObjectByType<FieldEffects>();
        Check("decoy is visual only", echo && !echo.GetComponentInChildren<PlayerController>(true) &&
            !echo.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) && !echo.GetComponentInChildren<Collider>(true) &&
            !echo.GetComponentInChildren<Animator>(true) && game.RatControllers.Count == 4);
        var begin = echo ? echo.transform.position : Vector3.zero;
        float side = Vector3.Dot(begin - start, right);
        yield return Delay(.14f);
        Check("idle mirror stays beside the real rat", echo &&
            Mathf.Abs(Mathf.Abs(side) - MirrorMotion.Spacing) < .02f && Vector3.Distance(begin, echo.transform.position) < .02f);
        var cc = rat.CharacterController;
        Room.Trace($"Mirror height real={body.position.y:F4} copy={begin.y:F4} floor={cc.bounds.min.y:F4} radius={cc.radius:F4} height={cc.height:F4} scale={cc.transform.lossyScale} center={cc.center}");
        Check("mirror root keeps original height above floor", echo && Mathf.Abs(body.position.y - echo.transform.position.y) < .01f);
        float stamina = rat.SprintAmountVar.Value;
        DrillInput.Move = new Vector2(-Mathf.Sign(side), 1);
        yield return step;
        float boosted = Vector3.ProjectOnPlane(rat.Velocity, Vector3.up).magnitude;
        Check("trickster gains 35 percent sprint acceleration", normal > 0 && Mathf.Abs(boosted / normal - 1.35f) < .025f);
        Check("trickster pays native sprint cost", rat.IsSprinting &&
            Mathf.Abs(stamina - rat.SprintAmountVar.Value - Time.fixedDeltaTime / rat.Movement.SprintDuration) < .0001f);
        for (int tick = 0; tick < 9 && Vector3.Dot(rat.CharacterController.transform.position - start, forward) < .1f; tick++)
            yield return step;
        DrillInput.Move = null;
        rat.Velocity = Vector3.zero;
        rat.IsSprinting = false;
        rat.FirstPersonCameraPosition.Rotate(Vector3.up, Mathf.Sign(side) * 65f, Space.World);
        yield return Delay(.35f);
        var travel = body.position - start;
        var copy = echo ? echo.transform.position - begin : Vector3.zero;
        float turn = Mathf.DeltaAngle(yaw, body.eulerAngles.y);
        Room.Trace($"Mirror motion real={travel} copy={copy} turn={turn:F1} normal={normal:F4} boost={boosted:F4}");
        Check("mirror preserves forward speed and reverses strafe", echo &&
            Vector3.Dot(travel, forward) > .04f && Mathf.Abs(Vector3.Dot(travel, right)) > .04f &&
            Mathf.Abs(Vector3.Dot(travel - copy, forward)) < .015f && Mathf.Abs(Vector3.Dot(travel + copy, right)) < .015f);
        Check("mirror reverses the turn around the original axis", echo && Mathf.Abs(turn) > 30 &&
            Mathf.Abs(Mathf.DeltaAngle(yaw - turn, echo.transform.eulerAngles.y)) < 2f);
        var source = rat.RatAnimation.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
        Check("mirror has a separate skinned skeleton", echo && echo.transform.localScale.x * body.lossyScale.x < 0 &&
            echo.GetComponentsInChildren<SkinnedMeshRenderer>().Any(mesh => mesh.enabled && mesh.sharedMesh &&
                source.Any(original => original.sharedMesh == mesh.sharedMesh) &&
                mesh.bones.Any(bone => bone && bone.IsChildOf(echo.transform))));
        if (echo)
        {
            var original = source.First(r => r.sharedMesh && r.bones.Length > 5);
            var duplicate = echo.GetComponentsInChildren<SkinnedMeshRenderer>().First(r => r.sharedMesh == original.sharedMesh);
            var peers = duplicate.bones;
            var joints = original.bones;
            float deltaY = 0;
            for (int i = 0; i < joints.Length; i++)
                if (joints[i] && peers[i])
                    deltaY = Mathf.Max(deltaY, Mathf.Abs(joints[i].position.y - peers[i].position.y));
            Room.Trace($"Mirror height after turn real={body.position.y:F4} copy={echo.transform.position.y:F4} joints={joints.Length} maxDeltaY={deltaY:F4}");
            Check("mirror skeleton stays level while turning", deltaY < .025f);
        }
        Snapshot("decoy");
        yield return Delay(Mathf.Max(0, (float)(cast + 1.8 - game.NetworkManager.ServerTime.Time)));
        Check("decoy and sprint boost are both active", echo && Jobs.State(rat).BoostUntil > game.NetworkManager.ServerTime.Time);
        // LateUpdate 在本帧末销毁替身，协程在下一帧读到销毁结果。
        float timeout = Time.unscaledTime + 1f;
        while (echo && game.NetworkManager.ServerTime.Time - cast < 2.5 && Time.unscaledTime < timeout)
            yield return null;
        double lifetime = game.NetworkManager.ServerTime.Time - cast;
        Check($"mirror expires after 2.2 seconds (observed {lifetime:F2})", !echo &&
            lifetime is >= 2.19 and < 2.5 && Jobs.State(rat).BoostUntil <= game.NetworkManager.ServerTime.Time);
        Snapshot("cooldown");
        yield return Delay(.15f);
        Room.Select(Course.Sprint);
        Exercises.Wall();
        yield return Delay(.5f);
        rat.TauntServerRpc();
        yield return Delay(.07f);
        var againstWall = Object.FindAnyObjectByType<FieldEffects>();
        Check("decoy started facing bookcase", againstWall);
        // 真鼠移动至书柜另一侧，镜像的连续路径必须被书柜截住。
        rat.TeleportTo(new Vector3(-3.65f, .115f, -2.7f), Quaternion.LookRotation(Vector3.right));
        yield return Delay(.25f);
        Check("bookcase stops decoy before timeout", !againstWall && Jobs.State(rat).BoostUntil > game.NetworkManager.ServerTime.Time);
    }

    private static IEnumerator CheckLanding(RatController rat)
    {
        var floor = rat.CharacterController.transform.position;
        var facing = rat.FirstPersonCameraPosition.rotation;
        var step = new WaitForFixedUpdate();
        float threshold = rat.FallDamageHeight;
        try
        {
            // 室内从同一点下落，临时降低摔晕阈值，比较最后一次滑翔后的实际剩余落差。
            rat.FallDamageHeight = .75f;
            foreach (string trial in new[] { "low release", "high release", "exhaustion", "no glide" })
            {
                if (rat.IsStunnedOrDead())
                {
                    Room.Select(Course.Flight);
                    rat.TeleportTo(floor, facing);
                    yield return Delay(.3f);
                }
                bool low = trial == "low release";
                bool exhaust = trial == "exhaustion";
                DrillInput.HoldJump = trial != "no glide";
                rat.TeleportTo(floor + Vector3.up * 1.8f, facing);
                float lastGlide = -1;
                bool depleted = false;
                float end = Time.fixedTime + 5f;
                float glideTime = 0, spent = 0, descent = 0;
                do
                {
                    float energy = rat.SprintAmountVar.Value;
                    float height = rat.CharacterController.transform.position.y;
                    yield return step;
                    if (Movement.Gliding)
                    {
                        glideTime += Time.fixedDeltaTime;
                        spent += energy - rat.SprintAmountVar.Value;
                        descent += height - rat.CharacterController.transform.position.y;
                        lastGlide = rat.CharacterController.transform.position.y - floor.y;
                        if (exhaust)
                        {
                            if (rat.SprintAmountVar.Value > 0)
                                rat.SprintAmountVar.Value = .001f;
                            else
                                depleted = true;
                        }
                        else if (!low || lastGlide < .45f)
                            DrillInput.HoldJump = false;
                    }
                } while (!rat.IsGroundedOrClimbing && Time.fixedTime < end);
                DrillInput.HoldJump = false;
                Room.Trace($"Landing {trial} lastGlide={lastGlide:F2} depleted={depleted} stun={rat.StunTimer:F2}");
                bool landed = rat.IsGroundedOrClimbing && Mathf.Abs(rat.CharacterController.transform.position.y - floor.y) < .1f;
                if (low)
                {
                    Room.Trace($"Glide time={glideTime:F2} drop={descent:F3} spent={spent:F3}");
                    Check("gliding descends 0.6 and spends 18 percent per second", glideTime > .2f &&
                        Mathf.Abs(descent / glideTime - .6f) < .04f && Mathf.Abs(spent / glideTime - .18f) < .005f);
                    Check("short drop after glide is safe", lastGlide is > 0 and < .45f && landed && !rat.IsStunnedOrDead());
                }
                else
                    Check($"dangerous remaining drop stuns after {trial}", landed && (!exhaust || depleted) &&
                        (trial == "no glide" ? lastGlide < 0 : lastGlide > rat.FallDamageHeight) &&
                        rat.RatStateVar.Value == RatController.RatState.Stunned && rat.StunTimer > 0);
                yield return step;
            }
        }
        finally
        {
            DrillInput.HoldJump = false;
            rat.FallDamageHeight = threshold;
        }
    }

    private static IEnumerator CheckRecall(ChefController chef, RatController mouse, GameScreen screen, bool blocked)
    {
        Room.Select(Course.Listening);
        Exercises.Assist(Course.Listening);
        yield return Delay(.65f);
        ulong actor = chef.NetworkObjectId;
        var grip = mouse.GetComponentInChildren<RatPickupInteractable>();
        var anchor = chef.CharacterController.transform.position;
        float placed = Time.time;
        Check("six second scarecrow creates one cooldown", Room.TryChefSkill() && FieldEffects.DecoyFor(actor) &&
            Mathf.Abs(FieldEffects.ScarecrowLeft(actor, chef.NetworkManager.ServerTime.Time) - 6f) < .01f &&
            Mathf.Abs(Jobs.State(chef).Wait - 30) < .01f);
        chef.TeleportTo(anchor + Vector3.right * 2f, Quaternion.LookRotation(Vector3.left));
        yield return Delay(.4f);
        var away = chef.CharacterController.transform.position;
        Check("recall starts away from the original anchor", Vector3.Distance(away, anchor) > 1.5f &&
            FieldEffects.DecoyFor(actor) && Vector3.Distance(FieldEffects.DecoyFor(actor).position, anchor) < .01f);
        double started = chef.NetworkManager.ServerTime.Time;
        Check("second Shift starts one recall despite cooldown", Room.TryChefSkill() && !Room.TryChefSkill() &&
            Recall.Pending(actor) && Mathf.Abs(Recall.Left(actor, started) - .8f) < .01f);
        yield return Delay(.32f);
        var label = screen.GetComponentsInChildren<TMPro.TextMeshProUGUI>()
            .FirstOrDefault(t => t.name == "Time" && t.text?.StartsWith("折返 ", System.StringComparison.Ordinal) == true);
        var fill = label ? label.transform.parent.Find("Reserve")?.GetComponent<SlicedFilledImage>() : null;
        Check("recall meter advances before teleport", fill && fill.fillAmount is > .12f and < .85f &&
            Recall.Pending(actor) && Vector3.Distance(away, chef.CharacterController.transform.position) < .15f);
        grip.PickUpRatServerRpc(new(mouse), new(chef));
        Check("recall windup denies a real grab", !chef.HeldRat && !mouse.IsHeldByChef && Jobs.State(chef).GripLock > 0);
        if (!blocked)
            Snapshot("recall");
        GameObject barrier = null;
        try
        {
            if (blocked)
            {
                // 读条中途才挡住假人，复核落地那一刻的碰撞检测。
                barrier = new GameObject("Practice recall obstacle");
                barrier.transform.position = anchor;
                barrier.AddComponent<BoxCollider>().size = new Vector3(.45f, .6f, .45f);
                Physics.SyncTransforms();
            }
            float timeout = Time.time + 1.4f;
            while (Recall.Pending(actor) && Time.time < timeout)
                yield return null;
            double elapsed = chef.NetworkManager.ServerTime.Time - started;
            Check("recall finishes at 0.8 seconds and removes its anchor", elapsed is >= .79 and < 1.2 &&
                !Recall.Pending(actor) && !FieldEffects.DecoyFor(actor));
            Check("recall leaves the first cast cooldown running", !Room.TryChefSkill() &&
                Mathf.Abs(Jobs.State(chef).Wait + Time.time - placed - 30) < .05f);
            var landing = chef.CharacterController.transform.position;
            Room.Trace($"Recall blocked={blocked} anchor={anchor} away={away} landed={landing} elapsed={elapsed:F2}");
            if (blocked)
                Check("obstructed anchor cancels recall", Vector3.Distance(landing, away) < .15f);
            else
            {
                Check("recall returns to the exact cast position", Vector3.Distance(landing, anchor) < .08f);
                Check("one second of recovery starts on landing", Jobs.State(chef).GripLock is > .85f and <= 1.01f);
                yield return Delay(.55f);
                grip.PickUpRatServerRpc(new(mouse), new(chef));
                Check("cannot grab during recovery", !chef.HeldRat && !mouse.IsHeldByChef && Jobs.State(chef).GripLock > 0);
                yield return Delay(.6f);
            }
        }
        finally
        {
            if (barrier)
            {
                barrier.SetActive(false);
                Object.Destroy(barrier);
            }
        }
        yield return Delay(.1f);
        grip.PickUpRatServerRpc(new(mouse), new(chef));
        Check(blocked ? "cancelled recall adds no recovery" : "grab available after recovery",
            Jobs.State(chef).GripLock == 0 && chef.HeldRat == mouse && mouse.IsHeldByChef);
        if (chef.HeldRat == mouse)
            grip.DropRatServerRpc(new(mouse), new(chef));
    }

    public static IEnumerator Run()
    {
        yield return Delay(.8f);
        if (Room.HasArg("-ratlab-kitchen-check"))
        {
            yield return KitchenChecks();
            yield break;
        }
        var game = GameManager.instance;
        var rat = Exercises.Mice[0];
        var chef = Exercises.Chef;
        var door = Exercises.Door;
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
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
        if (Room.HasArg("-ratlab-skills-check"))
        {
            if (_failed == 0)
                yield return CheckKitchenSkills(chef, rat);
            Room.Trace($"KITCHEN SKILLS COMPLETE failures={_failed}");
            Application.Quit();
            yield break;
        }
        Snapshot("sprint");
        yield return Delay(.2f);
        PracticeHud.Preview = true;
        yield return Delay(.3f);
        Snapshot("menu");
        PracticeHud.Preview = false;
        Room.Trace($"Pilot at {rat.CharacterController.transform.position}, chef {chef.CharacterController.transform.position}");
        var openFloor = rat.CharacterController.transform.position;
        yield return CheckMirror(rat);
        Room.Select(Course.Escape);
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        Check("fighter starts struggling as soon as grabbed", rat.IsHeldByChef && !grip.CanDropVar.Value &&
            Struggle.Required == 10);
        for (int tap = 1; tap < Struggle.Required; tap++)
        {
            rat.TauntServerRpc();
            yield return Delay(.2f);
            Check($"struggle progress {tap}/{Struggle.Required}", Jobs.State(rat).Struggle == tap &&
                Jobs.State(rat).Wait == 0 && rat.IsHeldByChef);
        }
        yield return Delay(.13f);
        Snapshot("struggle");
        double escapedAt = game.NetworkManager.ServerTime.Time;
        rat.TauntServerRpc();
        rat.SprintAmountVar.Value = 0;
        rat.IsSprinting = true;
        yield return Delay(.25f);
        Check("Fighter escaped", !rat.IsHeldByChef && Capture.BlockSecondsLeft(chef.OwnerClientId) > 0);
        Check("chef immunity after escape", Jobs.State(chef).EscapeLock is > 9 and <= 10);
        var escape = Jobs.State(rat);
        Check("escape gives four seconds of free sprint and one 45 second cooldown", escape.Cooldown == 45 &&
            escape.Wait is > 44 and <= 45 && System.Math.Abs(escape.BoostUntil - escapedAt - 4) < .05 &&
            rat.IsSprinting && rat.SprintAmountVar.Value == 0);
        rat.TauntServerRpc();
        Check("escape prevents an extra cast", Jobs.State(rat).BoostUntil == escape.BoostUntil &&
            Jobs.State(rat).Wait == escape.Wait);
        rat.IsSprinting = false;
        grip.PickUpRatServerRpc(new(rat), new(chef));
        Check("escape still blocks immediate regrab", !chef.HeldRat && !rat.IsHeldByChef);
        yield return Delay(Balance.GrabLockSeconds);
        grip.PickUpRatServerRpc(new(rat), new(chef));
        yield return Delay(.75f);
        var held = Jobs.State(rat);
        Check("regrab preserves the shared 45 second cooldown", rat.IsHeldByChef && chef.HeldRat == rat &&
            held.Cooldown == 45 && System.Math.Abs(held.Wait + game.NetworkManager.ServerTime.Time - escapedAt - 45) < .1);
        // R 重练后按 G 脱手，单独验证自由状态下主动发动。
        Room.Select(Course.Escape);
        yield return Delay(.65f);
        Exercises.Assist(Course.Escape);
        yield return Delay(.35f);
        var toFighter = Vector3.ProjectOnPlane(rat.CharacterController.transform.position -
            chef.CharacterController.transform.position, Vector3.up);
        Check("G leaves the fighter free in front of the chef", !rat.IsHeldByChef && !chef.HeldRat &&
            toFighter.magnitude < 1.5f && Vector3.Dot(toFighter.normalized, chef.CharacterController.transform.forward) > .9f &&
            Jobs.State(rat).Wait == 0 && SkillDisplays("就绪"));
        double sprintAt = game.NetworkManager.ServerTime.Time;
        rat.SprintAmountVar.Value = 0;
        rat.IsSprinting = true;
        rat.TauntServerRpc();
        yield return Delay(.25f);
        var sprint = Jobs.State(rat);
        Check("free fighter activates four seconds of stamina on a 45 second cooldown", sprint.Cooldown == 45 &&
            sprint.Wait is > 44 and <= 45 && System.Math.Abs(sprint.BoostUntil - sprintAt - 4) < .05);
        Check("fighter sprints on empty without refilling", rat.IsSprinting && rat.SprintAmountVar.Value == 0);
        Snapshot("stamina");
        var teammate = Exercises.Mice[1];
        var grab = teammate.GetComponentInChildren<RatPickupInteractable>();
        grab.PickUpRatServerRpc(new(teammate), new(chef));
        yield return Delay(.2f);
        Check("fighter sprint leaves chef free to grab", Capture.BlockSecondsLeft(chef.OwnerClientId) == 0 &&
            chef.HeldRat == teammate && teammate.IsHeldByChef);
        rat.TauntServerRpc();
        yield return Delay(Mathf.Max(0, (float)(sprintAt + 3.55 - game.NetworkManager.ServerTime.Time)));
        Check("repeat F leaves the active stamina deadline unchanged", rat.IsSprinting && rat.SprintAmountVar.Value == 0 &&
            Jobs.State(rat).BoostUntil == sprint.BoostUntil);
        yield return Delay(.7f);
        Check("empty sprint stops at expiry during cooldown", !rat.IsSprinting && Jobs.State(rat).Wait is > 39 and < 42);
        grab.DropRatServerRpc(new(teammate), new(chef));
        grip.PickUpRatServerRpc(new(rat), new(chef));
        yield return Delay(.2f);
        rat.TauntServerRpc();
        Check("manual sprint also blocks struggle", rat.IsHeldByChef && Jobs.State(rat).Struggle == 0 &&
            System.Math.Abs(Jobs.State(rat).Wait + game.NetworkManager.ServerTime.Time - sprintAt - 45) < .1);
        Room.Select(Course.Rescue);
        Exercises.Wall();
        yield return Delay(.7f);
        var camera = GameCamera.instance.Cam;
        Check("solid bookcase obstructs view", Physics.Linecast(camera.transform.position,
            chef.CharacterController.transform.position, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore));
        Snapshot("wall-before");
        rat.TauntServerRpc();
        yield return Delay(.38f);
        Check("rendered cyan silhouette behind wall", OutlineCovers(chef) &&
            ScoutVision.Image.color is { r: < .5f, g: > .7f, b: > .8f });
        CheckScoutTarget(rat, screen);
        Snapshot("wall-after");
        rat.TauntServerRpc();
        yield return Delay(.18f);
        Check("outline clears on release", !ScoutVision.Image);
        Check("release clears all objective markers", !screen.AlertMessageElements.Any(IsObjectivePin));
        Room.Select(Course.Rescue);
        yield return Delay(.85f);
        Room.Trace($"Cage count={Exercises.Trapped}, outside={rat.CharacterController.transform.position}, interact={string.Join(",", rat.PossibleInteractables.ConvertAll(x => x.GetType().Name))}");
        Check("two held and outsider free", Exercises.Trapped == 2 && !rat.IsInCage());
        Check("ready to open with E", rat.PossibleInteractables.Exists(x => x is CageDoorInteractable));
        rat.TauntServerRpc();
        yield return Delay(.25f);
        Check("scout active", Jobs.State(rat).BoostUntil > rat.NetworkManager.ServerTime.Time && ScoutVision.Image);
        CheckScoutTarget(rat, screen);
        Snapshot("scout");
        rat.SprintAmountVar.Value = .6f;
        rat.IsSprinting = true;
        yield return new WaitForFixedUpdate();
        Check("scout pays native sprint cost", rat.IsSprinting &&
            Mathf.Abs(.6f - rat.SprintAmountVar.Value - Time.fixedDeltaTime / rat.Movement.SprintDuration) < .0001f);
        rat.SprintAmountVar.Value = 0;
        yield return Delay(.22f);
        Check("scouting cannot sustain an exhausted sprint", Jobs.State(rat).BoostUntil > rat.NetworkManager.ServerTime.Time &&
            !rat.IsSprinting);
        rat.IsSprinting = false;
        rat.TauntServerRpc();
        yield return Delay(.16f);
        Check("scout released", !ScoutVision.Image && !screen.AlertMessageElements.Any(IsObjectivePin) &&
            Jobs.State(rat).BoostUntil == 0 &&
            Jobs.State(rat).Energy <= 2.51f && Jobs.State(rat).Wait > 0);
        door.StartInteract(rat);
        yield return Delay(.15f);
        Check("faster rescue", door.IsTimingVar.Value && door.InteractingPlayer == rat &&
            Mathf.Abs(door.InteractionTime - 3f) < .01f && !door.CanBeInteractedBy(chef) &&
            door.GetStatusBarText() != "正在搬笼");
        door.StopInteract(rat);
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
        Check("ready to deliver with E", chef.PossibleInteractables.Exists(x => x is TrapRatInteractable) &&
            !chef.PossibleInteractables.Contains(door) && !door.CanBeInteractedBy(chef));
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
        float listenAt = Time.time;
        double warningAt = game.NetworkManager.ServerTime.Time;
        Check("chef rings once", Room.TryChefSkill() && !Room.TryChefSkill());
        Check("whole-map warning lasts 1.8 seconds", System.Math.Abs(Jobs.State(chef).CueUntil - warningAt - 1.8) < .01);
        yield return Delay(.35f);
        Snapshot("listen");
        Check("chef warning", Jobs.State(chef).Cue == Cue.Windup);
        Check("rat warning", Jobs.State(rat).Cue == Cue.Windup);
        yield return Delay(Mathf.Max(.01f, listenAt + 2f - Time.time));
        var heard = Jobs.State(chef);
        Check("moving target detected for 1.5 seconds", heard.Cue == Cue.Heard &&
            System.Math.Abs(heard.CueUntil - warningAt - 3.3) < .2);
        Check("rat feedback", Jobs.State(rat).Cue == Cue.Detected);
        Snapshot("found");
        Check("personal listen cooldown", Mathf.Abs(Jobs.State(chef).Wait + Time.time - listenAt - 30) < .05f);
        yield return Delay(Mathf.Max(.01f, listenAt + 3.6f - Time.time));
        Check("listen marks and warnings expire", Jobs.State(chef).Cue == Cue.None && Jobs.State(rat).Cue == Cue.None);
        Room.Select(Course.Listening);
        Exercises.Assist(Course.Listening);
        yield return Delay(.9f);
        Check("probe stationary", Room.TryChefSkill());
        yield return Delay(Listen.Windup + .25f);
        Check("no moving rat", Jobs.State(chef).Cue == Cue.Miss && Jobs.State(chef).Wait > 0);
        chef.MovementStateVar.Value = ChefMovementState.Prone;
        yield return Delay(.85f);
        Check("prone breath starts for this chef", Jobs.State(chef).HiddenUntil > chef.NetworkManager.ServerTime.Time &&
            Jobs.State(chef).HiddenActor == chef.NetworkObjectId &&
            Stealth.Hidden(chef.NetworkObjectId, chef.NetworkManager.ServerTime.Time) &&
            !Stealth.Hidden(rat.NetworkObjectId, chef.NetworkManager.ServerTime.Time));
        Snapshot("breath");
        yield return Delay(.1f);
        chef.MovementStateVar.Value = ChefMovementState.Default;
        yield return Delay(.25f);
        Check("standing breaks stealth", Jobs.State(chef).HiddenUntil == 0 && Jobs.State(chef).BreathWait > 19 &&
            !Stealth.Hidden(chef.NetworkObjectId, chef.NetworkManager.ServerTime.Time));
        Session.Style = ChefStyle.Scarecrow;
        Room.Select(Course.Listening);
        yield return Delay(.75f);
        Check("double starts without a scan", Room.TryChefSkill() && FieldEffects.ChefDouble &&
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
        Check("the cage does not cancel the double", FieldEffects.ChefDouble);
        yield return CheckCageMove(chef, door, screen);
        yield return CheckRecall(chef, rat, screen, false);
        yield return CheckRecall(chef, rat, screen, true);
        Session.Style = ChefStyle.Hunt;
        // 保留可调瞄准时间的回归，另开一轮恢复默认瞬时锁定。
        var defaults = Tuning.Current;
        var focused = defaults;
        focused.HuntTenths = 5;
        Tuning.Current = focused;
        Room.Select(Course.Listening);
        Exercises.Assist(Course.Listening);
        yield return Delay(.7f);
        Check("hunter aims without spending cooldown", Room.TryChefSkill() && Jobs.State(chef).HuntPhase == 1 &&
            Jobs.State(chef).Wait == 0);
        chef.CameraPositionTransform.LookAt(chef.CameraPositionTransform.position + Vector3.up + Vector3.back);
        yield return Delay(.2f);
        Check("lost aim before lock costs no cooldown", Jobs.State(chef).HuntPhase == 3 && Jobs.State(chef).Wait == 0);
        chef.CameraPositionTransform.LookAt(rat.CharacterController.transform.position);
        double aimedAt = game.NetworkManager.ServerTime.Time;
        Check("hunter can retry immediately", Room.TryChefSkill() && Jobs.State(chef).HuntPhase == 1 &&
            System.Math.Abs(Jobs.State(chef).HuntUntil - aimedAt - .5) < .05);
        yield return Delay(.7f);
        Check("configured focus charges only after lock", Jobs.State(chef).HuntPhase == 2 &&
            Jobs.State(chef).Wait is > 29 and <= 30);
        Tuning.Current = defaults;
        Room.Select(Course.Listening);
        Exercises.Assist(Course.Listening);
        yield return Delay(.7f);
        chef.CameraPositionTransform.LookAt(rat.CharacterController.transform.position);
        Check("default hunter locks immediately", HuntRules.Focus == 0 && Room.TryChefSkill() &&
            Jobs.State(chef).HuntPhase == 2 && !Room.TryChefSkill());
        var hunt = Jobs.State(chef);
        double lockedAt = game.NetworkManager.ServerTime.Time - (hunt.Cooldown - hunt.Wait);
        Check("hunter locks one mouse for seven seconds and starts cooldown on lock",
            hunt.HuntTarget == rat.NetworkObjectId && hunt.HuntPhase == 2 && hunt.Wait is > 29 and <= 30 &&
            System.Math.Abs(hunt.HuntUntil - lockedAt - 7) < .15);
        Check("only target warned", Jobs.State(rat).HuntPhase == 2 && Jobs.State(Exercises.Mice[1]).HuntPhase == 0);
        yield return Delay(.25f);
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
        Check("returning to the cage keeps hunt", Jobs.State(chef).HuntPhase == 2);
        Session.Style = ChefStyle.Listen;
        Room.Select(Course.Dodge);
        yield return Delay(3.35f);
        Snapshot("warn");
        Check("counterplay warning", Jobs.State(rat).Cue == Cue.Windup);
        yield return Delay(Listen.Windup);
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
        rat.TeleportTo(openFloor, Quaternion.LookRotation(Vector3.right));
        yield return Delay(.45f);
        Check("flight role", Jobs.State(rat).Job == Job.Glider);
        foreach (bool sprinting in new[] { false, true })
        {
            Room.Select(Course.Flight);
            rat.TeleportTo(openFloor, Quaternion.LookRotation(Vector3.right));
            yield return Delay(.4f);
            yield return CheckWallClimb(rat, sprinting);
        }
        Room.Select(Course.Flight);
        rat.TeleportTo(openFloor, Quaternion.LookRotation(Vector3.right));
        yield return Delay(.4f);
        yield return CheckLanding(rat);
        Room.Select(Course.Thunder);
        yield return Delay(.75f);
        var heldByCook = chef.HeldRat;
        Check("thunder exercise has a real held rat", heldByCook && heldByCook.IsHeldByChef);
        Snapshot("storm-before");
        rat.TauntServerRpc();
        yield return Delay(.2f);
        Check("shaman starts a personal 90 second cooldown", Jobs.State(rat).Cooldown == 90 &&
            Jobs.State(rat).Wait is > 89 and <= 90);
        Check("thunder drops the rat without a stun", heldByCook && !heldByCook.IsHeldByChef && !chef.HeldRat &&
            Capture.BlockSecondsLeft(chef.OwnerClientId) == 0);
        Snapshot("thunder");
        heldByCook.GetComponentInChildren<RatPickupInteractable>().PickUpRatServerRpc(new(heldByCook), new(chef));
        yield return Delay(.25f);
        rat.TauntServerRpc();
        Check("repeat thunder on cooldown does not undo a fresh grab", heldByCook.IsHeldByChef && chef.HeldRat == heldByCook);
        Exercises.HoldCheese = true;
        Room.Select(Course.Thunder);
        rat.TeleportTo(farSide, Quaternion.LookRotation(Vector3.left));
        yield return Delay(.65f);
        var cheese = chef.HeldObject;
        Check("thunder exercise holds cheese", cheese && cheese.ItemId == "cheese" && cheese.HeldBy == chef);
        Check("shaman and chef are separated by a solid wall", Physics.Linecast(rat.FirstPersonCameraPosition.position,
            chef.CharacterController.transform.position, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore));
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
        float projectedAt = Time.time;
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
            var paid = Jobs.State(rat);
            Room.Trace($"Spirit return energy={paid.Energy:F6} wait={paid.Wait:F6}");
            float cost = Mathf.Max(3f, Time.time - projectedAt);
            Check("spirit spends at least three seconds from sixteen and rests ten",
                Mathf.Abs(paid.Energy + cost - 16) < .05f && Mathf.Abs(paid.Wait - 10) < .01f);
            var reserve = Reservoir.Spirit();
            Check("spirit recovers one second per three after resting", reserve.Begin(0) && reserve.End(3) &&
                reserve.Left(13) == 13 && reserve.Left(16) == 14);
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
        float finalCast = Time.time;
        rat.TauntServerRpc();
        yield return Delay(.5f);
        var last = Projection.Spirit;
        yield return Delay(Mathf.Max(.01f, finalCast + 14f - Time.time));
        Check("spirit still controls the ghost after fourteen seconds", Projection.Active && last &&
            last.IsControlled && Jobs.State(last).Energy is > 1 and < 2.1f);
        Snapshot("danger");
        yield return Delay(Mathf.Max(.01f, finalCast + 16.5f - Time.time));
        Check("timeout kills body", rat.RatStateVar.Value == RatController.RatState.Dead && !Projection.Active);
        Check("timeout preserves native ghost", last && last.IsControlled && game.GetControlledPlayerController() == last);
        // 原版身体死亡满三秒才申请新幽灵。必须等过该请求再检查重复生成。
        yield return Delay(3.25f);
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
            var newGrip = chef.HeldRat.GetComponentInChildren<RatPickupInteractable>();
            Check($"swap {scene} new grip starts locked", !newGrip.CanDropVar.Value);
            yield return Delay(.24f);
            Check($"swap {scene} cannot skip original grip window", !newGrip.CanDropVar.Value);
            yield return Delay(.43f);
            Check($"swap {scene} release becomes available", newGrip.CanDropVar.Value);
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
            Check("tour room label " + goal, Exercises.Station.Contains(Restaurant.SiteName(site)));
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
        yield return CheckWildcard(rat);
        yield return CheckCagedSpirit(rat, chef);
        yield return CheckVessel(rat);
        yield return KitchenChecks();
    }

    private static IEnumerator CheckStations()
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var altar = Object.FindAnyObjectByType<Pentagram>();
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        var phone = Object.FindAnyObjectByType<PhoneInteractable>();
        var computer = Object.FindAnyObjectByType<Computer>();
        var ring = GameObject.Find("RingInteractable");
        var mouse = Exercises.Mice[0];
        var lighter = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .First(p => p.ItemId == "lighter" && !p.HeldBy);
        var desk = computer.transform.position;
        var originals = Object.FindObjectsByType<HighlightIfActive>(FindObjectsSortMode.None).Length;
        var landings = new System.Collections.Generic.HashSet<(int, int)>();
        for (int n = 1; n <= Seating.Plans; n++)
        {
            int plan = Seating.Compose((n - 1) % Seating.Altars + 1, n);
            Check($"layout {n} excludes closed shelves", !Seating.Uses(plan, 11) && !Seating.Uses(plan, 13));
            Restaurant.Apply(plan);
            // InitializePlanElements 将旧行安排在帧末销毁，下一帧才只剩当前方案的行。
            yield return null;
            // 电脑留在原位。三件换位任务使用原版 Tab 条目，缺项时仅临时补一条用于验证原版 Update。
            var pages = screen.PlanParent.GetComponentsInChildren<PlanElement>(true);
            var entries = new PlanElement[3];
            for (int i = 0; i < entries.Length; i++)
            {
                var goal = Restaurant.Goals[i];
                entries[i] = pages.FirstOrDefault(page => page.MyGoal == goal);
                if (!entries[i])
                {
                    entries[i] = Object.Instantiate(screen.PlanElementPrefab, screen.PlanParent);
                    entries[i].SetGoal(goal);
                }
            }
            yield return Delay(.32f);
            for (int i = 0; i < entries.Length; i++)
            {
                var goal = Restaurant.Goals[i];
                string location = Restaurant.SiteName(Seating.Site(plan, i + 1));
                Check($"layout {n} short location {goal}", location.Length > 0 &&
                    PlanElement.GetGoalText(goal, true, true).Contains(location));
                Check($"layout {n} Tab location {goal}", entries[i] && entries[i].GoalText.text.Contains(location));
                if (entries[i] && !pages.Contains(entries[i]))
                    Object.Destroy(entries[i].gameObject);
            }
            Check($"layout {n} original furniture", !GameObject.Find("salontafel(Clone)") &&
                computer.transform.position == desk &&
                Object.FindObjectsByType<HighlightIfActive>(FindObjectsSortMode.None).Length == originals);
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
            for (int station = 0; station < Seating.Objects; station++)
            {
                int site = Seating.Site(plan, station);
                if (!landings.Add((station, site)))
                    continue;
                Exercises.FocusStation(station);
                yield return Delay(.45f);
                var offset = mouse.CharacterController.transform.position - Table(station);
                Check($"tour {site}/{station} lands on furniture", offset.y is > -.02f and < .48f &&
                    Vector3.ProjectOnPlane(offset, Vector3.up).magnitude < 1.1f);
                Room.Trace($"Tour {site}/{station} offset={offset}");
                if (station == 0 || site is 9 or 12)
                    Snapshot($"spot-{site}-{station}");
            }
            // 近距离采用游戏实际选择出的目标，不以场景中存在 Collider 代替可操作性。
            var candles = altar.GetComponentsInChildren<WaxineInteractable>();
            lighter.StartInteract(mouse);
            foreach (var candle in candles)
                yield return CanReach(n, 0, candle, Table(0));
            lighter.Drop(mouse);
            yield return CanReach(n, 1, bell, Table(1));
            yield return CanReach(n, 2, phone.GetComponentsInChildren<PhoneButtonInteractable>()[0], Table(2));
            yield return CanReach(n, 3, ring.GetComponent<StealInteractable>(), Table(3));
            if (n == 1)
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
            if (mouse.PossibleInteractables.Contains(control))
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
