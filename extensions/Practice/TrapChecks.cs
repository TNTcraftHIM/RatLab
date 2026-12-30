using System.Collections;
using System.Linq;
using FMODUnity;
using HarmonyLib;
using RatLab.Advanced;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private const string PreviewRoot = "RatLab · 夹口", MarkRoot = "RatLab · 触发位置";
    private const string EscapeRoot = "RatLab Break Free";

    // 只在自检中按下或松开原版动作键。谁在准星下、交互是否成立，仍由原版选取和执行。
    [HarmonyPatch]
    private static class TrapProbe
    {
        internal static InteractionKey? Down, Up;
        internal static Key? Direction;
        internal static int Calls, Played, PlacePresses;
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

        [HarmonyPostfix, HarmonyPatch(typeof(InputController), nameof(InputController.GetKeyDown))]
        private static void PressDirection(Key key, ref bool __result) =>
            __result |= Room.Current == Course.Traps && Direction == key;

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
            InvalidCry |= !rat.IsGroundedVar.Value || rat.IsStunnedOrDead() || rat.IsHeldByChef ||
                !TrapView.Attached(rat) || rat.moveTimer < .35f || Vector3.Distance(pos, rat.CharacterController.transform.position) > .005f ||
                (LastCry == 0 ? rat.moveTimer > .6f : interval < 1.8f || (rat.moveTimer > 2.3f && interval > 2.3f));
            LastCry = Time.time;
            Calls++;
            SprintCry |= rat.IsSprinting;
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
            Room.Trace($"Injury cry move={rat.moveTimer:F3} interval={interval:F3} sprint={rat.IsSprinting} pos={pos:F3} live={playing}");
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
        TrapProbe.Calls = TrapProbe.Played = 0;
        TrapProbe.InvalidCry = false;
        DrillInput.Move = Vector2.zero;
        try
        {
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
            yield return TripTrap(trap, rat);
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
            yield return CheckInjuryHelp(helper, rat, help, stunned: false);
            Exercises.TrapT();
            yield return ResetInPlace(trap, chef);
            if (trap.HasTriggeredVar.Value)
                yield break;

            yield return TripTrap(trap, rat);
            Exercises.TrapT();
            yield return Delay(.35f);
            Check("chef-only hit markers disappear on switching to the victim", rat.IsControlled &&
                !GameObject.Find(MarkRoot) && !TrapAlert(trap) && TrapView.Attached(rat) && Jobs.State(rat).TrapMeters == 12f);
            yield return WaitForWake(rat);
            yield return CheckBreakFree(rat);
            yield return WalkWithTrap(trap, rat, allTheWay: true);
            Exercises.TrapT();
            yield return Delay(.35f);
            Check("no help action remains after walking free", !help.CanBeInteractedBy(helper) &&
                !helper.PossibleInteractables.Contains(help));
            Exercises.TrapT();
            yield return ResetInPlace(trap, chef);
            if (trap.HasTriggeredVar.Value)
                yield break;

            yield return TripTrap(trap, rat);
            Exercises.TrapT();
            Exercises.TrapT();
            yield return Delay(.5f);
            yield return CheckInjuryHelp(helper, rat, help, stunned: true, caught: true);
            yield return CheckTrapBait(chef);
            yield return CheckOutletInjuries(rat, helper, help);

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

            // 先救下醒着的受困鼠，再重练一次，在救醒读条中换课。
            foreach (bool awake in new[] { true, false })
            {
                Room.Select(Course.Traps);
                yield return Delay(.8f);
                trap = Exercises.PracticeTrap;
                rack = Exercises.TrapRack;
                Check("retry restores a held native trap without old markers", trap && trap.Pickup.HeldBy == chef &&
                    !trap.HasTriggeredVar.Value && TrapSnare.Remaining(rat) == 0 && !GameObject.Find(MarkRoot) && HoldCleared());
                if (!trap)
                    yield break;
                yield return TrapButton(InteractionKey.RightMouseButton);
                yield return Delay(.4f);
                yield return TripTrap(trap, rat);
                Exercises.TrapT();
                if (awake)
                    yield return WaitForWake(rat);
                Exercises.TrapT();
                yield return Delay(.4f);
                Check("switching to the helper hides the directions without freeing the mouse",
                    helper.IsControlled && CaughtTrap.Target == rat && CaughtTrap.Awake == awake && !GameObject.Find(EscapeRoot));
                if (awake)
                    yield return CheckInjuryHelp(helper, rat, help, stunned: false, caught: true, source: "caught");
            }
            yield return TrapButton(InteractionKey.Use);
            yield return Delay(.2f);
            Check("leave drill during an active rescue", help.IsTimingVar.Value && help.InteractingPlayer == helper &&
                TrapView.Attached(rat) && TrapSnare.Remaining(rat) > 0 && CaughtTrap.Target == rat);
        }
        finally
        {
            TrapProbe.Down = TrapProbe.Up = null;
            DrillInput.Move = null;
            DrillInput.PressSprint = DrillInput.HoldSprint = DrillInput.ReleaseSprint = false;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.45f);
        Check("leaving the drill removes the snare, timer and all local visuals", !Exercises.PracticeTrap &&
            rat.IsControlled && !rat.IsHeldByChef && !rat.IsStunnedOrDead() && !chef.IsHoldingItem &&
            !help.IsTimingVar.Value && help.InteractionTime == 1f && !TrapView.Attached(rat) && TrapSnare.Remaining(rat) <= 0 &&
            !GameObject.Find(PreviewRoot) && !GameObject.Find(MarkRoot) && HoldCleared());
        Check("native stock restored after retries", Object.FindObjectsByType<Mousetrap>(FindObjectsSortMode.None).Length == original &&
            (rack is Pose pose ? trap && trap.IsSpawned && !trap.Pickup.HeldBy &&
                Vector3.Distance(trap.transform.position, pose.position) < .1f : !trap));
    }

    // 单独开一次练习，把原版物件固定在夹口，先验证确实重叠，再等原版 Update 裁决。
    private static IEnumerator CheckTrapBait(ChefController chef)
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
            bottle = Spawn(PrefabManager.instance.PoisonBottlePrefab);
            yield return Delay(.35f);
            Check("a loose bottle alongside the cheese trips the trap without scoring or injuring a rat",
                Touches(cheese) && Touches(bottle) && trap.HasTriggeredVar.Value && GameObject.Find(MarkRoot) && HoldCleared() &&
                TrapAlert(trap) && TrapScore() == score && !trap.Placeable.CanBeInteractedBy(chef) &&
                Exercises.Mice.All(r => !r.IsStunnedOrDead() && !TrapView.Attached(r)));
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

    private static bool TrapAlert(Mousetrap trap) => AlertNear(trap.transform.position);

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
        Check("one native ten-second stun and one twelve-metre injury", trap.HasTriggeredVar.Value && stuns == 1 &&
            timer == 10f && rat.IsStunnedOrDead() && TrapSnare.Remaining(rat) == 12f && TrapView.Attached(rat) &&
            Exercises.Mice.Skip(1).All(r => !r.IsStunnedOrDead() && !TrapView.Attached(r)));
        Check("the ground trap catches only its victim and offers no directions during stun",
            CaughtTrap.Target == rat && !CaughtTrap.Awake && CaughtTrap.Progress == 0 && !GameObject.Find(EscapeRoot));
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
        Check("stun keeps all twelve metres without refreshing the three-second marker",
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
                if (step < 2)
                    DrillInput.Move = OrderAxes[direction];
                else
                    TrapProbe.Direction = OrderKeys[direction];
                if (step == 0)
                    TrapProbe.TurnFrame = Time.frameCount + 1;
                yield return step == 0 ? Delay(.55f) : null;
                DrillInput.Move = Vector2.zero;
                TrapProbe.Direction = null;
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
            TrapProbe.Direction = null;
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
        float raw = 0, gaps = 0, walked = 0, lastAttached = 0;
        float timeout = Time.time + (allTheWay ? 18f : 4f);
        bool grounded = rat.IsGroundedOrClimbing;
        DrillInput.PressSprint = DrillInput.HoldSprint = !allTheWay;
        while (rat.IsControlled && TrapSnare.Remaining(rat) > 0 && Time.time < timeout)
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
            lastAttached = walked;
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
        Room.Trace($"Trap walk start={start:F3} end={foot.position:F3} raw={raw:F3} gaps={gaps:F3} last={lastAttached:F3} walked={walked:F3} remaining={remaining:F3} cries={TrapProbe.Played}/{TrapProbe.Calls} invalid={TrapProbe.InvalidCry}");
        Check("walking and sprinting trigger occasional positional pain cries, without moving the trap",
            rat.IsControlled && TrapProbe.Played - played >= (allTheWay ? 2 : 1) && TrapProbe.Played == TrapProbe.Calls &&
            !TrapProbe.InvalidCry && TrapProbe.SprintCry == !allTheWay && trap.HasTriggeredVar.Value &&
            Vector3.Distance(trap.transform.position, original) < .02f && OnlyRealTraps());
        if (allTheWay)
        {
            Check("twelve metres of walking, not straight-line displacement, releases the mouse",
                lastAttached is > 11.5f and < 12.15f && walked is >= 11.95f and < 12.4f &&
                Vector3.Distance(start, foot.position) < 3 && remaining == 0 && Jobs.State(rat).TrapMeters == 0 &&
                !TrapView.Attached(rat));
            int calls = TrapProbe.Calls;
            DrillInput.Move = Vector2.up;
            yield return Delay(.8f);
            DrillInput.Move = Vector2.zero;
            Check("a recovered mouse can walk without crying", TrapProbe.Calls == calls);
        }
        else
        {
            int calls = TrapProbe.Calls;
            yield return Delay(2.35f);
            Check("standing still beyond the next cry stays silent without losing the injury",
                walked > .5f && remaining is > 7 and < 11.6f && TrapView.Attached(rat) &&
                TrapProbe.Calls == calls && Mathf.Abs(TrapSnare.Remaining(rat) - remaining) < .02f);
        }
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
            // 回到同一片空地，避免救助者也碰到插座。传送和眩晕都不应扣除路程。
            rat.TeleportTo(home.position, home.rotation);
            yield return Delay(.35f);
            Check("only the shocked mouse has a twelve-metre injury", TrapView.Attached(rat) && HoldCleared() &&
                Jobs.State(rat).TrapMeters == 12f && !GameObject.Find(MarkRoot) &&
                Exercises.Mice.Skip(1).All(r => !r.IsStunnedOrDead() && !TrapView.Attached(r)));
            if (!trap || !TrapView.Attached(rat))
                continue;

            Exercises.TrapT();
            bool stunned = i == 0;
            if (!stunned)
            {
                yield return Delay(5f);
                Check("natural recovery from shock leaves the injury for treatment", rat.IsControlled && HoldCleared() &&
                    !rat.IsStunnedOrDead() && TrapView.Attached(rat) && Jobs.State(rat).TrapMeters > 11.95f);
            }
            Exercises.TrapT();
            yield return Delay(.5f);
            yield return CheckInjuryHelp(helper, rat, help, stunned, source: "outlet");
        }
    }

    private static IEnumerator CheckInjuryHelp(RatController helper, RatController rat, RatReviveInteractable help,
        bool stunned, bool caught = false, string source = "trap")
    {
        var copy = new RatLab.API.TextTable(typeof(TrapSnare), "traps");
        float seconds = caught ? 4f : 1f;
        string action = caught ? Room.Lessons.Format("trap.unclip", 4f) : copy[stunned ? "revive" : "release"];
        string progress = caught ? Room.Lessons["trap.unclipping"] : copy[stunned ? "reviving" : "releasing"];
        bool Unchanged() => CaughtTrap.Target == (caught ? rat : null) && rat.IsStunnedOrDead() == stunned &&
            help.InteractionTime == seconds && TrapView.Attached(rat);
        string mode = stunned ? "stunned" : "awake";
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
            yield return TrapButton(InteractionKey.Use);
            yield return Delay(caught ? .1f : .25f);
            Check("native help timer starts without instant release", help.IsTimingVar.Value &&
                help.InteractingPlayer == helper && help.FillAmountVar.Value is > 0 and < 1 && Unchanged());
            if (!stunned)
                Snapshot(source + "-help");
            yield return TrapButton(InteractionKey.Use, up: true);
            yield return Delay(1f);
            Check("releasing Use cancels a partial rescue", !help.IsTimingVar.Value && Unchanged() &&
                TrapSnare.Remaining(rat) > 0);
        }
        yield return TrapButton(InteractionKey.Use);
        float started = Time.time;
        yield return Delay(seconds * .5f);
        Check($"{source} {mode} rescue still in progress halfway through", help.IsTimingVar.Value &&
            help.InteractingPlayer == helper && Unchanged() && help.FillAmountVar.Value is > .35f and < .75f &&
            help.GetStatusBarText() == progress);
        while (help.IsTimingVar.Value && Time.time - started < seconds + .5f)
            yield return null;
        float elapsed = Time.time - started;
        yield return Delay(.2f);
        Check($"{source} full Use hold frees the {mode} mouse in {elapsed:F3}s of {seconds}s",
            Mathf.Abs(elapsed - seconds) < .2f && !help.IsTimingVar.Value && help.InteractionTime == 1f &&
            !rat.IsStunnedOrDead() && rat.StunTimer <= 0 && !TrapView.Attached(rat) && TrapSnare.Remaining(rat) == 0 &&
            !help.CanBeInteractedBy(helper) && !helper.PossibleInteractables.Contains(help) && HoldCleared());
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
