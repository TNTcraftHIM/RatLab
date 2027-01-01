using System.Collections;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckSentry()
    {
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var previous = Session.Style;
        var move = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            yield return CheckSentryAlarm();
            yield return CheckSentryReturn();
            yield return CheckSentryTurn();
            yield return CheckSentryHands();
            yield return CheckSentryPreview();
            yield return CheckSentryOutline();
        }
        finally
        {
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            DrillInput.Move = move;
            Session.Style = previous;
            Room.Select(Course.Sprint);
        }
    }

    private static IEnumerator CheckSentryAlarm()
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var text = NativeHud.Text;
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
        Check("the robot pursues the visible mouse before it can grab or sound an alarm",
            flash.Cue == Cue.Watched && Now() < flash.CueUntil && Sentry.Target.HasValue &&
            LayoutDrills.Flat(robot.position - front).magnitude < LayoutDrills.Flat(home - front).magnitude - .1f &&
            !Sentry.Holding && Pins() == 0 && SentryNotices(screen) == 0);
        rat.TeleportTo(side, gaze);
        yield return Delay(.2f);
        Check("brief exposure leaves no warning or alarm", flash.Cue == Cue.Watched && !Watching() && Pins() == 0);

        // 用窄围栏限制绕行，隔墙和拆墙时保持同一只鼠、同一位置、同一朝向。
        var wall = new GameObject("Practice sentry wall");
        double due = 0;
        try
        {
            var position = robot.position;
            var forward = robot.forward;
            // 先挡住视线，再把围栏降到脚踝。鼠仍在原地，能看见但够不着。
            front = position + forward * (chef.Bot.InteractDistance + .62f);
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
            float foot = chef.CharacterController.bounds.min.y;
            foreach (var fence in wall.GetComponents<BoxCollider>())
            {
                var center = fence.center;
                center.y = foot + .18f - wall.transform.position.y;
                fence.center = center;
                var size = fence.size;
                size.y = .36f;
                fence.size = size;
            }
            Physics.SyncTransforms();
            double clear = Now();
            Exercises.SwitchSide();
            yield return Delay(glimpse);
            var warning = Jobs.State(rat);
            float gap = LayoutDrills.Flat(robot.position - rat.CharacterController.transform.position).magnitude;
            Room.Trace($"Sentry clear gap={gap:F3} reach={chef.Bot.InteractDistance:F3} cue={warning.Cue} target={Sentry.Target} eye={eye:F3}");
            Check("only the exposed mouse receives a fresh full warning", rat.IsControlled && chef.OwnerClientId == owner &&
                gap > chef.Bot.InteractDistance && warning.Cue == Cue.Watched &&
                warning.CueUntil >= clear + Sentry.Seconds - .001 && warning.CueUntil <= clear + Sentry.Seconds + .2 &&
                warning.CueUntil > Now() && Jobs.State(chef).Cue == Cue.None &&
                Exercises.Mice.Skip(1).All(other => Jobs.State(other).Cue == Cue.None));
            Check("the exposed mouse sees the chase warning without a countdown", LocalView.TryGetActorFrame(rat, out var local) &&
                local.Cue == Cue.Watched && Feedback() == text["sentry.chasing"] && Pins() == 0 && SentryNotices(screen) == 0);
            Snapshot("sentry-warning");
            // 离屏截图可能跨过连续采样间隔，以最后一次房主下发的截止时间为准。
            limit = Time.unscaledTime + (float)Sentry.Seconds + 2;
            due = warning.CueUntil;
            do
            {
                yield return null;
                if (Watching())
                    due = Jobs.State(rat).CueUntil;
            } while (Watching() && Now() < due + .12 && Time.unscaledTime < limit);
            Check("outside arm's reach the mouse still sees the chase warning after the full exposure", robot && Watching() &&
                Now() >= due && Sentry.Target.HasValue && !Sentry.Holding && Feedback() == text["sentry.chasing"] &&
                Pins() == 0 && SentryNotices(screen) == 0 &&
                LayoutDrills.Flat(robot.position - rat.CharacterController.transform.position).magnitude > chef.Bot.InteractDistance);
            Room.Assist(Key.Y);
            yield return Delay(.15f);
            Check("the Warden gets no alarm while the robot cannot reach the mouse", chef.IsControlled &&
                Watching() && !Sentry.Holding && Pins() == 0 && SentryNotices(screen) == 0 && Feedback() == "");
        }
        finally
        {
            wall.SetActive(false);
            Object.Destroy(wall);
            Physics.SyncTransforms();
        }
        yield return WaitForSentry(chef, rat, robot);
        if (!robot || !Sentry.Held(rat))
            yield break;
        var point = robot.position;
        var hand = FieldEffects.WardenHand(chef.NetworkObjectId);
        yield return Delay(.15f);
        string take = text.Format("sentry.take", HudArt.Binding("Interact_Use"));
        Check("one native notice and pin mark the catch within arm's reach", chef.IsControlled &&
            chef.OwnerClientId == owner && Now() >= due && !Watching() && !Sentry.Target.HasValue &&
            Vector3.Distance(point, home) > .15f && LayoutDrills.Flat(point - front).magnitude <= chef.Bot.InteractDistance &&
            Pins() == 1 && SentryPins(screen, point) == 1 && SentryNotices(screen) == 1 && Feedback() == "" &&
            Jobs.State(chef).Cue == Cue.None && HunterLabel(take));
        CheckAlertEyes(chef);
        Check("standing in front of the robot the warden sees its model and red eyes, with no outline", !ScoutVision.Image);
        Snapshot("sentry-alert");

        var grip = rat.GetComponentInChildren<RatPickupInteractable>();
        // 真人仍在机器人身后，过远或未对准时，迟到的抓取请求不能接手。
        grip.PickUpRatServerRpc(new(rat), new(chef));
        Check("the chef cannot take the mouse from across the lane", Sentry.Held(rat) && !chef.IsHoldingItem &&
            !rat.IsHeldByChef && Exercises.Mice.Skip(1).All(other => !Sentry.Held(other)));
        Room.Assist(Key.Y);
        DrillInput.Move = Vector2.up;
        yield return Delay(.35f);
        DrillInput.Move = Vector2.zero;
        var animator = robot.GetComponentInChildren<Animator>();
        Check("the robot stops and holds one live mouse at the wrist while movement is pressed", rat.IsControlled &&
            Sentry.Held(rat) && !rat.IsStunnedOrDead() && hand && Vector3.Distance(point, robot.position) < .01f &&
            Vector3.Distance(rat.CharacterController.transform.position, hand.position) < .025f &&
            Vector3.Distance(rat.AllVisuals.position, hand.position) < .025f &&
            animator && animator.GetFloat("Speed") == 0 && animator.GetFloat("ForwardSpeed") == 0 &&
            rat.Velocity == Vector3.zero && !Jobs.Use(rat) && HunterLabel(text["sentry.held"]));
        Snapshot("sentry-held");
        Room.Assist(Key.Y);
        yield return Delay(.2f);

        // 用真实 E 和原版准星。只移动真人与视线，不改候选、被扣鼠坐标或任一端的持有关系。
        var target = rat.CharacterController.bounds.center;
        var near = target + robot.forward * 1.10f;
        near.y = home.y;
        Exercises.PlaceChef(near, target - near, 35f);
        yield return Delay(.32f);
        float timeout = Time.unscaledTime + 1.5f;
        while (robot && !chef.PossibleInteractables.Contains(grip) && Time.unscaledTime < timeout)
        {
            Exercises.AimAtPrint(rat.CharacterController.bounds.center);
            yield return null;
        }
        Room.Trace($"Sentry E candidate={chef.PossibleInteractables.Contains(grip)} owner={chef.IsControlled} " +
            $"eye={chef.CameraPositionTransform.position:F3} forward={chef.CameraPositionTransform.forward:F3} " +
            $"reach={chef.MaxGrabDistance:F2} target={target:F3} hand={(hand ? hand.position : Vector3.zero):F3}");
        Check("only the near chef sees a native pickup for the waiting mouse", chef.IsControlled && !chef.IsHoldingItem &&
            Sentry.Held(rat) && chef.PossibleInteractables.Contains(grip) && HunterLabel(take));
        Snapshot("sentry-take");
        yield return HubKey(Key.E);
        yield return Delay(.18f);
        Check("a fresh E delivers the same live mouse through both native hand references", chef.HeldRat == rat &&
            rat.IsHeldByChef && rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef &&
            !Sentry.Holding && !FieldEffects.ChefDouble && !robot && !HunterLabel(take) &&
            !Recall.Pending(chef.NetworkObjectId) && Jobs.State(chef).Wait > 0);
        Check("the outline goes with the robot once the rat is taken", !ScoutVision.Image);
        Snapshot("sentry-taken");
    }

    private static IEnumerator CheckSentryReturn()
    {
        Room.StartHunters(ChefStyle.Scarecrow);
        Exercises.PrepareSentryLane();
        yield return Delay(.55f);
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var other = Exercises.Mice[1];
        var home = chef.CharacterController.transform.position;
        var side = new Vector3(home.x, rat.CharacterController.transform.position.y, home.z + .85f);
        Check("the chef sends a fresh robot down the lane", chef.IsControlled && !chef.IsHoldingItem &&
            HunterShift() && FieldEffects.ChefDouble);
        var robot = FieldEffects.ChefDouble;
        if (!robot)
            yield break;
        yield return WaitForSentry(chef, rat, robot);
        if (!robot || !Sentry.Held(rat))
            yield break;
        var anchor = robot.position;
        // 放出另一只陪练，真人背对机器。只按折返，不对准鼠也不按 E。
        other.TeleportTo(side, Quaternion.identity);
        Exercises.PlaceChef(home, home - anchor, 0);
        yield return Delay(.2f);
        Check("return starts facing away with the same captive and a second free mouse", RatStatus.CanLocate(other) &&
            Sentry.Held(rat) && !Sentry.Held(other) && !chef.HeldRat && HunterShift() && Recall.Pending(chef.NetworkObjectId));
        yield return Delay(Recall.Windup + .2f);
        Check("landing directly transfers the captive to both native hand references without E", !robot &&
            !FieldEffects.ChefDouble && !Sentry.Holding && !Recall.Pending(chef.NetworkObjectId) &&
            Vector3.Distance(chef.CharacterController.transform.position, anchor) < .12f &&
            chef.HeldRat == rat && rat.IsHeldByChef && rat.HeldByVar.Value.TryGet(out ChefController holder) &&
            holder == chef && Exercises.Mice.Skip(1).All(mouse => !mouse.IsHeldByChef) &&
            Jobs.State(chef).GripLock == 0 && Jobs.State(chef).Wait > 0);
        Snapshot("sentry-return-taken");
    }

    // 守望者隔着墙也看得到自己的机器厨师：和侦察看厨师同一张遮罩、同一种蓝。只画给派出它的人，
    // 只在它整个被挡住时画，机器一撤就收掉。站在眼前不画、红眼看得见，在抓鼠报警那一段里查。
    private static IEnumerator CheckSentryOutline()
    {
        Room.StartHunters(ChefStyle.Scarecrow);
        Exercises.PrepareSentryLane();
        yield return Delay(.55f);
        var chef = Exercises.Chef;
        // 书柜两侧，和侦察隔墙检查用的是同一处。
        Vector3 near = new(-8.3f, 1.25f, -2.7f), far = new(-3.65f, 1.25f, -2.7f);
        Exercises.PlaceChef(far, near - far, 0);
        yield return Delay(.3f);
        Check("no outline before the robot is sent", chef.IsControlled && !FieldEffects.ChefDouble && !ScoutVision.Image);
        Check("the warden sends a robot behind the bookcase", HunterShift() && FieldEffects.ChefDouble);
        var robot = FieldEffects.ChefDouble;
        if (!robot)
            yield break;
        var camera = GameCamera.instance.Cam;
        // 和插件里同一条规矩：头、胸、脚三条线全被挡住才算挡住。
        bool Hidden() => new[] { .85f, .2f, -1f }.All(height => Physics.Linecast(camera.transform.position,
            robot.position + Vector3.up * height, FieldEffects.Walls, QueryTriggerInteraction.Ignore));
        yield return Delay(.3f);
        Check("no outline while the robot walks off in plain view", !Hidden() && !ScoutVision.Image);

        Exercises.PlaceChef(near, far - near, 0);
        GameCamera.instance.HardsetPosition();
        yield return Delay(.45f);
        Check("the warden sees its robot through a solid bookcase in scout blue", Hidden() && WardenOutline(robot));
        Snapshot("warden-wall");

        // 换到鼠这边：机器还在，鼠看不到轮廓。
        Exercises.SwitchSide();
        yield return Delay(.3f);
        Check("a rat does not see the warden's robot outline", !chef.IsControlled && FieldEffects.ChefDouble && !ScoutVision.Image);
        Exercises.SwitchSide();
        yield return Delay(.2f);

        // 每帧多花多少：只量本机打三条线和重画这一张遮罩的耗时，不含显卡。只记不判，机器忙的时候数会飘。
        var watch = new System.Diagnostics.Stopwatch();
        double spent = 0;
        int frames = 0, drawn = 0;
        for (; frames < 120 && robot; frames++)
        {
            yield return null;
            watch.Restart();
            ScoutVision.ShowMachine(robot);
            watch.Stop();
            spent += watch.Elapsed.TotalMilliseconds;
            if (ScoutVision.Image)
                drawn++;
        }
        Room.Trace($"Warden outline cost frames={frames} drawn={drawn} mean={spent / Mathf.Max(1, frames):F4} ms");

        FieldEffects.DismissWarden(chef.NetworkObjectId);
        yield return null;
        yield return null;
        Check("the outline goes as soon as the robot is dismissed", chef.IsControlled && !FieldEffects.ChefDouble && !ScoutVision.Image);
        Snapshot("warden-gone");
    }

    // 遮罩用侦察看厨师的蓝，机器厨师胸口的位置有墨。
    private static bool WardenOutline(Transform robot)
    {
        var image = ScoutVision.Image;
        if (!robot || !image || !image.isActiveAndEnabled || image.color is not { r: < .5f, g: > .7f, b: > .8f })
            return false;
        var mask = (RenderTexture)image.texture;
        var saved = RenderTexture.active;
        RenderTexture.active = mask;
        var tex = new Texture2D(mask.width, mask.height, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, tex.width, tex.height), 0, 0);
        RenderTexture.active = saved;
        // 机器的挂点在身体中心，胸口再往上一点。
        var point = GameCamera.instance.Cam.WorldToViewportPoint(robot.position + Vector3.up * .2f);
        int count = tex.GetPixels32().Count(pixel => pixel.a > 128);
        bool chest = point.z > 0 && point.x is > 0 and < 1 && point.y is > 0 and < 1 && tex.GetPixelBilinear(point.x, point.y).a > .5f;
        Object.Destroy(tex);
        Room.Trace($"Warden outline pixels={count} chest={chest} view={point:F2}");
        return chest && count > 500;
    }

    private static IEnumerator WaitForSentry(ChefController chef, RatController rat, Transform robot)
    {
        float limit = Time.unscaledTime + 3.5f;
        while (robot && !Sentry.Holding && Time.unscaledTime < limit)
            yield return null;
        var hand = FieldEffects.WardenHand(chef.NetworkObjectId);
        Room.Trace($"Sentry hold={Sentry.Held(rat)} reach={chef.Bot.InteractDistance:F3} " +
            $"eyeHeight={chef.HeadTransform.position.y - chef.CharacterController.transform.position.y:F3} " +
            $"robot={(robot ? robot.position : Vector3.zero):F3} hand={(hand ? hand.position : Vector3.zero):F3} mouse={rat.CharacterController.transform.position:F3} " +
            $"cue={Jobs.State(rat).Cue} target={Sentry.Target} time={chef.NetworkManager.ServerTime.Time:F3}");
        Check("the robot reaches and holds the intended mouse without giving it to the chef", robot && hand &&
            Sentry.Held(rat) && !rat.IsHeldByChef && chef.HeldRat != rat && !Sentry.Target.HasValue);
    }

    private static int SentryPins(GameScreen screen, Vector3? point = null) =>
        screen.AlertMessageElements.Count(p => p && p.isActiveAndEnabled && string.IsNullOrEmpty(p.Id) &&
            (!point.HasValue || Vector3.Distance(p.WorldPos, point.Value) < .1f));

    private static int SentryNotices(GameScreen screen) =>
        screen.GameMessageParent.GetComponentsInChildren<GameMessageElement>().Count(item =>
            item.MessageText.isActiveAndEnabled && item.MessageText.text == NativeHud.Text["sentry.alert"]);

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
            SentryPins(screen) == 0 && SentryNotices(screen) == 0 && SentryFeedback(screen) == "" &&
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
        yield return WaitForSentry(chef, rat, robot);
        if (!robot || !Sentry.Holding)
            yield break;
        yield return Delay(.12f);
        Check("one robot hold can coexist with another mouse in the chef's hand", Sentry.Held(rat) && chef.HeldRat == other &&
            Jobs.State(rat).Cue == Cue.None && !rat.IsHeldByChef && SentryPins(screen, robot.position) == 1 &&
            SentryNotices(screen) == 1 && SentryFeedback(screen) == "");
        CheckAlertEyes(chef);
        if (chef.HeldRat == other)
            grip.DropRatServerRpc(new(other), new(chef));
        yield return Delay(2.15f);
        Check("dropping the passenger never repeats the alarm and makes recall available", robot &&
            Sentry.Held(rat) && !chef.HeldRat && !other.IsHeldByChef && Jobs.State(rat).Cue == Cue.None && SentryPins(screen) == 0 &&
            SentryNotices(screen) == 0 && SentryFeedback(screen) == "" &&
            HunterShift() && Recall.Pending(chef.NetworkObjectId) && Sentry.Held(rat));
        var before = chef.CharacterController.transform.position;
        Exercises.GiveCheese();
        yield return Delay(Recall.Windup + .2f);
        Check("picking up an item during recall cancels landing and retires the robot", chef.HeldObject &&
            !robot && !FieldEffects.ChefDouble && !Recall.Pending(chef.NetworkObjectId) && !Sentry.Target.HasValue &&
            !Sentry.Holding && !chef.HeldRat && !rat.IsHeldByChef && !other.IsHeldByChef &&
            Vector3.Distance(chef.CharacterController.transform.position, before) < .12f &&
            Jobs.State(chef).Wait > 0);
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
        yield return Delay(.15f);
        Room.Trace($"Sentry preview target={Sentry.Target} cue={Jobs.State(rat).Cue} glow={Glowing()} trapped={Exercises.Trapped}");
        Check("the scout and the Warden keep separate seats while the player controls the mouse",
            Plugin.Seat(chef) != Plugin.Seat(rat) && Round.ControlledPlayer(Plugin.Seat(chef)) == chef &&
            Round.ControlledPlayer(Plugin.Seat(rat)) == rat && GameManager.instance.GetControlledPlayerController() == rat);
        Check("one Y press starts a live preview with only the scout exposed", robot && rat.IsControlled &&
            !chef.IsControlled && Jobs.State(rat) is { Job: Job.Scout, Cue: Cue.Watched } && !Glowing() &&
            Exercises.Mice.Skip(1).All(other => !RatStatus.CanLocate(other)));
        if (!robot)
            yield break;
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));
        yield return Delay(.2f);
        bool marked = OutlineCovers(chef, robot);
        Room.Trace($"Sentry scouting target={Sentry.Target} active={LocalView.Scouting(rat)} glow={Glowing()} marked={marked} pins={SentryPins(screen)}");
        Check("scouting marks the real chef alone while the robot still sees the mouse", Sentry.Target.HasValue &&
            LocalView.Scouting(rat) && !Glowing() && marked && SentryPins(screen) == 0);
        Snapshot("sentry-scout");
        RoleRuntime.Press(RoleRuntime.Of(Job.Scout));

        // 静音验收只读原版心跳参数的距离选择，保留真人和机器各自在近处的两种情况。
        var distance = AccessTools.Method(typeof(BreathAudio), "Distance");
        float Heard(float real) => (float)distance.Invoke(null, new object[] { real });
        var body = rat.CharacterController.transform;
        float Real() => Vector3.Distance(body.position, chef.CharacterController.transform.position);
        float Fake() => Vector3.Distance(body.position, robot.position);
        Check("a closer robot contributes to the heartbeat", Real() > Fake() &&
            Mathf.Abs(Heard(Real()) - Fake()) < .01f);
        var home = chef.CharacterController.transform.position;
        // 在机器伸手前靠近真人，比较相同位置的心跳和侦察高亮。
        var near = Vector3.Lerp(home, body.position, .65f);
        near.y = home.y;
        Exercises.PlaceChef(near, body.position - near, 40f);
        Exercises.AimAtPrint(rat.CharacterController.bounds.center);
        yield return Delay(.18f);
        Room.Trace($"Sentry proximity real={Real():F2} robot={Fake():F2} heard={Heard(Real()):F2} glow={Glowing()} eye={chef.CameraPositionTransform.forward:F2}");
        Check("a closer real chef still drives the heartbeat and the scout edge", !ScoutVision.Image && Glowing() &&
            Real() < Fake() && Mathf.Abs(Heard(Real()) - Real()) < .01f);
        Exercises.PlaceChef(home, home - body.position, 0);

        yield return WaitForSentry(chef, rat, robot);
        if (!robot || !Sentry.Held(rat))
            yield break;
        var stopped = robot.position;
        bool stayed = true;
        float end = Time.unscaledTime + Warden.DurationSeconds + 1f;
        while (robot && Now() < placed + Warden.DurationSeconds - .18 && Time.unscaledTime < end)
        {
            stayed &= Sentry.Held(rat) && !rat.IsHeldByChef && !chef.HeldRat &&
                (robot.position - stopped).sqrMagnitude < .0001f;
            yield return null;
        }
        Check("the robot waits in place with its one mouse until the original deadline", stayed && robot &&
            FieldEffects.ChefDouble == robot && Now() >= placed + Warden.DurationSeconds - .2);
        yield return Delay(.45f);
        Check("expiry releases the live mouse and clears the alarm, robot and heartbeat", !robot && !FieldEffects.ChefDouble &&
            !Sentry.Holding && RatStatus.CanLocate(rat) && !rat.IsHeldByChef && !chef.HeldRat &&
            !Sentry.Target.HasValue && Jobs.State(rat).Cue == Cue.None && Heard(50f) == 50f &&
            !Recall.Pending(chef.NetworkObjectId) && !HunterLabel(NativeHud.Text["sentry.held"]));
        var start = body.position;
        DrillInput.Move = Vector2.up;
        yield return Delay(.42f);
        DrillInput.Move = Vector2.zero;
        Check("the same mouse can move again without chef intervention", rat.IsControlled && rat.CanControlCharacter() &&
            LayoutDrills.Flat(start - body.position).magnitude > .12f && !rat.IsHeldByChef);
        Snapshot("sentry-release");
        Room.Assist(Key.Y);
        yield return Delay(.2f);
        Check("Y returns control without reviving an expired robot", chef.IsControlled && !rat.IsControlled &&
            !HunterShift() && !Room.TryChefSkill() && Jobs.State(chef).Wait > 0 && !FieldEffects.ChefDouble);
        Room.Assist(Key.Y);
        yield return Delay(.15f);
        var fresh = FieldEffects.ChefDouble;
        Check("Y starts a fresh chase after expiry", fresh && rat.IsControlled && Jobs.State(rat).Cue == Cue.Watched &&
            SentryFeedback(screen) == NativeHud.Text["sentry.chasing"]);
        Room.Retry();
        yield return Delay(.2f);
        Check("retry clears the chase and returns control to a ready Warden", !fresh && !FieldEffects.ChefDouble &&
            !Sentry.Target.HasValue && !Sentry.Holding && !Recall.Pending(chef.NetworkObjectId) &&
            chef.IsControlled && !rat.IsControlled && Round.ControlledPlayer(Plugin.Seat(rat)) == rat &&
            Jobs.State(chef) is { Style: ChefStyle.Scarecrow, Wait: 0 } && Jobs.State(rat) is { Job: Job.Scout, Cue: Cue.None } &&
            SentryFeedback(screen) == "" && SentryPins(screen) == 0 && SentryNotices(screen) == 0);
    }
}
