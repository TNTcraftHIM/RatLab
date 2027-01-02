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
    private static Color32[] Snapshot(string name, bool measure = false, int width = 1600, int height = 900)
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
        var target = RenderTexture.GetTemporary(width, height, 24);
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            ui.renderMode = RenderMode.ScreenSpaceCamera;
            ui.worldCamera = cam;
            // 第三人称视野较窄。过近的离屏画布会把距离场字体画成矩形。
            ui.planeDistance = Mathf.Max(cam.fieldOfView < 65f ? .34f : .06f, cam.nearClipPlane + .04f);
            // 原生菜单叠在场景之上。离屏改用相机画布时，暂停在镜头前的模型可能遮住菜单。
            const int uiMask = 1 << 5;
            if (!measure && PracticeHub.Open && mode == RenderMode.ScreenSpaceOverlay)
            {
                cam.cullingMask = uiMask;
                Room.Trace($"Preview {name} · overlay UI only, no scene background");
            }
            else
                cam.cullingMask |= uiMask;
            if (Room.LegacyChecks && !Room.HasArg("-ratlab-goal-lock-check") && !Room.HasArg("-ratlab-hud-check"))
                GameCanvas.instance.GetScreen<GameScreen>().TodoText.gameObject.SetActive(false);
            Canvas.ForceUpdateCanvases();
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam,
                new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = target });
            RenderTexture.active = target;
            tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
            if (name != null && Room.HasArg("-ratlab-preview"))
            {
                string file = "hud-" + name + ".png";
                File.WriteAllBytes(Path.Combine(Paths.GameRootPath, file), tex.EncodeToPNG());
                Room.Trace("Saved " + file);
            }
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

    private static bool OutlineCovers(PlayerController actor, Transform unmarked = null, bool vessel = false)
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
        var camera = GameCamera.instance.Cam;
        var body = actor.CharacterController;
        var point = camera.WorldToViewportPoint(unmarked ? body.bounds.center : body.transform.position);
        // 倒地的鼠比厨师小，碰撞中心可能落在脚边。检查投影位置周围而非按厨师的全身面积要求。
        int count = tex.GetPixels32().Count(c => c.a > 128);
        bool center = tex.GetPixelBilinear(point.x, point.y).a > .5f;
        if (actor is RatController)
        {
            int x = Mathf.Clamp((int)(point.x * mask.width) - 8, 0, mask.width - 16);
            int y = Mathf.Clamp((int)(point.y * mask.height) - 8, 0, mask.height - 16);
            center = tex.GetPixels(x, y, 16, 16).Count(pixel =>
                pixel.a > .5f && (!vessel || (pixel.g > pixel.r && pixel.g > pixel.b))) >= 8;
        }
        bool visible = point.z > 0 && point.x is > 0 and < 1 && point.y is > 0 and < 1 &&
            center && count > (actor is RatController ? 20 : 500);
        if (unmarked)
        {
            // 在同一张遮罩内检查两个躯干中心，离开视野不能算作通过。
            var other = camera.WorldToViewportPoint(unmarked.position + (body.bounds.center - body.transform.position));
            bool clear = other.z > 0 && other.x is > 0 and < 1 && other.y is > 0 and < 1 &&
                tex.GetPixelBilinear(other.x, other.y).a < .1f;
            Room.Trace($"Mask unmarked={unmarked.name} clear={clear} viewport={other}");
            visible &= clear;
        }
        Room.Trace($"Mask {actor.GetType().Name}: pixels={count} center={center} viewport={point}");
        Object.Destroy(tex);
        return visible;
    }

    // 按技能实际记录的服务器时刻测量，排除按键注入和截屏本身带来的延迟。
    private static IEnumerator CheckCloakTransition(ChefController chef, CloakPhase from)
    {
        var target = from == CloakPhase.Entering ? CloakPhase.Hidden : CloakPhase.None;
        var initial = Jobs.State(chef);
        double Elapsed() => chef.NetworkManager.ServerTime.Time - initial.CloakAt;
        float timeout = Time.unscaledTime + 3f;
        double previous = -1;
        while (Jobs.State(chef).Cloak == from && Time.unscaledTime < timeout)
        {
            previous = Elapsed();
            yield return null;
        }
        double elapsed = Elapsed();
        Check($"default cloak {from} changes at 1.5s (samples {previous:F3}, {elapsed:F3})",
            initial.Cloak == from && previous >= 0 && previous < 1.5 && elapsed >= 1.5 - 1e-6 &&
            Jobs.State(chef).Cloak == target && CloakRules.AtTime(from, 1.499, 1.5, 1.5) == from &&
            CloakRules.AtTime(from, 1.5, 1.5, 1.5) == target);
        Check($"default cloak {from} uses its own acceleration curve",
            Phantom.SpeedPercent(initial, initial.CloakAt + .75) == (from == CloakPhase.Entering ? 0 : -65));
    }

    // 显形后的第一帧已经允许交互。短冲沿用显形起点，不能从收到新帧时重新计时。
    private static IEnumerator CheckCloakBurst(ChefController chef)
    {
        var visible = Jobs.State(chef);
        double start = visible.CloakAt + 1.5;
        double Now() => chef.NetworkManager.ServerTime.Time;
        Check("visible Phantom has a one-second burst on the same body",
            visible.Cloak == CloakPhase.None && visible.CloakActor == chef.NetworkObjectId && visible.CloakAt > 0 &&
            Phantom.SpeedPercent(visible, start + .5) == 50 &&
            Phantom.SpeedPercent(visible, start + .999) > 0 && Phantom.SpeedPercent(visible, start + 1) == 0);
        float timeout = Time.unscaledTime + 2f;
        while (Now() < start + .4 && Time.unscaledTime < timeout)
            yield return null;
        var peak = Jobs.State(chef);
        Check("visible Phantom reaches 50 percent extra acceleration while cooling down",
            peak.Cloak == CloakPhase.None && peak.Wait > 0 && Phantom.SpeedPercent(peak, Now()) == 50);
        while (Now() < start + 1 && Time.unscaledTime < timeout)
            yield return null;
        var after = Jobs.State(chef);
        Check("burst ends without clearing the remaining cooldown",
            after.Cloak == CloakPhase.None && after.Wait > 0 && Phantom.SpeedPercent(after, Now()) == 0);
    }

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
        Check($"scout labels only nearest objective {nearest.Goal} in plain text",
            SignalPin(pin, PlanElement.GetGoalText(nearest.Goal, preferShort: true).TrimStart('•', '·', ' ')) &&
            Vector3.Distance(pin.WorldPos, nearest.Point) < .01f &&
            screen.AlertMessageElements.Count(IsObjectivePin) == 1);
    }

    private static bool IsObjectivePin(AlertMessageElement pin) =>
        pin && pin.Id != null && pin.Id.StartsWith("ratlab-goal-", System.StringComparison.Ordinal);

    // 仅自检提供输入。运动、瞄准、取消和计时仍由原版与正式补丁结算。
    [HarmonyPatch]
    private static class DrillInput
    {
        internal static Vector2? Move;
        internal static bool HoldJump;
        internal static bool PressDoor, PressUse, PressTaunt;
        internal static bool HoldSprint, PressSprint, ReleaseSprint;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && !Room.HasArg("-ratlab-kitchen-check");

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetMove))]
        private static void Direction(ref Vector2 __result)
        {
            if (Move.HasValue)
                __result = Move.Value;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetSprintStarted))]
        private static void SprintStart(ref bool __result) => __result |= PressSprint;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetSprintEnded))]
        private static void SprintEnd(ref bool __result) => __result |= ReleaseSprint;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetSprint))]
        private static void Sprint(ref bool __result) => __result |= HoldSprint;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetTauntTriggered))]
        private static void Taunt(ref bool __result) => __result |= PressTaunt;

        [HarmonyPostfix, HarmonyPatch(typeof(Movement), "JumpHeld")]
        private static void Jump(ref bool __result)
        {
            if (Room.Current == Course.Flight)
                __result = HoldJump;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionStartTriggered))]
        private static void Use(InteractionKey key, ref bool __result)
        {
            if (Room.Current != Course.Listening || key != InteractionKey.Use)
                return;
            __result |= PressUse;
            if (!PressDoor || !Exercises.Chef.PossibleInteractables.Contains(Exercises.Door))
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
        Check("the practice player controls the chef moving the cage", Round.ControlledPlayer(chef.OwnerClientId) == chef);
        Check("T aims at the closed empty door", LocalView.CanMoveCage(chef) && Aimed() && door.InteractionKey == InteractionKey.Use &&
            door.InteractionType == InteractionType.Status_RequireInteraction && Jobs.State(chef).MoveWait == 0);
        string hold = new TextTable(typeof(CageHint), "cage").Format("cage.hold",
            InputController.instance.GetActionDisplayString(door.InteractionKey));
        string action = Words.Events["cage.move"];
        // 原版键帽可同时列出键盘和手柄，练习说明只列当前设备。
        string moveLesson = PracticeHud.Copy.Prompt("chef.move", HudArt.Binding("Interact_Use"));
        var status = screen.transform.Find("RatLab Skill/CageMove")?.GetComponent<TMPro.TextMeshProUGUI>();
        var hud = new TextTable(typeof(NativeHud), "hud");
        var bar = screen.transform.Find("RatLab Skill")?.GetChild(1);
        var barName = bar?.Find("Skill")?.GetComponent<TMPro.TextMeshProUGUI>();
        var barValue = bar?.Find("Time")?.GetComponent<TMPro.TextMeshProUGUI>();
        var barKey = bar?.Find("Keycap/Key")?.GetComponent<TMPro.TextMeshProUGUI>();
        var barFill = bar?.Find("Reserve")?.GetComponent<SlicedFilledImage>();
        bool MoveRow(InteractElement e) => e && e.isActiveAndEnabled && e.Enable && e.InteractText.text == action;
        var prompt = screen.InteractElements.FirstOrDefault(MoveRow);
        Check("the door shows one localized hold with the current binding and 0.8s duration", prompt &&
            prompt.ControlText.text == hold && action.Contains("0.8") && screen.InteractElements.Count(MoveRow) == 1 &&
            status && !status.isActiveAndEnabled);
        Check("move cage bar is ready with the interact binding", bar && bar.gameObject.activeInHierarchy &&
            barName?.text == hud["cage.name"] && barValue?.text == hud["cage.ready"] &&
            barKey && barKey.gameObject.activeInHierarchy && barKey.text == HudArt.Binding("Interact_Use") &&
            barFill && Mathf.Abs(barFill.fillAmount - 1f) < .001f);
        var canvas = (RectTransform)GameCanvas.instance.MyCanvas.transform;
        var hint = prompt ? prompt.InteractText.rectTransform : null;
        var corner = hint ? Rect.PointToNormalized(canvas.rect,
            canvas.InverseTransformPoint(hint.TransformPoint(hint.rect.center))) : Vector2.zero;
        Room.Trace($"Cage prompt binding={hold} corner={corner} text={door.GetText(chef)}");
        var center = screen.transform.Find("Skill feedback");
        Room.Trace($"Cage prompt size={prompt?.InteractText.fontSize:F2} canvas={canvas.rect.height:F2} " +
            $"center={center && center.gameObject.activeInHierarchy} text={center?.GetComponentInChildren<TMPro.TextMeshProUGUI>()?.text}");
        if (SentryNotices(screen) > 0)
        {
            Check("the native alarm leaves the cage prompt and center clear",
                SentryNotices(screen) == 1 && MoveRow(prompt) && Aimed() && (!center || !center.gameObject.activeInHierarchy));
            float end = Time.unscaledTime + 2.15f;
            while (SentryNotices(screen) > 0 && Time.unscaledTime < end)
                yield return null;
            Check("after the alarm, the same native cage interaction remains",
                SentryNotices(screen) == 0 && MoveRow(prompt) && Aimed());
        }
        Snapshot("cage-start");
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

        // 越过笼门上沿瞄准笼顶，另外核对这条射线确实没有碰到门。
        eye.rotation = Quaternion.LookRotation(cage.RatTargetTransform.position - eye.position);
        yield return Delay(.25f);
        var hits = Physics.RaycastAll(eye.position, eye.forward, chef.MaxGrabDistance);
        Check("aiming at the cage body alone offers one native hold", Aimed() &&
            hits.Any(h => h.collider.GetComponentInParent<TrapRatInteractable>() == cage) &&
            !hits.Any(h => h.collider.GetComponentInParent<CageDoorInteractable>() == door) &&
            screen.InteractElements.Count(MoveRow) == 1 && screen.InteractElements.First(MoveRow).ControlText.text == hold);
        Snapshot("cage-body");

        // 机器扣鼠的课程说明优先于搬笼。右上警报已消失时，机器仍可能在等接手。
        float patrol = FieldEffects.ScarecrowLeft(chef.NetworkObjectId, chef.NetworkManager.ServerTime.Time);
        if (patrol > 0)
        {
            Room.Trace($"Cage lesson before patrol ends: left={patrol:F2} held={Sentry.Holding} action={HubLabel("Action")}");
            if (Sentry.Holding)
                Check("the handoff lesson keeps priority while the native cage action remains available",
                    HubLabel("Action") == PracticeHud.Copy[Sentry.Held(Exercises.Mice[0]) ? "warden.peek" : "warden.release"] &&
                    Aimed() && screen.InteractElements.Count(MoveRow) == 1);
            yield return Delay(patrol + .15f);
            Check("the cage lesson returns after the robot leaves", !FieldEffects.ChefDouble && !Sentry.Holding &&
                Unmoved() && Aimed() && HubLabel("Action") == moveLesson);
        }

        // 经原版 PerformInteractions 登记本次按键，转头后必须由它调用 StopInteract。
        DrillInput.PressDoor = true;
        yield return Delay(.2f);
        DrillInput.PressDoor = false;
        Check("door enters the native held interaction list with the practice hint", chef.LastInteractedInteractables.Contains(door) &&
            chef.GetCurrentInteractable() == door && HubLabel("Action") == moveLesson);
        eye.rotation = Quaternion.LookRotation(-Vector3.ProjectOnPlane(eye.forward, Vector3.up));
        yield return Delay(.25f);
        Check("looking away cancels the move and restores the lesson", !screen.InteractElements.Any(MoveRow) &&
            HubLabel("Action") == PracticeHud.Copy["warden.controls"] &&
            !chef.PossibleInteractables.Contains(door) &&
            !chef.LastInteractedInteractables.Contains(door) && !door.IsTimingVar.Value && Unmoved());
        Exercises.ToCage();
        yield return Delay(.5f);
        Check("targeting the door again restores its hint", Aimed() && HubLabel("Action") == moveLesson);
        int alerts = SignalAlerts.Count;
        DrillInput.PressDoor = true;
        yield return Delay(.34f);
        DrillInput.PressDoor = false;
        Check("native cage progress bar advances from zero", Unmoved() && chef.GetCurrentInteractable() == door &&
            door.GetStatusBarText() == Words.Events["cage.moving"] && screen.StatusBarText.text == Words.Events["cage.moving"] &&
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
        string place = CageMove.Name((int)cage.LocationVar.Value);
        Check("a silent five-second word marks the moved cage",
            SignalPin(cagePin, hud["cage.marker"]) && cagePin.MaxTime == 5 &&
            Vector3.Distance(cagePin.WorldPos, cage.transform.position) < .01f && SignalAlerts.Count == alerts &&
            screen.AlertMessageElements.Count(pin => pin && pin.Id == "ratlab-cage") == 1);
        Snapshot("cage-moved");
        Exercises.ToCage();
        yield return Delay(.45f);
        // 练习房把搬笼成功的地点通知放在中央。只等这条消息自行收起，其他横幅仍算失败。
        string moved = hud.Format("cage.moved", place);
        var notice = center ? center.GetComponentInChildren<TMPro.TextMeshProUGUI>(true) : null;
        float until = Time.unscaledTime + 1.8f;
        while (center && center.gameObject.activeInHierarchy && notice && notice.text == moved && Time.unscaledTime < until)
            yield return null;

        // CanBeInteractedBy 会记录一次命中，先核对真实射线和已画出的冷却。
        bool aimed = Physics.RaycastAll(eye.position, eye.forward, chef.MaxGrabDistance).Any(h =>
            h.collider.GetComponentInParent<CageDoorInteractable>() == door ||
            h.collider.GetComponentInParent<TrapRatInteractable>() == cage);
        int left = Mathf.CeilToInt(Jobs.State(chef).MoveWait);
        Room.Trace($"Cage cooldown aimed={aimed} left={left} statusVisible={status && status.isActiveAndEnabled} " +
            $"barVisible={bar && bar.gameObject.activeInHierarchy} barText={barValue?.text} fill={barFill?.fillAmount:F3} center={center && center.gameObject.activeInHierarchy}");
        Check("aiming at the moved cage shows cooldown on the cage bar without a duplicate status line",
            aimed && status && !status.isActiveAndEnabled && (!center || !center.gameObject.activeInHierarchy) &&
            bar && bar.gameObject.activeInHierarchy && barName?.text == hud["cage.name"] &&
            (barValue?.text == hud.Format("meter.cooldown", left) || barValue?.text == hud.Format("meter.cooldown", left + 1)) &&
            barKey && barKey.gameObject.activeInHierarchy && barKey.text == HudArt.Binding("Interact_Use") &&
            barFill && barFill.fillAmount is >= 0f and < .25f);
        Snapshot("cage-cooldown");
        Check("T follows the moved cage, cooldown prevents a new hold",
            CageMove.Distance(chef) <= Balance.CageMoveReach && left > 0 &&
            !door.CanBeInteractedBy(chef) && !chef.PossibleInteractables.Contains(door) && !screen.InteractElements.Any(MoveRow));
    }

    private static IEnumerator CheckMirror(RatController rat)
    {
        var game = GameManager.instance;
        var body = rat.AllVisuals;
        var step = new WaitForFixedUpdate();
        Exercises.PlaceDecoyTrial(rat);
        yield return Delay(.55f);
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
        var forward = Vector3.ProjectOnPlane(rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
        var right = Vector3.Cross(Vector3.up, forward);
        double cast = game.NetworkManager.ServerTime.Time;
        RoleRuntime.Press(RoleRuntime.Of(Job.Trickster));
        var state = Jobs.State(rat);
        Check("trickster starts one cooldown and a three-second boost", state.Wait is > 29 and <= 30 &&
            System.Math.Abs(state.BoostUntil - cast - 3) < .05);
        var echo = Object.FindAnyObjectByType<FieldEffects>();
        var rays = DecoyRoutes(echo);
        Check("five decoys are visual only and keep first person", echo && rays.All(t => t) && rat.InFirstPerson() &&
            !echo.GetComponentInChildren<PlayerController>(true) &&
            !echo.GetComponentInChildren<Unity.Netcode.NetworkObject>(true) && !echo.GetComponentInChildren<Collider>(true) &&
            !echo.GetComponentInChildren<Animator>(true) && game.RatControllers.Count == 4);
        if (rays.Any(t => !t))
        {
            DrillInput.Move = null;
            rat.IsSprinting = false;
            yield break;
        }
        var born = rays.Select(t => t.position).ToArray();
        var indices = Enumerable.Range(0, rays.Length).ToArray();
        var turns = indices.Select(i => Quaternion.AngleAxis(60f * (i + 1), Vector3.up)).ToArray();
        // 真鼠两邻和正对面都反向。独立用弦中垂面计算反向鼠的位置和朝向。
        static bool Reflected(int i) => i is 0 or 2 or 4;
        Vector3 Map(int i, Vector3 v) => Reflected(i) ?
            Vector3.Reflect(v, Quaternion.AngleAxis(30f * (i + 1), Vector3.up) * right) : turns[i] * v;
        var center = start - .30f * forward;
        yield return Delay(.14f);
        Check("idle decoys stay on the same ring at the original height", indices.All(i => rays[i] &&
            Vector3.Distance(born[i], center + turns[i] * (.30f * forward)) < .02f &&
            Vector3.Distance(born[i], rays[i].position) < .02f && Mathf.Abs(rays[i].position.y - body.position.y) < .01f));
        Check("every other rat mirrors only the horizontal axis", indices.All(i =>
        {
            var scale = body.lossyScale;
            if (Reflected(i))
                scale.x = -scale.x;
            return rays[i] && (rays[i].localScale - scale).sqrMagnitude < .000001f;
        }));
        float stamina = rat.SprintAmountVar.Value;
        DrillInput.Move = new Vector2(-1, 1);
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
        rat.FirstPersonCameraPosition.Rotate(Vector3.up, 65f, Space.World);
        yield return Delay(.35f);
        var travel = body.position - start;
        float turn = Mathf.DeltaAngle(yaw, body.eulerAngles.y);
        Room.Trace($"Decoy motion real={travel} turn={turn:F1} normal={normal:F4} boost={boosted:F4}");
        Check("all five decoys follow a diagonal run",
            Vector3.Dot(travel, forward) > .04f && Mathf.Abs(Vector3.Dot(travel, right)) > .04f &&
            indices.All(i => rays[i] && Vector3.Distance(rays[i].position - born[i], Map(i, travel)) < .015f));
        Check("two turn with the caster and three turn the other way", Mathf.Abs(turn) > 30 &&
            indices.All(i => rays[i] && Vector3.Angle(rays[i].forward, Map(i, body.forward)) < 2f));
        Snapshot("decoy");
        yield return Delay(Mathf.Max(0, (float)(cast + 2.55 - game.NetworkManager.ServerTime.Time)));
        Check("five decoys and sprint boost outlast the previous defaults",
            rays.All(t => t && t.gameObject.activeInHierarchy) && Jobs.State(rat).BoostUntil > game.NetworkManager.ServerTime.Time);
        // LateUpdate 在本帧末销毁替身，协程在下一帧读到销毁结果。
        float timeout = Time.unscaledTime + 1f;
        while (echo && game.NetworkManager.ServerTime.Time - cast < 3.3 && Time.unscaledTime < timeout)
            yield return null;
        double lifetime = game.NetworkManager.ServerTime.Time - cast;
        Check($"five decoys expire after three seconds (observed {lifetime:F2})", !echo && rays.All(t => !t) &&
            lifetime is >= 2.99 and < 3.3 && Jobs.State(rat).BoostUntil <= game.NetworkManager.ServerTime.Time);
        Snapshot("cooldown");
        yield return Delay(.15f);
        Room.Select(Course.Sprint);
        Exercises.PlaceDecoyTrial(rat);
        yield return Delay(.5f);
        RoleRuntime.Press(RoleRuntime.Of(Job.Trickster));
        yield return Delay(.07f);
        var againstWall = Object.FindAnyObjectByType<FieldEffects>();
        rays = DecoyRoutes(againstWall);
        Check("the obstruction trial starts with five live decoys", rays.All(t => t));
        if (rays.All(t => t))
            yield return CheckDecoyWall(rat, rays, turns);
        Check("losing one decoy keeps the group and sprint boost active", againstWall &&
            Jobs.State(rat).BoostUntil > game.NetworkManager.ServerTime.Time);
    }

    private static IEnumerator CheckLevelFlight(RatController rat)
    {
        Room.StartDive();
        var body = rat.CharacterController;
        var step = new WaitForFixedUpdate();
        yield return step;
        FlightPitchCourse.Assist();
        // 与 CheckFlightPitch 一样，镜头低头 15 度平飞。沿中线飞，不转向两侧的落台。
        var view = Quaternion.Euler(15f, 90f, 0);
        // 短落差实测展翼 0.22 秒就收翼。试飞场从两台中点到远台有 4 米，按默认巡航速度可测约 0.94 秒。
        float from = (FlightPitchCourse.Near.x + FlightPitchCourse.Far.x) * .5f;
        float end = Time.fixedTime + 5f;
        float glideTime = 0, spent = 0, levelTime = 0, descent = 0;
        try
        {
            DrillInput.Move = Vector2.up;
            DrillInput.HoldJump = true;
            while (body.transform.position.x < FlightPitchCourse.Far.x && Time.fixedTime < end)
            {
                var before = body.transform.position;
                float energy = rat.SprintAmountVar.Value;
                rat.FirstPersonCameraPosition.rotation = GameCamera.instance.transform.rotation = view;
                yield return step;
                if (!Movement.Gliding)
                {
                    if (glideTime > 0 || rat.IsGroundedOrClimbing)
                        break;
                    continue;
                }
                glideTime += Time.fixedDeltaTime;
                spent += energy - rat.SprintAmountVar.Value;
                if (before.x >= from)
                {
                    levelTime += Time.fixedDeltaTime;
                    descent += before.y - body.transform.position.y;
                }
            }
            Room.Trace($"Glide time={glideTime:F2} level={levelTime:F2} drop={descent:F3} spent={spent:F3}");
            Check("level flight descends 0.6 and every gliding step spends 18 percent per second",
                Room.Dive && Movement.Gliding && body.transform.position.x >= FlightPitchCourse.Far.x && levelTime > .2f &&
                Mathf.Abs(descent / levelTime - .6f) < .04f && Mathf.Abs(spent / glideTime - .18f) < .005f);
        }
        finally
        {
            DrillInput.Move = null;
            DrillInput.HoldJump = false;
        }
    }

    private static IEnumerator CheckGlideAndLanding(RatController rat, float floorHeight)
    {
        yield return CheckLevelFlight(rat);
        Room.Select(Course.Flight);
        var landingLane = Exercises.GlideDrop;
        landingLane.y = floorHeight;
        rat.TeleportTo(landingLane, Quaternion.LookRotation(Vector3.right));
        yield return Delay(.4f);
        var floor = rat.CharacterController.transform.position;
        var facing = rat.FirstPersonCameraPosition.rotation;
        // 沿普通课空投方向飞。降低起点，让低处收翼也能落在前方横墙之前。
        var launch = new Vector3(floor.x, 1.35f, floor.z);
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
                    DrillInput.Move = Vector2.zero;
                    Room.Select(Course.Flight);
                    yield return Delay(.3f);
                }
                bool low = trial == "low release";
                bool exhaust = trial == "exhaustion";
                DrillInput.Move = Vector2.up;
                DrillInput.HoldJump = trial != "no glide";
                rat.TeleportTo(launch, facing);
                FlightPitchCourse.ResetLaunch(rat, airborne: true);
                float lastGlide = -1;
                bool depleted = false;
                float end = Time.fixedTime + 5f;
                float glideTime = 0, spent = 0;
                do
                {
                    float energy = rat.SprintAmountVar.Value;
                    yield return step;
                    if (Movement.Gliding)
                    {
                        glideTime += Time.fixedDeltaTime;
                        spent += energy - rat.SprintAmountVar.Value;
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
                    Room.Trace($"Short glide time={glideTime:F2} spent={spent:F3}");
                    Check("short glide spends 18 percent per second from deployment to release",
                        glideTime > 0 && Mathf.Abs(spent / glideTime - .18f) < .005f);
                    Check("forward glide ends in a safe short drop", lastGlide is > 0 and < .45f && landed &&
                        rat.CharacterController.transform.position.x > launch.x + 1f && !rat.IsStunnedOrDead());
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
            DrillInput.Move = null;
            DrillInput.HoldJump = false;
            rat.FallDamageHeight = threshold;
        }
    }

    private static IEnumerator CheckRecall(ChefController chef, RatController mouse, GameScreen screen, bool blocked)
    {
        Room.Select(Course.Listening);
        Exercises.PrepareSentryLane();
        yield return Delay(.65f);
        ulong actor = chef.NetworkObjectId;
        var grip = mouse.GetComponentInChildren<RatPickupInteractable>();
        var origin = chef.CharacterController.transform.position;
        float placed = Time.time;
        Check("deploying the robot starts its full patrol and one cooldown", Room.TryChefSkill() && FieldEffects.DecoyFor(actor) &&
            Vector3.Distance(FieldEffects.DecoyFor(actor).position, origin) < .01f &&
            Mathf.Abs(FieldEffects.ScarecrowLeft(actor, chef.NetworkManager.ServerTime.Time) - Warden.DurationSeconds) < .01f &&
            Mathf.Abs(Jobs.State(chef).Wait - 30) < .01f);
        chef.TeleportTo(origin + Vector3.right * 2f, Quaternion.LookRotation(Vector3.left));
        yield return Delay(.4f);
        var away = chef.CharacterController.transform.position;
        var robot = FieldEffects.DecoyFor(actor);
        var anchor = robot ? robot.position : origin;
        Check("recall starts away from both the placement and the moving robot", Vector3.Distance(away, origin) > 1.5f &&
            robot && LayoutDrills.Flat(anchor - origin).magnitude > .15f && Vector3.Distance(away, anchor) > .6f);
        double started = chef.NetworkManager.ServerTime.Time;
        Check("second Shift starts one recall despite cooldown", Room.TryChefSkill() && !Room.TryChefSkill() &&
            Recall.Pending(actor) && Mathf.Abs(Recall.Left(actor, started) - .8f) < .01f);
        yield return Delay(.32f);
        var label = screen.GetComponentsInChildren<TMPro.TextMeshProUGUI>()
            .FirstOrDefault(t => t.name == "Time" && t.text?.StartsWith("折返 ", System.StringComparison.Ordinal) == true);
        var fill = label ? label.transform.parent.Find("Reserve")?.GetComponent<SlicedFilledImage>() : null;
        Check("recall meter advances before teleport", fill && fill.fillAmount is > .12f and < .85f &&
            Recall.Pending(actor) && Vector3.Distance(away, chef.CharacterController.transform.position) < .15f &&
            robot && Vector3.Distance(robot.position, anchor) < .01f);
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
                Check("recall lands at the robot's position on second press", Vector3.Distance(landing, anchor) < .08f &&
                    Vector3.Distance(landing, origin) > .1f);
                Check("landing releases the cast lock without a queued grab", Jobs.State(chef).GripLock == 0 &&
                    !chef.HeldRat && !mouse.IsHeldByChef);
                grip.PickUpRatServerRpc(new(mouse), new(chef));
                Check("a fresh grab on the landing frame works", chef.HeldRat == mouse && mouse.IsHeldByChef);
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
        if (!chef.HeldRat)
            grip.PickUpRatServerRpc(new(mouse), new(chef));
        Check(blocked ? "cancelled recall adds no recovery" : "grab remains valid after landing",
            Jobs.State(chef).GripLock == 0 && chef.HeldRat == mouse && mouse.IsHeldByChef);
        if (chef.HeldRat == mouse)
            grip.DropRatServerRpc(new(mouse), new(chef));
    }

    private static IEnumerator CheckV17(string section)
    {
        bool all = section == "v17";
        if (section is "coffee" or "tv" or "safe" or "wine" or "phone" or "wiring")
            yield return CheckStationSection(section);
        if (section == "variants")
            yield return CheckVariantLessons();
        if (section == "heading")
            yield return CheckHeading();
        if (section == "remix")
            yield return CheckRemix();
        if (section == "mirror")
        {
            yield return CheckMirror(Exercises.Mice[0]);
            yield return CheckMirrorPose();
        }
        if (section is "mirror-swap" or "tricks")
            yield return CheckMirrorSwap();
        if (section is "decoy-burst" or "tricks")
            yield return CheckDecoyBurst();
        if (section == "tricks")
            yield return CheckTrickCycle();
        if (section == "doors")
            yield return CheckDoors();
        if (all || section == "tug")
            yield return CheckPull();
        if (all || section is "escort" or "tug")
            yield return CheckEscort();
        if (section == "sentry")
            yield return CheckSentry();
        if (section == "chase")
            yield return CheckChase();
        if (section == "drawing")
            yield return Room.HasArg("-ratlab-branch-check") ? CheckTwinLocks() : CheckDrawing();
        if (section == "sites")
            yield return CheckAnnexSites();
        if (section == "annex")
            yield return CheckAnnexRoutes();
        if (section is "sorting" or "storage-turn" or "office-turn")
            yield return CheckAnnexRoutes(section == "sorting" ? 3 : section == "storage-turn" ? 4 : 5);
        if (section == "tubes")
            yield return CheckTubes();
        if (section == "branch")
            yield return CheckBranch();
        if (section == "away")
            yield return CheckAway();
        if (section == "hud")
            yield return CheckHud();
        if (section == "cull")
            yield return CheckCull();
        if (section == "mark")
            yield return CheckDuelMark();
        if (all || section == "struggle")
            yield return CheckStruggle();
        if (all || section == "hunter")
            yield return CheckHunter();
        if (all || section == "traps")
            yield return CheckTraps();
        if (all || section == "computer")
        {
            Room.Select(Course.Computer);
            yield return Delay();
            yield return CheckComputer(Exercises.Mice[0]);
        }
        if (all || section == "toilets")
            yield return CheckToilets();
        if (all || section == "layout")
            yield return CheckLayouts();
        Room.Select(Course.Sprint);
        yield return Delay();
        Check("v17 drills return to normal practice", Round.Active && GameManager.instance.InTestModeVar.Value &&
            !TestingBonus && BonusOvens.ToiletStatus == 0 && BonusOvens.State == OvenProgress.Off &&
            Plugin.TrapsEnabled && Plugin.PuzzleVariants && !PrepCounter.Root &&
            Restaurant.Layout == 0 && Exercises.Mice[0].IsControlled && Exercises.CurrentJob == Job.Trickster &&
            TrickLesson.Mode == TrickMode.Original && !MirrorSwapLesson.Active && !DecoyBurst.Active);
    }

    // 在同一次练习中切换原版语言，读取实际画布，避免只验证 TSV 而漏掉未刷新的旧提示。
    private static IEnumerator CheckTrialLanguage(ChefTrial trial)
    {
        bool dive = Room.Dive;
        string name = dive ? "Dive" : ContentTrial.Title ?? trial.ToString();
        string language = TextTable.Language;
        string preference = GameSettings.Current.LanguageName;
        int round = Round.Id;
        string prior = null;
        try
        {
            foreach (var target in new[] { "English", "Chinese (Simplified)" })
            {
                if (TextTable.Language != target)
                    SokLoc.instance.SetLanguage(target);
                yield return null;
                yield return null;
                string title = HubLabel("Course/Title");
                string goal = HubLabel("Goal");
                string hint = HubLabel("Action");
                string keys = HubLabel("Controls");
                Room.Trace($"{name} HUD {target} · {title} / {goal} / {hint} / {keys}");
                Check(name + " shows live prompts in " + target, TextTable.Language == target &&
                    (!ContentTrial.Active || title == ContentTrial.Title) &&
                    title.Length > 0 && title != prior && goal.Length > 0 && hint.Length > 0 &&
                    keys.Contains(target == "English" ? "Retry" : "重练") && Round.Id == round && Room.Trial == trial);
                prior = title;
            }
        }
        finally
        {
            if (TextTable.Language != language && !string.IsNullOrEmpty(language))
                SokLoc.instance.SetLanguage(language);
        }
        yield return null;
        Check("language switch preserves settings and course", GameSettings.Current.LanguageName == preference &&
            TextTable.Language == language && Round.Id == round && Room.Trial == trial && Room.Dive == dive);
    }

    public static IEnumerator Run()
    {
        // 菜单打开时不推进游戏时间。
        yield return new WaitForSecondsRealtime(.8f);
        if (Room.HasArg("-ratlab-lightweight"))
            Application.targetFrameRate = 60;
        // 正式插件都依赖 API。练习房已自行编入这些补丁，混装会重复执行。
        Check("练习副本的 BepInEx/plugins 中只放 RatLab.Practice.dll", !Harmony.HasAnyPatches("ratlab.api"));
        if (!Room.Hub && Room.HasArg("-ratlab-kitchen-check"))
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
        if (Application.isBatchMode)
            Check("headless verification", Room.HasArg("-batchmode") && Room.HasArg("-noaudio"));
        else
            Check("secondary monitor", display > 1);
        Check("local solo, 4 rats + 1 chef", Round.Active && game.RatControllers.Count == 4 && game.ChefControllers.Count == 1);
        if (Room.HasArg("-ratlab-gas-perf-check"))
        {
            Check("gas comparison uses a muted, isolated batch with graphics", Application.isBatchMode &&
                Isolation.LocalProfile && game.InTestModeVar.Value && game.NetworkManagerReal.NetworkConfig.NetworkTransport is LocalOnly &&
                SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null);
            if (_failed == 0)
                yield return CheckGasPerf();
            Room.Trace($"GAS PERF CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.Hub)
        {
            Check("local profile and Steam isolation", Isolation.LocalProfile);
            if (_failed == 0)
                yield return PracticeMenuChecks();
            PracticeHub.Close();
            Room.Trace($"HUB CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.EntryPhoneRelay)
        {
            Check("local profile and Steam isolation", Isolation.LocalProfile);
            Check("phone relay enters its own practice without class skills", PhoneRelay.Active &&
                !Room.ShowSkills && Room.Current == Course.Layout && PracticeCatalog.Current?.Id == "phone-relay");
            if (_failed == 0)
                yield return CheckPhoneRelay();
            Room.Trace($"PHONE RELAY CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.EntryDive)
        {
            Check("local profile and Steam isolation", Isolation.LocalProfile);
            Check("dive is a dedicated shortcut with normal flight still available",
                TrainingRules.SelectDive(new[] { "-ratlab-practice", "-ratlab-dive" }) &&
                !TrainingRules.SelectDive(new[] { "-ratlab-verify", "-ratlab-dive" }) &&
                !TrainingRules.SelectDive(new[] { "-ratlab-dive-check" }) &&
                !TrainingRules.SelectDive(new[] { "-ratlab-practice" }));
            Check("dive keeps the glider job in flight practice", Room.Dive && Room.Current == Course.Flight &&
                Room.Trial == ChefTrial.None && Exercises.CurrentJob == Job.Glider);
            if (_failed == 0)
            {
                yield return CheckTrialLanguage(ChefTrial.None);
                yield return CheckFlightPitch();
            }
            Room.Trace($"DIVE CHECKS COMPLETE failures={_failed}");
            Application.Quit();
            yield break;
        }
        if (Room.EntryTrial != ChefTrial.None)
        {
            var trial = Room.EntryTrial;
            string flag = "-ratlab-" + trial.ToString().ToLowerInvariant();
            Check("local profile and Steam isolation", Isolation.LocalProfile);
            Check("direct entry and verification select the same trial",
                TrainingRules.SelectTrial(new[] { "-ratlab-practice", flag }) == trial &&
                TrainingRules.SelectTrial(new[] { "-ratlab-verify", flag + "-check" }) == trial);
            Check("ordinary practice and unrelated checks are unchanged",
                TrainingRules.SelectTrial(new[] { "-ratlab-practice" }) == ChefTrial.None &&
                TrainingRules.SelectTrial(new[] { "-ratlab-verify", flag }) == ChefTrial.None &&
                TrainingRules.SelectTrial(new[] { "-ratlab-template", "Practice", flag }) == ChefTrial.None);
            Check("entered requested trial without regular skills", Room.Trial == trial && !Room.ShowSkills &&
                Exercises.CurrentJob == Job.None && Room.Current == Course.Sprint);
            if (_failed == 0)
            {
                yield return CheckTrialLanguage(trial);
                if (trial == ChefTrial.Duel)
                    yield return CheckDuel();
                else if (trial == ChefTrial.Orders)
                    yield return CheckOrders();
                else
                    yield return CheckExileTrial();
            }
            Room.Trace($"{trial.ToString().ToUpperInvariant()} CHECKS COMPLETE failures={_failed}");
            Application.Quit();
            yield break;
        }
        if (ContentTrial.Entry is Course entry)
        {
            bool night = entry == Course.Capture;
            string name = night ? "NIGHT SHIFT" : "RAM";
            string flag = night ? "-ratlab-night-shift" : "-ratlab-ram";
            Check("local profile and Steam isolation", Isolation.LocalProfile);
            Check("content trials require an explicit solo shortcut or its own check",
                ContentTrial.Select(new[] { "-ratlab-practice", flag }) == entry &&
                ContentTrial.Select(new[] { "-ratlab-practice", "-ratlab-verify", flag + "-check" }) == entry &&
                ContentTrial.Select(new[] { "-ratlab-practice" }) == null &&
                ContentTrial.Select(new[] { "-ratlab-practice", "-ratlab-verify", flag }) == null &&
                ContentTrial.Select(new[] { "-ratlab-practice", "-ratlab-verify", flag + "-check", "-ratlab-traps-check" }) == null &&
                ContentTrial.Select(new[] { "-ratlab-practice", flag + "-check" }) == null &&
                ContentTrial.Select(new[] { "-ratlab-practice", "-ratlab-night-shift", "-ratlab-ram" }) == null);
            Check("entered requested trial without regular skills", ContentTrial.Active && Room.Current == entry &&
                !Room.ShowSkills && Exercises.CurrentJob == Job.None && ChefSkills.Assigned(chef.OwnerClientId) == ChefStyle.None);
            if (_failed == 0)
            {
                yield return CheckTrialLanguage(ChefTrial.None);
                yield return night ? CheckNightShiftTrial() : CheckRamTrial();
            }
            Room.Trace($"{name} CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.HasArg("-ratlab-relight-check"))
        {
            yield return CheckRelight();
            yield break;
        }
        if (Room.HasArg("-ratlab-paper-check"))
        {
            yield return CheckPaper();
            yield break;
        }
        if (Room.HasArg("-ratlab-service-check"))
        {
            yield return CheckService();
            yield break;
        }
        var section = new[] { "heading", "coffee", "tv", "safe", "wine", "phone", "wiring", "variants", "remix", "mirror",
            "mirror-swap", "decoy-burst", "tricks", "doors", "escort", "tug", "sentry", "chase", "sites", "drawing", "annex",
            "sorting", "storage-turn", "office-turn", "tubes", "branch", "v17", "struggle", "hunter", "traps", "computer", "toilets", "layout",
            "away", "hud", "cull", "mark" }
            .FirstOrDefault(name => Room.HasArg("-ratlab-" + name + "-check"));
        if (section != null)
        {
            if (_failed == 0)
                yield return CheckV17(section);
            Room.Trace($"{section.ToUpperInvariant()} CHECKS COMPLETE failures={_failed}");
            Application.Quit();
            yield break;
        }
        if (Room.HasArg("-ratlab-poison-check"))
        {
            if (_failed == 0)
                yield return CheckPoison();
            Room.Trace($"POISON CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.HasArg("-ratlab-poison-trap-check"))
        {
            if (_failed == 0)
                yield return CheckPoisonTrap();
            Room.Trace($"POISON TRAP CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.HasArg("-ratlab-hunters-check"))
        {
            if (_failed == 0)
                yield return CheckHunters();
            Room.Trace($"HUNTERS CHECKS COMPLETE failures={_failed}");
            Application.Quit();
            yield break;
        }
        if (Room.HasArg("-ratlab-goal-lock-check"))
        {
            yield return GoalLockChecks();
            yield break;
        }
        if (Room.HasArg("-ratlab-afterlife-check"))
        {
            if (_failed == 0)
                yield return CheckAfterlife();
            Room.Trace($"AFTERLIFE CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.HasArg("-ratlab-bowls-check"))
        {
            Check("bowls check needs the isolated practice room", Isolation.LocalProfile);
            if (_failed == 0)
                yield return CheckBowlRound();
            Room.Trace($"BOWLS CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.HasArg("-ratlab-bowl-decoy-check"))
        {
            if (_failed == 0)
                yield return CheckBowlDecoys(rat, chef);
            Room.Trace($"BOWL DECOY CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.HasArg("-ratlab-tarot-check"))
        {
            if (_failed == 0)
                yield return CheckTarot();
            Room.Trace($"TAROT CHECKS COMPLETE failures={_failed}");
            Application.Quit(_failed == 0 ? 0 : 1);
            yield break;
        }
        if (Room.HasArg("-ratlab-prop-check"))
        {
            if (_failed == 0)
                yield return CheckProps(rat, chef);
            Room.Trace($"PROP CHECKS COMPLETE failures={_failed}");
            Application.Quit();
            yield break;
        }
        if (Room.HasArg("-ratlab-puppet-check"))
        {
            if (_failed == 0)
                yield return CheckPuppeteer(rat, chef);
            Room.Trace($"PUPPET CHECKS COMPLETE failures={_failed}");
            Application.Quit();
            yield break;
        }
        if (Room.HasArg("-ratlab-v13-check"))
        {
            if (_failed == 0)
            {
                float floorHeight = rat.CharacterController.transform.position.y;
                yield return CheckCloak(chef, rat);
                yield return CheckGlidePush(rat);
                yield return CheckGlideAndLanding(rat, floorHeight);
                yield return CheckCageSkills(rat);
                yield return CheckCagedSpirit(rat, chef);
            }
            Room.Trace($"V13 CHECKS COMPLETE failures={_failed}");
            Application.Quit();
            yield break;
        }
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
        Room.Trace($"Pilot at {rat.CharacterController.transform.position}, chef {chef.CharacterController.transform.position}");
        var openFloor = rat.CharacterController.transform.position;
        yield return CheckMirror(rat);
        yield return CheckMirrorPose();
        Room.Select(Course.Escape);
        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        Check("fighter starts in grip", rat.IsHeldByChef && !grip.CanDropVar.Value);
        Snapshot("struggle");
        yield return PressForEscape(rat);
        double escapedAt = game.NetworkManager.ServerTime.Time;
        double escapeReady = Jobs.EscapeReadyAt(Plugin.Seat(rat));
        yield return Delay(.25f);
        Check("Fighter escaped", !rat.IsHeldByChef && !chef.HeldRat && Capture.BlockSecondsLeft(chef.OwnerClientId) > 0);
        Check("chef immunity after escape", Jobs.State(chef).EscapeLock is > 9 and <= 10);
        var escape = Jobs.State(rat);
        Check("escape starts its own cooldown and leaves burst ready", escape.Struggle == 0 && escape.Cooldown == 45 &&
            escape.Wait == 0 && escape.BoostUntil == 0 && System.Math.Abs(escapeReady - escapedAt - 45) < .05);
        grip.PickUpRatServerRpc(new(rat), new(chef));
        Check("escape still blocks immediate regrab", !chef.HeldRat && !rat.IsHeldByChef);
        // 两次起手错开，重新被抱时才能分辨显示的是哪一份冷却。
        double burstAt = game.NetworkManager.ServerTime.Time;
        RoleRuntime.Press(RoleRuntime.Of(Job.Fighter));
        var burst = Jobs.State(rat);
        Check("a fresh press after escape starts an independent burst", burst.Wait is > 44.8f and <= 45 &&
            System.Math.Abs(burst.BoostUntil - burstAt - 4) < .05 && Jobs.EscapeReadyAt(Plugin.Seat(rat)) == escapeReady);
        yield return Delay(Balance.GrabLockSeconds);
        grip.PickUpRatServerRpc(new(rat), new(chef));
        yield return Delay(.75f);
        var held = Jobs.State(rat);
        Check("regrab shows the original escape cooldown", rat.IsHeldByChef && chef.HeldRat == rat &&
            held.Cooldown == 45 && System.Math.Abs(held.Wait + game.NetworkManager.ServerTime.Time - escapeReady) < .1);
        // R 重练后按 G 脱手，单独验证自由状态下主动发动。
        Room.Select(Course.Escape);
        yield return Delay(.65f);
        Exercises.Assist(Course.Escape);
        yield return Delay(.35f);
        var toFighter = Vector3.ProjectOnPlane(rat.CharacterController.transform.position -
            chef.CharacterController.transform.position, Vector3.up);
        Check("G leaves the fighter free in front of the chef", !rat.IsHeldByChef && !chef.HeldRat &&
            toFighter.magnitude < 1.5f && Vector3.Dot(toFighter.normalized, chef.CharacterController.transform.forward) > .9f &&
            Jobs.State(rat).Wait == 0 &&
            screen.transform.Find("RatLab Skill/Ability/Time")?.GetComponent<TMPro.TextMeshProUGUI>()?.text ==
                Fighter.Text["fighter.action"]);
        double sprintAt = game.NetworkManager.ServerTime.Time;
        rat.SprintAmountVar.Value = 0;
        rat.IsSprinting = true;
        RoleRuntime.Press(RoleRuntime.Of(Job.Fighter));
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
        RoleRuntime.Press(RoleRuntime.Of(Job.Fighter));
        yield return Delay(Mathf.Max(0, (float)(sprintAt + 3.55 - game.NetworkManager.ServerTime.Time)));
        Check("repeat F leaves the active stamina deadline unchanged", rat.IsSprinting && rat.SprintAmountVar.Value == 0 &&
            Jobs.State(rat).BoostUntil == sprint.BoostUntil);
        yield return Delay(.7f);
        Check("empty sprint stops at expiry during cooldown", !rat.IsSprinting && Jobs.State(rat).Wait is > 39 and < 42);
        grab.DropRatServerRpc(new(teammate), new(chef));
        grip.PickUpRatServerRpc(new(rat), new(chef));
        yield return Delay(.65f);
        yield return PressPullKey();
        Check("a cooling burst still allows the first escape press", rat.IsHeldByChef && chef.HeldRat == rat &&
            Jobs.State(rat) is { Struggle: 1, Wait: 0, EscapeLock: 0 });
        grip.DropRatServerRpc(new(rat), new(chef));
        Check("release shows the original burst cooldown", !rat.IsHeldByChef && !chef.HeldRat &&
            System.Math.Abs(Jobs.State(rat).Wait + game.NetworkManager.ServerTime.Time - sprintAt - 45) < .1);
        Room.Select(Course.Rescue);
        Exercises.Wall();
        yield return Delay(.7f);
        var camera = GameCamera.instance.Cam;
        Check("solid bookcase obstructs view", Physics.Linecast(camera.transform.position,
            chef.CharacterController.transform.position, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore));
        Snapshot("wall-before");
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        yield return Delay(.38f);
        Check("rendered cyan silhouette behind wall", OutlineCovers(chef) &&
            ScoutVision.Image.color is { r: < .5f, g: > .7f, b: > .8f });
        CheckScoutTarget(rat, screen);
        Snapshot("wall-after");
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        yield return Delay(.18f);
        Check("outline clears on release", !ScoutVision.Image);
        Check("release clears all objective markers", !screen.AlertMessageElements.Any(IsObjectivePin));
        Room.Select(Course.Rescue);
        yield return Delay(.85f);
        Room.Trace($"Cage count={Exercises.Trapped}, outside={rat.CharacterController.transform.position}, interact={string.Join(",", rat.PossibleInteractables.ConvertAll(x => x.GetType().Name))}");
        Check("two held and outsider free", Exercises.Trapped == 2 && !rat.IsInCage());
        Check("ready to open with E", rat.PossibleInteractables.Exists(x => x is CageDoorInteractable));
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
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
        float stoppedAt = Time.time;
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        yield return Delay(.16f);
        var scoutReserve = Jobs.State(rat);
        Check("scout released with another scan available", !ScoutVision.Image &&
            !screen.AlertMessageElements.Any(IsObjectivePin) && scoutReserve.BoostUntil == 0 &&
            scoutReserve.Energy is >= 1.5f and <= 2.5f && scoutReserve.Wait == 0 &&
            Mathf.Abs(scoutReserve.Cooldown + (Time.time - stoppedAt) - 6f) < .01f);
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        var rescan = Jobs.State(rat);
        Check("scout spends the existing reserve while recharge is paused",
            rescan.BoostUntil > rat.NetworkManager.ServerTime.Time && rescan.Energy == scoutReserve.Energy);
        yield return Delay(.16f);
        float secondStop = Time.time;
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        var spent = Jobs.State(rat);
        // 收招和读帧在同一帧，直接核对剩余秒数，避免把单精度时钟加回去时舍入。
        const float expectedCooldown = 6f;
        float expectedWait = expectedCooldown + (1.5f - spent.Energy) * 6f;
        bool chargedTwice = spent.BoostUntil == 0 && spent.Energy == scoutReserve.Energy - 1.5f && spent.Energy < 1.5f;
        bool refillMatches = spent.Cooldown == expectedCooldown && Mathf.Abs(spent.Wait - expectedWait) < .01f;
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        var rejected = Jobs.State(rat);
        bool restarted = rejected.BoostUntil > 0;
        bool unchanged = !restarted && rejected.BoostUntil == spent.BoostUntil && rejected.Cooldown == spent.Cooldown &&
            rejected.Energy == spent.Energy && rejected.Wait == spent.Wait;
        Room.Trace($"Scout stop={secondStop:R} energy={scoutReserve.Energy:R}->{spent.Energy:R}->{rejected.Energy:R} " +
            $"cooldown={spent.Cooldown:R}/{expectedCooldown:R} wait={spent.Wait:R}/{expectedWait:R} " +
            $"chargedTwice={chargedTwice} refillMatches={refillMatches} restarted={restarted} unchanged={unchanged}");
        Check("scout below threshold waits for the pause and refill, rejected press spends nothing",
            chargedTwice && refillMatches && unchanged);
        var scout = new Reservoir(4f, Scout.Minimum, Scout.Minimum, 6f, 6f);
        Check("two brief scans leave 1s, recharge begins after 6s and the next scan is ready after 9s",
            scout.Begin(0) && scout.End(.25f) && scout.Begin(.25f) && scout.End(.5f) &&
            scout.Left(6.5f) == 1 && !scout.CanStart(9.49f) && scout.Left(9.5f) == 1.5f && scout.CanStart(9.5f));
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
        if (PoisonDrill.Requested && _failed == 0)
            yield return CheckPoison();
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
        Check("whole-map warning lasts 0.5 seconds", System.Math.Abs(Jobs.State(chef).CueUntil - warningAt - .5) < .01);
        yield return Delay(.2f);
        Snapshot("listen");
        Check("chef warning", Jobs.State(chef).Cue == Cue.Windup);
        Check("rat warning", Jobs.State(rat).Cue == Cue.Windup);
        yield return Delay(Mathf.Max(.01f, listenAt + .75f - Time.time));
        var firstEcho = Jobs.State(chef);
        var scanning = Jobs.State(Exercises.Mice[1]);
        Check("the first hit opens the follow-up while a quiet mouse is still being scanned",
            firstEcho.Cue == Cue.Heard && System.Math.Abs(firstEcho.CueUntil - warningAt - 9) < .01 &&
            scanning.Cue == Cue.Listening && System.Math.Abs(scanning.CueUntil - warningAt - 3) < .01);
        Check("rat feedback", Jobs.State(rat).Cue == Cue.Detected);
        Snapshot("found");
        Check("hearing footsteps alone leaves the original cooldown unchanged",
            System.Math.Abs(Jobs.State(chef).Wait + game.NetworkManager.ServerTime.Time - warningAt - 30) < .05);
        yield return Delay(Mathf.Max(.01f, listenAt + 2.3f - Time.time));
        Check("waiting keeps the same follow-up deadline and keeps listening for other mice",
            Jobs.State(chef).Cue == Cue.Heard && Jobs.State(chef).CueUntil == firstEcho.CueUntil &&
            Jobs.State(rat).Cue == Cue.Detected && Jobs.State(Exercises.Mice[1]).Cue == Cue.Listening);
        yield return Delay(Mathf.Max(.01f, listenAt + 3.3f - Time.time));
        var heard = Jobs.State(chef);
        Check("the six-second follow-up window outlives the pin", heard.Cue == Cue.Heard &&
            System.Math.Abs(heard.CueUntil - warningAt - 9) < .01 && Jobs.State(rat).Cue == Cue.Detected);
        yield return Delay(Mathf.Max(.01f, listenAt + 9.35f - Time.time));
        Check("listen prompts expire", Jobs.State(chef).Cue == Cue.None && Jobs.State(rat).Cue == Cue.None);
        Room.Select(Course.Listening);
        Exercises.Assist(Course.Listening);
        yield return Delay(.9f);
        Check("probe stationary", Room.TryChefSkill());
        yield return Delay(RoleRuntime.Number(ChefStyle.Listen, EchoChef.Warning) + .25f);
        Check("no follow-up before the first footstep", Jobs.State(chef).Cue == Cue.Listening &&
            !HunterShift() && !Room.TryChefSkill() && Jobs.State(chef).Cooldown == 30);
        yield return Delay(RoleRuntime.Number(ChefStyle.Listen, EchoChef.Scan));
        Check("no moving rat", Jobs.State(chef).Cue == Cue.Miss && Jobs.State(chef).Wait > 0);
        Session.Style = ChefStyle.Scarecrow;
        Room.Select(Course.Listening);
        yield return Delay(.75f);
        Check("double starts without a scan", Room.TryChefSkill() && FieldEffects.ChefDouble &&
            Jobs.State(chef).Cue == Cue.None && Mathf.Abs(Jobs.State(chef).Wait - 30) < .001f);
        var home = chef.CharacterController.transform.position;
        chef.TeleportTo(home + Vector3.right * 2f, Quaternion.LookRotation(Vector3.left));
        yield return Delay(.4f);
        CheckSentryTravel(home, chef);
        CheckScarecrowModel(chef);
        Snapshot("double");
        Exercises.ToCage();
        yield return Delay(.5f);
        Check("the cage does not cancel the double", FieldEffects.ChefDouble);
        yield return CheckCageMove(chef, door, screen);
        yield return CheckRecall(chef, rat, screen, false);
        yield return CheckRecall(chef, rat, screen, true);
        yield return CheckCloak(chef, rat);
        Room.Select(Course.Dodge);
        yield return Delay(3.15f);
        Snapshot("warn");
        Check("counterplay warning", Jobs.State(rat).Cue == Cue.Windup);
        yield return Delay(RoleRuntime.Number(ChefStyle.Listen, EchoChef.Warning));
        Check("staying still through the warning enters the scan", Jobs.State(rat).Cue == Cue.Listening);
        yield return Delay(RoleRuntime.Number(ChefStyle.Listen, EchoChef.Scan));
        Check("staying still through the scan beats the first strike", Jobs.State(rat).Cue == Cue.Quiet);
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
        yield return CheckGlidePush(rat);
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
        yield return CheckGlideAndLanding(rat, openFloor.y);
        Room.Select(Course.Thunder);
        yield return Delay(.75f);
        var heldByCook = chef.HeldRat;
        Check("thunder exercise has a real held rat", heldByCook && heldByCook.IsHeldByChef);
        Snapshot("storm-before");
        RoleRuntime.Press(RoleRuntime.Of(Job.Shaman));
        yield return Delay(.2f);
        Check("shaman starts a personal 90 second cooldown", Jobs.State(rat).Cooldown == 90 &&
            Jobs.State(rat).Wait is > 89 and <= 90);
        // 落雷让厨师松手后定身 1 秒，这一秒也抓不了鼠（docs/design.md「萨满的落雷」）。
        Check("thunder drops the rat and stuns the chef for a second", heldByCook && !heldByCook.IsHeldByChef && !chef.HeldRat &&
            ChefStun.Left(chef) > 0 && ChefStun.Left(chef) <= Shaman.StunSeconds && Capture.BlockSecondsLeft(chef.OwnerClientId) > 0);
        Snapshot("thunder");
        yield return Delay(ChefStun.Left(chef) + .1f);
        heldByCook.GetComponentInChildren<RatPickupInteractable>().PickUpRatServerRpc(new(heldByCook), new(chef));
        yield return Delay(.25f);
        RoleRuntime.Press(RoleRuntime.Of(Job.Shaman));
        Check("repeat thunder on cooldown does not undo a fresh grab", heldByCook.IsHeldByChef && chef.HeldRat == heldByCook);
        Exercises.HoldCheese = true;
        Room.Select(Course.Thunder);
        rat.TeleportTo(new Vector3(-3.65f, .115f, -2.7f), Quaternion.LookRotation(Vector3.left));
        yield return Delay(.65f);
        var cheese = chef.HeldObject;
        Check("thunder exercise holds cheese", cheese && cheese.ItemId == "cheese" && cheese.HeldBy == chef);
        Check("shaman and chef are separated by a solid wall", Physics.Linecast(rat.FirstPersonCameraPosition.position,
            chef.CharacterController.transform.position, LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore));
        RoleRuntime.Press(RoleRuntime.Of(Job.Shaman));
        yield return Delay(.4f);
        Check("thunder drops the actual item", cheese && !cheese.HeldBy && !chef.HeldObject);
        Exercises.HoldCheese = false;
        Room.Select(Course.Spirit);
        yield return Delay(.65f);
        door.StartInteract(rat);
        RoleRuntime.Press(RoleRuntime.Of(Job.Medium));
        Check("holding a timed interaction blocks projection", door.IsTimingVar.Value && !Projection.Active &&
            Jobs.State(rat).Energy == RoleRuntime.Number(Job.Medium, Medium.Reserve.Seconds));
        door.StopInteract(rat);
        yield return Delay(.25f);
        Snapshot("medium");
        yield return Delay(.1f);
        rat.IsSprinting = true;
        float projectedAt = Time.time;
        RoleRuntime.Press(RoleRuntime.Of(Job.Medium));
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
            Check("too far to return", !Room.ReturnSpirit(rat.OwnerClientId));
            MoveGhost(ghost, pos);
            Exercises.Assist(Course.Spirit);
            yield return Delay(.75f);
            MoveGhost(ghost, rat.CharacterController.transform.position);
            Check("chef can carry the apparently dead rat", !rat.RatAnimation.Animator.GetBool("IsDead") && rat.RatAnimation.Animator.GetBool("IsHeld"));
            Check("cannot return while carried", rat.IsHeldByChef && !Room.ReturnSpirit(rat.OwnerClientId));
            Snapshot("held");
            yield return Delay(.1f);
            Exercises.Assist(Course.Spirit);
            yield return Delay(.7f);
            MoveGhost(ghost, rat.CharacterController.transform.position);
            Check("returned to original body", Room.ReturnSpirit(rat.OwnerClientId) && rat.IsControlled);
            Check("return releases item without transferring", food && !food.HeldBy && !rat.HeldObject);
            var paid = Jobs.State(rat);
            Room.Trace($"Spirit return energy={paid.Energy:F6} wait={paid.Wait:F6}");
            float cost = Mathf.Max(3f, Time.time - projectedAt);
            Check("spirit spends at least three seconds and can reuse the remaining reserve",
                Mathf.Abs(paid.Energy + cost - 16) < .05f && paid.Energy >= 4 && paid.Wait == 0);
            var reserve = new Reservoir(16, 4, 3, 0, 3);
            Check("spirit starts refilling immediately and recovers one per three",
                paid.Cooldown == 0 && reserve.Begin(0) && reserve.End(13) && reserve.Cooldown(13) == 0 &&
                reserve.Left(13) == 3 && reserve.Wait(13) == 3 && reserve.Left(14.5f) == 3.5f &&
                !reserve.CanStart(15.99f) && reserve.Left(16) == 4 && reserve.CanStart(16));
            Check("the return press cannot project again in the same frame", !Room.PressMedium() && !Projection.Active);
            float returnedAt = Time.time;
            yield return Delay(.2f);
            Check("returned body stands up", !rat.RatAnimation.Animator.GetBool("IsDead"));
            float refilled = paid.Energy + (Time.time - returnedAt) / 3f;
            RoleRuntime.Press(RoleRuntime.Of(Job.Medium));
            var again = Projection.Spirit;
            Check("a fresh taunt projects with the partially refilled reserve", again && again.IsControlled &&
                Projection.Body == rat && Mathf.Abs(Jobs.State(again).Energy - refilled) < .01f);
        }
        Room.Select(Course.Spirit);
        Exercises.Wall();
        yield return Delay(.6f);
        var oldBody = rat.CharacterController.transform.position;
        RoleRuntime.Press(RoleRuntime.Of(Job.Medium));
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
        Check("cannot return at previous position", !Room.ReturnSpirit(rat.OwnerClientId));
        Check("only the spirit sees its body behind a solid wall", Physics.Linecast(eye.position, newBody,
            LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore) && OutlineCovers(rat));
        Snapshot("body");
        MoveGhost(roaming, newBody);
        Check("can return to moved body", Room.ReturnSpirit(rat.OwnerClientId));
        yield return Delay(.3f);
        Check("body silhouette removed after return", !ScoutVision.Image);
        Room.Select(Course.Spirit);
        yield return Delay(.6f);
        float finalCast = Time.time;
        RoleRuntime.Press(RoleRuntime.Of(Job.Medium));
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
        RoleRuntime.Press(RoleRuntime.Of(Job.Magician));
        yield return Delay(.15f);
        Check("low hunger costs no cooldown", Jobs.State(rat).Wait == 0 && rat.IsInCage());
        // 技能条跟着每 0.4 秒一次的状态帧更新，等它收到饱食度。
        yield return Delay(.4f);
        Check("magician HUD flags insufficient hunger", SkillDisplays(NativeHud.Line(RoleRuntime.Sheet, "magician.hungry")));
        rat.HungerAmountVar.Value = 1;
        RoleRuntime.Press(RoleRuntime.Of(Job.Magician));
        yield return Delay(.3f);
        Check("swapper exchanges cell without opening door", !rat.IsInCage() && Exercises.Trapped == 1 && !door.IsOpenVar.Value);
        Check("swapper pays 15 percent and cools down", Mathf.Abs(rat.HungerAmountVar.Value - .85f) < .001f && Jobs.State(rat).Wait > 19);
        var swappedIn = Exercises.Mice.Single(m => m.IsInCage());
        Check("twenty seconds is the only personal cooldown", Jobs.State(rat).Cooldown == 20);
        RoleRuntime.Press(RoleRuntime.Of(Job.Magician));
        Check("no second charge on repeat", swappedIn.IsInCage() &&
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
            RoleRuntime.Press(RoleRuntime.Of(Job.Magician));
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
            RoleRuntime.Press(RoleRuntime.Of(Job.Magician));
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
        yield return CheckV17("v17");
        Check("reset", Jobs.State(rat).Wait == 0 && !rat.IsHeldByChef && !rat.IsInCage() && rat.IsControlled);
        yield return CheckWildcard(rat);
        yield return CheckCageSkills(rat);
        yield return CheckCagedSpirit(rat, chef);
        yield return CheckPuppeteer(rat, chef);
        yield return CheckHunters();
        yield return CheckVessel(rat);
        yield return KitchenChecks();
    }

    private static void MoveGhost(GhostController ghost, Vector3 point) =>
        ghost.TeleportTo(point, ghost.FirstPersonCameraPosition.rotation);
}
