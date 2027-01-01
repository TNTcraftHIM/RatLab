using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只给厨师移动输入。由实际碰撞体位置和惯性决定何时松键，不把人挪到碗旁。
    private static IEnumerator BowlApproach(ChefController chef, int slot)
    {
        var body = chef.CharacterController;
        var target = BowlStage.Approach(slot);
        var start = body.bounds.center;
        var previous = start;
        var tick = new WaitForFixedUpdate();
        float peak = 0;
        int steps = 0;
        try
        {
            for (; steps < 120 && BowlRound.Phase == BowlPhase.Choosing; steps++)
            {
                var current = body.bounds.center;
                peak = Mathf.Max(peak, Vector3.Distance(current, previous));
                previous = current;
                if (!chef.CanControlCharacter() || !BowlStage.Contains(current) || peak > .17f)
                    break;
                var delta = LayoutDrills.Flat(target - current);
                var speed = LayoutDrills.Flat(chef.Velocity);
                if (delta.magnitude < .075f && speed.magnitude < .009f)
                    break;
                var move = delta - speed * (chef.Drag / Mathf.Max(.01f, 1 - chef.Drag));
                var direction = move.normalized;
                DrillInput.Move = move.magnitude < .03f ? Vector2.zero :
                    new Vector2(Vector3.Dot(direction, body.transform.right), Vector3.Dot(direction, body.transform.forward));
                yield return tick;
            }
        }
        finally { DrillInput.Move = Vector2.zero; }
        yield return Delay(.12f);
        var end = body.bounds.center;
        Room.Trace($"Bowls walk slot={slot} steps={steps} start={start:F3} end={end:F3} target={target:F3} maxStep={peak:F3}");
        Check($"bowls chef walks to {slot} along the kitchen floor", steps > 0 && peak <= .17f && body.isGrounded &&
            LayoutDrills.Flat(end - start).magnitude > 1 && LayoutDrills.Flat(end - target).magnitude < .15f);
    }

    // 在出发视角对照最终画面和只隐去三只碗的同帧画面。每只碗都须在自己的投影区域留下可见轮廓。
    private static float[] BowlPicture(RatEnterable[] bowls, string shot)
    {
        if (!Room.HasArg("-ratlab-preview"))
            return null;
        var centers = new float[bowls.Length];
        const int width = 960, height = 540;
        var camera = GameCamera.instance.Cam;
        var meshes = bowls.Select(b => b.transform.Find("bowl").GetComponent<MeshRenderer>()).ToArray();
        var saved = meshes.Select(m => m.forceRenderingOff).ToArray();
        var baseFrame = Snapshot(null, true, width, height);
        var shown = Snapshot(shot, true, width, height);
        Color32[] hidden;
        try
        {
            foreach (var mesh in meshes)
                mesh.forceRenderingOff = true;
            hidden = Snapshot(null, true, width, height);
        }
        finally
        {
            for (int i = 0; i < meshes.Length; i++)
                meshes[i].forceRenderingOff = saved[i];
        }
        static int Difference(Color32 a, Color32 b) =>
            Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
        for (int i = 0; i < meshes.Length; i++)
        {
            var point = camera.WorldToViewportPoint(meshes[i].bounds.center);
            int cx = Mathf.RoundToInt(point.x * width), cy = Mathf.RoundToInt(point.y * height);
            int changed = 0, noise = 0, sum = 0;
            for (int y = Mathf.Max(0, cy - 23); y < Mathf.Min(height, cy + 23); y++)
                for (int x = Mathf.Max(0, cx - 25); x < Mathf.Min(width, cx + 25); x++)
                {
                    int k = y * width + x;
                    int drift = Difference(baseFrame[k], shown[k]);
                    if (drift > 36)
                        noise++;
                    if (Difference(shown[k], hidden[k]) > 36 + 3 * drift)
                    {
                        changed++;
                        sum += x;
                    }
                }
            centers[i] = (float)sum / Mathf.Max(1, changed);
            Check($"{shot} visible mesh {i + 1} at {point:F3} pixels={changed} noise={noise}", point.z > 0 &&
                point.x is > 0 and < 1 && point.y is > 0 and < 1 && changed > noise + 60);
        }
        return centers;
    }

    private static bool BowlLabel(string text)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var action = screen.transform.Find("RatLab Bowl/Action")?.GetComponent<TextMeshProUGUI>();
        var cover = screen.transform.Find("RatLab Bowl Cover");
        return (!cover || !cover.gameObject.activeInHierarchy) && action && action.isActiveAndEnabled &&
            !action.isTextTruncated && action.text == text;
    }

    // 收圈时抽中鼠才进入完整冷却，双方到场且鼠已入碗才开始选碗计时。
    private static IEnumerator OpenBowls(ChefController chef)
    {
        double Now() => chef.NetworkManager.ServerTime.Time;
        double earliestEntry = Now() + Gambler.RingSeconds;
        yield return HubKey(Key.LeftShift);
        float limit = Time.realtimeSinceStartup + (float)(Gambler.RingSeconds + GambleRules.PrepareSeconds) + .5f;
        while (BowlRound.Phase == BowlPhase.None && BowlRound.Result == BowlResult.None && Time.realtimeSinceStartup < limit)
            yield return null;
        double entered = Now() + Jobs.State(chef).Wait - Gambler.CooldownSeconds;
        Check($"bowls cooldown starts at {entered:F3} after the warning ring (earliest {earliestEntry:F3})", BowlRound.Active &&
            entered >= earliestEntry - .01 && entered <= Now() + .01);
        if (_failed != 0)
            yield break;
        double earliest = entered;
        while (BowlRound.Phase == BowlPhase.Preparing && Time.realtimeSinceStartup < limit)
        {
            earliest = Now();
            yield return null;
        }
        double start = BowlRound.Until - Gambler.Seconds;
        Room.Trace($"Bowls opening phase={BowlRound.Phase}/{Gamble.Phase} now={Now():F3} start={start:F3} until={BowlRound.Until:F3}");
        Check("bowls the host starts a full clock only after setup", Gamble.Phase == GambleResult.Pending &&
            BowlRound.Phase == BowlPhase.Choosing && start >= earliest - .01 && start <= Now() + .01);
        Check("bowls both players leave an away sign in the restaurant", AwaySigns().Count() == 2);
        yield return Delay(.26f);
    }

    // 首局不揭碗。厨师看静止的三只碗，T 换鼠按原版方向键，再切回原厨师核对同一排碗。
    private static IEnumerator BowlPush(RatEnterable[] bowls, int occupied, double until, string choose)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var bowl = bowls[occupied];
        var secret = BowlHud.Copy[occupied switch { 0 => "bowl.rat-left", 1 => "bowl.rat-middle", _ => "bowl.rat-right" }];
        var rest = bowls.Select(b => b.transform.position).ToArray();
        bool Covered() => BowlRound.Phase == BowlPhase.Choosing && BowlRound.Until == until && bowl && bowl.IsSpawned &&
            rat.EnteredObject == bowl && bowl.EnteredBy == rat && bowl.OwnerClientId == rat.OwnerClientId;
        bool Blind() => chef.IsControlled && !rat.IsControlled && BowlLabel(choose) && BowlHud.Visible &&
            !rat.AllVisuals.gameObject.activeInHierarchy &&
            !screen.AlertMessageElements.Any(p => p && p.isActiveAndEnabled && BowlStage.Contains(p.WorldPos)) &&
            !screen.GetComponentsInChildren<TextMeshProUGUI>().Any(t => t.isActiveAndEnabled && t.text == secret);
        float Drift(int i) => Vector3.Distance(bowls[i].transform.position, rest[i]);
        int left = (occupied + 1) % 3, right = (occupied + 2) % 3;
        yield return Delay(.18f);
        var meshes = bowls.Select(b => b.transform.Find("bowl").GetComponent<MeshRenderer>()).ToArray();
        Check("bowls stationary mouse gives the chef no marker, different material or movement", Covered() && Blind() &&
            meshes.All(m => m.enabled && !m.forceRenderingOff && m.sharedMaterials.SequenceEqual(meshes[0].sharedMaterials)) &&
            Enumerable.Range(0, 3).All(i => Drift(i) < .01f));
        if (_failed != 0)
            yield break;
        var before = BowlPicture(bowls, "bowls-kitchen");
        var side = LayoutDrills.Flat(GameCamera.instance.transform.right).normalized;
        yield return HubKey(Key.T);
        yield return Delay(.15f);
        Check("bowls T shows the rat its actual hiding place without moving the bowl", rat.IsControlled &&
            Covered() && BowlLabel(secret) && Drift(occupied) < .01f &&
            Mathf.Abs(GameCamera.instance.Cam.fieldOfView - GameCamera.instance.FirstPersonRatFov) < .2f);
        if (_failed != 0)
            yield break;
        Snapshot("bowls-inside");

        // 不用 DrillInput 覆写 GetMove，直接由 Input System 发送方向键。移动到目标距离即松键以免冲出台面。
        // 鼠的镜头每局朝向不同，固定按 D 有时正好往远处推，厨师画面里几乎不动。挑最接近厨师画面横向的那个键。
        var start = rat.CharacterController.transform.position;
        var ahead = LayoutDrills.Flat(GameCamera.instance.transform.forward).normalized;
        var across = LayoutDrills.Flat(GameCamera.instance.transform.right).normalized;
        var (key, axis) = Mathf.Abs(Vector3.Dot(across, side)) > Mathf.Abs(Vector3.Dot(ahead, side)) ? (Key.D, across) : (Key.W, ahead);
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(key));
        bool pressed;
        try
        {
            yield return null;
            pressed = Keyboard.current[key].wasPressedThisFrame && InputController.instance.GetMove().magnitude > .5f;
            float limit = Time.time + .45f;
            while (Covered() && Time.time < limit && Vector3.Dot(rat.CharacterController.transform.position - start, axis) < .18f)
                yield return null;
        }
        finally { InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState()); }
        yield return Delay(.18f);
        if (!Covered())
        {
            Check($"bowls {key} keeps the mouse inside the selected bowl", false);
            yield break;
        }
        var run = LayoutDrills.Flat(rat.CharacterController.transform.position - start);
        var push = LayoutDrills.Flat(bowl.transform.position - rest[occupied]);
        Room.Trace($"Bowls {key} slot={occupied + 1} rat={run:F3} bowl={push:F3} axis={axis:F3} empty={Drift(left):F4}/{Drift(right):F4}");
        Check($"bowls native {key} pushes the occupied bowl with its mouse and leaves the two empty bowls still",
            pressed && rat.IsControlled && InputController.instance.GetMove() == Vector2.zero &&
            Vector3.Dot(push, axis) > .12f && (run - push).magnitude < .04f && Drift(left) < .01f && Drift(right) < .01f);
        yield return HubKey(Key.T);
        yield return Delay(.15f);
        Check("bowls T returns the same blind chef prompt and deadline with the moved bowl still occupied",
            Covered() && Blind() && Drift(occupied) > .12f && Drift(left) < .01f && Drift(right) < .01f);
        if (_failed != 0 || before == null)
            yield break;
        // 用两只空碗抵消换镜头的共同偏移。位移来自画面中碗的可见像素，不取物体投影作为结果。
        var after = BowlPicture(bowls, "bowls-pushed");
        float Shift(int i) => after[i] - before[i];
        float moved = Shift(occupied) - (Shift(left) + Shift(right)) / 2;
        Check($"bowls chef sees only the pushed bowl shift by {moved:F1}px", Mathf.Abs(Shift(left) - Shift(right)) < 5 &&
            moved * Mathf.Sign(Vector3.Dot(push, GameCamera.instance.Cam.transform.right)) > 6);
    }

    // HubKey 会在抬起 T 时一并松开 D。这里逐帧保留原方向，验证换边不会把厨师的脚步带给碗。
    private static IEnumerator BowlHeldDirection(ChefController chef, RatController rat)
    {
        var bowl = rat.EnteredObject;
        double until = BowlRound.Until;
        bool SameTurn() => BowlRound.Phase == BowlPhase.Choosing && BowlRound.Until == until &&
            bowl && bowl.IsSpawned && rat.EnteredObject == bowl && bowl.EnteredBy == rat;
        if (!SameTurn())
        {
            Check("bowls held direction starts with a covered mouse", false);
            yield break;
        }
        var origin = bowl.transform.position;
        var start = rat.CharacterController.transform.position;
        float MouseShift() => LayoutDrills.Flat(rat.CharacterController.transform.position - start).magnitude;
        float BowlShift() => LayoutDrills.Flat(bowl.transform.position - origin).magnitude;
        var keyboard = Keyboard.current;
        DrillInput.Move = null;
        try
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
            yield return null;
            bool carried = chef.IsControlled && keyboard.dKey.wasPressedThisFrame &&
                InputController.instance.GetMove().x > .5f;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D, Key.T));
            yield return null;
            bool switched = keyboard.tKey.wasPressedThisFrame && keyboard.dKey.isPressed &&
                !keyboard.dKey.wasPressedThisFrame;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
            yield return Delay(.24f);
            Check("bowls holding D across T leaves the controlled mouse and its bowl still", carried && switched &&
                SameTurn() && rat.IsControlled && rat.CanControlCharacter() && !chef.IsControlled &&
                keyboard.dKey.isPressed && InputController.instance.GetMove().x > .5f &&
                GambleView.WaitForRelease(rat) && MouseShift() < .01f && BowlShift() < .01f);
            if (_failed != 0)
                yield break;
            Snapshot("bowls-release-keys");
        }
        finally { InputSystem.QueueStateEvent(keyboard, new KeyboardState()); }
        yield return Delay(.1f);
        Check("bowls neutral input clears the warning without pushing the bowl", SameTurn() &&
            !keyboard.dKey.isPressed && InputController.instance.GetMove() == Vector2.zero &&
            !GambleView.WaitForRelease(rat) && MouseShift() < .01f && BowlShift() < .01f);
        if (_failed != 0)
            yield break;
        yield return HubKey(Key.D, .2f);
        yield return Delay(.15f);
        Check("bowls a fresh D after neutral moves the same mouse and bowl", SameTurn() && rat.IsControlled &&
            MouseShift() > .1f && BowlShift() > .1f && Mathf.Abs(MouseShift() - BowlShift()) < .05f);
        yield return HubKey(Key.T);
        yield return Delay(.12f);
        Check("bowls T returns chef control without extending the original deadline", SameTurn() && chef.IsControlled &&
            chef.CanControlCharacter() && !rat.IsControlled && !GambleView.WaitForRelease(rat) &&
            BowlLabel(BowlHud.Copy.Prompt("bowl.choose", HudArt.Binding("Interact_Use"))));
    }

    private static IEnumerator CheckBowlRound()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var original = Object.FindObjectsByType<RatEnterable>(FindObjectsSortMode.None)
            .Where(b => b.IsSpawned).Select(b => (Bowl: b, Id: b.NetworkObjectId, Position: b.transform.position)).ToArray();
        var cheese = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .Where(p => p.IsSpawned && p.isActiveAndEnabled && p.HoldableByChef && p.HoldableByRat &&
                p.ItemId == "cheese" && !p.HeldBy && p.LastHeldBy is null && p.TryGetComponent<Rigidbody>(out _))
            .OrderBy(p => p.HoldRadius).FirstOrDefault();
        Check("bowls the restaurant has an unused piece of cheese both players can hold", cheese);
        if (!cheese)
            yield break;
        var home = new Pose(cheese.transform.position, cheese.transform.rotation);
        var previous = Session.Style;
        var move = DrillInput.Move;
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        double Now() => chef.NetworkManager.ServerTime.Time;
        Vector3 Position(PlayerController actor) => actor.CharacterController.transform.position;
        try
        {
            DrillInput.Move = null;
            if (!Room.GamblerLesson)
                Room.StartHunters(ChefStyle.Gambler);
            foreach (var expected in new[] { BowlResult.Timeout, BowlResult.Wrong, BowlResult.Escaped, BowlResult.Caught })
            {
                bool timeout = expected == BowlResult.Timeout, wrong = expected == BowlResult.Wrong;
                bool caught = expected == BowlResult.Caught;
                if (!timeout)
                    yield return HubKey(Key.R);
                yield return Delay(.55f);
                Check($"bowls {expected} starts with an empty-handed chef in the original restaurant",
                    Room.LegacyChecks && Room.Silent && Round.Active && BowlRound.Enabled && !BowlRound.Active &&
                    Room.GamblerLesson && chef.CanControlCharacter() && !chef.IsHoldingItem && !rat.EnteredObject &&
                    !rat.IsHeldByChef && !BowlStage.Root && original.Length > 0 && Gamble.Idle && Room.SeparateSeats &&
                    Jobs.State(chef) is { Style: ChefStyle.Gambler, Wait: 0 } && Plugin.Seat(chef) != Plugin.Seat(rat) &&
                    Round.ControlledPlayer(Plugin.Seat(rat)) == rat);
                if (_failed != 0)
                    yield break;
                float missCooldown = Gambler.CooldownSeconds / 6f;
                if (wrong)
                {
                    // 落圈后拿起原版奶酪会中断。这和拿着奶酪时根本不能放圈是两种情况。
                    yield return HubKey(Key.LeftShift);
                    Check("bowls a placed ring waits for a draw before charging", AimFx.GambleLit(chef) &&
                        Jobs.State(chef).Wait == 0 && Gamble.Idle);
                    double interrupted = Now();
                    cheese.StartInteract(chef);
                    yield return null;
                    yield return null;
                    bool held = PropPickup.Held(chef, cheese);
                    var cancelled = Jobs.State(chef);
                    double readyAt = Now() + cancelled.Wait;
                    Check("bowls taking food after placement closes the ring for one sixth of the wager cooldown",
                        held && !AimFx.GambleLit(chef) && Gamble.Idle && !BowlStage.Root && !AwaySigns().Any() &&
                        cancelled.Cooldown == Gambler.CooldownSeconds && readyAt >= interrupted + missCooldown - .01 &&
                        readyAt <= Now() + missCooldown + .01);
                    yield return Delay(missCooldown + .1f);
                    yield return HubKey(Key.LeftShift);
                    Check("bowls full hands block Shift without losing food or cooldown", held && !AimFx.GambleLit(chef) &&
                        PropPickup.Held(chef, cheese) && Gamble.Idle && !BowlStage.Root && Jobs.State(chef).Wait == 0);
                    if (_failed != 0)
                        yield break;
                    yield return HubKey(Key.G);
                    cheese.StartInteract(rat);
                    yield return Delay(.3f);
                    Check("bowls the target holds the same food before Shift", !chef.IsHoldingItem && PropPickup.Held(rat, cheese));
                    if (_failed != 0)
                        yield break;
                }
                var cookHome = Position(chef);
                var mouseHome = Position(rat);
                var heading = chef.CharacterController.transform.rotation;
                var pitch = chef.CameraPositionTransform.localRotation;
                var gaze = rat.FirstPersonCameraPosition.rotation;
                double began = Now();
                yield return OpenBowls(chef);
                if (_failed != 0)
                    yield break;
                var stage = BowlStage.Root;
                var bowls = Enumerable.Range(1, 3).Select(BowlProps.At).ToArray();
                bool ready = BowlRound.Phase == BowlPhase.Choosing && BowlRound.Chef == chef && BowlRound.Rat == rat &&
                    stage && BowlStage.Contains(Position(chef)) && BowlStage.Contains(Position(rat)) && BowlHud.Visible &&
                    bowls.All(b => b && b.IsSpawned && b.isActiveAndEnabled && original.All(o => o.Bowl != b)) &&
                    bowls.Select(b => b.NetworkObjectId).Distinct().Count() == 3;
                Check($"bowls {expected} Shift enters the small kitchen with three distinct native bowls", ready);
                if (!ready)
                    yield break;
                if (wrong)
                    Check("bowls the original food stayed where the rat left the restaurant",
                        cheese && cheese.IsSpawned && !cheese.HeldBy && !rat.HeldObject && cheese.LastHeldBy == rat &&
                        LayoutDrills.Flat(cheese.transform.position - mouseHome).magnitude < .6f);
                var state = Jobs.State(chef);
                double cooldown = Now() + state.Wait;
                Check("bowls one challenge occupies only these two players and spends one cooldown",
                    Gamble.Contains(chef) && Gamble.Contains(rat) && Exercises.Mice.Skip(1).All(r => !Gamble.Contains(r)) &&
                    state.Cooldown == Gambler.CooldownSeconds && state.Wait > missCooldown && !Room.TryChefSkill());
                int answer = System.Array.FindIndex(bowls, b => b.EnteredBy == rat) + 1;
                double until = BowlRound.Until;
                Check("bowls exactly one object contains the original mouse", answer > 0 &&
                    rat.EnteredObject == bowls[answer - 1] && bowls.Count(b => b.EnteredBy) == 1 &&
                    bowls[answer - 1].OwnerClientId == rat.OwnerClientId && !rat.AllVisuals.gameObject.activeInHierarchy &&
                    Enumerable.Range(1, 3).All(i => BowlProps.Item(i) == bowls[i - 1].GetComponent<PickUpInteractable>() &&
                        !BowlProps.Item(i).HeldBy && LayoutDrills.Flat(bowls[i - 1].transform.position -
                            BowlStage.Point(i)).magnitude < .13f));
                string choose = BowlHud.Copy.Prompt("bowl.choose", HudArt.Binding("Interact_Use"));
                var clock = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Bowl/Clock")?.GetComponent<TextMeshProUGUI>();
                Check("bowls chef gets a timed E prompt without the answer", BowlLabel(choose) && until > Now() &&
                    clock && clock.isActiveAndEnabled && !clock.isTextTruncated && !string.IsNullOrWhiteSpace(clock.text));
                if (_failed != 0)
                    yield break;
                if (timeout)
                {
                    yield return BowlPush(bowls, answer - 1, until, choose);
                    if (_failed != 0)
                        yield break;
                    DrillInput.Move = Vector2.zero;
                }
                else
                {
                    int slot = wrong ? answer % 3 + 1 : answer;
                    yield return BowlApproach(chef, slot);
                    if (_failed != 0)
                        yield break;
                    var item = BowlProps.Item(slot);
                    var target = bowls[slot - 1].transform.Find("bowl").GetComponent<MeshRenderer>();
                    Exercises.AimAtPrint(target.bounds.center);
                    yield return Delay(.22f);
                    Check($"bowls only the aimed bowl {slot} is offered before E", chef.PossibleInteractables.Contains(item) &&
                        item.CanBeInteractedBy(chef) && item.InteractionKey == InteractionKey.Use &&
                        chef.PossibleInteractables.OfType<PickUpInteractable>().Count() == 1 && !chef.IsHoldingItem);
                    if (_failed != 0)
                        yield break;
                    if (wrong)
                        Snapshot("bowls-aim");
                    // 原生拾取在 LateUpdate 触发。松键后立刻查双向持有，不能等到自动放碗。
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(Key.E));
                    yield return null;
                    bool pressed = Keyboard.current.eKey.wasPressedThisFrame;
                    InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
                    yield return null;
                    Check($"bowls E lifts the real bowl {slot}, occupied={slot == answer}", pressed && PropPickup.Held(chef, item) &&
                        BowlProps.HeldBy(chef) == slot && !bowls[slot - 1].EnteredBy &&
                        (wrong ? rat.EnteredObject == bowls[answer - 1] : !rat.EnteredObject));
                    if (_failed != 0)
                        yield break;
                    float limit = Time.realtimeSinceStartup + 1;
                    while (BowlRound.Active && BowlRound.Phase != BowlPhase.Chasing && Time.realtimeSinceStartup < limit)
                        yield return null;
                    if (!wrong)
                    {
                        Check("bowls correct lift starts a live chase without granting a catch", !chef.IsHoldingItem &&
                            !rat.EnteredObject && !rat.IsHeldByChef && BowlRound.Phase == BowlPhase.Chasing &&
                            Gamble.Phase == GambleResult.Chasing && !BowlProps.At(slot) && !BowlProps.Item(slot) &&
                            BowlStage.Contains(Position(chef)) && BowlStage.Contains(Position(rat)));
                        if (_failed != 0)
                            yield break;
                        if (caught)
                        {
                            var grip = rat.GetComponentInChildren<RatPickupInteractable>(true);
                            Exercises.AimAtPrint(rat.CharacterController.bounds.center);
                            yield return Delay(.17f);
                            Check("bowls a separate native rat pickup is now offered", grip && grip.CanBeInteractedBy(chef) &&
                                chef.PossibleInteractables.Contains(grip) && !chef.HeldRat &&
                                BowlLabel(BowlHud.Copy.Prompt("bowl.chase", HudArt.Binding("Interact_Use"))));
                            if (_failed != 0)
                                yield break;
                            Snapshot("bowls-catch");
                            yield return HubKey(Key.E);
                        }
                        else
                        {
                            yield return HubKey(Key.T);
                            var start = Position(rat);
                            float travelled = 0;
                            var tick = new WaitForFixedUpdate();
                            while (BowlRound.Phase == BowlPhase.Chasing && rat.CanControlCharacter() && travelled < .60f &&
                                Time.realtimeSinceStartup < limit + 1)
                            {
                                var view = GameCamera.instance.transform;
                                DrillInput.Move = new Vector2(LayoutDrills.Flat(view.right).normalized.z,
                                    LayoutDrills.Flat(view.forward).normalized.z);
                                yield return tick;
                                if (BowlRound.Phase == BowlPhase.Chasing)
                                    travelled = Position(rat).z - start.z;
                            }
                            DrillInput.Move = Vector2.zero;
                            Check($"bowls the released mouse runs on the real counter {travelled:F3}m", travelled >= .60f &&
                                rat.IsControlled && !rat.IsHeldByChef && BowlStage.Contains(Position(rat)) &&
                                BowlLabel(BowlHud.Copy["bowl.run"]));
                            Snapshot("bowls-run");
                        }
                    }
                }

                float end = Time.realtimeSinceStartup + Gambler.Seconds + 1;
                while (BowlRound.Active && Time.realtimeSinceStartup < end)
                    yield return null;
                yield return Delay(.2f);
                Room.Trace($"Bowls {expected} result={BowlRound.Result} elapsed={Now() - began:F3} " +
                    $"chef={Position(chef):F3} mouse={Position(rat):F3} held={chef.HeldRat?.NetworkObjectId}");
                string result = caught ? "chef.hit" : wrong ? "chef.miss" : timeout ? "chef.timeout" : "chef.escaped";
                Check($"bowls {expected} returns the chef result without restarting the cooldown", Gamble.Idle &&
                    !BowlHud.Visible && BowlLabel(BowlHud.Copy[result]) && !Room.TryChefSkill() &&
                    System.Math.Abs(Now() + Jobs.State(chef).Wait - cooldown) < .01);
                Check($"bowls {expected} restores the original controllers", !BowlRound.Active && chef.IsControlled &&
                    BowlRound.Result == expected && (!timeout || Now() >= until) && chef.CanControlCharacter() &&
                    Vector3.Distance(Position(chef), cookHome) < .15f &&
                    Quaternion.Angle(heading, chef.CharacterController.transform.rotation) < 3 &&
                    Quaternion.Angle(pitch, chef.CameraPositionTransform.localRotation) < 3 &&
                    (caught ? chef.HeldRat == rat && rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef :
                        !chef.IsHoldingItem && !rat.IsHeldByChef && Vector3.Distance(Position(rat), mouseHome) < .15f &&
                        Quaternion.Angle(gaze, rat.FirstPersonCameraPosition.rotation) < 3));
                Check($"bowls {expected} removes the stage, both away signs and all three temporary objects", !BowlStage.Root && !stage && !AwaySigns().Any() &&
                    !rat.EnteredObject && !chef.HeldObject && bowls.All(b => !b || !b.IsSpawned) &&
                    Enumerable.Range(1, 3).All(i => !BowlProps.At(i) && !BowlProps.Item(i)) &&
                    original.All(o => o.Bowl && o.Bowl.IsSpawned && o.Bowl.NetworkObjectId == o.Id &&
                        Vector3.Distance(o.Position, o.Bowl.transform.position) < .1f));
                Snapshot("bowls-" + expected.ToString().ToLowerInvariant());
                if (_failed != 0)
                    yield break;
            }

            // 保留从鼠视角直接换课的中断路径。第三方持有的餐厅物品和旧碗不能随本轮一起消失。
            yield return HubKey(Key.R);
            yield return Delay(.45f);
            yield return OpenBowls(chef);
            if (_failed != 0)
                yield break;
            yield return BowlHeldDirection(chef, rat);
            if (_failed != 0)
                yield break;
            yield return HubKey(Key.T);
            yield return Delay(.15f);
            Check("bowls leaving from the rat view interrupts an occupied bowl", rat.IsControlled && rat.EnteredObject &&
                rat.EnteredObject.EnteredBy == rat && BowlHud.Visible);
        }
        finally
        {
            DrillInput.Move = move;
            Session.Style = previous;
            Room.Select(Course.Sprint);
            if (cheese && cheese.IsSpawned && !cheese.HeldBy && (cheese.LastHeldBy == rat || cheese.LastHeldBy == chef))
            {
                cheese.LastHeldBy = null;
                Restaurant.MoveUnused(cheese, home);
            }
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
        }
        yield return Delay(.25f);
        Check("bowls switching courses clears the room and restores normal rat control", !BowlStage.Root &&
            !BowlRound.Active && Gamble.Idle && !BowlHud.Visible && !chef.IsHoldingItem && !rat.EnteredObject &&
            !rat.IsHeldByChef && rat.CanControlCharacter() && Enumerable.Range(1, 3).All(i => !BowlProps.At(i)) &&
            original.All(o => o.Bowl && o.Bowl.IsSpawned && o.Bowl.NetworkObjectId == o.Id));
    }
}
