using System.Collections;
using System.Collections.Generic;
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
                if (trial == ChefTrial.Exile && Room.HasArg("-ratlab-gap-check"))
                    yield return CheckRopeGap(rat);
                else if (trial == ChefTrial.Exile)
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
        var heights = new List<float>();
        foreach (var pace in new[] { RopePace.Fast, RopePace.Extreme, RopePace.Normal })
        {
            if (pace != RopePace.Fast)
                yield return RestartRope(rat, pace);
            yield return RestartRope(rat);
            if (!ExileLab.Running)
                yield break;
            yield return MixedRopes(rat, RopeAttempt.Clear, heights);
        }
        yield return RestartRope(rat, RopePace.Fast);
        foreach (var attempt in new[] { RopeAttempt.JumpHigh, RopeAttempt.TapTall })
        {
            yield return RestartRope(rat);
            if (!ExileLab.Running)
                yield break;
            yield return MixedRopes(rat, attempt, heights);
        }
        // 不要求每局都抽到中间段。合看五局，旧版三段按厘米抽高的绳子达不到这个条件。
        Check("rope samples intermediate heights between the former bands, including fractions of a cm",
            heights.Any(h => h is > .40f and < .90f && Mathf.Abs(h * 100f - Mathf.Round(h * 100f)) > .01f));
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
                // 开头也可能连着几根从头顶通过。
                float until = Time.time + 30f;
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

    private enum RopeAttempt { Clear, JumpHigh, TapTall }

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

    private static bool RopeHud(int index, int misses, bool gap = false)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>().transform;
        string Read(string line)
        {
            var node = screen.Find("Room practice/" + line);
            return node && node.gameObject.activeInHierarchy && node.TryGetComponent<TMPro.TextMeshProUGUI>(out var text)
                ? text.text : "";
        }
        string difficulty = Room.Lessons[ExileLab.Pace switch
        {
            RopePace.Normal => "exile.normal",
            RopePace.Fast => "exile.fast",
            _ => "exile.extreme"
        }];
        string prefix = gap ? "exile.gap." : "exile.";
        string intro = index == 1 ? Room.Lessons.Prompt(prefix + "move", PracticeHud.JumpKey) : "";
        bool ok = Read("Action") == intro &&
            Read("Goal") == Room.Lessons.Format(prefix + "run", index, RopeRound.Count, misses, RopeRound.Limit, difficulty) &&
            Read("Controls") == PracticeHud.Copy["controls.common"] + "      " + Room.Lessons[prefix + "controls"];
        if (!ok)
            Room.Trace($"Rope HUD {index} actual={Read("Goal")}/{Read("Action")}/{Read("Controls")}");
        return ok;
    }

    private static IEnumerator CheckRopeGap(RatController rat)
    {
        var original = GameObject.Find(RopeName);
        bool regular = ExileLab.Running && !ExileLab.Game.Gap && ExileLab.Pace == RopePace.Fast;
        yield return OrderInput.Tap(Key.Y);
        Check("gap Y replaces the ordinary rope", regular && !original && ExileLab.Running && ExileLab.Game.Gap);
        foreach (var pace in new[] { RopePace.Fast, RopePace.Extreme, RopePace.Normal })
        {
            if (pace != RopePace.Fast)
                yield return RestartRope(rat, pace);
            var rope = GameObject.Find(RopeName);
            var lower = rope ? rope.transform.Find("Braid")?.GetComponent<MeshRenderer>() : null;
            var upper = rope ? rope.transform.Find("Upper braid")?.GetComponent<MeshRenderer>() : null;
            bool ready = ExileLab.Running && ExileLab.Game.Gap && ExileLab.Pace == pace && lower && upper &&
                !rope.GetComponentInChildren<Collider>() && RopeHud(1, 0, gap: true);
            Check($"gap {pace} shows both boundaries after switching", ready);
            if (!ready)
                yield break;
            if (pace == RopePace.Fast)
                TrialSnapshot("gap-start");

            // 跳过启程时的半帧，在实景中量同一根的匀速区段和净空。
            float z = lower.bounds.center.z;
            float until = Time.time + 1.5f;
            while (lower.bounds.center.z > z - .1f && Time.time < until)
                yield return null;
            z = lower.bounds.center.z;
            float at = Time.time;
            yield return Delay(.12f);
            float speed = (z - lower.bounds.center.z) / (Time.time - at);
            float width = upper.bounds.min.y - lower.bounds.max.y;
            var (first, opening) = pace switch
            {
                RopePace.Fast => (2.8f, .68f),
                RopePace.Extreme => (3f, .58f),
                _ => (2.6f, .80f)
            };
            Check($"gap {pace} first speed={speed:F3} opening={width:F3}",
                Mathf.Abs(speed - first) < .02f && Mathf.Abs(width - opening) < .002f);
        }

        foreach (bool faults in new[] { false, true })
        {
            yield return RestartRope(rat);
            if (!ExileLab.Running || !ExileLab.Game.Gap || ExileLab.Game.Pace != RopePace.Normal)
            {
                Check("gap R keeps the selected mode and difficulty", false);
                yield break;
            }
            yield return JumpGaps(rat, faults);
        }
        var old = GameObject.Find(RopeName);
        yield return OrderInput.Tap(Key.Y);
        var standard = GameObject.Find(RopeName);
        Check("gap Y restores one ordinary rope and resets misses", !old && standard &&
            !standard.transform.Find("Upper braid") && ExileLab.Running && !ExileLab.Game.Gap &&
            ExileLab.Game.Misses == 0 && RopeHud(1, 0) && Mathf.Abs(rat.HungerAmountVar.Value - .65f) < .001f);
    }

    // 原生鼠不同持键时长的实测跳高。只按可见开口的中点选起跳提前量和松键时刻。
    private static (float Lead, float Hold) GapJump(float target) => target switch
    {
        < .60f => (.235f, .046f),
        < .75f => (.260f, .094f),
        < .92f => (.287f, .145f),
        < 1.04f => (.324f, .219f),
        _ => (.405f, .40f)
    };

    private static IEnumerator JumpGaps(RatController rat, bool faults)
    {
        var game = ExileLab.Game;
        var rope = GameObject.Find(RopeName);
        var shadow = GameObject.Find(AnchorName);
        var home = ExileLab.Origin;
        var start = BanishCourse.Spawn;
        var cc = rat.CharacterController;
        var parts = rope.GetComponentsInChildren<MeshRenderer>();
        MeshRenderer Part(string name) => parts.FirstOrDefault(r => r.name == name && r.enabled);
        var lower = Part("Braid");
        var upper = Part("Upper braid");
        var cords = Part("Cords");
        var curtain = Part("Upper cords");
        if (!lower || !upper || !cords || !curtain || !Part("Upper spools") || !Part("Spools"))
        {
            Check("gap uses two visible ropes, cords and spools", false);
            yield break;
        }
        var finish = RopeFinish(parts);
        int observed = 0, seen = 0, presses = 0, landings = 0, below = 0, above = 0;
        bool active = false, acted = false, missTop = false, missBottom = false;
        bool visuals = true, response = true, charges = true, inputs = true;
        float lastZ = lower.bounds.center.z, lastGap = lastZ - TrialFeet(rat).z;
        float lastFoot = cc.bounds.min.y - start.y, lastHead = cc.bounds.max.y - start.y;
        float floor = 0, ceiling = 0, release = 0, decisionAt = 0, decisionZ = 0, crossedAt = 0;
        float minTarget = float.MaxValue, maxTarget = 0;
        float until = Time.time + 31f;
        while (ExileLab.Running && rope && Time.time < until)
        {
            LayoutInput.Jump = false;
            if (release > 0 && Time.time >= release)
            {
                AnnexInput.Release = true;
                release = 0;
            }
            var feet = TrialFeet(rat);
            float foot = feet.y - start.y, head = cc.bounds.max.y - start.y;
            if (!cc.isGrounded && foot > .08f)
                active = true;
            if (active && cc.isGrounded)
            {
                active = false;
                landings++;
            }
            float z = lower.bounds.center.z, gap = z - feet.z;
            if (observed == 0 || z > lastZ + 1f)
            {
                observed++;
                acted = false;
                floor = lower.bounds.max.y - start.y;
                ceiling = upper.bounds.min.y - start.y;
                // 选一处低开口故意满跳撞上绳，另一次完全不跳触下绳。
                missTop = faults && above == 0 && ceiling < 1.23f;
                missBottom = faults && below == 0 && !missTop;
            }
            float target = (floor + ceiling - cc.bounds.size.y) * .5f;
            var (lead, hold) = missTop ? (.41f, .40f) : GapJump(target);
            float speed = (lastZ - z) / Mathf.Max(.0001f, Time.deltaTime);
            if (!acted && gap > 0 && gap <= lead * speed)
            {
                acted = true;
                decisionAt = Time.time;
                decisionZ = z;
                visuals &= RopeHud(observed, above + below, gap: true) &&
                    parts.SequenceEqual(rope.GetComponentsInChildren<MeshRenderer>()) &&
                    finish.SequenceEqual(RopeFinish(parts));
                inputs &= cc.isGrounded && rat.InFirstPerson();
                if (!missBottom)
                {
                    LayoutInput.Jump = true;
                    presses++;
                    release = Time.time + hold;
                }
            }
            if (game.Resolved > seen)
            {
                seen++;
                crossedAt = Time.time;
                float t = Mathf.InverseLerp(lastGap, gap, 0);
                float footAt = Mathf.Lerp(lastFoot, foot, t), headAt = Mathf.Lerp(lastHead, head, t);
                bool low = footAt < floor, high = headAt > ceiling;
                if (low)
                    below++;
                if (high)
                    above++;
                minTarget = Mathf.Min(minTarget, target);
                maxTarget = Mathf.Max(maxTarget, target);
                float measured = (decisionZ - z) / Mathf.Max(.001f, Time.time - decisionAt);
                float opening = Mathf.Lerp(.80f, .64f, (seen - 1) / 14f);
                visuals &= Mathf.Abs(lower.bounds.max.y - start.y - floor) < .001f &&
                    Mathf.Abs(upper.bounds.min.y - start.y - ceiling) < .001f &&
                    Mathf.Abs(upper.bounds.center.z - z) < .001f &&
                    Mathf.Abs(cords.bounds.min.y - start.y) < .001f &&
                    Mathf.Abs(curtain.bounds.min.y - upper.bounds.center.y) < .001f &&
                    Mathf.Abs(game.Top - floor) < .001f && Mathf.Abs(game.Ceiling - ceiling) < .001f &&
                    Mathf.Abs(ceiling - floor - opening) < .002f;
                response &= acted && observed == seen && lastGap >= -.00002f && gap <= .00002f &&
                    Mathf.Abs(measured - (2.6f + .22f * (seen - 1))) < .08f &&
                    low == missBottom && high == missTop && (missBottom ? cc.isGrounded : active);
                Room.Trace($"Gap {seen} speed={measured:F3} opening={floor:F3}..{ceiling:F3} " +
                    $"body={footAt:F3}..{headAt:F3} low={low} high={high} dt={Time.deltaTime:F3} " +
                    $"misses={game.Misses} food={rat.HungerAmountVar.Value:F2}");
            }

            int hits = above + below;
            charges &= game.Resolved == seen && game.Misses == hits &&
                Mathf.Abs(rat.HungerAmountVar.Value - RopeHunger(hits)) < .001f;
            if (faults && hits == 2 && cc.isGrounded && Time.time - crossedAt > .42f)
                break;
            lastZ = z;
            lastGap = gap;
            lastFoot = foot;
            lastHead = head;
            yield return null;
        }
        LayoutInput.Jump = AnnexInput.Release = false;
        string label = faults ? "gap deliberate hits" : "gap clean run";
        Check(label + " has aligned edges, narrowing space and no HUD answers", visuals && seen > 0);
        Check(label + " matches measured crossings and native jumps", response && inputs &&
            presses == landings && presses == seen - below);
        Check(label + " charges once per contact", charges && seen > 0);
        if (faults)
        {
            Check("gap hitting each edge once costs two steps and 40 hunger", below == 1 && above == 1 &&
                ExileLab.Running && !game.Fell && Mathf.Abs(start.z - TrialFeet(rat).z - .92f) < .025f &&
                Mathf.Abs(rat.HungerAmountVar.Value - .25f) < .001f);
        }
        else
        {
            yield return Delay(.25f);
            Check("gap clears all 15 randomized openings unhurt and returns home", seen == 15 && presses == 15 &&
                minTarget < .60f && maxTarget > 1.04f && above + below == 0 && game.Won && !game.Fell &&
                !shadow && !rope && RopeReturned(rat, home, 0, "exile.gap.home"));
        }
    }

    // 同一个网格也能按材质槽单独换色，连同发光色一起比对。
    private static (Mesh, Material, Color, Vector4)[] RopeFinish(MeshRenderer[] parts)
    {
        var paint = new MaterialPropertyBlock();
        return parts.SelectMany(part => part.sharedMaterials.Select((material, i) =>
        {
            part.GetPropertyBlock(paint, i);
            return (part.GetComponent<MeshFilter>().sharedMesh, material,
                paint.GetColor("_BaseColor"), paint.GetVector("_EmissiveColor"));
        })).ToArray();
    }

    // 按画面中绳身和垂线的高度选动作，前后两帧的位移决定何时按键。交会时独立量胶囊上下沿。
    private static IEnumerator MixedRopes(RatController rat, RopeAttempt attempt, List<float> heights)
    {
        var game = ExileLab.Game;
        var start = BanishCourse.Spawn;
        var home = ExileLab.Origin;
        var shadow = GameObject.Find(AnchorName);
        var rope = GameObject.Find(RopeName);
        var cc = rat.CharacterController;
        var parts = rope.GetComponentsInChildren<MeshRenderer>(true);
        var braid = parts.FirstOrDefault(r => r.name == "Braid");
        var cords = parts.FirstOrDefault(r => r.name == "Cords");
        bool complete = braid && cords && parts.Length == 4 && parts.Any(r => r.name == "Spools") &&
            parts.Any(r => r.name == "Rail arms") && parts.All(r => r.TryGetComponent<MeshFilter>(out var f) && f.sharedMesh) &&
            !rope.transform.root.GetComponentsInChildren<MeshRenderer>(true)
                .Any(r => r.name.StartsWith("Cue ", System.StringComparison.Ordinal));
        Check($"rope {game.Pace} {attempt} uses one braid with cords and no signals", complete);
        if (!complete)
            yield break;
        var finish = RopeFinish(parts);
        float standingHead = cc.bounds.max.y - start.y;
        int jumps = 0, landings = 0, presses = 0, seen = 0, observed = 0, misses = 0;
        int low = 0, tall = 0, overhead = 0;
        bool airborne = false, geometry = true, prompts = true, eyes = true, motion = true, hunger = true;
        bool acted = false, jump = false, tap = false, hit = false, sameLook = true;
        float previousSpeed = 0, maxDrift = 0, pressedAt = 0, pressedZ = 0, release = 0;
        float lastZ = braid.bounds.center.z, lastGap = lastZ - TrialFeet(rat).z;
        float lastFoot = cc.bounds.min.y - start.y, lastHead = standingHead;
        float top = 0, bottom = 0;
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
            float head = cc.bounds.max.y - start.y;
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

            float z = braid.bounds.center.z, gap = z - feet.z;
            if (observed == 0 || z > lastZ + 1f)
            {
                observed++;
                acted = false;
                top = braid.bounds.max.y - start.y;
                bottom = cords.bounds.min.y - start.y;
                if (attempt == RopeAttempt.Clear && game.Pace == RopePace.Fast)
                {
                    if (bottom > standingHead && overhead == 0)
                        TrialSnapshot("exile-high");
                    else if (top is >= 1.0499f and <= 1.1101f && tall == 0)
                        TrialSnapshot("exile-medium");
                    else if (top <= .4001f && low == 0)
                        TrialSnapshot("exile-low");
                }
                if (attempt == RopeAttempt.Clear && game.Pace == RopePace.Extreme && observed == 1)
                    TrialSnapshot("exile-extreme");
                if (attempt == RopeAttempt.Clear && game.Pace == RopePace.Normal && observed == 1)
                    TrialSnapshot("exile-normal");
            }

            bool clearUnder = bottom > standingHead;
            bool shortJump = top <= .4001f;
            bool nearPeak = !clearUnder && top >= 1.0499f;
            bool wrongTap = attempt == RopeAttempt.TapTall && nearPeak && misses == 0;
            float lead = shortJump || wrongTap ? .25f : .41f;
            float approach = (lastZ - z) / Mathf.Max(.0001f, Time.deltaTime);
            if (!acted && gap > 0 && gap <= lead * approach)
            {
                acted = true;
                hit = wrongTap || clearUnder && attempt == RopeAttempt.JumpHigh && misses == 0;
                jump = !clearUnder || hit;
                tap = shortJump || wrongTap;
                pressedAt = Time.time;
                pressedZ = z;
                prompts &= RopeHud(observed, misses);
                sameLook &= parts.SequenceEqual(rope.GetComponentsInChildren<MeshRenderer>()) &&
                    parts.All(r => r.enabled) && finish.SequenceEqual(RopeFinish(parts));
                if (jump)
                {
                    LayoutInput.Jump = true;
                    presses++;
                    release = Time.time + (tap ? .05f : .40f);
                }
            }

            if (game.Resolved > seen)
            {
                seen++;
                heights.Add(top);
                if (shortJump)
                    low++;
                if (nearPeak)
                    tall++;
                if (clearUnder)
                    overhead++;
                if (hit)
                    misses++;
                float speed = (pressedZ - z) / Mathf.Max(.001f, Time.time - pressedAt);
                float fraction = Mathf.InverseLerp(lastGap, gap, 0);
                float footAt = Mathf.Lerp(lastFoot, height, fraction);
                float headAt = Mathf.Lerp(lastHead, head, fraction);
                bool collision = footAt < top && headAt > bottom;
                bool pose = jump ? airborne && (tap ? footAt < .80f : footAt > 1f) : cc.isGrounded;
                bool shape = Mathf.Abs(braid.bounds.size.y - .08f) < .001f &&
                    Mathf.Abs(braid.bounds.size.z - .08f) < .001f && braid.bounds.size.x > 2f &&
                    Mathf.Abs(braid.bounds.max.y - start.y - top) < .001f &&
                    Mathf.Abs(cords.bounds.max.y - braid.bounds.center.y) < .001f &&
                    Mathf.Abs(cords.bounds.min.y - start.y - bottom) < .001f &&
                    Mathf.Abs(cords.bounds.center.z - z) < .001f &&
                    Mathf.Abs(bottom - Mathf.Max(0f, top - 1f)) < .001f &&
                    (clearUnder ? top is >= 1.2399f and <= 1.3201f : top is >= .1999f and <= 1.1101f);
                geometry &= shape && acted && seen == observed && game.Wave == seen && pose && hit == collision &&
                    Mathf.Abs(game.Top - top) < .001f && Mathf.Abs(game.Bottom - bottom) < .001f;
                motion &= lastGap >= -.00002f && gap <= .00002f && pressedZ > feet.z &&
                    speed > previousSpeed && Mathf.Abs(speed - game.Speed) < .08f;
                previousSpeed = speed;
                Room.Trace($"Rope {game.Pace} {attempt} {seen} speed={speed:F3} rope={bottom:F3}..{top:F3} " +
                    $"jump={jump} tap={tap} body={footAt:F3}..{headAt:F3} hit={collision} shape={shape} pose={pose} " +
                    $"gap={lastGap:F4}..{gap:F4} misses={game.Misses} food={rat.HungerAmountVar.Value:F2}");
                if (attempt == RopeAttempt.Clear && game.Pace == RopePace.Fast && jump && jumps == 1)
                    TrialSnapshot("exile-jump");
                if (hit)
                    TrialSnapshot(tap ? "exile-short-hit" : "exile-high-hit");
            }
            hunger &= game.Misses == misses && Mathf.Abs(rat.HungerAmountVar.Value - RopeHunger(misses)) < .001f;
            lastZ = z;
            lastGap = gap;
            lastFoot = height;
            lastHead = head;
            yield return null;
        }
        LayoutInput.Jump = AnnexInput.Release = false;
        string label = $"rope {game.Pace} {attempt}";
        Room.Trace($"Rope {game.Pace} {attempt} sightings={seen} low={low} nearPeak={tall} overhead={overhead} presses={presses} " +
            $"jumps={jumps} landings={landings} drift={maxDrift:F3} elapsed={Time.time - begin:F3}");
        Check(label + " keeps one mesh and palette without HUD answers", prompts && sameLook && seen == 15);
        Check(label + " matches the visible rope and capsule at every crossing", geometry && seen == 15);
        Check(label + " only charges when hit, on the crossing frame", hunger && seen == 15);
        Check(label + " stays first-person during accelerating sweeps", eyes && motion && seen == 15);
        yield return Delay(.25f);
        float endSpeed = game.Pace switch { RopePace.Normal => 5.68f, RopePace.Fast => 6.58f, _ => 7.2f };
        int errors = attempt == RopeAttempt.Clear ? 0 : 1;
        Check(label + $" completes the course with {errors} deliberate hit(s)", game.Won && !game.Fell &&
            Mathf.Abs(previousSpeed - endSpeed) < .08f && seen == 15 && low > 0 && tall > 0 &&
            overhead is >= 3 and <= 5 && misses == errors && presses == seen - overhead + (attempt == RopeAttempt.JumpHigh ? 1 : 0) &&
            jumps == presses && landings == presses && Mathf.Abs(maxDrift - errors * RopeRound.Step) < .04f);
        Check("rope win keeps the remaining hunger with no shadow", !shadow && !rope &&
            RopeReturned(rat, home, errors, "exile.home"));
        TrialSnapshot(errors == 0 ? "exile-win-" + game.Pace : "exile-win-" + attempt);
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
        var cords = rope.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.name == "Cords");
        if (!cords)
        {
            Check("rope has visible lower edges in the stationary run", false);
            yield break;
        }
        var previous = TrialFeet(rat);
        float longest = 0, highest = 0, landedAt = -1f;
        int settled = 0, moving = 0, seen = 0, hits = 0;
        bool smooth = true, lava = false, lamps = true, charges = true;
        float until = Time.time + 30f;
        while (ExileLab.Running && Time.time < until)
        {
            yield return tick;
            if (!ExileLab.Running)
                break;
            var feet = TrialFeet(rat);
            if (game.Resolved > seen)
            {
                seen++;
                if (cords.bounds.min.y < rat.CharacterController.bounds.max.y)
                    hits++;
            }
            charges &= game.Resolved == seen && game.Misses == hits &&
                Mathf.Abs(rat.HungerAmountVar.Value - RopeHunger(hits)) < .001f;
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
        Check("rope standing still only takes damage from ropes below the head", charges && hits == 3 && seen >= 3);
        Check("rope missed sweeps push one smooth step each", smooth && longest < RopeRound.Step * .5f &&
            settled == 3 && game.Misses == 3 && highest < .05f);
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
