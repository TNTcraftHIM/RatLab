using System.Collections;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static Mesh TrackMesh() => Resources.FindObjectsOfTypeAll<Mesh>().FirstOrDefault(m => m.name == "RatLab · 鼠迹");

    // 跑道朝 +X。选最靠近起点且在自动提示距离外的一枚，避开停在跑道尽头的鼠。
    private static Vector3 HunterPrint(ChefController chef, Mesh mesh)
    {
        var vertices = mesh.vertices;
        float start = chef.CharacterController.bounds.center.x + 1.6f;
        var print = (vertices[0] + vertices[2]) * .5f;
        for (int i = 4; i < vertices.Length; i += 4)
        {
            var point = (vertices[i] + vertices[i + 2]) * .5f;
            if (point.x > start && (print.x <= start || point.x < print.x))
                print = point;
        }
        return print;
    }

    private static bool HunterPrompt(bool expected)
    {
        string action = new TextTable(typeof(NativeHud), "hud")["action.analyze"];
        var screen = GameCanvas.instance.GetScreen<GameScreen>();
        var rows = screen.InteractElements.Where(row => row && row.Enable && row.isActiveAndEnabled &&
            row.InteractText && row.InteractText.text == action).ToArray();
        bool fallback = HunterLabel(action);
        if (!expected)
            return rows.Length == 0 && !fallback;
        if (fallback)
            return rows.Length == 0 && HunterLabel(HudArt.Binding("Interact_Use"));
        return rows.Length == 1 && rows[0].ControlText &&
            rows[0].ControlText.text == InputController.instance.GetActionDisplayString(InteractionKey.Use);
    }

    // 菜单巡检走完整键盘绑定。专项没有键盘设备，只注入原版动作的按下沿。
    private static IEnumerator HuntKey(Key key)
    {
        if (!Room.LegacyChecks)
        {
            yield return HubKey(key);
            yield break;
        }
        if (key == Key.LeftShift)
            HunterShift();
        else
            DrillInput.PressUse = true;
        yield return null;
        DrillInput.PressUse = false;
        yield return null;
        yield return null;
    }

    // 只让跑鼠向前留下一段足迹，折返前停步，避免倒退时顺着另一串反向足迹加速。
    private static IEnumerator LeaveHunterTrail(RatController runner)
    {
        if (Exercises.Moving)
            Exercises.Assist(Course.Listening);
        Room.HunterT();
        yield return Delay(.2f);
        var start = runner.CharacterController.transform.position;
        Exercises.Assist(Course.Listening);
        float limit = Time.time + 2f;
        while (runner.CharacterController.transform.position.x < start.x + 1.05f && Time.time < limit)
            yield return null;
        Exercises.Assist(Course.Listening);
        Room.Trace($"Hunter runner stopped frame={Time.frameCount} t={Time.unscaledTimeAsDouble:F3} " +
            $"from={start:F3} to={runner.CharacterController.transform.position:F3}");
        yield return Delay(.18f);
        Check("the grounded runner moves but its prints stay hidden before Shift",
            runner.CharacterController.transform.position.x > start.x + .9f && runner.IsGroundedVar.Value &&
            !TrackMesh() && !Hunt.OnTrail && !Hunt.CanAnalyze && !HubReport());
    }

    private static IEnumerator CheckHunter()
    {
        var game = GameManager.instance;
        var chef = Exercises.Chef;
        var runner = Exercises.Mice[0];
        var other = Exercises.Mice[1];
        var grip = other.GetComponentInChildren<RatPickupInteractable>();
        var previous = Session.Style;
        double Now() => chef.NetworkManager.ServerTime.Time;
        DrillInput.Move = Vector2.zero;
        try
        {
            Room.StartHunters(ChefStyle.Hunter);
            Exercises.Assist(Course.Listening);
            yield return Delay();
            Check("6 + V offers the hunter with four live free rats", chef.IsControlled && chef.CanControlCharacter() &&
                HunterLabel(Words.StyleName(ChefStyle.Hunter)) && !chef.IsHoldingItem && Exercises.Trapped == 0 && !Exercises.Moving &&
                Jobs.State(chef) is { Style: ChefStyle.Hunter, Wait: 0, HuntUntil: 0, HuntTier: 0 });
            grip.StartInteract(chef);
            yield return Delay(.55f);
            Check("holding a rat prevents both Shift and host activation", chef.HeldRat == other &&
                !HunterShift() && !Room.TryChefSkill() && Jobs.State(chef) is { Wait: 0, HuntUntil: 0 });
            if (chef.HeldRat == other)
                grip.StartInteract(chef);

            yield return LeaveHunterTrail(runner);
            double cast = Now();
            bool began = HunterShift();
            var active = Jobs.State(chef);
            double until = active.HuntUntil;
            Check("Shift opens one 20-second hunt on the small-room cooldown", began &&
                System.Math.Abs(until - cast - 20) < .12 && active.Wait > 29.8f && active.Cooldown == 30 &&
                !Room.TryChefSkill() && Jobs.State(chef).HuntUntil == until);
            if (!began)
                yield break;
            yield return Delay(.18f);
            var words = new TextTable(typeof(NativeHud), "hud");
            var hud = GameCanvas.instance.GetScreen<GameScreen>().transform.Find("RatLab Skill");
            var reason = hud?.Find("Hunt")?.GetComponent<TextMeshProUGUI>();
            var cost = hud?.Find("HuntCost")?.GetComponent<TextMeshProUGUI>();
            bool ShowsHunt(int count, int extra, bool asChef = false, bool hungerOnly = false)
            {
                if (!reason || !cost || !reason.isActiveAndEnabled)
                    return false;
                string key = (asChef ? "hunt.tier" : "hunt.warning") + (count > 3 ? "-capped" : "");
                int left = Mathf.CeilToInt((float)(until - Now()));
                // 协程可能在本帧 LateUpdate 前读到上一秒的数字。
                if (reason.text != words.Format(key, count, left) && reason.text != words.Format(key, count, left + 1))
                    return false;
                if (extra == 0)
                    return !cost.isActiveAndEnabled;
                string effect = asChef ? "hunt.pressure" : hungerOnly ? "hunt.hunger" : "hunt.drain";
                return cost.isActiveAndEnabled && cost.text == words.Format(effect, extra) &&
                    reason.rectTransform.anchoredPosition.y >= cost.rectTransform.anchoredPosition.y + cost.rectTransform.rect.height;
            }
            Check("the hunter sees zero prisoners without a drain penalty", ShowsHunt(0, 0, asChef: true));
            var mesh = TrackMesh();
            Room.Trace($"Hunter prints on the chef camera: {(mesh ? mesh.vertexCount / 4 : 0)} " +
                $"frame={Time.frameCount} t={Time.unscaledTimeAsDouble:F3} dt={Time.unscaledDeltaTime:F3}");
            Check("fresh forward paw prints appear on the visible floor while the chef stands still",
                !Hunt.OnTrail && ForwardPrint(mesh));
            CaptureTrail("hunter-prints");
            if (mesh && mesh.vertexCount >= 4)
                yield return CheckTrailBarrier(chef, mesh);
            yield return CheckTrailPace(chef, Vector2.down, 0);
            yield return CheckTrailPace(chef, Vector2.up, 25);

            for (int count = 1; count <= 3; count++)
            {
                Room.HunterG();
                yield return Delay(.2f);
                var host = Jobs.State(chef);
                var mouse = Jobs.State(runner);
                Check($"caging {count} raises the current hunt on both personal frames",
                    Exercises.Trapped == count && host.HuntTier == count && mouse.HuntTier == count &&
                    host.HuntUntil == until && mouse.HuntUntil == until &&
                    LocalView.TryGetState(chef, out var seen) && seen.HuntTier == count);
                Check($"the hunter sees {count} prisoners above the free rats' costs", ShowsHunt(count, 15 * count, asChef: true));
            }
            yield return CheckTrailPace(chef, Vector2.up, 40);
            Check("running along fresh prints never spends the hunter's analysis",
                !Hunt.Analyzed && !HubReport() && Jobs.State(chef).HuntUntil == until);

            // 同一局换到鼠方的本机身体。原版控制器扣体力，服务器扣饱食；笼内活鼠提供同期对照。
            int switched = Time.frameCount;
            chef.ControllingClientIdVar.Value = RatStatus.Parked;
            runner.ControllingClientIdVar.Value = game.NetworkManagerReal.LocalClientId;
            GameCamera.instance.HardsetPosition();
            yield return Delay(.3f);
            Check("the free runner receives tier three without the chef's track mesh", runner.IsControlled &&
                !chef.IsControlled && !TrackMesh() && !Hunt.OnTrail && LocalView.TryGetState(runner, out var pressure) &&
                pressure.HuntTier == 3 && pressure.HuntUntil == until && Now() < until);
            Room.Trace($"Hunter rat HUD frames={switched}..{Time.frameCount} dt={Time.unscaledDeltaTime:F3} " +
                $"left={until - Now():F3} root={hud && hud.gameObject.activeInHierarchy} cage={runner.IsInCage()} " +
                $"reason={reason && reason.isActiveAndEnabled} '{reason?.text}' cost={cost && cost.isActiveAndEnabled} '{cost?.text}'");
            Check("the free rat sees three prisoners and both costs", ShowsHunt(3, 45));
            Snapshot("hunter-pressure");
            // 单机只有三只陪练。只替换传给 HUD 的显示帧，核实大房与格斗家免耗的文字。
            var sample = Jobs.State(runner);
            sample.HuntTier = 4;
            NativeHud.Draw(runner, sample, 0);
            Check("four caged rats are shown but only three count", ShowsHunt(4, 45));
            sample.Job = Job.Fighter;
            sample.BoostUntil = until;
            NativeHud.Draw(runner, sample, 0);
            Check("free sprint leaves only the hunger penalty", ShowsHunt(4, 45, hungerOnly: true));
            NativeHud.Draw(runner, Jobs.State(runner), 0);
            yield return CheckHuntCosts(runner, other, 1.45f, "three prisoners");
            Room.HunterG();
            yield return Delay(.21f);
            Check("rescue removes all three tiers without ending or restarting the hunt", Exercises.Trapped == 0 &&
                Now() < until && LocalView.TryGetState(runner, out var free) && free.HuntUntil == until && free.HuntTier == 0);
            Check("rescue updates the count and removes the drain line", ShowsHunt(0, 0));
            yield return CheckHuntCosts(runner, other, 1, "rescued");
            Room.HunterG();
            yield return Delay(.2f);
            Check("another live capture restores pressure before expiry", other.IsInCage() && Now() < until &&
                Jobs.State(runner).HuntTier == 1 && ShowsHunt(1, 15));
            yield return Delay(Mathf.Max(.1f, (float)(until - Now()) + .25f));
            Check("a prisoner cannot sustain an expired hunt", other.IsInCage() &&
                Jobs.State(runner).HuntUntil == 0 && Jobs.State(chef).HuntUntil == 0 &&
                reason && !reason.isActiveAndEnabled && cost && !cost.isActiveAndEnabled);
            yield return CheckHuntCosts(runner, other, 1, "expired");

            runner.ControllingClientIdVar.Value = Exercises.VesselSeat;
            chef.ControllingClientIdVar.Value = game.NetworkManagerReal.LocalClientId;
            Room.HunterT();
            yield return Delay(.3f);
            Check("the main cooldown outlasts tracking", chef.IsControlled && Jobs.State(chef).Wait > 0 &&
                !HunterShift() && !Room.TryChefSkill() && !Hunt.OnTrail && !TrackMesh());
            Snapshot("hunter-cooldown");

            Room.StartHunters(ChefStyle.Hunter);
            yield return Delay(.6f);
            yield return CheckHunterAnalysis();
            grip.StartInteract(chef);
            Check("analyzed tracks still allow a different rat to be grabbed", Hunt.Analyzed && chef.HeldRat == other &&
                other.IsHeldByChef && !runner.IsHeldByChef && Jobs.State(chef).GripLock == 0 && Jobs.State(chef).HuntUntil > Now());
        }
        finally
        {
            DrillInput.Move = null;
            DrillInput.PressSprint = DrillInput.HoldSprint = DrillInput.PressUse = false;
            Session.Style = previous;
            Room.Select(Course.Sprint);
        }
        yield return Delay(.25f);
        Check("changing courses during a hunt releases the grip, pressure and track resources",
            game.InTestModeVar.Value && !TrackMesh() && !Hunt.OnTrail && !Hunt.CanAnalyze && !Hunt.Analyzed &&
            !HubReport() && !chef.HeldRat && runner.IsControlled &&
            Jobs.State(runner) is { HuntUntil: 0, HuntTier: 0 });
    }

    private static bool ForwardPrint(Mesh mesh)
    {
        if (!mesh || mesh.vertexCount == 0)
            return false;
        var vertices = mesh.vertices;
        var colors = mesh.colors32;
        if (colors.Length != vertices.Length)
            return false;
        var camera = GameCamera.instance.Cam;
        for (int i = 0; i + 3 < vertices.Length; i += 4)
        {
            var center = (vertices[i] + vertices[i + 2]) * .5f;
            var view = camera.WorldToViewportPoint(center);
            if (colors[i].a > 0 && vertices[i + 1].x > vertices[i].x + .2f &&
                view.z > 0 && view.x is > 0 and < 1 && view.y is > 0 and < 1 &&
                Physics.Raycast(center, Vector3.down, out var floor, .04f, LayerMask.GetMask("Default", "DontPush", "Cage"),
                    QueryTriggerInteraction.Ignore) && floor.normal.y > .75f)
                return true;
        }
        return false;
    }

    private static void CaptureTrail(string name)
    {
        if (!Room.HasArg("-ratlab-preview"))
            return;
        // 足迹由 RenderMesh 逐帧提交。离屏截取发生在本帧 LateUpdate 前，先提交同一份本机画面。
        double started = Time.realtimeSinceStartupAsDouble;
        LocalView.Draw();
        Snapshot(name);
        Room.Trace($"Hunter {name} render={Time.realtimeSinceStartupAsDouble - started:F3}s frame={Time.frameCount}");
    }

    private static IEnumerator CheckTrailBarrier(ChefController chef, Mesh mesh)
    {
        var body = chef.CharacterController;
        var print = HunterPrint(chef, mesh);
        Exercises.AimAtPrint(print);
        yield return Delay(.15f);
        Check("the same unobstructed print offers Use before the panel is installed",
            TrailView.Aimed == Exercises.Mice[0] && Hunt.CanAnalyze && HunterPrompt(true));
        var barrier = new GameObject("Practice track sight blocker");
        try
        {
            // 只挡视线。底边留出地面连通检测的空间，厨师这几步仍能正常向前走。
            var center = body.bounds.center + body.transform.forward * 1.3f;
            center.y = body.bounds.min.y + 1.2f;
            barrier.transform.SetPositionAndRotation(center, body.transform.rotation);
            var box = barrier.AddComponent<BoxCollider>();
            box.size = new Vector3(1.8f, 1.8f, .04f);
            Physics.SyncTransforms();
            yield return Delay(.13f);
            Check("a solid panel blocks the same print above an open floor",
                Physics.Linecast(GameCamera.instance.Cam.transform.position, print, out var hit,
                    LayerMask.GetMask("Default", "DontPush", "Cage"), QueryTriggerInteraction.Ignore) && hit.collider == box);
            double until = Jobs.State(chef).HuntUntil;
            yield return HuntKey(Key.E);
            Check("Use cannot analyze a hidden print or restart the hunt",
                !Hunt.CanAnalyze && HunterPrompt(false) && !Hunt.Analyzed && !HubReport() && Jobs.State(chef).HuntUntil == until);
            yield return CheckTrailPace(chef, Vector2.up, 0);
        }
        finally
        {
            barrier.SetActive(false);
            Object.Destroy(barrier);
            Physics.SyncTransforms();
        }
    }

    private static IEnumerator CheckTrailPace(ChefController chef, Vector2 input, int bonus)
    {
        Room.HunterT();
        yield return Delay(.12f);
        var body = chef.CharacterController.transform;
        var origin = body.position;
        var heading = body.forward * input.y;
        int frame = Time.frameCount;
        double started = Time.unscaledTimeAsDouble;
        var mesh = TrackMesh();
        var print = mesh && mesh.vertexCount >= 4 ? HunterPrint(chef, mesh) : Vector3.zero;
        var view = GameCamera.instance.Cam.WorldToViewportPoint(print);
        bool aimed = TrailView.Aimed;
        var step = new WaitForFixedUpdate();
        float normal = chef.Acceleration * Time.fixedDeltaTime, peak = 0;
        bool following = false;
        DrillInput.Move = input;
        // 原版先加速再乘 Drag，Velocity 是单步位移。逐步扣掉上一步惯性，再对照原值算增幅。
        for (int i = 0; i < 18 && Vector3.Distance(body.position, origin) < .75f; i++)
        {
            var before = chef.Velocity;
            yield return step;
            var added = chef.Velocity / chef.Drag - before;
            peak = Mathf.Max(peak, Vector3.Dot(added, heading) / normal);
            following |= Hunt.OnTrail;
        }
        DrillInput.Move = Vector2.zero;
        float distance = Vector3.Dot(body.position - origin, heading);
        Room.Trace($"Hunter pace input={input} distance={distance:F3} peak={peak:F3} following={following} bonus={bonus} " +
            $"frames={frame}..{Time.frameCount} t={started:F3}..{Time.unscaledTimeAsDouble:F3} " +
            $"origin={origin:F3} grounded={chef.CharacterController.isGrounded} cachedPrint={print:F3} view={view:F3} aimed={aimed}");
        Check($"hunter input {input} receives {bonus}% only along visible tracks",
            distance > .1f && following == (bonus > 0) && Mathf.Abs(peak - 1 - bonus * .01f) < .025f);
        if (bonus == 40)
            CaptureTrail("hunter-follow");
    }

    private static IEnumerator CheckHuntCosts(RatController runner, RatController witness, float factor, string phase)
    {
        var game = GameManager.instance;
        if (!Round.Active || !Room.HasArg("-ratlab-verify") || !game.InTestModeVar.Value || !runner.IsControlled)
        {
            Check("hunter cost checks require an isolated controlled rat", false);
            yield break;
        }
        Room.HunterT();
        yield return Delay(.18f);
        try
        {
            TestingHunger = true;
            game.InTestModeVar.Value = false;
            float start = Time.time, fed = runner.HungerAmountVar.Value, reference = witness.HungerAmountVar.Value;
            DrillInput.PressSprint = DrillInput.HoldSprint = true;
            yield return null;
            DrillInput.PressSprint = false;
            var step = new WaitForFixedUpdate();
            yield return step;
            float initial = runner.SprintAmountVar.Value;
            var movement = runner.Movement;
            float expected = Mathf.Min(movement.MaxSpeed, movement.SprintAcceleration * Time.fixedDeltaTime) * movement.Drag;
            DrillInput.Move = Vector2.up;
            yield return step;
            float impulse = Vector3.ProjectOnPlane(runner.Velocity, Vector3.up).magnitude;
            for (int n = 1; n < 5; n++)
                yield return step;
            float cost = (initial - runner.SprintAmountVar.Value) * movement.SprintDuration / (5 * Time.fixedDeltaTime);
            Check($"hunter {phase} sprint costs ×{factor} without slowing the rat", runner.IsSprinting &&
                Mathf.Abs(cost - factor) < .01f && expected > 0 && Mathf.Abs(impulse / expected - 1) < .03f);
            DrillInput.Move = Vector2.zero;
            DrillInput.HoldSprint = runner.IsSprinting = false;
            yield return Delay(.42f);
            float native = (Time.time - start) / game.HungerTimeVar.Value;
            float loss = fed - runner.HungerAmountVar.Value, control = reference - witness.HungerAmountVar.Value;
            Room.Trace($"Hunter {phase} sprint={cost:F3} thrust={impulse:F5}/{expected:F5} hunger={loss:F6}/{control:F6} native={native:F6}");
            Check($"hunter {phase} natural hunger costs ×{factor} while the control stays native",
                Round.Active && native > 0 && Mathf.Abs(control / native - 1) < .05f &&
                Mathf.Abs(loss / control - factor) < .035f);
        }
        finally
        {
            if (game && game.IsSpawned)
                game.InTestModeVar.Value = true;
            TestingHunger = false;
            DrillInput.Move = Vector2.zero;
            DrillInput.PressSprint = DrillInput.HoldSprint = runner.IsSprinting = false;
        }
    }
}
