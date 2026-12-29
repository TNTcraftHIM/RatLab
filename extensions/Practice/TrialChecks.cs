using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private const string AnchorName = "RatLab · Exile Anchor";
    private const string RopeName = "RatLab · Rope";

    private static Vector3 TrialFeet(RatController rat)
    {
        var bounds = rat.CharacterController.bounds;
        return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
    }

    private static void TrialSnapshot(string name)
    {
        if (Room.HasArg("-ratlab-preview") && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            Snapshot(name);
    }

    private static int TrialGhosts() =>
        GameManager.instance.AllPlayerControllers.Count(p => p && p.IsSpawned && p is GhostController);

    private static IEnumerator CheckTrial(ChefTrial trial)
    {
        var rat = Exercises.Mice[0];
        var move = DrillInput.Move;
        try
        {
            DrillInput.Move = Vector2.zero;
            yield return Delay(.25f);
            bool ready = Round.Active && Room.Silent && Room.Trial == trial && Room.HasArg("-ratlab-verify") &&
                GameManager.instance.InTestModeVar.Value && GameManager.instance.GetControlledPlayerController() == rat &&
                rat && rat.CanControlCharacter() && rat.CharacterController.isGrounded;
            Check(trial + " starts with the local rat standing under player control", ready);
            if (ready)
            {
                if (trial == ChefTrial.Exile)
                    yield return CheckExile(rat);
                else
                    yield return CheckPortals(rat);
            }
        }
        finally
        {
            LayoutInput.Jump = AnnexInput.Release = false;
            if (trial == ChefTrial.Exile)
                OrderInput.Release();
            DrillInput.Move = move;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.35f);
        Check(trial + " leaves a normal practice rat without a ghost, gates or course", Round.Active &&
            Room.Trial == ChefTrial.None && Room.Current == Course.Sprint && Exercises.CurrentJob == Job.Trickster &&
            !ExileLab.Running && ExileLab.Game == null && !PortalLab.Active &&
            !GameObject.Find("RatLab · Banish") && !GameObject.Find(RopeName) &&
            !GameObject.Find("RatLab · Portals") && !GameObject.Find(AnchorName) && TrialGhosts() == 0 &&
            Exercises.Mice[0] == rat && rat.CanControlCharacter() && rat.InFirstPerson() && !rat.HeldObject &&
            rat.CharacterController.isGrounded && rat.HungerAmountVar.Value == 1f);
    }

    private static bool ReturnedFromExile(RatController rat, Vector3 home, float hunger)
    {
        var feet = TrialFeet(rat);
        var view = GameCamera.instance.Cam.transform;
        var heading = Room.Trial == ChefTrial.Orders ? LayoutDrills.Flat(rat.FirstPersonCameraPosition.forward) :
            Vector3.forward;
        float yaw = Vector3.Angle(LayoutDrills.Flat(view.forward), heading);
        float eyeGap = Vector3.Distance(view.position, rat.FirstPersonCameraPosition.position);
        bool floor = FieldEffects.Floor(feet, out var ground) && Mathf.Abs(ground.point.y - feet.y) < .035f;
        Room.Trace($"Exile return feet={feet:F3} floor={floor} yawError={yaw:F2} eyeGap={eyeGap:F3}");
        return !ExileLab.Running && rat.CanControlCharacter() && rat.InFirstPerson() &&
            floor && rat.CharacterController.isGrounded && yaw < 2f && eyeGap < .15f &&
            Vector3.Distance(rat.CharacterController.transform.position, home) < .22f && TrialGhosts() == 0 &&
            Mathf.Abs(rat.HungerAmountVar.Value - hunger) < .001f && !GameObject.Find("RatLab · Banish") &&
            !GameObject.Find(RopeName) && !GameObject.Find(AnchorName);
    }

    private static bool VisualAnchor(GameObject anchor)
    {
        if (!anchor || Vector3.Distance(anchor.transform.position, ExileRound.Origin) > .01f ||
            anchor.GetComponentsInChildren<Component>(true).Any(c => c is not (Transform or MeshRenderer or MeshFilter)))
            return false;
        var parts = anchor.GetComponentsInChildren<MeshRenderer>();
        Room.Trace($"Exile anchor at={anchor.transform.position:F3} meshes={parts.Length}");
        return parts.Any(p => p.enabled && p.name == "rat") && parts.All(p => !p.receiveShadows &&
            p.shadowCastingMode == ShadowCastingMode.Off && p.TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh &&
            p.sharedMaterials.Length > 0 && p.sharedMaterials.All(m => m &&
                m.renderQueue == (int)RenderQueue.Transparent && m.GetColor(FadedLit.Tint).a is > 0 and < 1));
    }

    private static IEnumerator CheckExile(RatController rat)
    {
        var start = BanishCourse.Spawn;
        var rope = GameObject.Find(RopeName);
        var anchor = GameObject.Find(AnchorName);
        Room.Trace($"Rope start={start:F3} feet={TrialFeet(rat):F3} hunger={rat.HungerAmountVar.Value:F2}");
        Check("rope starts with the same live rat on a solid platform", ExileLab.Running && ExileLab.Rat == rat &&
            LayoutDrills.Standing(rat, start) && FieldEffects.Floor(start, out var hit) &&
            Mathf.Abs(hit.point.y - start.y) < .035f && hit.collider.transform.root.name == "RatLab · Banish");
        Check("rope leaves a translucent visual without a second body", VisualAnchor(anchor));
        Check("rope is visible without a blocking collider", rope && rope.GetComponentInChildren<Renderer>() &&
            !rope.GetComponentInChildren<Collider>());
        Check("rope starts at fast pace with the native first-person view",
            ExileLab.Pace == RopePace.Fast && RopeEyes(rat));
        var prefab = PrefabManager.instance.RatObject.GetComponent<RatController>();
        Check("rope keeps the native prefab's 30 second starvation period", prefab &&
            Mathf.Abs(prefab.StarveTime - 30f) < .001f && rat.StarveTime == prefab.StarveTime);
        TrialSnapshot("exile-start");

        // 先在运行中按 R，避免进房和切换语言占用第一波的预备时间。
        foreach (var pace in new[] { RopePace.Fast, RopePace.Extreme, RopePace.Normal })
        {
            if (pace != RopePace.Fast)
                yield return RestartRope(rat, pace);
            yield return RestartRope(rat);
            if (!ExileLab.Running)
                yield break;
            yield return MixedRopes(rat, RopeAttempt.Clear);
        }
        yield return RestartRope(rat, RopePace.Fast);
        foreach (var attempt in new[] { RopeAttempt.JumpHigh, RopeAttempt.MissLow })
        {
            yield return RestartRope(rat);
            if (!ExileLab.Running)
                yield break;
            yield return MixedRopes(rat, attempt);
        }
        yield return RestartRope(rat);
        if (!ExileLab.Running)
            yield break;
        yield return MissEverySweep(rat);

        // 只预置两个低饱食起值，靠实际漏跳触发扣减。饱食到零仍由原版计时。
        foreach (var (initial, hits) in new[] { (.65f, 1), (.65f, 0), (.22f, 2), (.07f, 1) })
        {
            yield return RestartRope(rat);
            if (!ExileLab.Running)
                yield break;
            var home = ExileLab.Origin;
            var shadow = GameObject.Find(AnchorName);
            if (initial < .65f)
                rat.HungerAmountVar.Value = initial;
            for (int miss = 1; miss <= hits; miss++)
            {
                float until = Time.time + 4f;
                while (ExileLab.Running && ExileLab.Game.Misses < miss && Time.time < until)
                    yield return null;
                float left = Mathf.Max(0f, initial - .20f * miss);
                Check($"rope {initial:P0} hit {miss} leaves a live rat at {left:P0}",
                    ExileLab.Running && ExileLab.Game.Misses == miss && !rat.IsStunnedOrDead() &&
                    Mathf.Abs(rat.HungerAmountVar.Value - left) < .001f);
            }
            yield return OrderInput.Tap(Key.G);
            yield return OrderInput.Tap(Key.G);
            float expected = initial > .60f ? .05f : 0;
            Check($"rope G charges the remaining misses once, initial {initial:P0} hits={hits}", !shadow &&
                !rat.IsStunnedOrDead() && rat.StarveTime == 30f &&
                ReturnedFromExile(rat, home, expected) &&
                ExileLab.Goal == Room.Lessons.Format("exile.leave", Mathf.RoundToInt(expected * 100f)));
        }

        var before = TrialFeet(rat);
        DrillInput.Move = Vector2.up;
        yield return Delay(.28f);
        DrillInput.Move = Vector2.zero;
        Check("rope returns normal movement control in the kitchen", TrialFeet(rat).z > before.z + .06f);
        // 最后从尚未结算的新一局直接换课，检查上层的统一清场。
        yield return RestartRope(rat);
    }

    private static IEnumerator RestartRope(RatController rat, RopePace? change = null)
    {
        var oldRope = GameObject.Find(RopeName);
        var shadow = GameObject.Find(AnchorName);
        int id = Round.Id;
        var pace = change ?? ExileLab.Pace;
        var key = change.HasValue ? Key.T : Key.R;
        yield return OrderInput.Tap(key);
        var game = ExileLab.Game;
        Check($"rope {key} restarts at {pace} with a fresh room and shadow", Round.Id == id + 1 &&
            !oldRope && !shadow && ExileLab.Running && ExileLab.Remaining is > 28.5f and <= 30f &&
            game != null && ExileLab.Pace == pace && game.Pace == pace && game.Wave == 1 &&
            game.Resolved == 0 && game.Misses == 0 && !game.Won && !game.Fell && Mathf.Abs(game.Offset) < .001f &&
            GameObject.Find(RopeName) && VisualAnchor(GameObject.Find(AnchorName)) && ExileLab.Rat == rat &&
            TrialGhosts() == 0 && Mathf.Abs(rat.HungerAmountVar.Value - .65f) < .001f &&
            LayoutDrills.Standing(rat, BanishCourse.Spawn) && RopeEyes(rat));
    }

    private enum RopeAttempt { Clear, JumpHigh, MissLow }

    private static float RopeHunger(int hits) => hits switch { 0 => .65f, 1 => .45f, 2 => .25f, _ => .05f };

    private static bool RopeReturned(RatController rat, Vector3 home, int hits, string result) =>
        ReturnedFromExile(rat, home, RopeHunger(hits)) &&
        ExileLab.Goal == Room.Lessons.Format(result, Mathf.RoundToInt(RopeHunger(hits) * 100f));

    private static bool RopeEyes(RatController rat)
    {
        var cam = GameCamera.instance;
        var eye = rat.FirstPersonCameraPosition;
        return rat.InFirstPersonVar.Value && rat.InFirstPerson() && !cam.InFreeModeOrEndOfGame &&
            Vector3.Distance(cam.Cam.transform.position, eye.position) < .15f &&
            Vector3.Angle(cam.Cam.transform.forward, eye.forward) < 2f;
    }

    private static bool RopeHud(RopeKind kind, int index, int misses, Transform root)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>().transform;
        string Read(string line)
        {
            var node = screen.Find("Room practice/" + line);
            return node && node.gameObject.activeInHierarchy && node.TryGetComponent<TMPro.TextMeshProUGUI>(out var text)
                ? text.text : "";
        }
        string key = kind switch
        {
            RopeKind.Low => "exile.low",
            RopeKind.Medium => "exile.medium",
            _ => "exile.high"
        };
        string difficulty = Room.Lessons[ExileLab.Pace switch
        {
            RopePace.Normal => "exile.normal",
            RopePace.Fast => "exile.fast",
            _ => "exile.extreme"
        }];
        bool normal = ExileLab.Pace == RopePace.Normal;
        var signs = root.GetComponentsInChildren<MeshRenderer>()
            .Where(r => r.enabled && r.name.StartsWith("Cue ", System.StringComparison.Ordinal)).ToArray();
        bool arrow = normal ? signs.Length == 1 && signs[0].name == "Cue " + kind : signs.Length == 0;
        bool ok = arrow && Read("Action") == Room.Lessons[normal ? key : "exile.judge"] &&
            Read("Goal") == Room.Lessons.Format("exile.run", index, RopeRound.Count, misses, RopeRound.Limit, difficulty) &&
            Read("Controls").Contains(Room.Lessons.Prompt("exile.move", PracticeHud.JumpKey));
        if (!ok)
            Room.Trace($"Rope HUD {index} {kind} arrow={arrow} actual={Read("Goal")}/{Read("Action")}/{Read("Controls")}");
        return ok;
    }

    // 从本轮正在渲染的绳身识别高度。跳键只发按下、松开沿，触绳时独立量胶囊上下沿。
    private static IEnumerator MixedRopes(RatController rat, RopeAttempt attempt)
    {
        var game = ExileLab.Game;
        var start = BanishCourse.Spawn;
        var home = ExileLab.Origin;
        var shadow = GameObject.Find(AnchorName);
        var rope = GameObject.Find(RopeName);
        var cc = rat.CharacterController;
        int jumps = 0, landings = 0, presses = 0, seen = 0, observed = 0, misses = 0;
        int low = 0, medium = 0, high = 0;
        bool airborne = false, geometry = true, prompts = true, eyes = true, motion = true, hunger = true;
        bool acted = false, jump = false, hit = false;
        float previousSpeed = 0, maxDrift = 0, pressedAt = 0, pressedZ = 0, release = 0;
        float top = 0, bottom = 0;
        var kind = RopeKind.Low;
        float begin = Time.time;
        while (ExileLab.Running && rope && Time.time - begin < 33f)
        {
            LayoutInput.Jump = false;
            if (release > 0 && Time.time >= release)
            {
                AnnexInput.Release = true;
                release = 0;
            }
            var feet = TrialFeet(rat);
            float height = feet.y - start.y;
            eyes &= rat.InFirstPerson() && rat.InFirstPersonVar.Value;
            maxDrift = Mathf.Max(maxDrift, LayoutDrills.Flat(feet - start).magnitude);
            if (cc.isGrounded && airborne)
            {
                landings++;
                airborne = false;
            }
            if (!cc.isGrounded && !airborne && height > .08f)
            {
                jumps++;
                airborne = true;
            }
            if (game.Wave != observed)
            {
                observed = game.Wave;
                acted = false;
                var braid = rope.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "Braid" && r.enabled);
                if (!braid)
                {
                    Check($"rope {observed} has a visible braid", false);
                    break;
                }
                top = braid.bounds.max.y - start.y;
                bottom = braid.bounds.min.y - start.y;
                kind = top - bottom > .5f ? RopeKind.High : top > .5f ? RopeKind.Medium : RopeKind.Low;
                geometry &= kind == game.Kind && Mathf.Abs(top - game.Top) < .01f &&
                    Mathf.Abs(bottom - (kind == RopeKind.High ? .30f : top - .08f)) < .01f;
                if (attempt == RopeAttempt.Clear && game.Pace == RopePace.Fast && kind == RopeKind.High && high == 0)
                    TrialSnapshot("exile-high");
                if (attempt == RopeAttempt.Clear && game.Pace == RopePace.Fast && kind == RopeKind.Medium && medium == 0)
                    TrialSnapshot("exile-medium");
                if (attempt == RopeAttempt.Clear && game.Pace == RopePace.Extreme && observed == 1)
                    TrialSnapshot("exile-extreme");
                if (attempt == RopeAttempt.Clear && game.Pace == RopePace.Normal && observed == 1)
                    TrialSnapshot("exile-normal");
            }
            if (!acted && game.Resolved < observed && game.UntilSweep <= (kind == RopeKind.Low ? .25f : .41f))
            {
                acted = true;
                hit = kind == RopeKind.High && attempt == RopeAttempt.JumpHigh && misses == 0 ||
                    kind == RopeKind.Low && attempt == RopeAttempt.MissLow;
                jump = kind == RopeKind.High ? hit : !hit;
                pressedAt = Time.time;
                pressedZ = rope.transform.position.z;
                prompts &= RopeHud(kind, observed, game.Misses, rope.transform.root);
                if (jump)
                {
                    LayoutInput.Jump = true;
                    presses++;
                    release = Time.time + (kind == RopeKind.Low ? .05f : .40f);
                }
            }
            if (game.Resolved > seen)
            {
                seen++;
                if (kind == RopeKind.Low)
                    low++;
                else if (kind == RopeKind.Medium)
                    medium++;
                else
                    high++;
                if (hit)
                    misses++;
                float z = rope.transform.position.z;
                float speed = (pressedZ - z) / Mathf.Max(.001f, Time.time - pressedAt);
                float head = cc.bounds.max.y - start.y;
                bool collision = height < top && (kind != RopeKind.High || head > bottom);
                hunger &= Mathf.Abs(rat.HungerAmountVar.Value - RopeHunger(misses)) < .001f;
                geometry &= acted && seen == observed && game.Misses == misses && hit == collision &&
                    (jump ? airborne : cc.isGrounded) && (kind != RopeKind.Low || height < .8f);
                motion &= speed >= previousSpeed - .02f && Mathf.Abs(speed - game.Speed) < .08f &&
                    pressedZ > feet.z && z <= feet.z + .01f;
                previousSpeed = speed;
                Room.Trace($"Rope {game.Pace} {attempt} {seen} {kind} speed={speed:F3} braid={bottom:F3}..{top:F3} " +
                    $"jump={jump} body={height:F3}..{head:F3} hit={collision} misses={game.Misses} food={rat.HungerAmountVar.Value:F2}");
                if (attempt == RopeAttempt.Clear && game.Pace == RopePace.Fast && seen == 1)
                    TrialSnapshot("exile-jump");
                if (attempt == RopeAttempt.JumpHigh && hit)
                    TrialSnapshot("exile-high-hit");
            }
            yield return null;
        }
        LayoutInput.Jump = AnnexInput.Release = false;
        Room.Trace($"Rope {game.Pace} {attempt} sightings={seen} low={low} medium={medium} high={high} presses={presses} " +
            $"jumps={jumps} landings={landings} drift={maxDrift:F3} elapsed={Time.time - begin:F3}");
        Check($"rope {game.Pace} {attempt} visible heights match signals and HUD bindings", prompts && geometry && seen > 0);
        Check($"rope {game.Pace} {attempt} only charges when hit, on the crossing frame", hunger && seen > 0);
        Check($"rope {game.Pace} {attempt} stays first-person during accelerating sweeps", eyes && motion);
        yield return Delay(.25f);
        if (attempt != RopeAttempt.MissLow)
        {
            float endSpeed = game.Pace switch { RopePace.Normal => 5.68f, RopePace.Fast => 6.58f, _ => 7.2f };
            int errors = attempt == RopeAttempt.JumpHigh ? 1 : 0;
            Check($"rope {game.Pace} completes the course with {errors} deliberate hit(s)", game.Won && !game.Fell &&
                Mathf.Abs(previousSpeed - endSpeed) < .08f &&
                seen == 15 && low == 6 && medium == 5 && high == 4 && misses == errors &&
                presses == low + medium + errors && jumps == presses && landings == presses &&
                Mathf.Abs(maxDrift - errors * RopeRound.Step) < .04f);
            Check("rope win keeps the remaining hunger with no shadow", !shadow && !rope &&
                RopeReturned(rat, home, errors, "exile.home"));
            TrialSnapshot(errors == 0 ? "exile-win-" + game.Pace : "exile-win-after-hit");
        }
        else
            Check("rope missing only three low ropes drops the rat into lava", low == 3 && game.Misses == 3 &&
                game.Fell && !game.Won && !shadow && !rope && RopeReturned(rat, home, 3, "exile.lava"));
    }

    // 不送跳跃。逐物理步检查三次后退的方向、距离与步长，最后必须量到在岩浆上的真实落地。
    private static IEnumerator MissEverySweep(RatController rat)
    {
        var game = ExileLab.Game;
        var start = BanishCourse.Spawn;
        var home = ExileLab.Origin;
        var shadow = GameObject.Find(AnchorName);
        var rope = GameObject.Find(RopeName);
        var tick = new WaitForFixedUpdate();
        float drift = 0;
        foreach (var axis in new[] { Vector2.up, Vector2.left, Vector2.down, Vector2.right })
        {
            DrillInput.Move = axis;
            for (int i = 0; i < 6; i++)
            {
                yield return tick;
                drift = Mathf.Max(drift, LayoutDrills.Flat(TrialFeet(rat) - start).magnitude);
            }
        }
        DrillInput.Move = Vector2.zero;
        Check("rope prevents moving around the rope with WASD", drift < .02f && game.Misses == 0);
        var previous = TrialFeet(rat);
        float longest = 0, highest = 0, landedAt = -1f;
        int settled = 0, moving = 0;
        bool smooth = true, lava = false, lamps = true;
        float until = Time.time + 15f;
        while (ExileLab.Running && Time.time < until)
        {
            yield return tick;
            if (!ExileLab.Running)
                break;
            var feet = TrialFeet(rat);
            float step = previous.z - feet.z;
            previous = feet;
            highest = Mathf.Max(highest, feet.y - start.y);
            longest = Mathf.Max(longest, step);
            smooth &= Mathf.Abs(feet.x - start.x) < .02f && step >= -.002f;
            if (step > .001f)
                moving++;
            float retreat = start.z - feet.z;
            if (game.Misses == settled + 1 && Mathf.Abs(retreat - game.Misses * RopeRound.Step) < .003f)
            {
                settled++;
                smooth &= moving >= 3;
                lamps &= rope && rope.transform.root.GetComponentsInChildren<MeshRenderer>()
                    .Count(r => r.name == "Safety lights" && r.enabled) == 3 - settled;
                Room.Trace($"Rope retreat hit={settled} distance={retreat:F3} movingSteps={moving} longest={longest:F3}");
                moving = 0;
                if (settled == 1)
                    TrialSnapshot("exile-miss");
            }
            if (!lava && game.Fell && rat.CharacterController.isGrounded && feet.y <= BanishCourse.LavaY + .04f)
            {
                if (landedAt < 0f)
                    landedAt = Time.time;
                // 先让 Update 判定真正落地，再等 LateUpdate 刷新画布。
                if (Time.time - landedAt < .12f || ExileLab.Goal != Room.Lessons["exile.falling"])
                    continue;
                lava = true;
                Room.Trace($"Rope lava feet={feet:F3} surface={BanishCourse.LavaY:F3} misses={game.Misses}");
                TrialSnapshot("exile-lava");
            }
        }
        Check("rope missed sweeps push one smooth step each", smooth && longest < RopeRound.Step * .5f &&
            settled == 3 && game.Misses == 3 && game.Resolved == 3 && highest < .05f);
        Check("rope loses a light with each miss and lands in lava on the third", lamps && lava && game.Fell && !game.Won);
        yield return Delay(.25f);
        Check("rope lava returns alive at 5% hunger with no shadow", !shadow && !rope &&
            RopeReturned(rat, home, 3, "exile.lava"));
        TrialSnapshot("exile-return");
    }

    private static IEnumerator CheckPortals(RatController rat)
    {
        var spawn = TrialFeet(rat);
        bool ready = PortalLab.Active && PortalLab.Side == 0 && PortalLab.Count == 0;
        Check("portals open at A with no transfers", ready);
        if (!ready)
            yield break;
        var trim = GameObject.Find("RatLab · Portals");
        Check("both portal frames are present without extra collision", trim &&
            trim.GetComponentsInChildren<MeshRenderer>().Length == 2 && !trim.GetComponentInChildren<Collider>());
        Check("portals connect separate walls at right angles", Vector3.Distance(PortalLab.Gate(0), PortalLab.Gate(1)) > 1f &&
            Mathf.Abs(Vector3.Dot(PortalLab.Forward(0), PortalLab.Forward(1))) < .01f);
        TrialSnapshot("portals-A");
        yield return CrossPortal(rat, 0, back: false);
        if (PortalLab.Side == 1 && PortalLab.Count == 1)
            yield return CrossPortal(rat, 1, back: true);
        yield return Delay(.35f);
        Check("portals W then S returns without another trigger", PortalLab.Count == 2 && PortalLab.Side == 0 &&
            rat.CharacterController.isGrounded && rat.CanControlCharacter());
        if (PortalLab.Side == 0)
        {
            TrialSnapshot("portals-return");
            yield return StrafePortal(rat, Vector2.left, "A");
            yield return StrafePortal(rat, Vector2.right, "D");
        }

        // 单独用练习房 T、G 在另一头摆位叼奶酪，后续穿门仍只按 W。
        PortalLab.Focus();
        PortalLab.Cheese();
        yield return Delay(.35f);
        var cheese = rat.HeldObject;
        Check("portals T sets up B and G supplies cheese", PortalLab.Side == 1 && cheese &&
            cheese.IsSpawned && cheese.ItemId == PrefabManager.instance.CheeseTrianglePrefab.ItemId &&
            cheese.GetComponent<RatEatable>() && cheese.HeldBy == rat);
        TrialSnapshot("portals-B-cheese");
        if (PortalLab.Side == 1)
            yield return CrossPortal(rat, 1, back: false);
        yield return Delay(.35f);
        Check("portals crossing from B keeps the same carried item", PortalLab.Side == 0 &&
            cheese && rat.HeldObject == cheese && cheese.HeldBy == rat);
        Room.StartTrial(ChefTrial.Portals);
        yield return Delay(.35f);
        Check("portals retry restores A, empty hands and a fresh counter", !trim && PortalLab.Active && PortalLab.Side == 0 &&
            PortalLab.Count == 0 && !rat.HeldObject && (!cheese || !cheese.IsSpawned) && LayoutDrills.Standing(rat, spawn));
    }

    // 两端的入口法向不同。过门前后保持同一键，每个物理步检查镜头方向、速度和真实位移。
    private static IEnumerator CrossPortal(RatController rat, int side, bool back)
    {
        var tick = new WaitForFixedUpdate();
        var view = GameCamera.instance.Cam.transform;
        var toward = PortalLab.Forward(side);
        var away = -PortalLab.Forward(1 - side);
        var entry = PortalLab.Gate(side);
        var exit = PortalLab.Gate(1 - side);
        int count = PortalLab.Count;
        string name = $"portal {side}->{1 - side} {(back ? "S" : "W")}";
        var start = TrialFeet(rat);
        var item = rat.HeldObject;
        var before = start;
        var incoming = Vector3.zero;
        int steps = 0;
        float sign = back ? -1 : 1;
        var sight = LayoutDrills.Flat(view.forward).normalized * sign;
        DrillInput.Move = Vector2.up * sign;
        while (steps++ < 110 && PortalLab.Count == count)
        {
            before = TrialFeet(rat);
            incoming = LayoutDrills.Flat(rat.Velocity);
            yield return tick;
        }
        var after = TrialFeet(rat);
        var outgoing = LayoutDrills.Flat(rat.Velocity);
        bool crossed = PortalLab.Count == count + 1 && PortalLab.Side == 1 - side;
        Room.Trace($"{name} start={start:F3} steps={steps} entry={entry:F3} before={before:F3} vIn={incoming:F4} " +
            $"exit={exit:F3} after={after:F3} vOut={outgoing:F4} count={PortalLab.Count}");
        Check(name + " walks into one plane and emerges beside the other", crossed && steps > 2 &&
            Vector3.Dot(sight, toward) > .998f && Vector3.Dot(before - start, toward) > .1f &&
            Vector3.Distance(before, entry) < .15f && Vector3.Distance(after, exit) < .23f &&
            Vector3.Dot(after - exit, away) > 0 && rat.CanControlCharacter() && !rat.GetCurrentTeleport());
        if (!crossed)
        {
            DrillInput.Move = Vector2.zero;
            yield break;
        }
        float speed = Vector3.Dot(incoming, toward);
        Check(name + " rotates momentum without stopping", speed > .004f && Vector3.Dot(outgoing, away) > speed * .8f &&
            outgoing.magnitude < incoming.magnitude * 1.25f && Vector3.Dot(outgoing.normalized, away) > .998f);
        float travel = 0, minimum = float.MaxValue, maxYaw = 0;
        float grip = item ? Vector3.Distance(item.transform.position, rat.GetItemPosition()) : 0;
        int moves = 0;
        for (; moves < 36 && travel < .25f; moves++)
        {
            var previous = TrialFeet(rat);
            yield return tick;
            var feet = TrialFeet(rat);
            minimum = Mathf.Min(minimum, Vector3.Dot(feet - previous, away));
            maxYaw = Mathf.Max(maxYaw, Vector3.Angle(LayoutDrills.Flat(view.forward) * sign, away));
            if (item)
                grip = Mathf.Max(grip, Vector3.Distance(item.transform.position, rat.GetItemPosition()));
            travel = Vector3.Dot(feet - after, away);
            if (PortalLab.Count != count + 1)
                break;
        }
        DrillInput.Move = Vector2.zero;
        Room.Trace($"{name} travel={travel:F3} ticks={moves} minStep={minimum:F4} maxYaw={maxYaw:F2} count={PortalLab.Count}");
        Check(name + " keeps moving along the new camera axis without bouncing back", moves > 1 &&
            travel >= .25f && minimum > speed * .5f && maxYaw < 2f && PortalLab.Count == count + 1 &&
            PortalLab.Side == 1 - side && rat.InFirstPerson() && rat.CanControlCharacter());
        if (item)
            Check($"{name} keeps cheese at the grip, maximum gap {grip:F3}m", grip < .22f);
    }

    private static IEnumerator StrafePortal(RatController rat, Vector2 key, string name)
    {
        var tick = new WaitForFixedUpdate();
        var view = GameCamera.instance.Cam.transform;
        var axis = LayoutDrills.Flat(view.right).normalized * key.x;
        var start = TrialFeet(rat);
        var delta = Vector3.zero;
        DrillInput.Move = key;
        for (int i = 0; i < 20 && delta.magnitude < .10f; i++)
        {
            yield return tick;
            delta = LayoutDrills.Flat(TrialFeet(rat) - start);
        }
        DrillInput.Move = Vector2.zero;
        yield return Delay(.3f);
        Room.Trace($"Portal {name} axis={axis:F3} delta={delta:F3}");
        Check($"portal {name} follows the horizontal camera axis", Vector3.Dot(delta, axis) > .06f &&
            Vector3.Angle(delta, axis) < 3f && PortalLab.Side == 0 && PortalLab.Count == 2 && rat.CanControlCharacter());
    }
}
