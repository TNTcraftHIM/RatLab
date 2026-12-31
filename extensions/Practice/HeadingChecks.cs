using System.Collections;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 仅此专项自检提供一帧水平转向。让原版 Update 与 LateUpdate 各自读取输入。
    [HarmonyPatch(typeof(InputController), nameof(InputController.GetLook))]
    private static class HeadingLook
    {
        internal static int Frame = -1;
        internal static float X;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && Room.HasArg("-ratlab-heading-check");

        [HarmonyPostfix]
        private static void Look(ref Vector2 __result) =>
            __result = Time.frameCount == Frame ? new Vector2(X, 0) : Vector2.zero;
    }

    private static IEnumerator CheckHeading()
    {
        var chef = Exercises.Chef;
        var rat = Exercises.Mice[0];
        var helper = Exercises.Mice[1];
        var camera = GameCamera.instance;
        var view = camera.Cam.transform;
        var step = new WaitForFixedUpdate();
        var previous = DrillInput.Move;
        var sprint = (DrillInput.PressSprint, DrillInput.HoldSprint, DrillInput.ReleaseSprint);
        var style = Session.Style;
        Vector3 Flat(Vector3 v) => Vector3.ProjectOnPlane(v, Vector3.up);
        float Yaw(Vector3 v) => Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;

        IEnumerator Turn(string name, float degrees, bool third = false)
        {
            yield return null;
            var input = InputController.instance;
            var scheme = input.SchemeOverride;
            float start = Yaw(view.forward);
            try
            {
                // 后台验证窗口未锁定光标时，走原版允许转向的手柄分支。
                if (Cursor.lockState != CursorLockMode.Locked)
                    input.SchemeOverride = ControlScheme.Controller;
                float gain = (third ? camera.Sensitivity * Mathf.Rad2Deg : camera.FirstPersonSensitivity) *
                    GameSettings.Current.CurrentCamSettings.Sensitivity;
                HeadingLook.X = degrees / Mathf.Max(.0001f, gain);
                HeadingLook.Frame = Time.frameCount + 1;
                yield return null;
                yield return null;
            }
            finally
            {
                HeadingLook.Frame = -1;
                input.SchemeOverride = scheme;
            }
            yield return Delay(.45f);
            float actual = Mathf.DeltaAngle(start, Yaw(view.forward));
            Room.Trace($"Heading turn {name} requested={degrees:F2} measured={actual:F2}");
            Check(name + " retains the manual turn", Mathf.Abs(Mathf.DeltaAngle(degrees, actual)) < 2f);
        }

        IEnumerator Walk(string name, PlayerController player, bool third = false, float settle = .65f,
            Vector2? move = null)
        {
            var mouse = player as RatController;
            var cc = player.CharacterController;
            var body = cc.transform;
            var eye = mouse ? mouse.FirstPersonCameraPosition : chef.CameraPositionTransform;
            // 不修正相机、身体及速度。单独记录开场辅助瞄准期间的最大水平偏差。
            float until = Time.time + settle;
            float peak = 0;
            do
            {
                yield return null;
                if (!mouse)
                    peak = Mathf.Max(peak, Vector3.Angle(Flat(body.forward), Flat(eye.forward)));
            } while (Time.time < until);

            yield return step;
            var sight = Flat(view.forward).normalized;
            var keys = move ?? Vector2.up;
            var expected = (sight * keys.y + Flat(view.right).normalized * keys.x).normalized;
            string key = keys == Vector2.up ? "W" : "D";
            var facing = Flat(body.forward).normalized;
            var aim = Flat(eye.forward).normalized;
            float eyeGap = Vector3.Distance(view.position, eye.position);
            var start = body.position;
            bool controlled = player.IsControlled && player.CanControlCharacter() &&
                GameManager.instance.GetControlledPlayerController() == player && !camera.InFreeModeOrEndOfGame &&
                camera.Cam.cullingMask != 0;
            if (third)
                Check(name + " observes the moving pilot in native third person",
                    controlled && mouse && !mouse.InFirstPerson() && PuppetPracticeView.ThirdPerson &&
                    eyeGap > .08f && sight.sqrMagnitude > .99f &&
                    Vector3.Angle(view.forward, mouse.AllVisuals.position - view.position) < 3f);
            else
                Check(name + " has the active first-person camera at the player's eyes",
                    controlled && (!mouse || mouse.InFirstPerson()) && eyeGap < .15f && sight.sqrMagnitude > .99f &&
                    Vector3.Angle(view.forward, eye.forward) < 1f && Vector3.Angle(sight, aim) < 1f);
            // 原版鼠用 GameCamera 作为行走基准，只有厨师按控制器的朝向行走。
            if (!mouse)
                Check(name + " chef controller and aiming ray share yaw", peak < 1f && Vector3.Angle(facing, aim) < 1f);

            var travel = Vector3.zero;
            bool blocked = false;
            float turn = 0;
            int ticks = 0;
            DrillInput.Move = keys;
            try
            {
                // 在首次侧碰前截止，避免把沿墙滑行判定成镜头偏转。
                while (ticks < 16 && travel.magnitude < .16f)
                {
                    yield return step;
                    if ((cc.collisionFlags & CollisionFlags.Sides) != 0)
                    {
                        blocked = true;
                        break;
                    }
                    ticks++;
                    turn = Mathf.Max(turn, Vector3.Angle(sight, Flat(view.forward)));
                    travel = Flat(body.position - start);
                }
            }
            finally
            {
                DrillInput.Move = Vector2.zero;
            }
            float error = Vector3.Angle(travel, expected);
            if (third)
                Room.Trace($"Puppet heading {name} model={Yaw(mouse.AllVisuals.forward):F2} " +
                    $"camera={Yaw(view.forward):F2} travel={Yaw(travel):F2}");
            Room.Trace($"Heading {name} pos={start:F3} body={Yaw(facing):F2} eye={Yaw(aim):F2} " +
                $"camera={Yaw(sight):F2} eyeGap={eyeGap:F3} setupPeak={peak:F2} delta={travel:F4} " +
                $"{key}={Yaw(travel):F2} error={error:F2} turn={turn:F2} ticks={ticks} blocked={blocked}");
            if (travel.magnitude < .025f)
                Check(name + (blocked ? " needs clear floor for " + key : " no measurable travel for " + key), false);
            else
                Check($"{name} {key} follows its horizontal camera axis", controlled && error < 2f && turn < 1f);
        }

        IEnumerator Puppets()
        {
            Room.Select(Course.PuppetAlly);
            yield return Delay(.5f);
            rat.TauntServerRpc();
            Check("live disguise begins in first person", Puppet.IsActor(rat) && Puppet.IsShell(helper) &&
                rat.InFirstPerson() && !PuppetPracticeView.ThirdPerson);
            PuppetPracticeView.Toggle();
            yield return Delay(.55f);
            yield return Turn("puppet-orbit", 34f, third: true);
            yield return Walk("puppet-T-third", rat, third: true);
            yield return Delay(.45f);
            var last = Flat(view.forward);
            PuppetPracticeView.Toggle();
            yield return Walk("puppet-T-eyes", rat);
            Check("leaving orbit retains the last screen heading", rat.InFirstPerson() &&
                Puppet.IsActor(rat) && Vector3.Angle(last, Flat(view.forward)) < 2f);
            yield return Delay(.55f);

            // 原生控制码模拟被套住的队友。两鼠初始朝向相反，解除后应当按队友自己的视角走。
            var local = rat.ControllingClientIdVar.Value;
            var seat = helper.ControllingClientIdVar.Value;
            try
            {
                rat.ControllingClientIdVar.Value = seat;
                helper.ControllingClientIdVar.Value = local;
                yield return Delay(.35f);
                var origin = helper.CharacterController.transform.position;
                DrillInput.Move = Vector2.up;
                yield return Delay(.15f);
                DrillInput.Move = Vector2.zero;
                Check("passenger sees the pilot and cannot steer either rat", PuppetView.Watching(helper) &&
                    !helper.CanControlCharacter() && !rat.CanControlCharacter() && camera.Cam.cullingMask != 0 &&
                    Vector3.Angle(view.forward, rat.FirstPersonCameraPosition.forward) < 2f &&
                    Vector3.Angle(view.forward, helper.FirstPersonCameraPosition.forward) > 60f &&
                    Flat(helper.CharacterController.transform.position - origin).magnitude < .01f);
                Check("passenger receives control on release", Puppet.Release() && !PuppetView.Watching(helper) &&
                    helper.CanControlCharacter());
                yield return Walk("puppet-passenger-release", helper);
            }
            finally
            {
                helper.ControllingClientIdVar.Value = seat;
                rat.ControllingClientIdVar.Value = local;
            }

            Room.Select(Course.PuppetCorpse);
            yield return Delay(.55f);
            rat.TauntServerRpc();
            PuppetPracticeView.Toggle();
            yield return Walk("puppet-corpse-T", rat, third: true);
            Check("the pilot moves while wearing the corpse", Puppet.IsActor(rat) && Puppet.IsShell(helper) &&
                helper.RatStateVar.Value == RatController.RatState.Dead);
            Room.Select(Room.Current);
            yield return Walk("puppet-corpse-R", rat);
            Check("retry clears both disguise and orbit", !Puppet.Active && !PuppetPracticeView.ThirdPerson);
            PuppetPracticeView.Toggle();
            yield return Delay(.45f);
        }

        IEnumerator Trickster()
        {
            Room.Select(Course.Sprint);
            yield return Walk("puppet-orbit-to-trickster", rat);
            var start = Flat(view.forward);
            foreach (float angle in new[] { -37f, 43f })
            {
                Room.Select(Room.Current);
                yield return Delay(.4f);
                string name = angle < 0 ? "trickster-R-left" : "trickster-R-right";
                Check(name + " resets the previous turn, disguise and sprint", rat.InFirstPerson() &&
                    !Puppet.Active && !PuppetPracticeView.ThirdPerson && !rat.IsSprinting &&
                    Jobs.State(rat) is { Job: Job.Trickster, Wait: 0 } && Vector3.Angle(start, Flat(view.forward)) < 1f);
                yield return Turn(name, angle);
                RoleRuntime.Press(RoleRuntime.Of(Job.Trickster));
                DrillInput.PressSprint = DrillInput.HoldSprint = true;
                yield return null;
                DrillInput.PressSprint = false;
                yield return Walk(name + "-boost", rat, settle: .1f);
                Check(name + " moves during the real boost", rat.IsSprinting &&
                    Jobs.State(rat).BoostUntil > rat.NetworkManager.ServerTime.Time && rat.SprintAmountVar.Value < 1f);
                DrillInput.HoldSprint = false;
                DrillInput.ReleaseSprint = true;
                yield return null;
                DrillInput.ReleaseSprint = false;
                yield return Walk(name + "-strafe", rat, move: Vector2.right);
            }
        }

        try
        {
            DrillInput.Move = Vector2.zero;
            DrillInput.PressSprint = DrillInput.HoldSprint = DrillInput.ReleaseSprint = false;
            Room.Select(Course.Traps);
            Check("heading starts with a live trap in hand", Exercises.PracticeTrap &&
                chef.HeldObject == Exercises.PracticeTrap.Pickup);
            yield return Walk("trap-start", chef);
            Exercises.TrapT();
            yield return Walk("trap-T-rat", rat);
            Exercises.TrapT();
            yield return Walk("trap-T-helper", helper);
            Exercises.TrapT();
            yield return Walk("trap-T-chef", chef);

            // 放夹后向侧面走，再用 G 及 T 回望夹口。此时目标方位必然不同于原来的 W。
            Room.Select(Course.Traps);
            yield return Delay(.8f);
            var trap = Exercises.PracticeTrap;
            yield return TrapButton(InteractionKey.RightMouseButton);
            yield return Delay(.35f);
            Check("heading test places the trap before sidestepping", trap && !trap.Pickup.HeldBy);
            if (trap && !trap.Pickup.HeldBy)
            {
                var origin = chef.CharacterController.transform.position;
                DrillInput.Move = Vector2.right;
                yield return Delay(.15f);
                DrillInput.Move = Vector2.zero;
                yield return Delay(.4f);
                Check("sidestep changes the bearing to the trap",
                    Flat(chef.CharacterController.transform.position - origin).magnitude > .1f);
                Exercises.TrapG();
                yield return Walk("trap-G-off-axis", chef);
                Exercises.TrapT();
                yield return null;
                Exercises.TrapT();
                yield return Delay(.4f);
                Exercises.TrapT();
                yield return Walk("trap-T-off-axis", chef);
            }
            Room.Select(Room.Current);
            yield return Walk("trap-R", chef);
            Room.StartHunters(ChefStyle.Shepherd);
            yield return Walk("shepherd", chef);
            Room.HunterT();
            yield return Walk("shepherd-T", chef);
            Room.StartHunters(ChefStyle.Scarecrow);
            yield return Walk("warden", chef);
            Exercises.SentryY();
            // 趁机器厨师还在追鼠时测移动，扣住后方向键应当无效。
            yield return Walk("warden-Y-rat", rat, settle: .2f);
            Exercises.SentryY();
            yield return Walk("warden-Y-chef", chef);
            Exercises.ToCage();
            yield return Walk("warden-T-cage", chef);
            Room.Select(Room.Current);
            yield return Walk("warden-R", chef);
            Room.StartHunters(ChefStyle.Hunter);
            yield return Walk("hunter", chef);
            Room.HunterT();
            yield return Walk("hunter-T", chef);
            Room.Select(Course.Escort);
            yield return Walk("escort", chef);
            Check("escort W was measured carrying the passenger", chef.HeldRat == rat && rat.IsHeldByChef);
            Room.Select(Room.Current);
            yield return Walk("escort-R", chef);
            Room.Select(Course.Traps);
            yield return Walk("escort-to-trap", chef);
            Room.Select(Room.Current);
            yield return Turn("trap-R-manual", -38f);
            yield return Walk("trap-R-manual", chef);
            yield return Puppets();
            yield return Trickster();
        }
        finally
        {
            HeadingLook.Frame = -1;
            DrillInput.Move = previous;
            (DrillInput.PressSprint, DrillInput.HoldSprint, DrillInput.ReleaseSprint) = sprint;
            TrapProbe.Down = TrapProbe.Up = null;
            Session.Style = style;
        }
    }
}
