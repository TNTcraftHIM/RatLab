using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckSentry()
    {
        var previous = Session.Style;
        var move = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            yield return CheckSentryAlarm();
            yield return CheckSentryTurn();
            yield return CheckSentryHands();
            yield return CheckSentryPreview();
        }
        finally
        {
            DrillInput.Move = move;
            Session.Style = previous;
            Room.Select(Course.Sprint);
        }
    }

    private static IEnumerator CheckSentryAlarm()
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var text = new RatLab.API.TextTable(typeof(NativeHud), "hud");
        Room.StartHunters(ChefStyle.Scarecrow);
        Exercises.PrepareSentryLane();
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        ulong owner = chef.OwnerClientId;
        float glimpse = Mathf.Min(.2f, (float)Sentry.Seconds * .4f);
        double Now() => chef.NetworkManager.ServerTime.Time;
        bool Watching() => Jobs.State(rat).Cue == Cue.Watched;
        string Feedback() => SentryFeedback(screen);

        yield return Delay(.55f);
        var home = chef.CharacterController.transform.position;
        var front = rat.CharacterController.transform.position;
        var side = new Vector3(home.x, front.y, home.z + .85f);
        var away = home + Vector3.right * 1.8f + Vector3.forward * .26f;
        var gaze = Quaternion.LookRotation(home + Vector3.up * .28f - front);
        int Pins() => SentryPins(screen);
        Check("sentry starts on the empty listening lane", chef.IsControlled && RatStatus.CanLocate(rat) &&
            HunterShift() && FieldEffects.ChefDouble && GameManager.instance.ChefControllers.Count == 1);
        var robot = FieldEffects.ChefDouble;
        if (!robot)
            yield break;
        Check("robot starts at the chef's exact position", Vector3.Distance(robot.position, home) < .01f);
        CheckScarecrowModel(chef);
        chef.TeleportTo(away, Quaternion.LookRotation(home - away));
        chef.CameraPositionTransform.localRotation = Quaternion.Euler(7, 0, 0);
        yield return Delay(glimpse);
        var flash = Jobs.State(rat);
        Room.Trace($"Sentry glimpse cue={flash.Cue} target={Sentry.Target} robot={robot.position:F2} front={front:F2}");
        rat.TeleportTo(side, gaze);
        yield return Delay(.2f);
        Check("brief exposure leaves no warning or alarm", flash.Cue == Cue.Watched && !Watching() && Pins() == 0);

        // 用窄围栏限制绕行，隔墙和拆墙时保持同一只鼠、同一位置、同一朝向。
        var wall = new GameObject("Practice sentry wall");
        try
        {
            var position = robot.position;
            var forward = robot.forward;
            // 复现旧视锥在脚前 2.04 米丢鼠的情况。拆墙前后都保持这个距离。
            front = position + forward * 2.04f;
            front.y = rat.CharacterController.transform.position.y;
            wall.transform.SetPositionAndRotation(position + Vector3.up * .6f, robot.rotation);
            float width = chef.CharacterController.bounds.extents.x + .22f;
            BoxCollider Fence(Vector3 direction)
            {
                var face = wall.AddComponent<BoxCollider>();
                face.center = direction * width;
                face.size = direction.x == 0 ? new Vector3(2 * width, 3f, .06f) : new Vector3(.06f, 3f, 2 * width);
                return face;
            }
            var box = Fence(Vector3.forward);
            Fence(Vector3.back);
            Fence(Vector3.right);
            Fence(Vector3.left);
            rat.TeleportTo(front, gaze);
            Physics.SyncTransforms();
            var eye = position + Vector3.up * (chef.HeadTransform.position.y - chef.CharacterController.transform.position.y);
            bool blocked = Physics.Linecast(eye, rat.CharacterController.bounds.center, out var hit,
                LayerMask.GetMask("Default"), QueryTriggerInteraction.Ignore) && hit.collider == box;
            bool warned = false;
            double end = Now() + Sentry.Seconds + .2;
            float limit = Time.unscaledTime + 4f;
            while (Now() < end && Time.unscaledTime < limit)
            {
                warned |= Watching() || Sentry.Target.HasValue || Pins() != 0;
                yield return null;
            }
            Check("solid wall blocks the full exposure including the previous deadline",
                blocked && !warned && Now() >= end && Now() > flash.CueUntil && Pins() == 0 &&
                robot && Vector3.Distance(position, robot.position) < .05f && Vector3.Angle(forward, robot.forward) < 1);
        }
        finally
        {
            wall.SetActive(false);
            Object.Destroy(wall);
            Physics.SyncTransforms();
        }

        double clear = Now();
        Exercises.SwitchSide();
        yield return Delay(glimpse);
        var warning = Jobs.State(rat);
        float gap = LayoutDrills.Flat(robot.position - rat.CharacterController.transform.position).magnitude;
        Room.Trace($"Sentry clear gap={gap:F3} cue={warning.Cue} target={Sentry.Target} forward={robot.forward:F2}");
        Check("only the exposed mouse receives a fresh full warning", rat.IsControlled && chef.OwnerClientId == owner &&
            Mathf.Abs(gap - 2.04f) < .05f && warning.Cue == Cue.Watched && warning.CueUntil >= clear + Sentry.Seconds - .001 &&
            warning.CueUntil <= clear + Sentry.Seconds + .2 &&
            warning.CueUntil > Now() && Jobs.State(chef).Cue == Cue.None &&
            Exercises.Mice.Skip(1).All(other => Jobs.State(other).Cue == Cue.None));
        Check("the exposed mouse sees its countdown before the alarm", LocalView.TryGetActorFrame(rat, out var local) &&
            local.Cue == Cue.Watched && Feedback().StartsWith(text["sentry.watched"].Split('{')[0],
                System.StringComparison.Ordinal) && Pins() == 0);
        Snapshot("sentry-warning");
        Exercises.SwitchSide();
        float timeout = Time.unscaledTime + (float)Sentry.Seconds + 1.5f;
        // 离屏渲染可能耗掉几个采样周期。若房主重启了计时，按实际下发的最后一个截止点验收。
        double due = warning.CueUntil;
        while (Watching() && Time.unscaledTime < timeout)
        {
            due = Jobs.State(rat).CueUntil;
            yield return null;
        }
        double alarm = Now();
        var point = robot.position;
        yield return Delay(.15f);
        Room.Trace($"Sentry home={home:F2} front={front:F2} robot={point:F2} clear={clear:F3} due={due:F3} alarm={alarm:F3}");
        Check("alarm clears the watched mouse and marks only the robot's current position for the chef", chef.IsControlled &&
            chef.OwnerClientId == owner && alarm >= due - .001 && alarm <= due + .2 && !Watching() &&
            Vector3.Distance(point, home) > .15f && Vector3.Distance(point, front) > 1f &&
            Pins() == 1 && SentryPins(screen, point) == 1 && Feedback() == text["sentry.alert"] && Jobs.State(chef).Cue == Cue.None);
        CheckAlertEyes(chef);
        Snapshot("sentry-alert");
        // 红眼只结束报警，追逐仍要追上离开原地的鼠，不能锁死上次标记的位置。
        var farther = front + Vector3.right * 1.2f;
        rat.TeleportTo(farther, gaze);
        yield return Delay(.8f);
        Check("the alerted robot closes on a moving target without moving the original alarm", robot &&
            Vector3.Distance(robot.position, point) > .5f && Sentry.Target.HasValue && !Watching() &&
            LayoutDrills.Flat(farther - robot.position).magnitude is > 2f and < 2.55f &&
            SentryPins(screen, point) == 1 && !chef.HeldRat && !rat.IsHeldByChef);
        yield return Delay(1.35f);
        Check("the same sentry stays silent while the mouse remains in sight", robot && Sentry.Target.HasValue &&
            !Watching() && Pins() == 0 && Feedback() != text["sentry.alert"]);
        CheckAlertEyes(chef);
    }

    private static int SentryPins(GameScreen screen, Vector3? point = null) =>
        screen.AlertMessageElements.Count(p => p && p.isActiveAndEnabled && string.IsNullOrEmpty(p.Id) &&
            (!point.HasValue || Vector3.Distance(p.WorldPos, point.Value) < .1f));

    private static string SentryFeedback(GameScreen screen)
    {
        var label = screen.transform.Find("Skill feedback/Feedback")?.GetComponentInChildren<TMPro.TextMeshProUGUI>();
        return label && label.isActiveAndEnabled ? label.text : "";
    }

    private static IEnumerator CheckSentryTurn()
    {
        Room.StartHunters(ChefStyle.Scarecrow);
        Exercises.PrepareSentryLane();
        yield return Delay(.55f);
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var text = new RatLab.API.TextTable(typeof(NativeHud), "hud");
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        bool Watching() => Jobs.State(rat).Cue == Cue.Watched;
        var origin = chef.CharacterController.transform.position;
        var front = rat.CharacterController.transform.position;
        var lane = LayoutDrills.Flat(front - origin).normalized;
        var across = Quaternion.Euler(0, -90, 0) * lane;
        Exercises.PlaceChef(origin, across, 0);
        Check("a new sentry spawns looking across the lane", HunterShift() && FieldEffects.ChefDouble &&
            Vector3.Angle(FieldEffects.ChefDouble.forward, lane) > 85f);
        var robot = FieldEffects.ChefDouble;
        if (!robot)
            yield break;

        // 鼠始终站在原地、真人背对它。仅机器厨师因障碍转向后才有视线。
        var away = origin + Vector3.right * 1.8f + Vector3.forward * .26f;
        Exercises.PlaceChef(away, -lane, 0);
        var wall = new GameObject("Practice sentry turn");
        try
        {
            wall.transform.SetPositionAndRotation(origin + across * (chef.CharacterController.bounds.extents.x + .2f) +
                Vector3.up * .6f, Quaternion.LookRotation(across));
            wall.AddComponent<BoxCollider>().size = new Vector3(3, 3, .06f);
            Physics.SyncTransforms();
            yield return Delay(.1f);
            Check("the stationary mouse beside the original view gets no early warning", !Watching() &&
                !Sentry.Target.HasValue && SentryPins(screen) == 0);
            float limit = Time.unscaledTime + 2f;
            while (robot && !Watching() && Time.unscaledTime < limit)
                yield return null;
            Check("turning past the wall acquires that same mouse", robot && Watching() && Sentry.Target.HasValue &&
                Vector3.Angle(robot.forward, across) > 30f && Vector3.Angle(robot.forward, lane) < 60f &&
                LayoutDrills.Flat(front - rat.CharacterController.transform.position).magnitude < .05f &&
                Vector3.Dot(robot.position - origin, across) < .15f);
            double due = Jobs.State(rat).CueUntil;
            while (robot && LayoutDrills.Flat(robot.position - origin).magnitude < .22f && Watching() &&
                chef.NetworkManager.ServerTime.Time < due - .08 && Time.unscaledTime < limit)
                yield return null;
        }
        finally
        {
            wall.SetActive(false);
            Object.Destroy(wall);
            Physics.SyncTransforms();
        }
        if (!robot)
        {
            Check("the robot survives turning", false);
            yield break;
        }
        var anchor = robot.position;
        CheckSentryTravel(origin, chef);
        Check("recall immediately cancels the current warning", Watching() && HunterShift() &&
            Recall.Pending(chef.NetworkObjectId) && !Watching() && !Sentry.Target.HasValue && !Room.TryChefSkill());
        yield return Delay(Mathf.Max(Recall.Windup, (float)Sentry.Seconds) + .35f);
        Check("recall lands where the robot stopped and leaves no delayed warning or grab", !robot &&
            !FieldEffects.ChefDouble && !Watching() && !Recall.Pending(chef.NetworkObjectId) &&
            SentryPins(screen) == 0 && SentryFeedback(screen) != text["sentry.alert"] &&
            Vector3.Distance(chef.CharacterController.transform.position, anchor) < .12f &&
            !chef.HeldRat && !rat.IsHeldByChef && Jobs.State(chef).GripLock == 0);
    }

    private static IEnumerator CheckSentryHands()
    {
        Room.StartHunters(ChefStyle.Scarecrow);
        Exercises.PrepareSentryLane();
        yield return Delay(.55f);
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var text = new RatLab.API.TextTable(typeof(NativeHud), "hud");
        var home = chef.CharacterController.transform.position;
        var front = rat.CharacterController.transform.position;
        var side = new Vector3(home.x, front.y, home.z + .85f);
        var gaze = Quaternion.LookRotation(home + Vector3.up * .28f - front);
        rat.TeleportTo(side, gaze);
        Check("sentry starts without a visible target", HunterShift() && FieldEffects.ChefDouble);
        var robot = FieldEffects.ChefDouble;
        if (!robot)
            yield break;
        var heading = robot.forward;
        Exercises.GiveCheese();
        var cheese = chef.HeldObject;
        yield return Delay(.12f);
        Check("a real item prevents both local and host recall without spending the robot", cheese &&
            cheese.ItemId == "cheese" && cheese.HeldBy == chef && !HunterShift() && !Room.TryChefSkill() &&
            !Recall.Pending(chef.NetworkObjectId) && FieldEffects.ChefDouble == robot);
        if (!robot)
            yield break;
        yield return CheckSentryWalk(robot, chef);
        Check("the robot patrols ahead while its owner carries cheese", robot && chef.HeldObject == cheese &&
            !Sentry.Target.HasValue && Jobs.State(rat).Cue == Cue.None && Vector3.Dot(robot.position - home, heading) > .3f);
        if (cheese && cheese.HeldBy == chef)
            cheese.Drop(chef);

        // 抱走旁边的陪练，原目标仍有完整预警、追逐和一次红眼。抱鼠不能折返。
        var other = Exercises.Mice[1];
        other.TeleportTo(side, gaze);
        rat.TeleportTo(front + Vector3.right * 1.1f, gaze);
        yield return Delay(.14f);
        var grip = other.GetComponentInChildren<RatPickupInteractable>();
        var warning = Jobs.State(rat);
        Check("the observer still watches only the runner", warning.Cue == Cue.Watched && Jobs.State(other).Cue == Cue.None);
        grip.PickUpRatServerRpc(new(other), new(chef));
        yield return Delay(.15f);
        Check("holding another mouse preserves the warning but denies recall", chef.HeldRat == other &&
            RatStatus.CanLocate(rat) && FieldEffects.ChefDouble == robot && Jobs.State(rat).Cue == Cue.Watched &&
            Jobs.State(rat).CueUntil == warning.CueUntil && !HunterShift() && !Room.TryChefSkill());
        yield return Delay((float)Sentry.Seconds);
        Check("the occupied chef receives one alarm while the runner stays free", robot && chef.HeldRat == other &&
            Jobs.State(rat).Cue == Cue.None && !rat.IsHeldByChef && SentryPins(screen, robot.position) == 1 &&
            SentryFeedback(screen) == text["sentry.alert"]);
        CheckAlertEyes(chef);
        if (chef.HeldRat == other)
            grip.DropRatServerRpc(new(other), new(chef));
        yield return Delay(2.15f);
        Check("dropping the passenger never repeats the alarm and makes recall available", robot &&
            !chef.HeldRat && !other.IsHeldByChef && Jobs.State(rat).Cue == Cue.None && SentryPins(screen) == 0 &&
            SentryFeedback(screen) != text["sentry.alert"] && HunterShift() && Recall.Pending(chef.NetworkObjectId));
        var before = chef.CharacterController.transform.position;
        Exercises.GiveCheese();
        yield return Delay(Recall.Windup + .2f);
        Check("picking up an item during recall cancels landing and retires the robot", chef.HeldObject &&
            !robot && !FieldEffects.ChefDouble && !Recall.Pending(chef.NetworkObjectId) && !Sentry.Target.HasValue &&
            Vector3.Distance(chef.CharacterController.transform.position, before) < .12f && Jobs.State(chef).Wait > 0);
    }

    private static IEnumerator CheckSentryPreview()
    {
        Room.StartHunters(ChefStyle.Scarecrow);
        yield return Delay(.45f);
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        double Now() => chef.NetworkManager.ServerTime.Time;
        bool Glowing()
        {
            var glow = screen.GetComponentInChildren<ScoutAlert>();
            return glow && glow.isActiveAndEnabled && glow.canvasRenderer.GetAlpha() > .01f;
        }
        double placed = Now();
        Room.Assist(Key.Y);
        var robot = FieldEffects.ChefDouble;
        yield return Delay(.22f);
        Room.Trace($"Sentry preview target={Sentry.Target} cue={Jobs.State(rat).Cue} glow={Glowing()} trapped={Exercises.Trapped}");
        Check("one Y press starts a live preview with only the scout exposed", robot && rat.IsControlled &&
            !chef.IsControlled && Jobs.State(rat) is { Job: Job.Scout, Cue: Cue.Watched } && !Glowing() &&
            Exercises.Mice.Skip(1).All(other => !RatStatus.CanLocate(other)));
        if (!robot)
            yield break;
        rat.TauntServerRpc();
        yield return Delay(.48f);
        bool marked = OutlineCovers(chef, robot);
        Room.Trace($"Sentry scouting target={Sentry.Target} active={LocalView.Scouting(rat)} glow={Glowing()} marked={marked} pins={SentryPins(screen)}");
        Check("scouting marks the real chef alone while the robot still sees the mouse", Sentry.Target.HasValue &&
            LocalView.Scouting(rat) && !Glowing() && marked && SentryPins(screen) == 0);
        Snapshot("sentry-scout");
        rat.TauntServerRpc();

        // 静音验收只读原版心跳参数的距离选择，保留真人和机器各自在近处的两种情况。
        var distance = AccessTools.Method(typeof(BreathAudio), "Distance");
        float Heard(float real) => (float)distance.Invoke(null, new object[] { real });
        var body = rat.CharacterController.transform;
        float Real() => Vector3.Distance(body.position, chef.CharacterController.transform.position);
        float Fake() => Vector3.Distance(body.position, robot.position);
        Check("a closer robot contributes to the heartbeat", Real() > Fake() &&
            Mathf.Abs(Heard(Real()) - Fake()) < .01f);
        var home = chef.CharacterController.transform.position;
        var near = Vector3.Lerp(home, body.position, .45f);
        near.y = home.y;
        Exercises.PlaceChef(near, body.position - near, 40f);
        yield return Delay(.38f);
        Room.Trace($"Sentry proximity real={Real():F2} robot={Fake():F2} heard={Heard(Real()):F2} glow={Glowing()} eye={chef.CameraPositionTransform.forward:F2}");
        Check("a closer real chef still drives the heartbeat and the scout edge", !ScoutVision.Image && Glowing() &&
            Real() < Fake() && Mathf.Abs(Heard(Real()) - Real()) < .01f);
        Exercises.PlaceChef(home, home - body.position, 0);

        // 按住前进键穿过机器人，逐个物理帧检查是否被抓，不能只看终点的持物状态。
        var forward = LayoutDrills.Flat(robot.position - body.position).normalized;
        float closest = float.PositiveInfinity;
        bool grabbed = false, passed = false;
        float end = Time.unscaledTime + 3f;
        var step = new WaitForFixedUpdate();
        DrillInput.Move = Vector2.up;
        while (robot && !passed && Time.unscaledTime < end)
        {
            yield return step;
            if (!robot)
                break;
            var delta = LayoutDrills.Flat(body.position - robot.position);
            grabbed |= rat.IsHeldByChef || chef.HeldRat;
            closest = Mathf.Min(closest, delta.magnitude);
            passed = Vector3.Dot(delta, forward) > .45f;
        }
        DrillInput.Move = Vector2.zero;
        Room.Trace($"Sentry pass closest={closest:F3} grabbed={grabbed} passed={passed}");
        Check("the controlled mouse walks right through the robot without a grab", passed && closest < .2f &&
            !grabbed && rat.IsControlled && rat.CanControlCharacter() && !rat.IsStunnedOrDead());
        end = Time.unscaledTime + Balance.ScarecrowSeconds + 1f;
        while (robot && Now() < placed + Balance.ScarecrowSeconds - .18 && Time.unscaledTime < end)
            yield return null;
        Check("the robot survives until its original ten-second deadline", robot && !rat.IsHeldByChef &&
            FieldEffects.ChefDouble == robot && Now() >= placed + 9.8);
        yield return Delay(.45f);
        Check("expiry clears the model, target, warning and heartbeat contribution", !robot && !FieldEffects.ChefDouble &&
            !Sentry.Target.HasValue && Jobs.State(rat).Cue == Cue.None && Heard(50f) == 50f && !Recall.Pending(chef.NetworkObjectId));
        Room.Assist(Key.Y);
        yield return Delay(.2f);
        Check("Y returns control without reviving an expired robot", chef.IsControlled && !rat.IsControlled &&
            !HunterShift() && !Room.TryChefSkill() && Jobs.State(chef).Wait > 0 && !FieldEffects.ChefDouble);
    }
}
