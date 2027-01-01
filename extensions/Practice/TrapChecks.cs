using System.Collections;
using System.Linq;
using FMODUnity;
using HarmonyLib;
using RatLab.Advanced;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private const string PreviewRoot = "RatLab · 夹口", MarkRoot = "RatLab · 触发位置";
    private const string EscapeRoot = "RatLab Break Free";
    private enum RescueTiming { Awake, Stunned, AcrossWake, Leave }

    // 只在自检中按下或松开原版动作键。谁在准星下、交互是否成立，仍由原版选取和执行。
    [HarmonyPatch]
    private static class TrapProbe
    {
        internal static InteractionKey? Down, Up;
        internal static int Calls, Played, CareCries, UntrapCries, PlacePresses;
        internal static int TurnFrame = -1;
        internal static bool InvalidCry, SprintCry;
        internal static float LastCry;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && !Room.HasArg("-ratlab-kitchen-check");

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionStartTriggered))]
        private static void Press(InteractionKey key, ref bool __result)
        {
            if (Room.Current != Course.Traps || Down != key)
                return;
            if (key == InteractionKey.RightMouseButton)
                PlacePresses++;
            __result = true;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetInteractionEndTriggered))]
        private static void Release(InteractionKey key, ref bool __result) =>
            __result |= Room.Current == Course.Traps && Up == key;

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetLook))]
        private static void Turn(ref Vector2 __result)
        {
            if (Room.Current == Course.Traps && Time.frameCount == TurnFrame)
            {
                float gain = GameCamera.instance.FirstPersonSensitivity * GameSettings.Current.CurrentCamSettings.Sensitivity;
                __result.x = 20f / Mathf.Max(.0001f, gain);
            }
        }

        // 只在练习自检中观察原生受伤事件。总线仍静音，读取真实 FMOD 实例的位置、遮挡和启动状态。
        [HarmonyPostfix, HarmonyPatch(typeof(Extensions), nameof(Extensions.PlayOneShotWithParameters),
            new[] { typeof(EventReference), typeof(Vector3), typeof((string, float)[]) })]
        private static void Cry(EventReference eventReference, Vector3 pos)
        {
            if (Room.Current != Course.Traps || !Exercises.PracticeTrap)
                return;
            var rat = Exercises.Mice[0];
            if (eventReference.Guid != rat.FallDamageSound.Guid)
                return;
            float interval = Time.time - LastCry;
            var help = rat.GetComponentInChildren<RatReviveInteractable>();
            bool untrapping = CaughtTrap.Target == rat && help.IsTimingVar.Value && help.InteractingPlayer == Exercises.Mice[1];
            bool treating = SelfCare.Active || (!CaughtTrap.Target && help.IsTimingVar.Value && !rat.IsStunnedOrDead());
            // 拆夹判定可以发生在眩晕中。其余痛叫仍须来自清醒的伤鼠。
            InvalidCry |= !rat.IsGroundedVar.Value || (rat.IsStunnedOrDead() && !untrapping) || rat.IsHeldByChef ||
                !TrapView.Attached(rat) || Vector3.Distance(pos, rat.CharacterController.transform.position) > .005f;
            if (untrapping)
            {
                UntrapCries++;
                InvalidCry |= rat.RatStateVar.Value == RatController.RatState.Dead ||
                    !TrapSnare.UntrapDone(rat) || rat.moveTimer >= .35f || rat.IsSprinting;
            }
            else if (treating)
            {
                CareCries++;
                InvalidCry |= rat.moveTimer >= .35f || rat.IsSprinting;
            }
            else
            {
                InvalidCry |= rat.moveTimer < .35f ||
                    (LastCry == 0 ? rat.moveTimer > .6f : interval < 1.8f || (rat.moveTimer > 2.3f && interval > 2.3f));
                LastCry = Time.time;
                SprintCry |= rat.IsSprinting;
            }
            Calls++;
            RuntimeManager.StudioSystem.flushCommands();
            var sound = RuntimeManager.GetEventDescription(eventReference);
            bool playing = sound.getInstanceList(out var live) == FMOD.RESULT.OK && live.Any(instance =>
                instance.getPlaybackState(out var state) == FMOD.RESULT.OK && state != FMOD.Studio.PLAYBACK_STATE.STOPPED &&
                instance.get3DAttributes(out var data) == FMOD.RESULT.OK &&
                Vector3.Distance(pos, new Vector3(data.position.x, data.position.y, data.position.z)) < .005f &&
                instance.getParameterByName("Occlusion", out float value) == FMOD.RESULT.OK &&
                Mathf.Abs(value - SoundOcclusionManager.GetOcclusion(pos).Occlusion) < .02f);
            if (playing)
                Played++;
            Room.Trace($"Injury cry move={rat.moveTimer:F3} interval={interval:F3} sprint={rat.IsSprinting} treating={treating} untrapping={untrapping} pos={pos:F3} live={playing}");
        }
    }

    private static IEnumerator TrapButton(InteractionKey key, bool up = false)
    {
        if (up)
            TrapProbe.Up = key;
        else
            TrapProbe.Down = key;
        yield return null;
        TrapProbe.Down = TrapProbe.Up = null;
    }

    private static IEnumerator TrapKeys(params Key[] keys)
    {
        InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState(keys));
        yield return null;
    }

    private static IEnumerator CheckTraps()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var helper = Exercises.Mice[1];
        var help = rat.GetComponentInChildren<RatReviveInteractable>();
        int original = Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None).Length;
        Room.Select(Course.Traps);
        var trap = Exercises.PracticeTrap;
        var rack = Exercises.TrapRack;
        TrapProbe.Calls = TrapProbe.Played = TrapProbe.CareCries = TrapProbe.UntrapCries = 0;
        TrapProbe.InvalidCry = false;
        DrillInput.Move = Vector2.zero;
        // 与菜单实测一样，批处理无设备时只为本进程提供键鼠。Q、E、C 走原版动作表。
        var keyboard = Keyboard.current == null ? InputSystem.AddDevice<Keyboard>() : null;
        var mouse = Mouse.current == null ? InputSystem.AddDevice<Mouse>() : null;
        var input = InputController.instance;
        var scheme = input.SchemeOverride;
        var actions = input.PlayerInput.actions;
        var devices = actions.devices;
        var disabled = actions.Where(a => !a.enabled).ToArray();
        try
        {
            input.SchemeOverride = ControlScheme.KeyboardMouse;
            if (keyboard != null || mouse != null)
            {
                actions.devices = new InputDevice[] { Keyboard.current, Mouse.current };
                actions.Enable();
            }
            yield return Delay(.85f);
            Check("trap drill starts with a real held mousetrap", trap && trap.IsSpawned && trap.IsOwner &&
                chef.IsControlled && chef.HeldObject == trap.Pickup && trap.Pickup.HeldBy == chef &&
                trap.PlacedBy == chef && !trap.HasTriggeredVar.Value && Jobs.State(chef).TrapMeters == 0);
            if (!trap)
                yield break;
            var injury = rat.FallDamageSound;
            var sound = RuntimeManager.GetEventDescription(injury);
            Check("pain is the original short spatial injury sound, distinct from death and taunt",
                injury.Guid == RuntimeManager.PathToEventReference("event:/RatSpecific/KOFall").Guid &&
                injury.Guid != rat.DeathSound.Guid && injury.Guid != rat.TauntSound.Guid &&
                sound.is3D(out bool spatial) == FMOD.RESULT.OK && spatial &&
                sound.isOneshot(out bool once) == FMOD.RESULT.OK && once &&
                sound.getLength(out int duration) == FMOD.RESULT.OK && duration is > 0 and <= 600 &&
                sound.getMinMaxDistance(out float near, out float far) == FMOD.RESULT.OK && far > near && near > 0);
            yield return CheckPlacement(trap, chef);
            if (trap.Pickup.HeldBy)
                yield break;
            CheckTrapPlate(trap, rat);
            if (Room.HasArg("-ratlab-plate-only"))
                yield break;
            int alerts = SignalAlerts.Count;
            yield return TripTrap(trap, rat);
            string trapLabel = CheckTrapSource(trap, alerts, "mouse");
            if (!TrapView.Attached(rat))
                yield break;
            yield return WaitForWake(rat, waitOut: true);
            yield return CheckTrapPickup(trap, chef, rat);
            if (chef.IsHoldingItem)
                yield break;
            Exercises.TrapT();
            yield return Delay(.4f);
            yield return WalkWithTrap(trap, rat, allTheWay: false);
            Exercises.TrapT();
            yield return Delay(.4f);
            yield return CheckInjuryHelp(helper, rat, help, RescueTiming.Awake);
            Exercises.TrapT();
            yield return ResetInPlace(trap, chef);
            if (trap.HasTriggeredVar.Value)
                yield break;

            yield return TripTrap(trap, rat);
            Exercises.TrapT();
            yield return Delay(.35f);
            Check("chef-only hit markers disappear on switching to the victim", rat.IsControlled &&
                !GameObject.Find(MarkRoot) && !TrapAlert(trap) &&
                TrapView.Attached(rat) && Jobs.State(rat).TrapMeters == 12f);
            yield return WaitForWake(rat);
            yield return CheckBreakFree(rat);
            yield return WalkWithTrap(trap, rat, allTheWay: true);
            yield return CheckSelfCare(rat);
            Exercises.TrapT();
            yield return Delay(.35f);
            Check("no help action remains after self-treatment", !help.CanBeInteractedBy(helper) &&
                !helper.PossibleInteractables.Contains(help));
            Exercises.TrapT();
            yield return ResetInPlace(trap, chef);
            if (trap.HasTriggeredVar.Value)
                yield break;

            yield return TripTrap(trap, rat);
            Exercises.TrapT();
            Exercises.TrapT();
            yield return Delay(.5f);
            yield return CheckInjuryHelp(helper, rat, help, RescueTiming.Stunned, caught: true);
            yield return CheckTrapBait(chef, trapLabel);
            yield return CheckOutletInjuries(rat, helper, help);
            yield return CheckCareHandoffs(rat, helper, help);

            // 用刚踩夹的陪练再试一次。保留前面醒后抱放、空手复位与治疗的对照。
            Room.Select(Course.Traps);
            yield return Delay(.85f);
            trap = Exercises.PracticeTrap;
            Check("carry reset starts with a real mousetrap", trap && trap.Pickup.HeldBy == chef);
            if (!trap)
                yield break;
            yield return TrapButton(InteractionKey.RightMouseButton);
            yield return Delay(.4f);
            yield return TripTrap(trap, rat);
            yield return CheckTrapPickup(trap, chef, rat, resetWhileHeld: true);

            // 醒后拆夹、拆到一半醒来，最后在拆夹读条中换课。
            foreach (var timing in new[] { RescueTiming.Awake, RescueTiming.AcrossWake, RescueTiming.Leave })
            {
                Room.Select(Course.Traps);
                yield return Delay(.8f);
                trap = Exercises.PracticeTrap;
                rack = Exercises.TrapRack;
                Check("retry restores a held native trap without old markers", trap && trap.Pickup.HeldBy == chef &&
                    !trap.HasTriggeredVar.Value && TrapSnare.Remaining(rat) == 0 && !GameObject.Find(MarkRoot) && HoldCleared() &&
                    CareCleared(rat));
                if (!trap)
                    yield break;
                yield return TrapButton(InteractionKey.RightMouseButton);
                yield return Delay(.4f);
                yield return TripTrap(trap, rat);
                Exercises.TrapT();
                bool awake = timing == RescueTiming.Awake;
                if (awake)
                    yield return WaitForWake(rat);
                Exercises.TrapT();
                yield return Delay(.4f);
                Check("switching to the helper hides the directions without freeing the mouse",
                    helper.IsControlled && CaughtTrap.Target == rat && CaughtTrap.Awake == awake && !GameObject.Find(EscapeRoot));
                if (timing != RescueTiming.Leave)
                    yield return CheckInjuryHelp(helper, rat, help, timing, caught: true, source: "caught");
            }
            yield return TrapButton(InteractionKey.Use);
            yield return Delay(.2f);
            Check("leave drill during an active rescue", help.IsTimingVar.Value && help.InteractingPlayer == helper &&
                TrapView.Attached(rat) && TrapSnare.Remaining(rat) > 0 && CaughtTrap.Target == rat);
        }
        finally
        {
            foreach (var action in disabled)
                action.Disable();
            actions.devices = devices;
            input.SchemeOverride = scheme;
            if (keyboard != null)
                InputSystem.RemoveDevice(keyboard);
            else
                InputSystem.QueueStateEvent(Keyboard.current, new KeyboardState());
            if (mouse != null)
                InputSystem.RemoveDevice(mouse);
            TrapProbe.Down = TrapProbe.Up = null;
            DrillInput.Move = null;
            DrillInput.PressSprint = DrillInput.HoldSprint = DrillInput.ReleaseSprint = false;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.45f);
        Check("leaving the drill removes the snare, timer and all local visuals", !Exercises.PracticeTrap &&
            rat.IsControlled && !rat.IsHeldByChef && !rat.IsStunnedOrDead() && !chef.IsHoldingItem &&
            !help.IsTimingVar.Value && help.InteractionTime == 1f && !TrapView.Attached(rat) && TrapSnare.Remaining(rat) <= 0 &&
            !GameObject.Find(PreviewRoot) && !GameObject.Find(MarkRoot) &&
            HoldCleared() && CareCleared(rat));
        Check("native stock restored after retries", Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None).Length == original &&
            (rack is Pose pose ? trap && trap.IsSpawned && !trap.Pickup.HeldBy &&
                Vector3.Distance(trap.transform.position, pose.position) < .1f : !trap));
    }

    // 单独开一次练习，把原版物件固定在夹口，先验证确实重叠，再等原版 Update 裁决。
    private static IEnumerator CheckTrapBait(ChefController chef, string trapLabel)
    {
        Room.Select(Course.Traps);
        yield return Delay(.85f);
        var trap = Exercises.PracticeTrap;
        yield return TrapButton(InteractionKey.RightMouseButton);
        yield return Delay(.4f);
        bool ready = trap && trap.IsOwner && !trap.Pickup.HeldBy && !trap.HasTriggeredVar.Value && chef.IsControlled;
        Check("decoy test starts with a placed, armed trap", ready);
        if (!ready)
            yield break;

        var box = trap.CheckCollider;
        var bounds = box.bounds;
        PickUpInteractable Spawn(PickUpInteractable prefab)
        {
            var item = Object.Instantiate(prefab, bounds.center, Quaternion.identity);
            item.NetworkObject.Spawn(destroyWithScene: true);
            item.GetComponent<Rigidbody>().constraints = RigidbodyConstraints.FreezeAll;
            Physics.SyncTransforms();
            var shape = item.GetComponentsInChildren<Collider>().First(c => !c.isTrigger && c.attachedRigidbody);
            item.transform.position += bounds.center - shape.bounds.center;
            Physics.SyncTransforms();
            return item;
        }
        bool Touches(PickUpInteractable item) => !item.HeldBy &&
            Physics.OverlapBox(bounds.center, bounds.extents, box.transform.rotation, trap.CheckLayerMask,
                QueryTriggerInteraction.Ignore).Any(c => c.attachedRigidbody && c.GetComponentInParent<PickUpInteractable>() == item);

        int score = TrapScore();
        PickUpInteractable cheese = null, bottle = null;
        try
        {
            cheese = Spawn(PrefabManager.instance.CheeseCubePrefab);
            yield return Delay(.25f);
            Check("a loose cheese cube overlaps the pressure box without spending the trap",
                Touches(cheese) && !trap.HasTriggeredVar.Value && !GameObject.Find(MarkRoot) &&
                !TrapAlert(trap) && TrapScore() == score);
            int alerts = SignalAlerts.Count;
            bottle = Spawn(PrefabManager.instance.PoisonBottlePrefab);
            yield return Delay(.35f);
            Check("a loose bottle alongside the cheese trips the trap without scoring or injuring a rat",
                Touches(cheese) && Touches(bottle) && trap.HasTriggeredVar.Value && GameObject.Find(MarkRoot) && HoldCleared() &&
                TrapAlert(trap) && TrapScore() == score && !trap.Placeable.CanBeInteractedBy(chef) &&
                Exercises.Mice.All(r => !r.IsStunnedOrDead() && !TrapView.Attached(r)));
            string baitLabel = CheckTrapSource(trap, alerts, "bottle");
            Check("the bottle and mouse give the chef the same trap source", !string.IsNullOrEmpty(trapLabel) &&
                trapLabel == baitLabel);
            Snapshot("trap-bait");
            bottle.NetworkObject.Despawn();
            yield return Delay(.2f);
            Check("removing just the bottle enables reset even with cheese in the pressure box",
                Touches(cheese) && trap.HasTriggeredVar.Value && trap.Placeable.CanBeInteractedBy(chef));
        }
        finally
        {
            if (bottle && bottle.IsSpawned)
                bottle.NetworkObject.Despawn();
            if (cheese && cheese.IsSpawned)
                cheese.NetworkObject.Despawn();
        }
        Exercises.TrapT();
    }

    // 预览用原件的三个网格，保持手中夹子张开时的姿势。
    private static bool NativeTrapPreview(GameObject model, Mousetrap trap)
    {
        if (!model || model.transform.parent || model.GetComponentsInChildren<Component>(true)
            .Any(part => part is not (Transform or MeshFilter or MeshRenderer)))
            return false;
        var original = trap.Animator.GetComponentsInChildren<MeshFilter>(true);
        var copies = model.GetComponentsInChildren<MeshFilter>(true);
        if (original.Length != 3 || copies.Length != original.Length)
            return false;
        bool matches = true;
        foreach (var part in original)
        {
            var match = copies.SingleOrDefault(copy => copy.sharedMesh == part.sharedMesh);
            if (!match || !match.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled ||
                renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy)
                return false;
            var material = renderer.sharedMaterial;
            var source = part.GetComponent<MeshRenderer>().sharedMaterial;
            var expected = trap.transform.InverseTransformPoint(part.transform.position);
            var actual = model.transform.InverseTransformPoint(match.transform.position);
            float offset = Vector3.Distance(expected, actual);
            float turn = Quaternion.Angle(Quaternion.Inverse(trap.transform.rotation) * part.transform.rotation,
                Quaternion.Inverse(model.transform.rotation) * match.transform.rotation);
            Room.Trace($"Trap preview part={part.name} offset={offset:F5} turn={turn:F3} " +
                $"expected={expected:F5} actual={actual:F5} material={material?.name}");
            if (offset > .002f || turn > 1 || Vector3.Distance(part.transform.lossyScale, match.transform.lossyScale) > .01f ||
                !material || material.shader != source.shader || source.GetColor("_BaseColor").a < .99f)
                matches = false;
            else if (material == source || material.GetColor("_BaseColor").a is not (> .1f and < .9f) ||
                !material.IsKeywordEnabled("_SURFACE_TYPE_TRANSPARENT"))
                matches = false;
        }
        return matches;
    }

    // 在同一机位取空地、半透明、原材质和地板后四幅画面，排除只改了 alpha、穿墙或看不见。
    private static void CheckTrapPixels(GameObject preview, Mousetrap trap)
    {
        var cam = GameCamera.instance.Cam;
        var origin = preview.transform.position;
        var viewport = cam.WorldToViewportPoint(origin);
        var meshes = preview.GetComponentsInChildren<MeshRenderer>();
        var fades = meshes.Select(mesh => mesh.sharedMaterial).ToArray();
        var native = trap.Animator.GetComponentsInChildren<MeshFilter>(true);
        var ghost = Snapshot("trap-preview", true);
        Color32[] floor, solid, behind;
        try
        {
            preview.SetActive(false);
            floor = Snapshot(null, true);
            preview.SetActive(true);
            preview.transform.position = origin + (origin - cam.transform.position) * .25f;
            behind = Snapshot(null, true);
            preview.transform.position = origin;
            foreach (var mesh in meshes)
                mesh.sharedMaterial = native.Single(p => p.sharedMesh == mesh.GetComponent<MeshFilter>().sharedMesh)
                    .GetComponent<MeshRenderer>().sharedMaterial;
            solid = Snapshot(null, true);
        }
        finally
        {
            preview.SetActive(true);
            preview.transform.position = origin;
            for (int i = 0; i < meshes.Length; i++)
                meshes[i].sharedMaterial = fades[i];
        }

        static int Delta(Color32 a, Color32 b) => Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b);
        int cx = Mathf.RoundToInt(1600 * viewport.x), cy = Mathf.RoundToInt(900 * viewport.y);
        int pixels = 0, blended = 0, leaked = 0;
        for (int y = Mathf.Max(0, cy - 100); y < Mathf.Min(900, cy + 100); y++)
            for (int x = Mathf.Max(0, cx - 100); x < Mathf.Min(1600, cx + 100); x++)
            {
                int i = y * 1600 + x;
                int contrast = Delta(solid[i], floor[i]);
                if (contrast < 45)
                    continue;
                pixels++;
                int visible = Delta(ghost[i], floor[i]);
                int gap = Delta(ghost[i], solid[i]);
                if (visible > contrast / 8 && gap > contrast / 8 && visible + gap < contrast + 30)
                    blended++;
                if (Delta(behind[i], floor[i]) > contrast / 4)
                    leaked++;
            }
        var pipeline = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        Room.Trace($"Trap HDRP={pipeline?.GetType().Name} viewport={viewport} opaque={pixels} blended={blended} leaked={leaked}");
        Check("HDRP blends the native trap with the floor", pipeline && pipeline.GetType().Name.Contains("HDRenderPipeline") &&
            pixels > 160 && blended > pixels / 3);
        Check("the floor hides the preview behind it", pixels > 160 && leaked < pixels / 8);
    }

    private static IEnumerator CheckPlacement(Mousetrap trap, ChefController chef)
    {
        var place = trap.Placeable;
        var preview = GameObject.Find(PreviewRoot);
        bool offered = chef.PossibleInteractables.Contains(place) && place.CanBeInteractedBy(chef);
        bool matches = NativeTrapPreview(preview, trap);
        Check("native place key offers only the open translucent trap model",
            offered && place.InteractionKey == InteractionKey.RightMouseButton && matches);
        var origin = preview ? preview.transform.position : Vector3.zero;
        var center = preview ? preview.transform.TransformPoint(trap.transform.InverseTransformPoint(
            trap.CheckCollider.bounds.center)) : Vector3.zero;
        var facing = preview ? preview.transform.forward : Vector3.zero;
        if (matches)
            CheckTrapPixels(preview, trap);
        yield return TrapButton(InteractionKey.RightMouseButton);
        yield return Delay(.5f);
        var box = trap.CheckCollider.bounds;
        Room.Trace($"Trap preview={origin:F3} actual={trap.transform.position:F3} mouth={center:F3}/{box.center:F3} owner={trap.IsOwner} offered={offered}");
        Check("real place returns ownership and retires the preview", !chef.IsHoldingItem && !trap.Pickup.HeldBy &&
            trap.IsOwner && !trap.HasTriggeredVar.Value && !GameObject.Find(PreviewRoot));
        Check("preview predicts native position, pressure point and heading", Vector3.Distance(origin, trap.transform.position) < .1f &&
            Vector3.Distance(center, box.center) < .1f && Vector3.Dot(facing, trap.transform.forward) > .98f);
    }

    // 同帧只查正式夹口，不让原版 Update 在试点间触发眩晕、报警或记分。
    private static void CheckTrapPlate(Mousetrap trap, RatController rat)
    {
        var pressed = AccessTools.Method(typeof(TrapSnare), "Pressed");
        var board = trap.transform;
        var facing = board.rotation;
        var body = rat.CharacterController;
        var home = body.transform.position;
        var bounds = body.bounds;
        var pivot = home - bounds.center + Vector3.up * bounds.extents.y;
        void Probe(string spot, Vector3 feet, bool expected)
        {
            body.transform.position = feet + pivot;
            Physics.SyncTransforms();
            object[] args = { trap, null };
            bool hit = (bool)pressed.Invoke(null, args);
            var target = (RatController)args[1];
            Check($"trap yaw={board.eulerAngles.y:F1} {spot} pressed={hit} expected={expected} victim={target == rat}",
                hit == expected && target == (expected ? rat : null));
        }

        try
        {
            foreach (var turn in new[] { facing, facing * Quaternion.Euler(0, 37, 0) })
            {
                board.rotation = turn;
                Probe("center", board.position, true);
                // 原鼠包围盒半径 .10 米，原夹口上沿处的实碰半径仅约 .078 米。沿夹板量这只鼠的截面。
                var top = board.position;
                top.y = trap.CheckCollider.bounds.max.y;
                bool measured = body.Raycast(new Ray(top + board.forward, -board.forward), out var contact, 1f);
                Check("trap mouth height intersects the native mouse controller", measured);
                if (!measured)
                    continue;
                float radius = Vector3.Distance(contact.point, top);
                Room.Trace($"Trap plate yaw={board.eulerAngles.y:F1} top={top:F4} mouse radius={radius:F4}");
                for (int x = -1; x <= 1; x++)
                    for (int z = -1; z <= 1; z++)
                    {
                        if (x == 0 && z == 0)
                            continue;
                        // level4 原板实测 .20 × .23348 米。只压入 2 厘米，避免鼠身半径掩盖旧夹口的偏移。
                        var edge = board.position + turn * new Vector3(x * .10f, 0, z * .11674f);
                        var outward = turn * new Vector3(x, 0, z).normalized;
                        Probe($"touching ({x},{z})", edge + outward * (radius - .02f), true);
                        Probe($"outside ({x},{z})", edge + outward * (radius + .02f), false);
                    }
                Probe("jumping over the board", top + Vector3.up * .02f, false);
            }
        }
        finally
        {
            body.transform.position = home;
            board.rotation = facing;
            Physics.SyncTransforms();
        }
    }

    private static bool TrapAlert(Mousetrap trap) => AlertNear(trap.transform.position);

    // 读实际画布与原版空间音效。文字必须附在本次叹号下，不能多创建一个点或再响一次。
    private static string CheckTrapSource(Mousetrap trap, int alerts, string cause)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var pins = screen.AlertMessageElements.Where(p => p && p.isActiveAndEnabled &&
            Vector3.Distance(p.WorldPos, trap.transform.position) < .12f).ToArray();
        var marker = pins.Length == 1 ? pins[0] : null;
        var label = marker ? marker.transform.Find("Plate/Word")?.GetComponent<TextMeshProUGUI>() : null;
        Room.Trace($"Trap source {cause} pins={pins.Length} alerts={SignalAlerts.Count - alerts} label={label?.text}");
        Check($"{cause} keeps one native alert, sound and lifetime", marker && string.IsNullOrEmpty(marker.Id) &&
            marker.MaxTime == screen.AlertMessageElementPrefab.MaxTime && SignalAlerts.Count == alerts + 1 &&
            Vector3.Distance(SignalAlerts.Last, marker.WorldPos) < .01f &&
            marker.GetComponent<Image>() is { isActiveAndEnabled: true });
        if (!label)
            return null;
        var view = (RectTransform)screen.transform;
        var shown = label.textBounds;
        Check($"{cause} writes what happened under the alert, inside the canvas",
            label.isActiveAndEnabled && !label.isTextTruncated && label.text == NativeHud.Text["trap.source"] && !label.raycastTarget &&
            view.rect.Contains(view.InverseTransformPoint(label.transform.TransformPoint(shown.min))) &&
            view.rect.Contains(view.InverseTransformPoint(label.transform.TransformPoint(shown.max))));
        return label.text;
    }

    private static bool AlertNear(Vector3 point) => GameCanvas.instance.GetScreen<GameScreen>().AlertMessageElements
        .Any(pin => pin && pin.isActiveAndEnabled && string.IsNullOrEmpty(pin.Id) &&
            Vector3.Distance(pin.WorldPos, point) < .12f);

    private static int TrapScore()
    {
        var scores = GameManager.instance.ScoreDatas;
        for (int i = 0; i < scores.Count; i++)
            if (scores[i].IsChefData && scores[i].ClientId == Exercises.Chef.OwnerClientId)
                return scores[i].GetValue(ScoreDataField_Chef.SuccesfulTraps);
        return 0;
    }

    private static IEnumerator TripTrap(Mousetrap trap, RatController rat)
    {
        int stuns = 0, score = TrapScore();
        float timer = 0;
        void OnStun(RatController.RatState before, RatController.RatState after)
        {
            if (after == RatController.RatState.Stunned)
            {
                stuns++;
                timer = rat.StunTimer;
            }
        }
        rat.RatStateVar.OnValueChanged += OnStun;
        try
        {
            Exercises.TrapG();
            yield return Delay(.65f);
        }
        finally
        {
            rat.RatStateVar.OnValueChanged -= OnStun;
        }
        var ring = GameObject.Find(MarkRoot);
        var line = ring ? ring.GetComponentInChildren<LineRenderer>() : null;
        Room.Trace($"Trap triggered={trap.HasTriggeredVar.Value} box={trap.CheckCollider.bounds} mouse={rat.CharacterController.bounds} stun={timer:F3} remaining={TrapSnare.Remaining(rat):F3}");
        Check("one native ten-second stun and one injured mouse", trap.HasTriggeredVar.Value && stuns == 1 &&
            timer == 10f && rat.IsStunnedOrDead() && TrapSnare.Remaining(rat) == 12f && TrapView.Attached(rat) &&
            Exercises.Mice.Skip(1).All(r => !r.IsStunnedOrDead() && !TrapView.Attached(r)));
        Check("the ground trap catches only its victim and offers no directions during stun",
            CaughtTrap.Target == rat && !CaughtTrap.Awake && CaughtTrap.Progress == 0 && !GameObject.Find(EscapeRoot) &&
            CareCleared(rat));
        Check("one chef marker sits at the original trap", line && line.loop && line.enabled &&
            ring.transform.childCount == 1 && Vector3.Distance(line.transform.position, trap.transform.position) < .12f);
        Check("native alert and exactly one successful-trap point survive", TrapAlert(trap) && TrapScore() == score + 1);
    }

    // 放下后，场景里所有可见的原夹网格都应属于真正的鼠夹。
    private static bool OnlyRealTraps()
    {
        var meshes = Exercises.PracticeTrap.Animator.GetComponentsInChildren<MeshFilter>()
            .Select(part => part.sharedMesh).ToArray();
        return Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None)
            .All(part => !meshes.Contains(part.sharedMesh) || part.GetComponentInParent<Mousetrap>());
    }

    private static Transform EscapePrompt => GameCanvas.instance.GetScreen<GameScreen>().transform.Find(EscapeRoot);

    private static bool HoldCleared() => !CaughtTrap.Target && !CaughtTrap.Awake &&
        CaughtTrap.Progress == 0 && CaughtTrap.SecondsLeft == 0 && !EscapePrompt;

    private static IEnumerator WaitForWake(RatController rat, bool waitOut = false)
    {
        int calls = TrapProbe.Calls;
        float expectedWake = Time.time + rat.StunTimer;
        if (Exercises.Chef.IsControlled)
            Snapshot("trap-hit");
        yield return Delay(2.7f);
        Check("stun preserves the injury without refreshing the three-second marker",
            rat.IsStunnedOrDead() && TrapSnare.Remaining(rat) == 12f && !GameObject.Find(MarkRoot) &&
            !CaughtTrap.Awake && !GameObject.Find(EscapeRoot));
        float timeout = Time.time + 8f;
        while (rat.IsStunnedOrDead() && Time.time < timeout)
            yield return null;
        float woke = Time.time;
        yield return Delay(.55f);
        Check("waking on time leaves an injured, silent mouse and the spent trap stays put",
            Mathf.Abs(woke - expectedWake) < .25f && !rat.IsStunnedOrDead() &&
            TrapView.Attached(rat) && TrapProbe.Calls == calls && TrapSnare.Remaining(rat) > 11.95f &&
            Exercises.PracticeTrap.HasTriggeredVar.Value && OnlyRealTraps());
        Check("waking starts a fresh thirty-second hold with directions only for the victim",
            CaughtTrap.Target == rat && CaughtTrap.Awake && CaughtTrap.SecondsLeft is > 28f and <= 30f &&
            (rat.IsControlled ? TrapDirection(0) >= 0 : !GameObject.Find(EscapeRoot)));
        if (!waitOut)
            yield break;

        // 从原版晕态结束计时。厨师旁观时不输入方向，也不推进或改写受困计时器。
        while (CaughtTrap.Target == rat && Time.time - woke < 31f)
            yield return null;
        float held = Time.time - woke;
        Check($"the hold alone expires after thirty seconds awake ({held:F3}s)", held is > 29.8f and < 30.3f &&
            HoldCleared() && !rat.IsStunnedOrDead() && TrapView.Attached(rat) && TrapSnare.Remaining(rat) > 11.95f &&
            Exercises.PracticeTrap.HasTriggeredVar.Value && TrapProbe.Calls == calls);
    }

    // 按画面上的箭头作答，不读取随机序列。
    private static int TrapDirection(int step)
    {
        var root = EscapePrompt;
        var arrow = root?.Find("Arrow");
        var key = root?.Find("Key")?.GetComponent<TextMeshProUGUI>();
        var progress = root?.Find("Progress")?.GetComponent<TextMeshProUGUI>();
        if (!arrow || !arrow.gameObject.activeInHierarchy || !key || !key.isActiveAndEnabled || key.text == NativeHud.Unbound ||
            !progress || !progress.isActiveAndEnabled || progress.text != PracticeHud.Copy.Format("breakfree.press", step, BreakFree.Count))
            return -1;
        Vector2 axis = arrow.localRotation * Vector3.up;
        int index = System.Array.FindIndex(OrderAxes, d => Vector2.Dot(d, axis) > .999f);
        return index >= 0 && !string.IsNullOrWhiteSpace(key.text) && key.text == OrdersInput.Labels[index] ? index : -1;
    }

    private static IEnumerator CheckBreakFree(RatController rat)
    {
        Snapshot("trap-break-free");
        var input = InputController.instance;
        var scheme = input.SchemeOverride;
        var foot = rat.CharacterController.transform;
        var start = foot.position;
        var camera = GameCamera.instance.Cam.transform;
        float yaw = camera.eulerAngles.y, began = Time.time;
        int calls = TrapProbe.Calls;
        try
        {
            for (int step = 0; step < BreakFree.Count; step++)
            {
                // 先用摇杆实测移动限制，后两题改按默认键。最后一键不能在解脱后的物理步多走一帧。
                input.SchemeOverride = step < 2 ? ControlScheme.Controller : ControlScheme.KeyboardMouse;
                yield return Delay(.15f);
                int direction = TrapDirection(step);
                if (direction < 0 || CaughtTrap.Progress != step || !CaughtTrap.Awake)
                {
                    Check($"the victim sees direction {step + 1} and its movement binding", false);
                    yield break;
                }
                if (step == 1)
                {
                    // 先错按，再不经回中直接转到正确方向。两次都不能跳过这一题。
                    DrillInput.Move = -OrderAxes[direction];
                    yield return Delay(.15f);
                    DrillInput.Move = OrderAxes[direction];
                    yield return Delay(.15f);
                    DrillInput.Move = Vector2.zero;
                    yield return Delay(.15f);
                    Check("a wrong direction keeps the same prompt and requires release before retry",
                        CaughtTrap.Progress == step && TrapDirection(step) == direction);
                }
                if (step >= 2)
                {
                    yield return HubKey(OrderKeys[direction]);
                    continue;
                }
                DrillInput.Move = OrderAxes[direction];
                if (step == 0)
                    TrapProbe.TurnFrame = Time.frameCount + 1;
                yield return step == 0 ? Delay(.55f) : null;
                DrillInput.Move = Vector2.zero;
                if (step == 0)
                {
                    float turn = Mathf.DeltaAngle(yaw, camera.eulerAngles.y);
                    float drift = LayoutDrills.Flat(foot.position - start).magnitude;
                    Check($"held input advances once and permits looking ({turn:F1}°) without walking ({drift:F3}m)",
                        CaughtTrap.Progress == 1 && rat.CanControlCharacter() && Mathf.Abs(turn - 20f) < 2f &&
                        drift < .02f && TrapProbe.Calls == calls && TrapSnare.Remaining(rat) > 11.95f);
                }
            }
            yield return Delay(.12f);
            Check("four correct directions release the mouse early without healing it", Time.time - began < 10f &&
                HoldCleared() && !rat.IsStunnedOrDead() && TrapSnare.Remaining(rat) > 11.95f && TrapView.Attached(rat) &&
                Exercises.PracticeTrap.HasTriggeredVar.Value && TrapProbe.Calls == calls);
        }
        finally
        {
            TrapProbe.TurnFrame = -1;
            DrillInput.Move = Vector2.zero;
            input.SchemeOverride = scheme;
        }
    }

    private static IEnumerator CheckTrapPickup(Mousetrap trap, ChefController chef, RatController rat, bool resetWhileHeld = false)
    {
        var pickup = rat.GetComponentInChildren<RatPickupInteractable>();
        chef.CameraPositionTransform.LookAt(rat.CharacterController.bounds.center);
        yield return Delay(.3f);
        var target = chef.PossibleInteractables.FirstOrDefault(i => i.InteractionKey == InteractionKey.Use);
        Room.Trace($"Trap grab eye={chef.CameraPositionTransform.position:F3} reach={chef.MaxGrabDistance} mouse={rat.CharacterController.bounds.center:F3} target={target?.GetType().Name}");
        Check("occupied trap cannot reset and the native Use target is the rat", target == pickup &&
            !chef.PossibleInteractables.Contains(trap.Pickup) && !trap.Placeable.CanBeInteractedBy(chef));
        Snapshot(resetWhileHeld ? "trap-grab-stunned" : "trap-grab");
        yield return TrapButton(InteractionKey.Use);
        yield return Delay(.75f);
        Check("Use actually grabs the mouse and leaves the spent trap on the ground", chef.HeldRat == rat &&
            rat.IsHeldByChef && !chef.HeldObject && !trap.Pickup.HeldBy && trap.HasTriggeredVar.Value &&
            TrapView.Attached(rat) && HoldCleared());
        if (resetWhileHeld)
        {
            var place = trap.Placeable;
            var origin = trap.transform.position;
            int score = TrapScore();
            chef.CameraPositionTransform.LookAt(trap.CheckCollider.bounds.center);
            yield return Delay(.35f);
            var rows = GameCanvas.instance.GetScreen<GameScreen>().InteractElements;
            bool Offered(Interactable action) => chef.PossibleInteractables.Contains(action) &&
                rows.Any(row => row && row.isActiveAndEnabled && row.Enable && row.InteractText.text == action.GetText(chef) &&
                    row.ControlText.text == InputController.instance.GetActionDisplayString(action.InteractionKey));
            Room.Trace($"Carry reset choices={string.Join(",", chef.PossibleInteractables.Select(i => i.GetType().Name))} text={place.GetText(chef)}");
            Check("held rat keeps the native drop and reset prompts together",
                chef.HeldRat == rat && Offered(pickup) && Offered(place) && pickup.InteractionKey != place.InteractionKey);
            Snapshot("trap-carry-reset");
            TrapProbe.PlacePresses = 0;
            yield return TrapButton(InteractionKey.RightMouseButton);
            yield return Delay(.25f);
            Check("one placement press resets the same trap without losing the rat, injury or drop action",
                TrapProbe.PlacePresses == 1 && chef.HeldRat == rat && rat.IsHeldByChef && !trap.HasTriggeredVar.Value &&
                !trap.Pickup.HeldBy && !place.IsTimingVar.Value && !Offered(place) && Offered(pickup) &&
                Vector3.Distance(origin, trap.transform.position) < .02f && TrapView.Attached(rat) && TrapScore() == score);
        }
        if (chef.HeldRat == rat)
            yield return TrapButton(InteractionKey.Use);
        yield return Delay(.8f);
        Check("normal drop preserves the injury without counting the carry", !chef.IsHoldingItem &&
            !rat.IsHeldByChef && TrapSnare.Remaining(rat) > 11.95f && TrapView.Attached(rat));
    }

    private static IEnumerator WalkWithTrap(Mousetrap trap, RatController rat, bool allTheWay)
    {
        // 对准开阔通道。只提供方向输入，从角色碰撞体的实测轨迹独立累计水平路程。
        int played = TrapProbe.Played;
        TrapProbe.LastCry = 0;
        TrapProbe.SprintCry = false;
        var original = trap.transform.position;
        var foot = rat.CharacterController.transform;
        var start = foot.position;
        var near = trap.transform.position + new Vector3(.45f, 0, -.4f);
        var far = near + Vector3.right * 1.2f;
        var goal = far;
        float raw = 0, gaps = 0, walked = 0;
        float timeout = Time.time + (allTheWay ? 18f : 4f);
        bool grounded = rat.IsGroundedOrClimbing;
        DrillInput.PressSprint = DrillInput.HoldSprint = !allTheWay;
        while (rat.IsControlled && TrapSnare.Remaining(rat) > 0 && walked < 12.2f && Time.time < timeout)
        {
            double sampledAt = rat.NetworkManager.ServerTime.Time;
            var before = foot.position;
            Vector3 Horizontal(Vector3 point) => Vector3.ProjectOnPlane(point, Vector3.up);
            if (Horizontal(goal - before).magnitude < .14f)
            {
                if (!allTheWay)
                    break;
                goal = goal == far ? near : far;
            }
            var direction = Horizontal(goal - before).normalized;
            var cam = GameCamera.instance.transform;
            DrillInput.Move = new Vector2(Vector3.Dot(direction, Horizontal(cam.right).normalized),
                Vector3.Dot(direction, Horizontal(cam.forward).normalized));
            yield return null;
            DrillInput.PressSprint = false;
            if (grounded && rat.IsGroundedOrClimbing)
            {
                double elapsed = rat.NetworkManager.ServerTime.Time - sampledAt;
                float step = Horizontal(foot.position - before).magnitude;
                raw += step;
                // 用房主时钟单列超过 250 毫秒的缺样段。空地折返不应有位置跳变，发现就报错。
                if (step != 0 && !(elapsed is > 0 and < double.PositiveInfinity && step <= .8f && step <= .2 + 8 * elapsed))
                    Check($"unexpected walk discontinuity frame={Time.frameCount} dt={elapsed:F4} step={step:F4}", false);
                else if (elapsed > .25)
                    gaps += step;
                else
                    walked += step;
            }
            grounded = rat.IsGroundedOrClimbing;
        }
        DrillInput.Move = Vector2.zero;
        DrillInput.HoldSprint = false;
        DrillInput.ReleaseSprint = !allTheWay;
        yield return null;
        DrillInput.ReleaseSprint = false;
        yield return Delay(.45f);
        float remaining = TrapSnare.Remaining(rat);
        Room.Trace($"Trap walk start={start:F3} end={foot.position:F3} raw={raw:F3} gaps={gaps:F3} walked={walked:F3} injury={remaining:F3} cries={TrapProbe.Played}/{TrapProbe.Calls} invalid={TrapProbe.InvalidCry}");
        Check("walking and sprinting trigger occasional positional pain cries, without moving the trap",
            rat.IsControlled && TrapProbe.Played - played >= (allTheWay ? 2 : 1) && TrapProbe.Played == TrapProbe.Calls &&
            !TrapProbe.InvalidCry && TrapProbe.SprintCry == !allTheWay && trap.HasTriggeredVar.Value &&
            Vector3.Distance(trap.transform.position, original) < .02f && OnlyRealTraps());
        if (allTheWay)
        {
            // 12 仍是旧伤势字段的初始值。在本课不再代表要走完的路程。
            Check($"walking {walked:F3} metres leaves the mouse injured", walked >= 12.2f &&
                Vector3.Distance(start, foot.position) < 3 && remaining == 12f && Jobs.State(rat).TrapMeters == 12f &&
                TrapView.Attached(rat));
        }
        else
        {
            int calls = TrapProbe.Calls;
            yield return Delay(2.35f);
            Check("standing still beyond the next cry stays silent without losing the injury",
                walked > .5f && remaining == 12f && TrapView.Attached(rat) &&
                TrapProbe.Calls == calls && Mathf.Abs(TrapSnare.Remaining(rat) - remaining) < .02f);
        }
    }

    private static string CareLabel(string path)
    {
        var item = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Bottle Check/" + path);
        return item && item.gameObject.activeInHierarchy ? item.GetComponent<TextMeshProUGUI>().text : "";
    }

    private static IEnumerator CheckSelfCare(RatController rat)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var feet = rat.CharacterController.transform;
        // 这一段使用动作表的真实 Q、W 和 C，撤下折返路线的方向替身。
        DrillInput.Move = null;
        yield return new WaitForFixedUpdate();
        Check("a free injured mouse sees one native Q action and the injury hint", CareHud(0) && !SelfCare.Active);
        Snapshot("trap-care-ready");
        yield return TrapKeys(Key.Q);
        yield return Delay(.45f);
        // 原版 Update 清空条中文字，在下一次物理步读上一帧 LateUpdate 留下的实际画布。
        yield return new WaitForFixedUpdate();
        Check("Q starts bandaging on the native status bar", SelfCare.Active &&
            screen.StatusBarText.text == Room.Lessons["trap.self-care"] && screen.StatusBar.transform.parent.localScale == Vector3.one &&
            screen.StatusBar.fillAmount is > .02f and < .12f && CareHud(SelfCare.Progress) &&
            Mathf.Abs(screen.StatusBar.fillAmount - SelfCare.Progress) < .02f);
        float partial = SelfCare.Progress;
        yield return TrapKeys();
        yield return Delay(.2f);
        yield return new WaitForFixedUpdate();
        float saved = TrapSnare.CareProgress(rat);
        Check("releasing Q stops the bar without erasing bandaging", !SelfCare.Active && saved > .02f &&
            Mathf.Abs(saved - partial) < .02f && Mathf.Abs(SelfCare.Progress - saved) < .001f && CareHud(saved) &&
            TrapView.Attached(rat) && screen.StatusBarText.text != Room.Lessons["trap.self-care"]);

        yield return TrapKeys(Key.Q);
        yield return Delay(.35f);
        Check("pressing Q again resumes the saved wound", SelfCare.Active && SelfCare.Progress - saved is > .02f and < .08f);
        partial = SelfCare.Progress;
        var start = feet.position;
        yield return TrapKeys(Key.Q, Key.W);
        yield return Delay(.18f);
        yield return new WaitForFixedUpdate();
        float paused = TrapSnare.CareProgress(rat);
        Check("moving replaces the native bandage prompt with the stop hint", !SelfCare.Active &&
            Mathf.Abs(paused - partial) < .02f && !CareAction() && CareMeter() == Room.Lessons["trap.care-stop"]);
        yield return TrapKeys(Key.Q);
        yield return Delay(.55f);
        Check("walking cancels bandaging and stopping with Q held does not restart it",
            LayoutDrills.Flat(feet.position - start).magnitude > .05f && Keyboard.current.qKey.isPressed &&
            !SelfCare.Active && TrapView.Attached(rat) && Mathf.Abs(TrapSnare.CareProgress(rat) - paused) < .001f);
        yield return TrapKeys();
        yield return Delay(.2f);

        int calls = TrapProbe.Calls;
        yield return TrapKeys(Key.Q);
        float began = Time.time;
        while (Time.time - began < 5f && CareLabel("Prompt/Action") != Room.Lessons["bottle.tap"])
            yield return null;
        Check("bandaging offers C in the green window while Q stays held", SelfCare.Active &&
            CareLabel("Prompt/Keycap/Key") == "C" && CareLabel("Prompt/Action") == Room.Lessons["bottle.tap"] &&
            Keyboard.current.qKey.isPressed && SelfCare.Progress is > .48f and < .6f);
        yield return TrapKeys(Key.Q, Key.C);
        yield return TrapKeys(Key.Q);
        yield return Delay(.15f);
        Check("a green hit keeps the original bandaging pace without crying", SelfCare.Active &&
            CareLabel("Result") == Room.Lessons["heal.hit"] && TrapProbe.Calls == calls &&
            CareCheck.Done(rat) && Mathf.Abs(SelfCare.Progress - paused - (Time.time - began) / 8f) < .03f &&
            TrapView.Attached(rat));
        while (SelfCare.Active && Time.time - began < 8.5f)
            yield return null;
        float elapsed = Time.time - began;
        yield return TrapKeys();
        yield return Delay(.2f);
        Check($"Q heals in eight active seconds, last hold {elapsed:F3}s", Mathf.Abs(elapsed - 8f * (1 - paused)) < .2f &&
            !SelfCare.Active && !TrapView.Attached(rat) && TrapSnare.Remaining(rat) == 0 &&
            Jobs.State(rat).TrapMeters == 0 && TrapProbe.Calls == calls && CareCleared(rat));
        DrillInput.Move = Vector2.up;
        yield return Delay(.8f);
        DrillInput.Move = Vector2.zero;
        Check("a recovered mouse can walk without crying", TrapProbe.Calls == calls);
    }

    private static IEnumerator CheckOutletInjuries(RatController rat, RatController helper, RatReviveInteractable help)
    {
        // 插座有十秒冷却。各用一处通电的低位插座，保留原版碰撞、电击与倒计时。
        var body = rat.CharacterController;
        var outlets = Object.FindObjectsByType<Electrocuter>(FindObjectsSortMode.None)
            .Where(e => e.isActiveAndEnabled && e.IsSpawned && e.IsOwner && e.TriggerCollider &&
                e.TriggerCollider.enabled && e.TriggerCollider.bounds.center.y < 1f)
            .OrderBy(e => (e.transform.position - body.transform.position).sqrMagnitude).Take(2).ToArray();
        Check("two live restaurant outlets are available", outlets.Length == 2);
        for (int i = 0; i < outlets.Length; i++)
        {
            Room.Select(Course.Traps);
            yield return Delay(.5f);
            var trap = Exercises.PracticeTrap;
            var outlet = outlets[i];
            var box = outlet.TriggerCollider;
            var home = new Pose(body.transform.position, rat.FirstPersonCameraPosition.rotation);
            int score = TrapScore();
            var contact = box.bounds.center + box.transform.forward * body.bounds.extents.x +
                (home.position - body.bounds.center);
            rat.TeleportTo(contact, home.rotation);
            Physics.SyncTransforms();
            bool overlap = PhysicsExtensions.OverlapBox(box, outlet.LayerMask)
                .Any(c => !c.CompareTag("NotReallyRat") && c.GetComponentInParent<RatController>() == rat);
            yield return Delay(.2f);
            Room.Trace($"Injury outlet={outlet.name} contact={contact:F3} overlap={overlap} stun={rat.StunTimer:F3} remaining={TrapSnare.Remaining(rat):F3}");
            Check("outlet gives the original five-second stun and alert without triggering a trap",
                overlap && rat.RatStateVar.Value == RatController.RatState.Stunned && rat.StunTimer is > 4 and <= 5 &&
                AlertNear(contact) && Exercises.Chef.IsControlled && trap && trap.Pickup.HeldBy == Exercises.Chef &&
                !trap.HasTriggeredVar.Value && TrapScore() == score && !GameObject.Find(MarkRoot));
            if (i == 0)
                Check("an ordinary outlet alert never says a trap went off", AlertNear(contact) &&
                    !GameCanvas.instance.GetScreen<GameScreen>().AlertMessageParent.GetComponentsInChildren<TextMeshProUGUI>().Any(t => t.name == "Word"));
            // 回到同一片空地，避免救助者也碰到插座。
            rat.TeleportTo(home.position, home.rotation);
            yield return Delay(.35f);
            Check("only the shocked mouse is injured, without a trap hold", TrapView.Attached(rat) && HoldCleared() &&
                Jobs.State(rat).TrapMeters == 12f && !GameObject.Find(MarkRoot) &&
                Exercises.Mice.Skip(1).All(r => !r.IsStunnedOrDead() && !TrapView.Attached(r)));
            if (!trap || !TrapView.Attached(rat))
                continue;

            Exercises.TrapT();
            Exercises.TrapT();
            yield return Delay(.5f);
            var timing = i == 0 ? RescueTiming.Stunned : RescueTiming.AcrossWake;
            yield return CheckInjuryHelp(helper, rat, help, timing, source: "outlet");
        }
    }

    private static IEnumerator CheckInjuryHelp(RatController helper, RatController rat, RatReviveInteractable help,
        RescueTiming timing, bool caught = false, string source = "trap")
    {
        var copy = new RatLab.API.TextTable(typeof(TrapSnare), "traps");
        bool stunned = timing != RescueTiming.Awake;
        bool across = timing == RescueTiming.AcrossWake;
        const float treatmentSeconds = 4f;
        float seconds = caught ? 4f : stunned ? 1f : treatmentSeconds;
        string treatmentAction = Room.Lessons.Format("trap.treat-action", treatmentSeconds);
        string action = caught ? Room.Lessons.Format("trap.unclip", seconds) :
            stunned ? Room.Lessons["trap.wake-action"] : treatmentAction;
        bool Unchanged() => CaughtTrap.Target == (caught ? rat : null) && rat.IsStunnedOrDead() == stunned &&
            help.InteractionTime == seconds && TrapView.Attached(rat);
        string mode = across ? "waking" : stunned ? "stunned" : "awake";
        bool offered = helper.IsControlled && helper.PossibleInteractables.Contains(help) && help.CanBeInteractedBy(helper);
        var eye = helper.FirstPersonCameraPosition;
        var target = rat.CharacterController.bounds.center;
        var hits = Physics.SphereCastAll(eye.position, helper.InteractRadius, eye.forward, helper.MaxInteractDistance);
        Room.Trace($"Trap help {mode} fps={helper.InFirstPerson()} eye={eye.position:F3} target={target:F3} angle={Vector3.Angle(eye.forward, target - eye.position):F2} distance={Vector3.Distance(eye.position, target):F3}/{helper.MaxInteractDistance:F3} radius={helper.InteractRadius:F3} hits={string.Join(",", hits.Select(h => h.collider.name))} accepts={help.CanBeInteractedBy(helper)} choices={string.Join(",", helper.PossibleInteractables.Select(i => i.GetType().Name))} text={help.GetText(helper)}");
        Check($"{source} helper aims at the {mode} mouse through the original revive action", offered && !helper.HeldObject &&
            Unchanged() && !help.CanBeInteractedBy(rat) && help.InteractionKey == InteractionKey.Use &&
            help.InteractionType == InteractionType.Status_RequireInteraction && help.GetText(helper) == action);
        if (!offered)
            yield break;
        if (!stunned || caught)
        {
            yield return TrapKeys(Key.E);
            yield return Delay(caught ? .1f : .25f);
            float beforeRelease = help.FillAmountVar.Value;
            Check("native help timer starts without instant release", help.IsTimingVar.Value &&
                help.InteractingPlayer == helper && beforeRelease is > 0 and < 1 && Unchanged());
            if (!stunned)
                Snapshot(source + "-help");
            yield return TrapKeys();
            yield return Delay(1f);
            Check("releasing Use cancels a partial rescue", !help.IsTimingVar.Value && Unchanged() &&
                TrapSnare.Remaining(rat) > 0);
            float saved = TrapSnare.CareProgress(rat);
            Check("only partial treatment contributes to the wound", caught ? saved == 0 :
                saved is > 0 and < .4f && Mathf.Abs(saved - beforeRelease) < .035f);
            Check("stopping before the prompt spends neither timing check", !TrapSnare.UntrapDone(rat) &&
                !CareCheck.Done(rat) && CareLabel("Prompt/Action") == "" && CareLabel("Result") == "");
        }

        // 清醒后拆夹，先按中一次再松手。下一次拆夹应从头读条，但同一把夹子不再出题。
        if (caught && !stunned)
            yield return CheckInterruptedUntrap(helper, rat, help);

        IEnumerator Hold(bool treatment)
        {
            bool crossWake = across && !treatment;
            bool interrupted = crossWake && !caught;
            float duration = treatment ? treatmentSeconds : seconds;
            float carried = treatment ? TrapSnare.CareProgress(rat) : 0;
            string phase = treatment ? "treatment" : caught ? "trap removal" : "revival";
            string progress = treatment ? copy["releasing"] : Room.Lessons[caught ? "trap.unclipping" : "trap.waking"];
            // 让自然醒落在读条中点。醒后检查拆夹是否继续，普通救醒则应在醒来那一帧结束。
            float sample = duration * (.5f - carried);
            if (crossWake)
                yield return Delay(rat.StunTimer - sample);
            int cries = TrapProbe.CareCries;
            int untrapCries = TrapProbe.UntrapCries;
            bool disarming = caught && !treatment;
            bool missUntrap = disarming && timing == RescueTiming.Stunned;
            yield return TrapKeys(Key.E);
            float started = Time.time, remaining = rat.StunTimer;
            if (crossWake)
            {
                Check($"{source} starts before natural wake with {remaining:F3}s left",
                    Unchanged() && Mathf.Abs(remaining - sample) < .15f && help.IsTimingVar.Value);
                sample += caught ? .3f : -.3f;
            }
            else if (treatment)
                Check("a fresh Use press resumes only saved treatment", help.IsTimingVar.Value &&
                    help.InteractingPlayer == helper && Mathf.Abs(help.FillAmountVar.Value - carried) < .04f && HoldCleared());
            else if (stunned)
                Check($"{source} can finish before natural wake", remaining > duration);
            if (crossWake && caught)
            {
                // 原版丢失候选也会松开交互。记录醒来和首次停条的实际帧，不把唤醒后的首个采样点当成停止时刻。
                var use = InputController.instance.PlayerInput.actions["Interact_Use"];
                bool awake = false;
                float peak = target.y;
                do
                {
                    yield return null;
                    var point = rat.CharacterController.bounds.center;
                    peak = Mathf.Max(peak, point.y);
                    if (awake == !rat.IsStunnedOrDead() && help.IsTimingVar.Value && Time.time - started < sample)
                        continue;
                    awake = !rat.IsStunnedOrDead();
                    bool hit = Physics.SphereCastAll(eye.position, helper.InteractRadius, eye.forward, helper.MaxInteractDistance)
                        .Any(h => h.collider.GetComponentInParent<RatController>() == rat);
                    Room.Trace($"Trap wake frame={Time.frameCount} t={Time.time - started:F3}/{duration:F1} awake={awake} " +
                        $"E={Keyboard.current.eKey.isPressed} use={use.IsPressed()} up={use.WasReleasedThisFrame()} " +
                        $"eye={eye.position:F3} target={point:F3} peakY={peak:F3} vy={rat.Velocity.y:F3} " +
                        $"angle={Vector3.Angle(eye.forward, point - eye.position):F2} hit={hit} accepts={help.CanBeInteractedBy(helper)} " +
                        $"candidate={helper.PossibleInteractables.Contains(help)} last={helper.LastInteractedInteractables.Contains(help)} " +
                        $"caught={CaughtTrap.Target == rat} timing={help.IsTimingVar.Value} fill={help.FillAmountVar.Value:F3}");
                } while (help.IsTimingVar.Value && Time.time - started < sample);
            }
            else
                yield return Delay(sample);
            bool stillStunned = !treatment && (timing == RescueTiming.Stunned || interrupted);
            Check($"{source} {mode} {phase} continues at the expected rate", help.IsTimingVar.Value &&
                help.InteractingPlayer == helper && help.InteractionTime == duration && TrapView.Attached(rat) &&
                Mathf.Abs(help.FillAmountVar.Value - carried - (Time.time - started) / duration) < .15f &&
                help.GetStatusBarText() == progress && CaughtTrap.Target == (caught && !treatment ? rat : null) &&
                rat.IsStunnedOrDead() == stillStunned);
            if (treatment)
            {
                Check("teammate treatment shows the timing cue while E stays held", Keyboard.current.eKey.isPressed &&
                    CareLabel("Prompt/Keycap/Key") == "C" && CareLabel("Prompt/Action") == Room.Lessons["bottle.wait"] &&
                    !TrapSnare.UntrapDone(rat) && !CareCheck.Done(rat));
                while (help.IsTimingVar.Value && Time.time - started < 3.5f && CareLabel("Result") == "")
                    yield return null;
                Check("missing the cue plays one pain cry at the patient and keeps treatment progress",
                    CareLabel("Result") == Room.Lessons["heal.miss"] && TrapProbe.CareCries == cries + 1 &&
                    TrapProbe.Played == TrapProbe.Calls && !TrapProbe.InvalidCry && help.IsTimingVar.Value &&
                    CareCheck.Done(rat) && Mathf.Abs(help.FillAmountVar.Value - carried - (Time.time - started) / duration) < .03f &&
                    TrapView.Attached(rat));
            }
            else if (disarming && stunned)
                yield return CheckUntrapCue(helper, rat, help, missUntrap);
            else
                Check($"{phase} has no treatment progress or new timing check", TrapSnare.CareProgress(rat) == 0 &&
                    TrapSnare.UntrapDone(rat) == disarming && !CareCheck.Done(rat) &&
                    CareLabel("Prompt/Action") == "" && CareLabel("Result") == "");
            bool unexpected = false;
            while (help.IsTimingVar.Value && Time.time - started < duration + .5f)
            {
                unexpected |= CareLabel("Prompt/Action") != "" || (!treatment &&
                    (CareCheck.Done(rat) || TrapSnare.CareProgress(rat) != 0 || TrapSnare.UntrapDone(rat) != disarming));
                yield return null;
            }
            float elapsed = Time.time - started;
            Check($"{source} {mode} {phase} ends after {elapsed:F3}s", !help.IsTimingVar.Value &&
                !rat.IsStunnedOrDead() && Mathf.Abs(elapsed - (interrupted ? remaining : duration * (1 - carried))) < .2f &&
                !unexpected && !TrapSnare.UntrapDone(rat) &&
                TrapProbe.UntrapCries == untrapCries + (missUntrap ? 1 : 0) && TrapProbe.CareCries == cries + (treatment ? 1 : 0));
        }

        if (caught || stunned)
        {
            yield return Hold(treatment: false);
            // 原版只读按下和松开沿。先不松键，等过完整的四秒治疗时间再检查。
            yield return Delay(treatmentSeconds + .25f);
            Check($"{source} {mode} rescue leaves the injury and never starts treatment on its own",
                Keyboard.current.eKey.isPressed && HoldCleared() && !rat.IsStunnedOrDead() &&
                rat.StunTimer <= 0 && !help.IsTimingVar.Value && CareCleared(rat) &&
                TrapView.Attached(rat) && TrapSnare.Remaining(rat) > 11.95f && Jobs.State(rat).TrapMeters > 11.95f &&
                help.CanBeInteractedBy(helper) && helper.PossibleInteractables.Contains(help) &&
                help.InteractionTime == treatmentSeconds && help.GetText(helper) == treatmentAction &&
                Exercises.TrapLesson.Hint == Room.Lessons.Format("trap.again", treatmentSeconds));
            yield return TrapKeys();
            yield return Delay(.15f);
            Check("releasing Use leaves the injury ready for a new press", !help.IsTimingVar.Value &&
                TrapView.Attached(rat) && !helper.LastInteractedInteractables.Contains(help) &&
                Exercises.TrapLesson.Hint == Room.Lessons.Format("trap.near", treatmentSeconds));
        }
        yield return Hold(treatment: true);
        yield return TrapKeys();
        yield return Delay(.2f);
        Check($"{source} full Use hold frees the {mode} mouse after independent treatment",
            !help.IsTimingVar.Value && help.InteractionTime == 1f &&
            !rat.IsStunnedOrDead() && rat.StunTimer <= 0 && !TrapView.Attached(rat) && TrapSnare.Remaining(rat) == 0 &&
            !help.CanBeInteractedBy(helper) && !helper.PossibleInteractables.Contains(help) && HoldCleared() && CareCleared(rat));
    }

    private static IEnumerator ResetInPlace(Mousetrap trap, ChefController chef)
    {
        yield return Delay(.55f);
        var place = trap.Placeable;
        var origin = trap.transform.position;
        var rotation = trap.transform.rotation;
        var eye = chef.CameraPositionTransform;
        int score = TrapScore();
        bool offered = chef.PossibleInteractables.Contains(place) && place.CanBeInteractedBy(chef);
        Room.Trace($"Trap reset eye={eye.position:F3} look={eye.forward:F3} location={origin:F3} accepts={place.CanBeInteractedBy(chef)} choices={string.Join(",", chef.PossibleInteractables.Select(i => i.GetType().Name))} text={place.GetText(chef)}");
        string PathTo(Vector3 point)
        {
            var walls = LayerMask.GetMask("Default", "Cage", "DontPush");
            string hit = Physics.Linecast(eye.position, point, out var wall, walls, QueryTriggerInteraction.Ignore)
                ? $"{wall.collider.name}@{wall.point:F4} self={wall.collider.GetComponentInParent<Mousetrap>() == trap}" : "clear";
            return $"{point:F4} distance={Vector3.Distance(eye.position, point):F4} hit={hit}";
        }
        var oldPoint = trap.VisiblityCheckPoint ? trap.VisiblityCheckPoint.position : origin;
        Room.Trace($"Trap reset reach={chef.MaxGrabDistance:F3} visibility={PathTo(oldPoint)} mouth={PathTo(trap.CheckCollider.bounds.center)}");
        Check("empty-handed chef gets the reset action at the spent trap", chef.IsControlled && !chef.IsHoldingItem &&
            trap.HasTriggeredVar.Value && offered && (place.GetText(chef).Contains("复位") || place.GetText(chef).Contains("Reset")));
        int resets = 0;
        void OnTrigger(bool before, bool after)
        {
            if (before && !after)
                resets++;
            Room.Trace($"Trap reset frame={Time.frameCount} triggered={before}->{after}");
        }
        void OnTimer(bool before, bool after) =>
            Room.Trace($"Trap reset frame={Time.frameCount} timing={before}->{after} chef={place.InteractingPlayer == chef}");
        trap.HasTriggeredVar.OnValueChanged += OnTrigger;
        place.IsTimingVar.OnValueChanged += OnTimer;
        TrapProbe.PlacePresses = 0;
        try
        {
            yield return TrapButton(InteractionKey.RightMouseButton);
            Room.Trace($"Trap reset presses={TrapProbe.PlacePresses} dispatched={chef.LastInteractedInteractables.Contains(place)} owner={trap.IsOwner} chef={RatLab.API.Round.ControlledPlayer(chef.OwnerClientId) == chef} triggered={trap.HasTriggeredVar.Value} timing={place.IsTimingVar.Value} held={chef.IsHoldingItem} shift={Vector3.Distance(origin, trap.transform.position):F4}");
            Check("reset is immediate and does not pick up or move the trap", !trap.HasTriggeredVar.Value &&
                !place.IsTimingVar.Value && !chef.IsHoldingItem && !trap.Pickup.HeldBy && trap.PlacedBy == chef &&
                Vector3.Distance(origin, trap.transform.position) < .02f && Quaternion.Angle(rotation, trap.transform.rotation) < 2f);
            yield return Delay(.25f);
            Check("ready trap has no second reset or free point", resets == 1 && !trap.HasTriggeredVar.Value &&
                !place.CanBeInteractedBy(chef) && TrapScore() == score && !chef.PossibleInteractables.Contains(place));
        }
        finally
        {
            trap.HasTriggeredVar.OnValueChanged -= OnTrigger;
            place.IsTimingVar.OnValueChanged -= OnTimer;
        }
    }
}
