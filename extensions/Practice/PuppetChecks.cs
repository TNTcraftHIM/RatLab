using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private const float MaxPuppetEdge = .004f;
    private static Mesh TargetRim(int index) =>
        AccessTools.StaticFieldRefAccess<List<Mesh>>(typeof(ScoutVision), "Rims").ElementAtOrDefault(index);

    private static void CheckPuppetHud(string step)
    {
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var practice = screen.transform.Find("Room practice");
        var hud = screen.transform.Find("RatLab Skill");
        var taunt = screen.InteractElements.Find(e => e && e.Enable && e.ControlName?.ToLowerInvariant() == "taunt");
        var labels = screen.GetComponentsInChildren<TMPro.TextMeshProUGUI>()
            .Where(l => l.transform.IsChildOf(hud) || l.transform.IsChildOf(practice))
            .Select(l => l.text).ToArray();
        Room.Trace($"Hud {step} {taunt?.InteractText.text} / " + string.Join(" | ", labels));
        if (step == "passenger")
        {
            Check("the passenger sees the reason, not the pilot's controls", !practice.gameObject.activeInHierarchy &&
                !taunt && labels.Any(s => s.Contains("说话")));
            return;
        }
        if (step == "active")
        {
            var emote = screen.InteractElements.Find(e => e && e.Enable && e.ControlName?.ToLowerInvariant() == "emote");
            Check("the emote line has the correct native binding", emote &&
                emote.ControlText.text == InputController.instance.GetActionDisplayString(emote.ControlName));
            if (emote)
            {
                emote.ControlText.text = InputController.instance.GetActionDisplayString(InteractionKey.Use);
                emote.UpdateText();
                Check("a row reused for interaction restores the emote key", emote.ControlText.text ==
                    InputController.instance.GetActionDisplayString(emote.ControlName));
            }
        }
        Check($"{step} has a bound skill and a single cooldown", practice.gameObject.activeInHierarchy &&
            !labels.Any(s => s.Contains("未绑定")) && labels.Count(s => s.Contains("冷却")) <= 1);
        if (step == "released")
            Check("release leaves only a cooldown", labels.Any(s => s.StartsWith("冷却 ")) &&
                !labels.Contains("伪装中"));
        else
            // 发动前借原版挑衅那一行写动作名，生效后动作名只写在技能条上。
            Check($"{step} labels the actual binding", taunt &&
                (step == "active" ? labels.Contains("解除伪装") : taunt.InteractText.text == "伪装") &&
                labels.Any(s => s.Contains(HudArt.Binding("Taunt"))) && !labels.Any(s => s.Contains("冷却")));
        if (step == "released")
            return;
        var ally = Exercises.Mice[1];
        var template = Puppeteer.Text[step == "active" ? "puppeteer.active" : "puppeteer.target"];
        Check($"the {step} hint names the stand-in", labels.Contains(template.Replace("{target}", TarotHud.Name(ally))));
        if (step == "ready")
        {
            // 鼻子不变形，描边网格比它宽出的一半就是边宽。量错距离时会顶到上限 12 毫米，糊住半张脸。
            var nose = (SkinnedMeshRenderer)ally.HighlightedRenderers[0];
            var rim = TargetRim(0);
            var bare = new Mesh();
            nose.BakeMesh(bare, useScale: false);
            static float Width(Mesh mesh) => mesh.vertices.Max(v => v.x) - mesh.vertices.Min(v => v.x);
            float edge = rim ? (Width(rim) - Width(bare)) / 2f : 0f;
            Object.Destroy(bare);
            Check($"the target outline is a thin line, got {edge * 1000:F1} mm", edge is > .001f and < MaxPuppetEdge);
        }
    }

    // 选中队友后再让尾巴左右摆。提前烘好的描边只能跟上静止的鼻子。
    private static IEnumerator CheckPuppetTail(RatController ally)
    {
        int index = ally.HighlightedRenderers.FindIndex(r => r.name == "tail");
        var tail = (SkinnedMeshRenderer)ally.HighlightedRenderers[index];
        var ik = ally.GetComponentInChildren<TailIk>();
        var solve = AccessTools.Method(typeof(TailIk), "LateUpdate");
        var pose = new GameObject("Practice target tail").AddComponent<MirrorPoseProbe>();
        var read = pose.gameObject.AddComponent<MirrorFigureProbe>();
        var bare = new Mesh();
        try
        {
            yield return null;
            Vector3[] previous = null;
            float travel = 0, gap = 0;
            void Sample()
            {
                tail.BakeMesh(bare, useScale: false);
                var rim = TargetRim(index);
                if (!rim || rim.vertexCount != bare.vertexCount)
                    return;
                var points = bare.vertices;
                gap = Mathf.Max(gap, points.Zip(rim.vertices, Vector3.Distance).Max());
                if (previous != null)
                    travel = points.Zip(previous, Vector3.Distance).Max();
                previous = points;
            }

            foreach (int sign in new[] { -1, 1 })
            {
                pose.Sample = () =>
                {
                    var saved = ik.TailTarget.position;
                    try
                    {
                        // 原版 RatAnimation.DetermineRatTailTarget 的横摆幅度为 0.2 米。
                        ik.TailTarget.position = saved + ally.RatAnimation.transform.right * (sign * .2f);
                        solve.Invoke(ik, null);
                        read.Sample = Sample;
                    }
                    finally
                    {
                        ik.TailTarget.position = saved;
                    }
                };
                yield return null;
            }
            Check($"the tail moves beyond both outline widths, moved {travel * 1000:F1} mm", travel > 2 * MaxPuppetEdge);
            Check($"the target outline follows both tail poses, max gap {gap * 1000:F1} mm", gap is > .001f and < MaxPuppetEdge);
        }
        finally
        {
            Object.Destroy(bare);
            Object.Destroy(pose.gameObject);
        }
    }

    private static bool VisibleRat(RatController rat)
    {
        var point = GameCamera.instance.Cam.WorldToViewportPoint(rat.AllVisuals.position);
        return point.z > 0 && point.x is > .05f and < .95f && point.y is > .05f and < .95f &&
            rat.RatAnimation.RatRenderers.Any(r => r && r.enabled && !r.forceRenderingOff);
    }

    private static bool MaskedRat(RatController rat) => rat.RatAnimation.RatRenderers.Count > 0 &&
        rat.RatAnimation.RatRenderers.All(r => r && r.forceRenderingOff);

    // 只在导出自检截图的同步调用中临时取景。输入、移动与每个正常渲染帧都用原版镜头。
    private static void PuppetShot(string name, RatController rat, RatController helper)
    {
        if (!Room.HasArg("-ratlab-preview"))
            return;
        var camera = GameCamera.instance;
        var position = camera.transform.position;
        var rotation = camera.transform.rotation;
        float fov = camera.Cam.fieldOfView;
        var origin = rat.AllVisuals.position;
        var forward = Vector3.ProjectOnPlane(rat.FirstPersonCameraPosition.forward, Vector3.up).normalized;
        var side = Vector3.Cross(Vector3.up, forward);
        var focus = (origin + helper.AllVisuals.position) * .5f;
        var offset = side * 1.12f + Vector3.up * .42f;
        Light fill = null;
        if (helper.IsHeldByChef)
        {
            var cook = Exercises.Chef.CharacterController.transform;
            offset = (cook.right + cook.forward * .86f + Vector3.up * .53f).normalized *
                Mathf.Max(.85f, Vector3.Distance(origin, helper.AllVisuals.position) * 1.48f);
        }
        else if (Puppet.Active)
        {
            focus = origin + forward * .07f;
            offset = side * .63f + forward * .07f + Vector3.up * .24f;
        }
        try
        {
            camera.transform.SetPositionAndRotation(focus + offset, Quaternion.LookRotation(-offset));
            camera.Cam.fieldOfView = 44f;
            if (helper.IsHeldByChef)
            {
                // 右手与地面都在厨师阴影里。两组离屏对照保持同一盏灯、同一亮度。
                fill = Object.Instantiate(rat.MyFpsLight);
                fill.transform.position = focus + offset * .5f + Vector3.up * .18f;
                fill.type = LightType.Point;
                fill.shadows = LightShadows.None;
                fill.range = 2.5f;
                fill.intensity = 2.4f;
                fill.enabled = true;
                fill.gameObject.SetActive(true);
                CheckHeldView(helper, name, camera.transform);
            }
            else
                Snapshot(name);
        }
        finally
        {
            if (fill)
            {
                fill.gameObject.SetActive(false);
                Object.Destroy(fill.gameObject);
            }
            camera.transform.SetPositionAndRotation(position, rotation);
            camera.Cam.fieldOfView = fov;
        }
        if (helper.IsHeldByChef)
            Check($"{name} both previews restore the player's camera", camera.transform.position == position &&
                camera.transform.rotation == rotation && Mathf.Approximately(camera.Cam.fieldOfView, fov));
    }

    // 保留能看见地面和厨师的全景对照。俯拍时帽檐会挡住鼠脸，平视手部再检查原鼠模型的像素。
    private static void CheckHeldView(RatController rat, string scene, Transform camera)
    {
        var meshes = rat.RatAnimation.RatRenderers.Where(r => r && r.enabled && !r.forceRenderingOff).ToArray();
        var center = rat.AllVisuals.position;
        VisibleSamples(scene, center, meshes);
        Check($"{scene} the held rat is in the overview", VisibleRat(rat));
        var side = Vector3.ProjectOnPlane(camera.position - center, Vector3.up).normalized;
        camera.position = center + side * .85f - Vector3.up * .04f;
        camera.LookAt(center);
        Check($"{scene} the held rat is visible beside the chef",
            VisibleSamples(scene + "-hand", center, meshes) > 200 && VisibleRat(rat));
    }

    // 投影中心在画面内仍可能被厨师挡住。在同一帧仅隐藏被查的原生模型，比较其投影附近的颜色差。
    private static int VisibleSamples(string scene, Vector3 center, Renderer[] meshes)
    {
        var full = Snapshot(scene, true);
        var point = GameCamera.instance.Cam.WorldToViewportPoint(center);
        if (point.z <= 0 || point.x is <= 0 or >= 1 || point.y is <= 0 or >= 1 || meshes.Length == 0)
            return 0;
        Color32[] empty;
        try
        {
            foreach (var mesh in meshes)
                mesh.forceRenderingOff = true;
            empty = Snapshot(null, true);
        }
        finally
        {
            foreach (var mesh in meshes)
                mesh.forceRenderingOff = false;
        }
        int cx = Mathf.RoundToInt(point.x * 1600), cy = Mathf.RoundToInt(point.y * 900);
        int changed = 0;
        for (int y = Mathf.Max(0, cy - 120); y < Mathf.Min(900, cy + 120); y += 2)
            for (int x = Mathf.Max(0, cx - 120); x < Mathf.Min(1600, cx + 120); x += 2)
            {
                int i = y * 1600 + x;
                var a = full[i];
                var b = empty[i];
                if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) > 45)
                    changed++;
            }
        Room.Trace($"{scene} viewport={point} changed samples={changed}");
        return changed;
    }

    // 脱身提示写在正中的横幅上，同时只有一条。
    private static int EscapeNotices() =>
        (string)AccessTools.Field(typeof(NativeHud), "_bannerText").GetValue(null) == NativeHud.Text["puppet.escaped"] &&
        Time.unscaledTime < (float)AccessTools.Field(typeof(NativeHud), "_bannerUntil").GetValue(null) ? 1 : 0;

    // 和按下技能键走同一条路，当帧就能看到结果。
    private static void Cast(RatController rat) => RoleRuntime.Press(RoleRuntime.Of(Jobs.State(rat).Job));

    private static bool PuppetRayHits(RatController rat, RatController helper)
    {
        var eye = rat.FirstPersonCameraPosition;
        var body = DuelHitbox(helper);
        return body && body.Raycast(new Ray(eye.position, eye.forward), out _, rat.MaxInteractDistance);
    }

    private static bool Refused(RatController rat)
    {
        Cast(rat);
        return !Puppet.Active && !Puppet.Prop;
    }

    // 单机只有一个座位，把控制权交给队友就等于傀儡师换了人，职业会马上收掉伪装。看队友视角这几帧先停住职业计时。
    [HarmonyPatch(typeof(RoleRun), nameof(RoleRun.Tick))]
    private static class SeatHold
    {
        internal static bool On;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify");

        // 跳过原方法时返回值是 false，正好表示没有收招。
        private static bool Prefix() => !On;
    }

    private static IEnumerator CheckPuppeteer(RatController rat, ChefController chef)
    {
        var helper = Exercises.Mice[1];
        var original = helper.RatAnimation.GetRatMaterial();
        int hat = helper.HatIndexVar.Value;
        DrillInput.Move = Vector2.zero;
        try
        {
            yield return CheckPuppetTarget(rat, helper, chef, Course.PuppetAlly);
            yield return CheckStunnedAlly(rat, helper);
            yield return CheckPuppetTarget(rat, helper, chef, Course.PuppetCorpse);
            yield return CheckPuppetLimits(rat, helper, chef);
        }
        finally
        {
            DrillInput.Move = null;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.45f);
        Check("leaving the puppet course restores the solo room", !Puppet.Active && !PuppetPracticeView.ThirdPerson &&
            rat.IsControlled && rat.InFirstPerson() && rat.CanControlCharacter() && !chef.HeldRat &&
            helper.RatStateVar.Value == RatController.RatState.Normal && helper.HatIndexVar.Value == hat &&
            helper.RatAnimation.GetRatMaterial() == original && !MaskedRat(rat) && !MaskedRat(helper) &&
            GameManager.instance.RatControllers.Count(r => r && r.IsSpawned) == 4);
        yield return CheckProps(rat, chef);
    }

    private static IEnumerator CheckStunnedAlly(RatController rat, RatController helper)
    {
        Room.Select(Course.PuppetAlly);
        yield return Delay(.45f);
        Room.Assist(Key.Y);
        float initial = helper.StunTimer;
        Check("Y only stuns the live practice ally", helper.RatStateVar.Value == RatController.RatState.Stunned &&
            initial > 0 && !rat.IsStunnedOrDead() && !Exercises.CanStunAlly);
        Room.Assist(Key.Y);
        Check("a repeated Y cannot restart the stun timer", helper.StunTimer == initial);
        var start = helper.CharacterController.transform.position;
        Cast(rat);
        DrillInput.Move = Vector2.left;
        yield return Delay(.35f);
        DrillInput.Move = Vector2.zero;
        Check("carrying a stunned ally moves the original body and keeps the stun clock running",
            Puppet.IsActor(rat) && Puppet.IsShell(helper) && helper.RatStateVar.Value == RatController.RatState.Stunned &&
            helper.StunTimer > 0 && helper.StunTimer < initial &&
            Vector3.Distance(start, helper.CharacterController.transform.position) > .1f &&
            Vector3.Distance(rat.CharacterController.transform.position, helper.CharacterController.transform.position) < .15f);
        var before = helper.StunTimer;
        Cast(rat);
        Check("setting the ally down neither cures the stun nor grants an escape boost",
            !Puppet.Active && helper.RatStateVar.Value == RatController.RatState.Stunned &&
            helper.StunTimer == before && Jobs.State(rat).BoostUntil == 0);
        Room.Retry();
        Check("retry restores a healthy ally", helper.RatStateVar.Value == RatController.RatState.Normal &&
            helper.StunTimer == 0);
    }

    private static IEnumerator CheckPuppetTarget(RatController rat, RatController helper, ChefController chef, Course course)
    {
        bool dead = course == Course.PuppetCorpse;
        string scene = dead ? "puppet-corpse" : "puppet-live";
        var expected = dead ? RatController.RatState.Dead : RatController.RatState.Normal;
        Room.Select(course);
        // 原版死后三秒才申请幽灵，套上后外层的运动更新会暂停。先等过原版申请时刻。
        yield return Delay(dead ? 3.35f : .6f);
        if (dead)
            Check("the prepared corpse stays dead without spawning a ghost", helper.RatStateVar.Value == expected &&
                !GameManager.instance.AllPlayerControllers.Any(player => player && player.IsSpawned && player is GhostController));
        var own = rat.RatAnimation.GetRatMaterial();
        var material = helper.RatAnimation.GetRatMaterial();
        int hat = rat.HatIndexVar.Value;
        bool events = helper.RatAnimation.Animator.fireEvents;
        float initial = rat.HungerAmountVar.Value;
        Check($"{scene} starts in native first person", !PuppetPracticeView.ThirdPerson && rat.InFirstPerson() &&
            Vector3.Angle(GameCamera.instance.transform.forward, rat.FirstPersonCameraPosition.forward) < 2f);
        float gap = Vector3.Distance(rat.CharacterController.bounds.center, helper.CharacterController.bounds.center);
        Check($"{scene} the crosshair hits the selected body at {gap:F3} m", gap is >= .2f and <= .25f &&
            PuppetRayHits(rat, helper) && RoleRuntime.View.Target == helper.NetworkObject);
        CheckPuppetHud("ready");
        Snapshot(scene + "-ready");
        if (course == Course.PuppetAlly)
            yield return CheckPuppetTail(helper);
        PuppetPracticeView.Toggle();
        yield return Delay(.55f);
        Room.Trace($"{scene} positions actor={rat.AllVisuals.position} target={helper.AllVisuals.position} camera={GameCamera.instance.transform.position}");
        Check($"{scene} T shows two distinct rats in native third person", PuppetPracticeView.ThirdPerson &&
            !rat.InFirstPerson() && !rat.InFirstPersonVar.Value && !Puppet.Active && rat.IsControlled &&
            rat.CanControlCharacter() && !rat.HeldObject && !helper.IsControlled && !helper.IsHeldByChef &&
            helper.ControllingClientIdVar.Value == Exercises.VesselSeat && helper.RatStateVar.Value == expected &&
            material != own && VisibleRat(rat) && VisibleRat(helper) &&
            Jobs.State(rat) is { Job: Job.Puppeteer, Wait: 0, Cooldown: 20 });
        PuppetShot(scene + "-before", rat, helper);

        // 饥饿按游戏帧的 deltaTime 结算。首次离屏截图可能使网络时钟比游戏时间多走一段。
        float start = Time.time;
        double cast = rat.NetworkManager.ServerTime.Time;
        Cast(rat);
        Check($"{scene} F charges five hunger points and starts twenty seconds of cooldown", Puppet.Active &&
            Puppet.Actor == rat && Puppet.Shell == helper && Mathf.Abs(initial - rat.HungerAmountVar.Value - .05f) < .001f &&
            Jobs.State(rat) is { Wait: > 19.9f and <= 20f, Cooldown: 20 } &&
            Jobs.State(rat).PuppetActor == rat.NetworkObjectId && Jobs.State(chef).PuppetShell == helper.NetworkObjectId);
        if (!Puppet.Active)
            yield break;
        yield return Delay(.4f);
        var from = rat.CharacterController.transform.position;
        DrillInput.Move = Vector2.up;
        yield return Delay(.18f);
        Check($"{scene} the living pilot runs in the borrowed skin", rat.RatAnimation.Animator.GetFloat("Speed") > .01f &&
            !rat.RatAnimation.Animator.GetBool("IsDead") && rat.RatAnimation.EyeTransform.gameObject.activeSelf &&
            !rat.RatAnimation.DeadEyeTransform.gameObject.activeSelf && !rat.IsStunnedOrDead() && MaskedRat(helper));
        Snapshot(scene + "-third");
        PuppetShot(scene + "-wearing", rat, helper);
        DrillInput.Move = Vector2.zero;
        yield return Delay(.6f);
        float elapsed = Time.time - start;
        float used = initial - rat.HungerAmountVar.Value;
        Room.Trace($"{scene} time={elapsed:F3} cost={used:F4} actor={rat.AllVisuals.position} shell={helper.AllVisuals.position}");
        Check($"{scene} one hunger point per second while cooldown ticks from the cast", Puppet.Active &&
            Mathf.Abs(used - .05f - elapsed * .01f) < .0005f &&
            System.Math.Abs(Jobs.State(rat).Wait + rat.NetworkManager.ServerTime.Time - cast - 20) < .05);
        Check($"{scene} only the pilot shows the borrowed material and hat", Vector3.Distance(from, rat.CharacterController.transform.position) > .03f &&
            VisibleRat(rat) && MaskedRat(helper) && rat.RatAnimation.GetRatMaterial() == material &&
            rat.RatAnimation.RatRenderers.Any(r => r.enabled && r.sharedMaterial == material) &&
            rat.HatHolder.HatId == helper.HatIndexVar.Value && rat.HatIndexVar.Value == hat &&
            helper.RatAnimation.Animator.fireEvents == events && helper.RatAnimation.GetRatMaterial() == material &&
            helper.RatStateVar.Value == expected && !rat.IsLocallyMuted && (dead || !helper.IsLocallyMuted));

        PuppetPracticeView.Toggle();
        yield return Delay(.3f);
        Check($"{scene} T returns to unobstructed first person", rat.InFirstPerson() &&
            !rat.RatAnimation.RatRenderers.Any(r => r.enabled && !r.forceRenderingOff) && MaskedRat(helper));
        CheckPuppetHud("active");
        Snapshot(scene + "-eyes");
        if (!dead)
            yield return CheckPuppetView(rat, helper, true);
        PuppetPracticeView.Toggle();
        yield return Delay(.35f);
        float beforeRelease = rat.HungerAmountVar.Value;
        Cast(rat);
        Check($"{scene} F releases during cooldown without a second fee", !Puppet.Active && Jobs.State(rat).Wait > 0 &&
            Mathf.Abs(rat.HungerAmountVar.Value - beforeRelease) < .001f);
        // 沿原版跟随镜头后退，分开两只鼠看解除后的外观。
        DrillInput.Move = Vector2.down;
        float until = Time.time + .55f;
        while (Time.time < until && Vector3.Distance(rat.CharacterController.transform.position,
                   helper.CharacterController.transform.position) < .48f)
            yield return null;
        DrillInput.Move = Vector2.zero;
        yield return Delay(.35f);
        Check($"{scene} release restores both models", VisibleRat(rat) && VisibleRat(helper) &&
            Vector3.Distance(rat.AllVisuals.position, helper.AllVisuals.position) > .05f &&
            rat.RatAnimation.GetRatMaterial() == own && rat.HatHolder.HatId == hat &&
            helper.RatAnimation.Animator.GetBool("IsDead") == dead &&
            helper.RatAnimation.Animator.fireEvents == events && helper.RatStateVar.Value == expected &&
            rat.CanControlCharacter() && !chef.HeldRat);
        CheckPuppetHud("released");
        Check($"{scene} manual release gives no escape boost or notice", Jobs.State(rat).BoostUntil == 0 && EscapeNotices() == 0);
        PuppetShot(scene + "-released", rat, helper);
        if (!dead)
            yield return CheckPuppetView(rat, helper, false);
        // 回到可选的位置，排除因没瞄准或站得太远而放不出技能。
        var eye = rat.FirstPersonCameraPosition;
        var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
        helper.TeleportTo(rat.CharacterController.transform.position + forward * Exercises.TarotSpacing,
            Quaternion.LookRotation(-forward));
        Physics.SyncTransforms();
        eye.LookAt(DuelHitbox(helper).bounds.center);
        yield return null;
        Check($"{scene} the same stand-in is back in reach during cooldown",
            PuppetRayHits(rat, helper) && RoleRuntime.View.Target == helper.NetworkObject);
        float afterRelease = rat.HungerAmountVar.Value;
        Cast(rat);
        Check($"{scene} another F during cooldown cannot charge again or restart the timer", !Puppet.Active &&
            rat.HungerAmountVar.Value == afterRelease && Jobs.State(rat).Wait > 0 &&
            System.Math.Abs(Jobs.State(rat).Wait + rat.NetworkManager.ServerTime.Time - cast - 20) < .05);
        Room.Select(course);
        yield return Delay(.5f);
        Check($"{scene} R restarts in first person with no remaining cooldown", !PuppetPracticeView.ThirdPerson &&
            rat.InFirstPerson() && Jobs.State(rat).Wait == 0 && rat.HungerAmountVar.Value == initial);
        PuppetPracticeView.Toggle();
        Cast(rat);
        yield return Delay(.45f);
        Check($"{scene} F works again after R", Puppet.IsActor(rat) && Puppet.IsShell(helper));
        double caughtAt = rat.NetworkManager.ServerTime.Time;
        Exercises.Assist(course);
        yield return Delay(.65f);
        float grip = Vector3.Distance(helper.AllVisuals.position, chef.RatHoldTransform.position);
        var point = GameCamera.instance.Cam.WorldToViewportPoint(helper.AllVisuals.position);
        Room.Trace($"{scene} held={chef.HeldRat?.NetworkObjectId} pilot={rat.NetworkObjectId} target={helper.NetworkObjectId} grip={grip:F3} viewport={point}");
        Check($"{scene} G delivers only the outer rat to the chef", !Puppet.Active && chef.HeldRat == helper &&
            helper.IsHeldByChef && !rat.IsHeldByChef && rat.CanControlCharacter() &&
            helper.RatStateVar.Value == expected && !MaskedRat(rat) && !MaskedRat(helper) &&
            rat.RatAnimation.GetRatMaterial() == own && rat.HatHolder.HatId == hat && Jobs.State(rat).Wait > 0);
        Check($"{scene} the real stand-in follows the chef's grip before any preview",
            helper.HeldByVar.Value.TryGet(out ChefController holder) && holder == chef && grip < .08f &&
            helper.RatAnimation.Animator.GetBool("IsHeld") && helper.RatAnimation.RatRenderers.Any(r => r && r.enabled && !r.forceRenderingOff));
        double boostUntil = Jobs.State(rat).BoostUntil;
        Check($"{scene} catching the stand-in gives the pilot two seconds of escape boost and one notice",
            System.Math.Abs(boostUntil - caughtAt - 2) < .05 && Balance.PuppetBoostPercent == 35 && EscapeNotices() == 1);
        PuppetShot(scene + "-caught", rat, helper);
        Exercises.Assist(course);
        yield return Delay(.2f);
        Check($"{scene} G puts down the same rat", !chef.HeldRat && !helper.IsHeldByChef && !rat.IsHeldByChef);
        float deadline = Time.unscaledTime + 2f;
        while (rat.NetworkManager.ServerTime.Time < caughtAt + 2.2 && Time.unscaledTime < deadline)
            yield return null;
        Check($"{scene} boost and notice expire while the disguise cooldown continues",
            Jobs.State(rat) is { BoostUntil: 0, Wait: > 0 } && EscapeNotices() == 0);
        yield return CheckCoveredPuppet(scene, rat, helper, chef);
    }

    private static IEnumerator CheckCoveredPuppet(string scene, RatController rat, RatController helper, ChefController chef)
    {
        var bowl = Object.FindObjectsByType<RatEnterable>(FindObjectsSortMode.None).FirstOrDefault(b =>
            b.IsSpawned && !b.EnteredBy && b.CanBeInteractedBy(rat) && b.GetComponent<PickUpInteractable>().CanBeInteractedBy(chef));
        Check($"{scene} has an empty bowl both sides can use", bowl);
        if (!bowl)
            yield break;
        var item = bowl.GetComponent<PickUpInteractable>();
        var body = item.GetComponent<Rigidbody>();
        var home = new Pose(body.position, body.rotation);
        var last = item.LastHeldBy;
        double Now() => rat.NetworkManager.ServerTime.Time;
        try
        {
            if (Room.Current == Course.Wildcard)
            {
                // 还没叫队友时，G 也应先揭碗。复用原版入碗和练习房抓取验证。
                bowl.StartInteract(rat);
                yield return Delay(.25f);
                Check("wildcard offers to lift the bowl before calling an ally", !rat.HeldObject && !Puppet.Active &&
                    rat.EnteredObject == bowl && bowl.EnteredBy == rat && Jobs.State(rat) is { Job: Job.Puppeteer, Wait: 0 } &&
                    HubLabel("Goal") == Room.Lessons.Format("prop.lift", Balance.PuppetBoostSeconds));
                yield return CheckPropCatch(scene, rat, chef, item);
                Check("wildcard G did not call an ally", helper.ControllingClientIdVar.Value != Exercises.VesselSeat &&
                    !Puppet.Active && HubLabel("Goal") == Room.Lessons["prop.lifted"]);

                // 只固定下一张牌和到期时间。让本局 Tick 换招，厨师一直拿着刚揭开的碗。
                var next = new RotationDeck(new[] { Job.Wildcard }, job => job == Job.Medium, _ => 0);
                AccessTools.Field(typeof(Jobs), "_deck").SetValue(null, next);
                AccessTools.Field(typeof(Jobs), "_rotationAt").SetValue(null, 0d);
                yield return null;
                Cast(rat);
                yield return Delay(.35f);
                var ghost = Projection.Spirit;
                Check("wildcard rotates to Medium and projects while the chef keeps the bowl",
                    Jobs.State(rat).Job == Job.Medium && Projection.Body == rat && ghost && ghost.IsControlled &&
                    chef.HeldObject == item && item.HeldBy == chef && !chef.HeldRat);
                Room.Assist(Key.G);
                Check("projected wildcard G only drops the bowl without grabbing a rat or calling an ally",
                    item && item.IsSpawned && !item.HeldBy && !chef.IsHoldingItem && !rat.IsHeldByChef &&
                    ghost && ghost.IsControlled && Projection.Spirit == ghost && !Puppet.Active &&
                    helper.ControllingClientIdVar.Value != Exercises.VesselSeat);
                yield break;
            }
            foreach (bool manual in new[] { true, false })
            {
                Room.Retry();
                yield return Delay(.4f);
                Cast(rat);
                bowl.StartInteract(rat);
                yield return Delay(.25f);
                Check($"{scene} only the pilot enters the bowl with the stand-in", Puppet.IsShell(helper) &&
                    !helper.EnteredObject && bowl.EnteredBy == rat && rat.EnteredObject == bowl &&
                    Vector3.Distance(item.transform.position, rat.AllVisuals.position + bowl.HoldOffset) < .03f);
                if (manual)
                {
                    Cast(rat);
                    Check($"{scene} F under the bowl releases both layers without a boost", !Puppet.Active &&
                        !rat.EnteredObject && !bowl.EnteredBy && !item.HeldBy && Jobs.State(rat) is { BoostUntil: 0, Wait: > 0 });
                    // 同帧重练。原版尚未重新显示鼠身，重置抓取器也要成功。
                    continue;
                }
                // 三次 G 都走原课操作，先揭碗、放下，再由真实抓取判定交出替身。
                Check($"{scene} the lesson offers to lift the bowl", HubLabel("Goal") ==
                    Room.Lessons.Format("prop.lift", Balance.PuppetBoostSeconds));
                double lifted = Now();
                Room.Assist(Key.G);
                yield return Delay(.25f);
                double until = Jobs.State(rat).BoostUntil;
                Check($"{scene} G lifts the bowl and boosts the pilot without taking the stand-in", chef.HeldObject == item &&
                    item.HeldBy == chef && !chef.HeldRat && !rat.EnteredObject && !bowl.EnteredBy && Puppet.IsActor(rat) &&
                    Puppet.IsShell(helper) && System.Math.Abs(until - lifted - 2) < .05 &&
                    HubLabel("Goal") == Room.Lessons["prop.lifted-paired"]);
                Room.Assist(Key.G);
                Check($"{scene} G sets down the same bowl", !chef.IsHoldingItem && !item.HeldBy && Puppet.IsShell(helper));
                yield return null;
                double caught = Now();
                Room.Assist(Key.G);
                yield return Delay(.25f);
                Check($"{scene} the next G takes the stand-in and refreshes the escape boost", chef.HeldRat == helper &&
                    helper.IsHeldByChef && !rat.IsHeldByChef && !Puppet.Active && Jobs.State(rat).BoostUntil > until &&
                    System.Math.Abs(Jobs.State(rat).BoostUntil - caught - 2) < .05 && EscapeNotices() == 1);
            }
        }
        finally
        {
            if (bowl.EnteredBy)
                bowl.LetRatLeaveServerRpc();
            if (item.HeldBy)
                item.Drop(item.HeldBy);
            Exercises.MoveProp(body, home);
            item.LastHeldBy = last;
            Physics.SyncTransforms();
        }
    }

    // 两只练习鼠都归本机所有。仅切换原版控制码，让真实相机连续跟随被套队友的视角。
    private static IEnumerator CheckPuppetView(RatController pilot, RatController shell, bool fitted)
    {
        var local = pilot.ControllingClientIdVar.Value;
        var seat = shell.ControllingClientIdVar.Value;
        var original = shell.FirstPersonCameraPosition.rotation;
        try
        {
            SeatHold.On = fitted;
            pilot.ControllingClientIdVar.Value = seat;
            shell.ControllingClientIdVar.Value = local;
            shell.FirstPersonCameraPosition.rotation = Quaternion.Euler(0, 90, 0) * pilot.FirstPersonCameraPosition.rotation;
            yield return Delay(.35f);
            var forward = GameCamera.instance.transform.forward;
            if (!fitted)
            {
                Check("released teammate controls their own view and movement", !PuppetView.Watching(shell) &&
                    GameManager.instance.GetControlledPlayerController() == shell && shell.CanControlCharacter() &&
                    Vector3.Distance(GameCamera.instance.transform.position, shell.GetCameraPosition()) < .08f &&
                    Vector3.Angle(forward, shell.FirstPersonCameraPosition.forward) < 2f);
                yield break;
            }
            Check("the live teammate watches the pilot without receiving movement or losing voice", PuppetView.Watching(shell) &&
                GameManager.instance.GetControlledPlayerController() == shell && !shell.CanControlCharacter() &&
                !shell.IsLocallyMuted && pilot.InFirstPerson() && GameCamera.instance.Cam.cullingMask != 0 &&
                Vector3.Angle(forward, pilot.FirstPersonCameraPosition.forward) < 2f &&
                Vector3.Angle(forward, shell.FirstPersonCameraPosition.forward) > 45f);
            CheckPuppetHud("passenger");
            Snapshot("puppet-live-teammate");
            CheckPuppetWall(pilot, shell);
            pilot.InFirstPersonVar.Value = false;
            Check("teammate third-person view follows the pilot", !shell.InFirstPerson());
        }
        finally
        {
            pilot.InFirstPersonVar.Value = true;
            shell.FirstPersonCameraPosition.rotation = original;
            shell.ControllingClientIdVar.Value = seat;
            pilot.ControllingClientIdVar.Value = local;
            SeatHold.On = false;
            GameCamera.instance.HardsetPosition();
        }
    }

    // 模拟同步点先落在薄墙另一侧。调用实际相机更新后，机位和近裁面四角都应留在鼠这一侧。
    private static void CheckPuppetWall(RatController pilot, RatController shell)
    {
        var camera = GameCamera.instance;
        var cam = camera.Cam;
        var eye = pilot.FirstPersonCameraPosition;
        var original = eye.position;
        var rotation = eye.rotation;
        var wall = new GameObject("Practice spectator wall");
        wall.AddComponent<BoxCollider>().size = new Vector3(1, 1, .04f);
        var origin = pilot.CharacterController.transform.position;
        var update = AccessTools.Method(typeof(GameCamera), "LateUpdate");
        try
        {
            foreach (bool first in new[] { true, false })
            {
                var facing = first ? Vector3.forward : Vector3.back;
                float edge = first ? .105f : .2f;
                wall.transform.position = origin + facing * (edge + .02f);
                Physics.SyncTransforms();
                var otherSide = origin + facing * .45f;
                pilot.InFirstPersonVar.Value = first;
                eye.SetPositionAndRotation(otherSide, Quaternion.identity);
                camera.transform.SetPositionAndRotation(otherSide, Quaternion.identity);
                update.Invoke(camera, null);
                float depth = Vector3.Dot(cam.transform.position - origin, facing);
                for (int x = 0; x <= 1; x++)
                    for (int y = 0; y <= 1; y++)
                    {
                        var corner = cam.ViewportToWorldPoint(new Vector3(x, y, cam.nearClipPlane));
                        depth = Mathf.Max(depth, Vector3.Dot(corner - origin, facing));
                    }
                Room.Trace($"Puppet wall first={first} near={cam.nearClipPlane:F3} depth={depth:F3} edge={edge:F3} layers={cam.cullingMask}");
                Check($"teammate camera and near plane stay clear of the wall first={first}",
                    PuppetView.Watching(shell) && pilot.InFirstPerson() == first && shell.InFirstPerson() == first &&
                    cam.cullingMask != 0 && depth < edge);
            }
        }
        finally
        {
            wall.SetActive(false);
            Object.Destroy(wall);
            pilot.InFirstPersonVar.Value = true;
            eye.SetPositionAndRotation(original, rotation);
            camera.HardsetPosition();
            Physics.SyncTransforms();
        }
    }

    private static IEnumerator CheckPuppetLimits(RatController rat, RatController helper, ChefController chef)
    {
        Room.Select(Course.PuppetAlly);
        yield return Delay(.45f);
        float hunger = rat.HungerAmountVar.Value;
        var point = helper.CharacterController.transform.position;
        var rotation = helper.FirstPersonCameraPosition.rotation;
        helper.TeleportTo(point + Vector3.right * 3f, rotation);
        Physics.SyncTransforms();
        Check("no nearby target does not charge hunger", Refused(rat) && rat.HungerAmountVar.Value == hunger);
        helper.TeleportTo(point, rotation);
        Physics.SyncTransforms();
        rat.HungerAmountVar.Value = .05f;
        Check("the five-point threshold cannot be spent down to zero", Refused(rat) &&
            rat.HungerAmountVar.Value == .05f);
        rat.HungerAmountVar.Value = hunger;
        var cheese = Object.FindObjectsByType<PickUpInteractable>(FindObjectsSortMode.None)
            .FirstOrDefault(item => item.IsSpawned && item.ItemId == "cheese" && !item.HeldBy && item.HoldableByRat);
        if (cheese)
            cheese.StartInteract(rat);
        Check("carrying an item blocks a cast without charge", cheese && rat.HeldObject == cheese && Refused(rat) && rat.HungerAmountVar.Value == hunger);
        if (rat.HeldObject)
            rat.HeldObject.Drop(rat);
        Exercises.Assist(Course.PuppetAlly);
        yield return Delay(.3f);
        Check("without a shell the chef really grabs the pilot", chef.HeldRat == rat && rat.IsHeldByChef && !Puppet.Active);
        rat.TauntServerRpc();
        Check("a held pilot struggles once instead of casting", Jobs.State(rat) is { Struggle: 1, Wait: 0, BoostUntil: 0 } &&
            !Puppet.Active && chef.HeldRat == rat && rat.IsHeldByChef && rat.HungerAmountVar.Value == hunger);
        Room.Select(Course.PuppetAlly);
        var cage = GameManager.instance.RatCage;
        var center = cage.RatTargetTransform.position;
        var offset = cage.transform.forward * (Exercises.TarotSpacing / 2);
        rat.TeleportTo(center - offset, Quaternion.LookRotation(offset));
        helper.TeleportTo(center + offset, Quaternion.LookRotation(-offset));
        Physics.SyncTransforms();
        yield return Delay(.4f);
        Check("caged puppeteers cannot wear another prisoner", rat.IsInCage() && helper.IsInCage() &&
            PuppetRayHits(rat, helper) && Refused(rat) && rat.HungerAmountVar.Value == hunger);
        Room.Select(Course.PuppetAlly);
        yield return Delay(.4f);
        var eye = rat.FirstPersonCameraPosition;
        var origin = rat.CharacterController.transform.position;
        var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
        var side = Vector3.Cross(Vector3.up, forward);
        // 沿用塔罗师的两处边界。第一处只擦到抓取球，第二处能射中鼠身但中心远了 1 厘米。
        helper.TeleportTo(origin + forward * .17f + side * .14f, Quaternion.LookRotation(forward));
        Physics.SyncTransforms();
        yield return Delay(.25f);
        var grab = helper.GetComponentsInChildren<SphereCollider>().First(c => c.name == "GrabSize");
        Check("hitting only the grab sphere leaves F unused", grab.Raycast(new Ray(eye.position, eye.forward), out _,
            rat.MaxInteractDistance) && !PuppetRayHits(rat, helper) && !RoleRuntime.View.Target &&
            Refused(rat) && rat.HungerAmountVar.Value == hunger);
        helper.TeleportTo(origin + forward * .26f, Quaternion.LookRotation(forward));
        Physics.SyncTransforms();
        yield return Delay(.25f);
        Check("a hit beyond contact range cannot start a disguise", PuppetRayHits(rat, helper) &&
            Vector3.Distance(rat.CharacterController.bounds.center, helper.CharacterController.bounds.center) > .25f &&
            !RoleRuntime.View.Target && Refused(rat) && rat.HungerAmountVar.Value == hunger);

        // 原目标已走开，另一只合格的鼠占了它的位置。把原目标的编号交给房主复核。
        var nearer = Exercises.Mice[2];
        nearer.ControllingClientIdVar.Value = Exercises.VesselSeat;
        helper.TeleportTo(origin + side, rotation);
        nearer.TeleportTo(origin + forward * Exercises.TarotSpacing, rotation);
        Physics.SyncTransforms();
        yield return null;
        Check("the replacement is now under the crosshair", RoleRuntime.View.Target == nearer.NetworkObject);
        Session.Wire.Press(new RolePress(RoleKeys.Of(Job.Puppeteer), rat.NetworkManager.ServerTime.Time,
            eye.position, eye.forward, helper.NetworkObjectId + 1));
        Check("a stale request cannot wear the replacement or spend hunger", !Puppet.Active && !Puppet.Prop &&
            Jobs.State(rat).Wait == 0 && rat.HungerAmountVar.Value == hunger);

        // 背后的鼠比准星下的鼠近 1 厘米。
        nearer.TeleportTo(origin - forward * (Exercises.TarotSpacing - .01f), rotation);
        helper.TeleportTo(origin + forward * Exercises.TarotSpacing, rotation);
        Physics.SyncTransforms();
        yield return null;
        Cast(rat);
        Check("F wears the aimed rat even with a closer rat behind", Puppet.IsShell(helper) && !Puppet.IsShell(nearer));
        rat.HungerAmountVar.Value = .002f;
        yield return Delay(.5f);
        Check("running out of hunger releases the shell", !Puppet.Active && rat.HungerAmountVar.Value == 0 && !MaskedRat(rat));

        Room.Select(Course.Wildcard, job => job == Job.Puppeteer);
        yield return CheckCoveredPuppet("wildcard-bowl", rat, helper, chef);
        Room.Select(Course.Wildcard, job => job == Job.Puppeteer);
        Exercises.WildcardAssist();
        yield return Delay(.45f);
        Cast(rat);
        yield return Delay(.35f);
        Check("wildcard G prepares a live ally and F fits the shell", Jobs.State(rat).Job == Job.Puppeteer &&
            Puppet.IsActor(rat) && Puppet.IsShell(helper) && !helper.IsStunnedOrDead());
    }
}
