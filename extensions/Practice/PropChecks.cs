using System.Collections;
using System.Linq;
using RatLab.Advanced;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Rendering;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // F、E 和右键走原版输入。专项模式不轮询菜单的 G/Y/R，直接调用同一练习动作。
    private static IEnumerator CheckProps(RatController rat, ChefController chef)
    {
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var move = DrillInput.Move;
        DrillInput.Move = Vector2.zero;
        try
        {
            Room.Select(Course.PuppetProp);
            foreach (bool food in new[] { true, false })
            {
                yield return Delay(.6f);
                yield return CheckProp(rat, chef, food);
                Room.Assist(Key.Y);
            }
            yield return CheckPropBowl(rat, chef);
            Room.Assist(Key.Y);
            yield return Delay(.5f);
            var item = Exercises.PracticeProp;
            yield return HubKey(Key.F);
            Check("Y cycles back to food and F equips it", item && item.GetComponent<RatEatable>() &&
                Puppet.IsPropActor(rat) && rat.HeldObject == item);
            Room.Retry();
            yield return Delay(.5f);
            Check("retry while wearing the prop restores the actual item, camera and skill", item && item == Exercises.PracticeProp &&
                !item.HeldBy && !rat.HeldObject && !Puppet.Prop && !MaskedRat(rat) && rat.InFirstPerson() &&
                rat.PossibleInteractables.Contains(item) && Jobs.State(rat) is { Wait: 0, BoostUntil: 0 });
            foreach (var course in new[] { Course.PuppetAlly, Course.PuppetCorpse })
                yield return CheckPuppetMeal(rat, course);
        }
        finally
        {
            DrillInput.Move = move;
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            Room.Select(Course.Sprint);
        }
        yield return Delay(.4f);
        Check("leaving props restores control and releases all grips", !Exercises.PracticeProp && !Puppet.Active &&
            !Puppet.Prop && !Puppet.PropActor && !rat.HeldObject && !rat.EnteredObject && !chef.IsHoldingItem &&
            rat.IsControlled && rat.CanControlCharacter() && rat.InFirstPerson() && !MaskedRat(rat) &&
            !GameManager.instance.AllPlayerControllers.Any(p => p is GhostController && p && p.IsSpawned));
    }

    private static bool SkillLabel(string key) => GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill")
        .GetComponentsInChildren<TMPro.TextMeshProUGUI>().Any(l => l.text == Puppeteer.Text[key]);

    private static bool PropAction(string key) => GameCanvas.instance.GetScreen<GameScreen>().InteractElements
        .Any(e => e && e.Enable && e.ControlName?.ToLowerInvariant() == "taunt" && e.InteractText.text == Puppeteer.Text[key]);

    private static IEnumerator CheckProp(RatController rat, ChefController chef, bool food)
    {
        string scene = food ? "prop-food" : "prop-item";
        var item = Exercises.PracticeProp;
        var meal = item ? item.GetComponent<RatEatable>() : null;
        bool ready = Room.PropLesson && item && item.IsSpawned && !item.HeldBy && !item.GetComponent<RatEnterable>() &&
            (food ? meal && !meal.InstantlyEat && meal.FoodAmount > 0 : !meal) && !chef.IsHoldingItem &&
            rat.InFirstPerson() && rat.PossibleInteractables.Contains(item) && Jobs.State(rat) is { Wait: 0, BoostUntil: 0 };
        var eye = rat.FirstPersonCameraPosition;
        Room.Trace($"{scene} target={item?.name} pos={item?.transform.position:F3} eye={eye.position:F3} " +
            $"aim={eye.forward:F3} reach={rat.MaxInteractDistance:F3} radius={rat.InteractRadius:F3} " +
            $"options={string.Join(",", rat.PossibleInteractables.Select(i => i.name))}");
        Check($"{scene} starts facing a real pickup with an F prompt", ready && PropAction("puppeteer.wear-item"));
        Snapshot(scene + "-ready");
        if (!ready)
            yield break;
        var id = item.NetworkObjectId;
        var body = item.GetComponent<Rigidbody>();
        var interpolation = body.interpolation;
        var colliders = item.GetComponentsInChildren<Collider>(true).Select(c => (Part: c, Enabled: c.enabled)).ToArray();
        var grab = rat.GetComponentInChildren<RatPickupInteractable>();
        // 只有本人看不到自己身上的白边，脱下、被拿走都要回到原来的层。
        var layers = item.GetComponentsInChildren<Transform>(true).Select(t => (Part: t.gameObject, t.gameObject.layer)).ToArray();
        int marked = LayerMask.NameToLayer("Item");
        string pickup = item.GetText(chef);
        string normal = grab.GetText(chef);
        float initial = rat.HungerAmountVar.Value;
        if (food)
        {
            var aim = eye.rotation;
            var ally = Exercises.Mice[1];
            var home = new Pose(ally.CharacterController.transform.position, ally.FirstPersonCameraPosition.rotation);
            ulong seat = ally.ControllingClientIdVar.Value;
            try
            {
                ally.ControllingClientIdVar.Value = Exercises.VesselSeat;
                var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
                var origin = rat.CharacterController.transform.position;
                ally.TeleportTo(origin + forward * Exercises.TarotSpacing, Quaternion.LookRotation(-forward));
                Physics.SyncTransforms();
                Check("the aimed food takes priority over the aimed ally", PuppetRayHits(rat, ally) &&
                    Puppet.PreviewObject(rat, out bool prop) == item.NetworkObject && prop);
                // 正后方可能有百变鼠课的奶酪。把陪练等距移到斜后方，同一帧转身，保留旧食物候选。
                var behind = (Vector3.Cross(Vector3.up, forward) - forward).normalized;
                ally.TeleportTo(origin + behind * Exercises.TarotSpacing, Quaternion.LookRotation(-behind));
                Physics.SyncTransforms();
                eye.LookAt(DuelHitbox(ally).bounds.center);
                bool turned = PuppetRayHits(rat, ally) && Vector3.Dot(eye.forward, item.transform.position - eye.position) < 0;
                Cast(rat);
                Check("a same-frame turn cannot redirect the stale pickup to the ally or charge the pilot",
                    turned && rat.PossibleInteractables.Contains(item) && !Puppet.Prop && !Puppet.Active && !rat.HeldObject &&
                    !item.HeldBy && Jobs.State(rat).Wait == 0 && rat.HungerAmountVar.Value == initial);
                // 下一帧原版刷新候选后，同位置的队友确实能被选中。
                yield return null;
                Check("the same ally is eligible after the pickup candidate clears", !rat.PossibleInteractables.Contains(item) &&
                    PuppetRayHits(rat, ally) && Puppet.PreviewObject(rat, out prop) == ally.NetworkObject && !prop);
            }
            finally
            {
                ally.ControllingClientIdVar.Value = seat;
                ally.TeleportTo(home.position, home.rotation);
                Physics.SyncTransforms();
            }
            yield return Delay(.25f);
            yield return HubKey(Key.F);
            Check("a nearby item behind the camera is not equipped or charged", !rat.PossibleInteractables.Contains(item) &&
                !Puppet.Prop && !rat.HeldObject && !item.HeldBy && Jobs.State(rat).Wait == 0 && rat.HungerAmountVar.Value == initial);
            eye.rotation = aim;
            yield return Delay(.25f);
            // 同帧的房主读条尚未进入本机提示缓存，不能趁这时披物。
            var door = Exercises.Door;
            door.StartTimedInteractionServerRpc(new(rat));
            Cast(rat);
            Check("F refuses a live timer before its first progress frame", door.IsTimingVar.Value &&
                door.InteractingPlayer == rat && rat.PossibleInteractables.Contains(item) && !Puppet.Prop &&
                !rat.HeldObject && Jobs.State(rat).Wait == 0 && rat.HungerAmountVar.Value == initial);
            door.StopTimedInteractionServerRpc();
            yield return null;
        }
        yield return HubKey(Key.F);
        bool Worn() => Puppet.IsPropActor(rat) && Puppet.Prop == item && item.IsSpawned && item.NetworkObjectId == id &&
            rat.HeldObject == item && item.HeldBy == rat && item.OwnerClientId == rat.OwnerClientId && !Puppet.Active;
        Check($"{scene} F equips the original pickup and pays once", Worn() &&
            initial - rat.HungerAmountVar.Value is >= .049f and < .06f && Jobs.State(rat) is { Wait: > 19 and <= 20, Cooldown: 20 });
        if (!Worn())
            yield break;

        var start = rat.CharacterController.transform.position;
        DrillInput.Move = Vector2.left;
        yield return Delay(.32f);
        DrillInput.Move = Vector2.zero;
        yield return Delay(.28f);
        Check($"{scene} the pilot moves and only F offers to drop the item", Worn() && rat.CanControlCharacter() &&
            Vector3.Distance(start, rat.CharacterController.transform.position) > .1f &&
            rat.PossibleInteractables.Count == 0 && !rat.GetCurrentInteractable() && SkillLabel("puppeteer.drop-item") &&
            !GameCanvas.instance.GetScreen<GameScreen>().InteractElements.Any(e => e && e.Enable && e.gameObject.activeInHierarchy &&
                (string.IsNullOrEmpty(e.ControlName) || e.ControlName.StartsWith("Interact_", System.StringComparison.OrdinalIgnoreCase) ||
                e.ControlName.ToLowerInvariant() == "emote")));
        Check($"{scene} chef sees the pickup name instead of the rat", normal != pickup && grab.GetText(chef) == pickup);
        CheckPropLook(scene, rat, item);
        Check($"{scene} the wearer's own item loses its outline and the hint names it",
            layers.Any(l => l.layer == marked) && layers.All(l => l.Part.layer != marked) &&
            GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill").GetComponentsInChildren<TMPro.TextMeshProUGUI>()
                .Any(l => l.text.StartsWith("现在扮成" + PropHint.ItemName(item))));
        yield return CheckPropWall(scene, rat, item);
        if (food)
            yield return CheckPropBite(scene, rat, meal, false);
        yield return HubKey(Key.E);
        Check($"{scene} E cannot release the prop", Worn() && rat.PossibleInteractables.Count == 0);

        // 绕过本机候选，模拟已经发出的交互和持物请求。原物不能被直接退掉或抢走。
        var timer = food ? (Interactable)meal : Exercises.Door;
        timer.StartTimedInteractionServerRpc(new(rat));
        item.StartInteract(rat);
        item.DropServerRpc(new(rat));
        item.PickupServerRpc(new(chef), chef.OwnerClientId);
        Check($"{scene} late use, hold, drop and pickup requests have no effect", Worn() &&
            !timer.IsTimingVar.Value && !chef.IsHoldingItem && Jobs.State(rat).BoostUntil == 0);
        if (timer.IsTimingVar.Value)
            timer.StopTimedInteractionServerRpc();
        if (!Worn())
            yield break;
        float before = rat.HungerAmountVar.Value;
        yield return HubKey(Key.F);
        yield return Delay(.28f);
        var feet = rat.CharacterController.bounds;
        var delta = body.position - feet.center;
        Room.Trace($"{scene} released id={id} item={body.position:F3} pilot={feet.center:F3} feet={feet.min.y:F3}");
        Check($"{scene} F leaves the same physical item at the pilot's feet", !Puppet.Prop && !rat.HeldObject &&
            item.IsSpawned && item.NetworkObjectId == id && !item.HeldBy && item.OwnerClientId == NetworkManager.ServerClientId &&
            Vector3.ProjectOnPlane(delta, Vector3.up).magnitude < .75f && Mathf.Abs(body.position.y - feet.min.y) < .3f &&
            !body.isKinematic && body.interpolation == interpolation && colliders.All(c => c.Part && c.Part.enabled == c.Enabled) &&
            layers.All(l => l.Part.layer == l.layer));
        Check($"{scene} voluntary release restores first person and has no second fee, boost or notice",
            rat.InFirstPerson() && !MaskedRat(rat) && grab.GetText(chef) == normal && EscapeNotices() == 0 &&
            Mathf.Abs(before - rat.HungerAmountVar.Value) < .004f && Jobs.State(rat) is { Wait: > 0, BoostUntil: 0 });
        // 侧移后物品落在侧脚边。只转回鼠眼，按同一个 E 验证普通拾取已经恢复。
        eye.LookAt(body.position);
        yield return Delay(.18f);
        Snapshot(scene + "-released");
        yield return HubKey(Key.E);
        Check($"{scene} E picks up the released item normally during cooldown",
            rat.HeldObject == item && item.HeldBy == rat && !Puppet.Prop && Jobs.State(rat).BoostUntil == 0);

        Room.Retry();
        yield return Delay(.5f);
        Check($"{scene} retry returns the same item to the crosshair", Room.PropLesson && item == Exercises.PracticeProp &&
            rat.PossibleInteractables.Contains(item) && Jobs.State(rat).Wait == 0);
        yield return HubKey(Key.F);
        yield return Delay(.3f);
        Check($"{scene} retry equips a real prop again", item && Puppet.Prop == item && rat.HeldObject == item);
        if (item && Puppet.Prop == item)
            yield return CheckPropCatch(scene, rat, chef, item);
        Check($"{scene} the chef takes the item with its outline back", layers.All(l => l.Part.layer == l.layer));
    }

    private static void CheckPropLook(string scene, RatController rat, PickUpInteractable item)
    {
        var meshes = item.GetComponentsInChildren<Renderer>().Where(r => r is MeshRenderer or SkinnedMeshRenderer &&
            r.enabled && !r.forceRenderingOff && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly).ToArray();
        var bounds = meshes.Length == 0 ? default : meshes[0].bounds;
        foreach (var mesh in meshes)
            bounds.Encapsulate(mesh.bounds);
        Room.Trace($"{scene} meshes={meshes.Length} center={bounds.center:F3} bottom={bounds.min.y:F3} rat={rat.AllVisuals.position:F3}");
        Check($"{scene} the original mesh follows the feet in third person without a visible rat or name",
            !rat.InFirstPerson() && !rat.InFirstPersonVar.Value && GameCamera.instance.Cam.cullingMask != 0 &&
            MaskedRat(rat) && rat.RatAnimation.RatRenderers.All(r => r.shadowCastingMode == ShadowCastingMode.Off) &&
            string.IsNullOrEmpty(rat.NameText.text) && !rat.SpeakingIcon.gameObject.activeSelf && meshes.Length > 0 &&
            Vector3.ProjectOnPlane(bounds.center - rat.AllVisuals.position, Vector3.up).magnitude < .1f &&
            Mathf.Abs(bounds.min.y - rat.CharacterController.bounds.min.y) < .1f);
        if (Room.HasArg("-ratlab-preview"))
            Check($"{scene} hiding the original pickup changes its pixels in the native view",
                VisibleSamples(scene + "-wearing", bounds.center, meshes) > 20);
    }

    // 身后立一面墙，镜头被推到物品跟前时本人屏幕上不画它，离开后立刻画回来。
    private static IEnumerator CheckPropWall(string scene, RatController rat, PickUpInteractable item)
    {
        var meshes = item.GetComponentsInChildren<MeshRenderer>();
        var origin = rat.CharacterController.transform.position;
        var back = Vector3.ProjectOnPlane(GameCamera.instance.transform.position - origin, Vector3.up).normalized;
        var wall = new GameObject("Practice prop wall");
        wall.AddComponent<BoxCollider>().size = new Vector3(1f, 1f, .04f);
        wall.transform.SetPositionAndRotation(origin + back * .17f, Quaternion.LookRotation(back));
        Physics.SyncTransforms();
        yield return Delay(.2f);
        float near = Vector3.Distance(GameCamera.instance.transform.position, origin);
        bool hidden = meshes.All(m => m.forceRenderingOff);
        Object.Destroy(wall);
        yield return Delay(.6f);
        Room.Trace($"{scene} wall camera={near:F2} away={Vector3.Distance(GameCamera.instance.transform.position, rat.CharacterController.transform.position):F2}");
        Check($"{scene} the worn item leaves the wearer's view against a wall and comes back", near < .2f && hidden &&
            Puppet.Prop == item && meshes.All(m => !m.forceRenderingOff));
    }

    private static IEnumerator CheckPropCatch(string scene, RatController rat, ChefController chef, PickUpInteractable item)
    {
        var bowl = item.GetComponent<RatEnterable>();
        var id = item.NetworkObjectId;
        double Now() => rat.NetworkManager.ServerTime.Time;
        double caught = Now();
        Room.Assist(Key.G);
        yield return Delay(.35f);
        var state = Jobs.State(rat);
        Room.Trace($"{scene} grip={chef.HeldObject?.NetworkObjectId} original={id} rat={chef.HeldRat?.NetworkObjectId} boost={state.BoostUntil - caught:F3}");
        Check($"{scene} G gives the chef that exact item and frees the pilot", item && item.IsSpawned &&
            item.NetworkObjectId == id && chef.HeldObject == item && item.HeldBy == chef && item.OwnerClientId == chef.OwnerClientId &&
            !chef.HeldRat && !rat.IsHeldByChef && !rat.HeldObject && !rat.EnteredObject && (!bowl || !bowl.EnteredBy) &&
            !Puppet.Prop && !Puppet.PropActor && !MaskedRat(rat) && rat.InFirstPerson() && rat.CanControlCharacter());
        Check($"{scene} only this pilot gains two seconds and one notice", System.Math.Abs(state.BoostUntil - caught - 2) < .05 &&
            Jobs.State(chef).BoostUntil == 0 && Exercises.Mice.Skip(1).All(other => Jobs.State(other).BoostUntil == 0) &&
            LocalView.TryGetState(rat, out var shown) && shown.BoostUntil == state.BoostUntil && EscapeNotices() == 1);
        if (Room.HasArg("-ratlab-preview") && chef.HeldObject == item)
        {
            rat.FirstPersonCameraPosition.LookAt(item.transform);
            yield return null;
        }
        Snapshot(scene + "-caught");

        // 原版先加推力再乘阻力。比较同一地点、同样静止起步的首个物理步，避免拿跑速上限当成推力。
        var step = new WaitForFixedUpdate();
        float boosted = 0;
        foreach (bool active in new[] { true, false })
        {
            if (!active)
            {
                float timeout = Time.unscaledTime + 3;
                while (Now() < caught + 2.2 && Time.unscaledTime < timeout)
                    yield return null;
                Check($"{scene} boost and notice expire without changing the skill cooldown",
                    Jobs.State(rat) is { BoostUntil: 0 } after && (bowl ? after.Wait == 0 : after.Wait > 0) &&
                    EscapeNotices() == 0 && chef.HeldObject == item && item.HeldBy == chef);
            }
            rat.Velocity = Vector3.zero;
            DrillInput.Move = Vector2.left;
            yield return step;
            DrillInput.Move = Vector2.zero;
            float speed = Vector3.ProjectOnPlane(rat.Velocity, Vector3.up).magnitude;
            if (active)
                boosted = speed;
            else
                Check($"{scene} horizontal thrust rises by 35 percent (first step {speed:F5} to {boosted:F5})",
                    speed > 0 && Mathf.Abs(boosted / speed - 1.35f) < .025f && !rat.IsSprinting);
        }
    }

    private static IEnumerator CheckPropBowl(RatController rat, ChefController chef)
    {
        foreach (string action in new[] { "leave", "ghost", "chef" })
        {
            if (action != "leave")
                Room.Retry();
            yield return Delay(.55f);
            var item = Exercises.PracticeProp;
            var bowl = item ? item.GetComponent<RatEnterable>() : null;
            Check($"bowl {action} starts with the original enter action", bowl && !bowl.EnteredBy &&
                !chef.IsHoldingItem && rat.PossibleInteractables.Contains(bowl) && !Puppet.HasPropTarget(rat));
            if (!bowl)
                yield break;
            yield return HubKey(Key.E);
            yield return Delay(.25f);
            Check($"bowl {action} E puts the pilot inside without spending the disguise", !rat.InFirstPerson() &&
                rat.EnteredObject == bowl && bowl.EnteredBy == rat && !item.HeldBy && !rat.HeldObject &&
                !Puppet.Prop && Jobs.State(rat) is { Wait: 0, BoostUntil: 0 });
            if (action == "chef")
            {
                Snapshot("prop-bowl-inside");
                yield return CheckPropCatch("prop-bowl", rat, chef, item);
                continue;
            }
            if (action == "leave")
            {
                yield return HubKey(Key.E);
                Check("E voluntarily leaves the bowl with no escape bonus", !rat.EnteredObject && !bowl.EnteredBy &&
                    !item.HeldBy && rat.InFirstPerson() && Jobs.State(rat).BoostUntil == 0 && EscapeNotices() == 0);
                item.StartInteract(chef);
                Check("picking up an empty bowl cannot reward the last occupant",
                    chef.HeldObject == item && item.HeldBy == chef && Jobs.State(rat).BoostUntil == 0);
                continue;
            }
            // 单人房复用房主所有权，给幽灵独立控制号。原版拾取会先退碗再交付。
            var game = GameManager.instance;
            const ulong seat = Exercises.VesselSeat + 1;
            game.CreateGhostRatServerRpc(rat.OwnerClientId, seat, item.transform.position + Vector3.up * .3f);
            var ghost = game.GetControlledPlayerControllerForClient(seat) as GhostController;
            if (ghost && item.CanBeInteractedBy(ghost))
                item.StartInteract(ghost);
            yield return Delay(.25f);
            Check("a real ghost takes the bowl and frees the pilot without a boost or notice",
                ghost && ghost.IsSpawned && ghost.HeldObject == item && item.HeldBy == ghost &&
                !bowl.EnteredBy && !rat.EnteredObject && rat.InFirstPerson() && !chef.IsHoldingItem &&
                Jobs.State(rat).BoostUntil == 0 && EscapeNotices() == 0);
            if (ghost && ghost.HeldObject == item)
                item.Drop(ghost);
        }
    }

    // 同一份右键输入，披着食物时不能吃，带着队友或鼠尸时仍可拿起奶酪、咬一口并松开。
    private static IEnumerator CheckPropBite(string scene, RatController rat, RatEatable food, bool allowed)
    {
        float initial = food.FillAmountVar.Value;
        var mouse = new MouseState { position = Mouse.current.position.ReadValue() };
        InputSystem.QueueStateEvent(Mouse.current, mouse.WithButton(MouseButton.Right));
        yield return null;
        bool pressed = Mouse.current.rightButton.wasPressedThisFrame;
        yield return Delay(.2f);
        bool started = food.IsTimingVar.Value && food.InteractingPlayer == rat && food.FillAmountVar.Value is > 0 and < 1 &&
            rat.GetCurrentInteractable() == food;
        bool blocked = !food.IsTimingVar.Value && food.FillAmountVar.Value == initial && !rat.GetCurrentInteractable();
        InputSystem.QueueStateEvent(Mouse.current, mouse.WithButton(MouseButton.Right, false));
        yield return Delay(.12f);
        Check($"{scene} right-click eating allowed={allowed}", pressed && (allowed ? started : blocked) &&
            !food.IsTimingVar.Value && food.IsSpawned && rat.HeldObject == food.PickupInteractable);
    }

    private static IEnumerator CheckPuppetMeal(RatController rat, Course course)
    {
        Room.Select(course);
        yield return Delay(.45f);
        yield return HubKey(Key.F);
        var item = Object.Instantiate(PrefabManager.instance.CheeseTrianglePrefab, rat.GetItemPosition(), Quaternion.identity);
        item.NetworkObject.Spawn(destroyWithScene: true);
        try
        {
            item.StartInteract(rat);
            yield return Delay(.2f);
            var meal = item.GetComponent<RatEatable>();
            Check($"{course} wearing the rat still permits real pickup and eating", Puppet.IsActor(rat) &&
                Puppet.IsShell(Exercises.Mice[1]) && !Puppet.Prop && item.HeldBy == rat && rat.HeldObject == item &&
                rat.PossibleInteractables.Contains(meal));
            yield return CheckPropBite(course.ToString(), rat, meal, true);
            yield return HubKey(Key.E);
            Check($"{course} E drops the meal and keeps the same rat disguise", !item.HeldBy && !rat.HeldObject &&
                Puppet.IsActor(rat) && Puppet.IsShell(Exercises.Mice[1]) && Jobs.State(rat).BoostUntil == 0);
        }
        finally
        {
            if (item && item.IsSpawned)
            {
                if (item.HeldBy == rat)
                    item.Drop(rat);
                item.NetworkObject.Despawn();
            }
        }
    }
}
