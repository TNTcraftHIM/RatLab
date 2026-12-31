using System.Collections;
using HarmonyLib;
using RatLab.Advanced;
using RatLab.API;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 画面上的镜头只能在 LateUpdate 末尾读。物理步一开始侧倾就摆正了。
    [HarmonyPatch]
    private static class RenderedView
    {
        // 向右压低为负，等于侧倾角的正弦。
        internal static float Lean { get; private set; }
        // 技能瞄准和鼠身朝向偏离鼠眼的最大正弦，以及屏幕中心射线的。
        internal static float Drift { get; private set; }
        internal static float Ray { get; private set; }
        internal static int Frames { get; private set; }

        internal static void Clear() => (Lean, Drift, Ray, Frames) = (0, 0, 0, 0);

        [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(GameCamera), "LateUpdate")]
        private static void Read(GameCamera __instance)
        {
            if (!Room.Dive || !Movement.Gliding || !RoleAim.TryView(out _, out var aim))
                return;
            var eye = Exercises.Mice[0].FirstPersonCameraPosition;
            Frames++;
            Lean = __instance.transform.right.y;
            Ray = Mathf.Max(Ray, Vector3.Cross(eye.forward, __instance.GetRay().direction).magnitude);
            // 第三人称按相机的偏航角转鼠身。
            Drift = Mathf.Max(Drift, Vector3.Cross(eye.forward, aim).magnitude, Mathf.Abs(Mathf.DeltaAngle(eye.eulerAngles.y, __instance.transform.eulerAngles.y)) * Mathf.Deg2Rad);
        }
    }

    private static IEnumerator CheckFlightPitch()
    {
        // 平时跑动的镜头，对应平飞。Aim 以低头为正。
        const float LevelView = 15f;
        var rat = Exercises.Mice[0];
        var body = rat.CharacterController;
        var step = new WaitForFixedUpdate();
        var old = FlightPitchCourse.Root;
        var words = new TextTable(typeof(FlightPitchCourse), "glider-lesson");
        void Exhaust()
        {
            rat.SprintAmountVar.Value = 0;
            AccessTools.FieldRefAccess<RatController, bool>(rat, "inSprintExhaustion") = true;
            AccessTools.FieldRefAccess<RatController, float>(rat, "sprintExhaustionTimer") = 1f;
        }
        bool FullyRested() => rat.SprintAmountVar.Value == 1 &&
            !AccessTools.FieldRefAccess<RatController, bool>(rat, "inSprintExhaustion") &&
            AccessTools.FieldRefAccess<RatController, float>(rat, "sprintExhaustionTimer") == 0;
        Vector3 Feet() => new(body.bounds.center.x, body.bounds.min.y, body.bounds.center.z);
        Vector3 Local() => Feet() - FlightPitchCourse.Start + Vector3.up * 6.5f;
        bool On(Vector3 top, float tolerance) => rat.IsGroundedOrClimbing &&
            Vector3.Distance(top, Feet()) < tolerance && !rat.IsStunnedOrDead();
        bool Visible(Vector3 top, bool left)
        {
            var camera = GameCamera.instance.Cam;
            var screen = camera.WorldToViewportPoint(top);
            var eye = camera.transform.position;
            return screen.z > 0 && screen.y is > .03f and < .97f && screen.x is > .03f and < .97f &&
                (screen.x < .5f) == left && Physics.Raycast(eye, top - eye, out var hit,
                    Vector3.Distance(eye, top) + .04f, LayerMask.GetMask("Default", "DontPush", "Cage"),
                    QueryTriggerInteraction.Ignore) && Vector3.Distance(hit.point, top) < .04f;
        }
        // 只有自检注入视角，试飞时不改摄像机姿态。
        void Aim(float degrees, float yaw = 90f)
        {
            var rotation = Quaternion.Euler(degrees, yaw, 0);
            rat.FirstPersonCameraPosition.rotation = rotation;
            GameCamera.instance.transform.rotation = rotation;
        }
        // 滚转会让右方向离开水平面，单纯低头不会。朝向由 Euler(俯仰, 偏航, 0) 写入，只留单精度误差。
        const float FloatNoise = .0001f;
        // 屏幕中心射线由 Unity 用近裁面上的点相减得出，没有侧倾时实测也会差到 .0006。
        const float RayNoise = .001f;
        bool EyeLevel() => Mathf.Abs(rat.FirstPersonCameraPosition.right.y) < FloatNoise;
        void Trace(string stage)
        {
            Room.Trace($"Dive {stage} feet={Local():F3} v={body.velocity:F3} speed={body.velocity.magnitude:F2} " +
                $"bank={Movement.Wing.Bank:F2} " +
                $"energy={rat.SprintAmountVar.Value:F3} rise={FlightPitchCourse.Rise:F2} gates={FlightPitchCourse.Passed}");
        }
        void Release()
        {
            DrillInput.HoldJump = DrillInput.HoldSprint = false;
            DrillInput.Move = Vector2.zero;
        }
        IEnumerator Begin(float down, float yaw, bool board = false, bool earlyPress = false)
        {
            if (board)
            {
                Room.Retry();
                yield return Delay(.32f);
                Check("retry restores the launch board for a running jump", On(FlightPitchCourse.Start, .08f) &&
                    FullyRested());
                AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = true;
            }
            else
            {
                Exhaust();
                Room.Assist(Key.G);
                Check("air drop clears the native one-second exhaustion lock immediately", FullyRested());
            }
            DrillInput.HoldJump = !earlyPress;
            DrillInput.Move = Vector2.up;
            int steps = 0;
            do
            {
                // 与一直按住跳跃对比。在空投后约 0.1 秒才按跳，仍应先下落，不能在空中再跳一次。
                if (earlyPress && steps == 6)
                {
                    DrillInput.HoldJump = true;
                    AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = true;
                }
                Aim(down, yaw);
                yield return step;
                steps++;
            } while (!Movement.Gliding && steps < 45);
            Trace(board ? "board deploy" : "deploy");
            if (board)
                Check("native jump reaches its apex before deploying", Movement.Gliding && Local().y > 7f);
            else
                Check(earlyPress ? "pressing jump during an air drop cannot add a jump" : "air start respects original jump grace",
                    Movement.Gliding && Local().y < 6.5f &&
                    (steps - 1) * Time.fixedDeltaTime >= .199f && steps * Time.fixedDeltaTime < .26f);
        }
        IEnumerator ExhaustInFlight()
        {
            float before = body.velocity.y;
            rat.SprintAmountVar.Value = .0001f;
            Aim(-38);
            yield return step;
            bool spent = Movement.Gliding && Movement.NeedsLanding;
            float last = body.velocity.y;
            Aim(-38);
            yield return step;
            Check("stamina exhaustion locks out the wing", spent && Movement.NeedsLanding && !Movement.Gliding);
            // 升力消失时保留原有竖速。原版每个物理步扣一次 Gravity，越过最高点仍不可展翼。
            bool ballistic = before > 0 && last > 0 && body.velocity.y > 0;
            for (int i = 0; i < 18; i++)
            {
                ballistic &= Movement.NeedsLanding && !Movement.Gliding &&
                    Mathf.Abs(last - body.velocity.y - rat.Movement.Gravity) < .03f;
                last = body.velocity.y;
                if (last < -.5f)
                    break;
                Aim(-38);
                yield return step;
            }
            Trace("exhausted");
            Check("exhaustion preserves momentum and gravity carries the rat over the crest", ballistic && last < 0);
        }
        IEnumerator SlowPull()
        {
            yield return Begin(-38, 90);
            bool controlled = true;
            float openedAt = Local().y, initialY = body.velocity.y;
            for (int i = 0; i < 64; i++)
            {
                Aim(-38);
                yield return step;
                controlled &= Movement.Gliding;
            }
            Trace("slow pull");
            // G 的离地宽限已带来下落速度。先让这股动量耗尽，再从低速改平、重新抬头。
            Check("pulling on deployment carries downward momentum and settles into a floating descent",
                controlled && initialY < 0 && Local().y < openedAt && body.velocity.x > 0 && body.velocity.y < 0);
            Aim(LevelView);
            yield return step;
            float slow = body.velocity.magnitude, fastestRise = body.velocity.y;
            for (int i = 0; i < 16; i++)
            {
                Aim(-38);
                yield return step;
                fastestRise = Mathf.Max(fastestRise, body.velocity.y);
                controlled &= Movement.Gliding;
            }
            Check($"a slow pull cannot climb (entry {slow:F2}, max vertical {fastestRise:F2} m/s)",
                controlled && slow < 3f && fastestRise < .02f);
            DrillInput.HoldJump = false;
            yield return step;
            bool folded = !Movement.Gliding;
            DrillInput.HoldJump = true;
            bool reopened = true;
            for (int i = 0; i < 12; i++)
            {
                Aim(-38);
                yield return step;
                reopened &= Movement.Gliding && body.velocity.y < .02f;
            }
            Check("reopening at low speed cannot launch the glider upward", folded && reopened);
            Release();
        }
        IEnumerator Fly(float down, int steps, float yaw = 90f)
        {
            for (int i = 0; i < steps; i++)
            {
                Aim(down, yaw);
                yield return step;
            }
        }
        IEnumerator PullThroughCrest(Vector3 level, float levelY)
        {
            // 同一空投点、方向和展翼时长，只换视角。看水平速度，避免把下坠本身当作加速。
            yield return Begin(60, 90);
            var entry = body.velocity;
            Check("the speed readout separates horizontal motion from the fall",
                FlightPitchCourse.Lesson(PracticeHud.JumpKey).Hint == words.Format("score",
                    Vector3.ProjectOnPlane(entry, Vector3.up).magnitude, entry.y, FlightPitchCourse.Rise, FlightPitchCourse.Passed));
            yield return Fly(60, 35);
            var dive = body.velocity;
            Trace("accelerated");
            Check("looking down builds more forward speed than level flight",
                Movement.Gliding && dive.x > level.x + .5f && dive.y < level.y && Local().y < levelY);

            // 保持抬头直到越过最高点。逐步取控制器实际速度，检查过顶时没有瞬落或自动收翼。
            float bottom = Local().y, peak = bottom, fastestRise = 0, maxDrop = 0;
            float entrySpeed = 0, crestSpeed = 0;
            bool continuous = true, sawRise = false;
            int descending = 0;
            for (int i = 0; i < 90 && descending < 12; i++)
            {
                float previous = body.velocity.y;
                float energy = rat.SprintAmountVar.Value;
                Aim(-38);
                yield return step;
                var v = body.velocity;
                continuous &= Movement.Gliding && v.x > 0 &&
                    rat.SprintAmountVar.Value < energy;
                sawRise |= FlightPitchCourse.Lesson(PracticeHud.JumpKey).Goal == words["rise"];
                if (v.y > 0)
                {
                    continuous &= descending == 0;
                    if (entrySpeed == 0)
                        entrySpeed = v.x;
                    peak = Local().y;
                    fastestRise = Mathf.Max(fastestRise, v.y);
                }
                else if (entrySpeed == 0)
                    bottom = Local().y;
                else
                {
                    if (descending == 0)
                    {
                        crestSpeed = v.x;
                        Trace("crest");
                    }
                    descending++;
                }
                if (entrySpeed > 0)
                    maxDrop = Mathf.Max(maxDrop, previous - v.y);
            }
            Trace("over crest");
            Check($"climbing trades forward speed for height ({entrySpeed:F2} to {crestSpeed:F2} m/s)",
                fastestRise > .5f && peak - bottom > .15f && crestSpeed > 0 && crestSpeed < entrySpeed - .25f && sawRise);
            Check($"holding pull rounds the crest without dropping out of glide (max vertical step {maxDrop:F2})",
                continuous && descending == 12 && body.velocity.y < 0 && Local().y < peak &&
                maxDrop < 24f * Time.fixedDeltaTime);

            // 不重开、不落地。在同一次飞行里重新俯冲攒速，再拉起时耗尽体力。
            yield return Fly(60, 36);
            float regained = body.velocity.x;
            for (int i = 0; i < 36 && body.velocity.y < .5f; i++)
            {
                Aim(-38);
                yield return step;
            }
            Check("a second dive and pull works without landing or folding",
                regained > crestSpeed + .5f && Movement.Gliding && body.velocity.y >= .5f);
            yield return ExhaustInFlight();
            Release();
        }
        IEnumerator FarBoard(bool board, Vector3 level)
        {
            // 各自瞄准远台中央。计步从第一次实际展翼开始，跳跃到顶和空投下落不算俯冲。
            string start = board ? "board" : "air drop";
            float yaw = board ? 97.33f : 97.71f;
            // 步数按公式离线推算，让两道门和远台都留有余量。待实机核对。
            int diveSteps = board ? 56 : 30;
            yield return Begin(60, yaw, board);
            yield return Fly(60, diveSteps - 1, yaw);
            var dive = body.velocity;
            Trace($"{start} full dive");
            Check($"{start} dive builds speed", Movement.Gliding && dive.x > level.x && dive.y < level.y && Local().x < 8.2f);
            if (!board)
                Snapshot("dive-low");

            float bottom = Local().y;
            bool continuous = true;
            DrillInput.Move = Vector2.down;
            for (int i = 0; i < 22; i++)
            {
                Aim(LevelView, yaw);
                float energy = rat.SprintAmountVar.Value;
                yield return step;
                if (i == 0)
                    Check($"{start} pull first slows the descent", body.velocity.y > dive.y && body.velocity.y < 0);
                bottom = Mathf.Min(bottom, Local().y);
                continuous &= Movement.Gliding && rat.InFirstPersonVar.Value && rat.SprintAmountVar.Value < energy;
                if (i == 12 && !board)
                    Snapshot("dive-pull");
            }
            Trace($"{start} pull");
            Check($"{start} pulling back trades speed for height", Local().y - bottom > .30f &&
                body.velocity.y > 0 && body.velocity.x > 0 && body.velocity.magnitude < dive.magnitude);
            Check($"{start} passes under the first gate", FlightPitchCourse.Passed == 1 && Local().x is > 4.5f and < 8.2f);

            DrillInput.Move = Vector2.zero;
            for (int i = 0; i < 180 && Local().x < 13.65f && !rat.IsGroundedOrClimbing; i++)
            {
                Aim(LevelView, yaw);
                yield return step;
                continuous &= Movement.Gliding && rat.InFirstPersonVar.Value;
                if (i == 60)
                {
                    Check($"{start} looking level settles into glide", Mathf.Abs(body.velocity.y + .6f) < .05f);
                    if (!board)
                        Snapshot("dive-level");
                }
            }
            Trace($"{start} approach");
            Check($"{start} crosses below gold and over teal", continuous && FlightPitchCourse.Passed == 2 &&
                FlightPitchCourse.Rise > .45f && Local().x >= 13.65f);
            Release();
            yield return Delay(.48f);
            Trace($"{start} land");
            Check($"{start} lands on the far board", On(FlightPitchCourse.Far, 1.06f) &&
                !Movement.Gliding && rat.InFirstPersonVar.Value);
            if (!board)
                Snapshot("dive-land");
        }
        try
        {
            Release();
            yield return Delay(.32f);
            Trace("launch");
            Check("first-person glider starts on the launch board",
                Room.Dive && old && rat.InFirstPersonVar.Value &&
                On(FlightPitchCourse.Start, .08f));
            Check("launch view sees both landing pads", Visible(FlightPitchCourse.Near, true) &&
                Visible(FlightPitchCourse.Far, false));
            Snapshot("dive-start");
            DrillInput.HoldJump = true;
            Aim(52);
            yield return step;
            Check("jump held on the ground cannot dive", !Movement.Gliding && rat.IsGroundedOrClimbing);

            yield return Begin(LevelView, 90, earlyPress: true);
            yield return Fly(LevelView, 35);
            var level = body.velocity;
            float levelY = Local().y;
            Trace("cruise");
            Check("wings turn the fall into forward glide", Movement.Gliding && level.x > 2.3f &&
                level.y < 0 && level.y > -1.8f);
            DrillInput.Move = Vector2.zero;
            for (int i = 0; i < 10; i++)
                yield return step;
            Trace("coast");
            Check("releasing move coasts instead of braking", Movement.Gliding && body.velocity.x > level.x * .80f);
            Snapshot("dive-cruise");
            DrillInput.Move = Vector2.right;
            yield return Fly(LevelView, 12);
            Trace("bank");
            Check("bank changes heading without rolling the rat's own eye", Movement.Gliding &&
                Movement.Wing.Bank > 10 && body.velocity.z < -.3f && rat.InFirstPersonVar.Value && EyeLevel());
            // 接着转，不再写视角。这几步里原版自己摆镜头，侧倾才会出现。
            RenderedView.Clear();
            bool upright = true;
            for (int i = 0; i < 6; i++)
            {
                yield return step;
                upright &= Mathf.Abs(GameCamera.instance.transform.right.y) < FloatNoise;
            }
            Room.Trace($"Dive lean frames={RenderedView.Frames} lean={Mathf.Asin(RenderedView.Lean) * Mathf.Rad2Deg:F2} " +
                $"drift={RenderedView.Drift:E1} ray={RenderedView.Ray:E1} upright={upright}");
            Check("only the rendered camera leans into the turn, by at most five degrees", RenderedView.Frames > 0 &&
                Mathf.Asin(-RenderedView.Lean) * Mathf.Rad2Deg is > .5f and <= 5f && EyeLevel());
            Check("the lean leaves the crosshair, interaction ray, role aim and strafe axis alone",
                RenderedView.Drift < FloatNoise && RenderedView.Ray < RayNoise && upright);
            bool Heading(Vector3 direction) => Movement.Gliding &&
                Vector3.Dot(Vector3.ProjectOnPlane(body.velocity, Vector3.up).normalized, direction.normalized) > .99f;
            yield return Fly(LevelView, 20);
            var right = Vector3.right + Vector3.back;
            Check("holding right settles on the camera's right diagonal", Heading(right));
            DrillInput.Move = Vector2.zero;
            yield return Fly(LevelView, 12, 0);
            Check("looking away with no direction preserves the flight heading", Heading(right));
            DrillInput.Move = Vector2.left;
            yield return Fly(LevelView, 32);
            Check("holding left crosses to the camera's left diagonal", Heading(Vector3.right + Vector3.forward));
            Release();
            float end = Local().y;
            for (int i = 0; i < 14; i++)
                yield return step;
            Trace("folded");
            Check("releasing jump folds the wings and restores stock gravity", !Movement.Gliding &&
                Local().y < end - .30f && body.velocity.y < -2.8f);
            yield return SlowPull();
            yield return PullThroughCrest(level, levelY);

            yield return FarBoard(board: true, level);
            yield return FarBoard(board: false, level);
            old = FlightPitchCourse.Root;

            Exhaust();
            Room.Retry();
            Check("retry immediately restores the native sprint state", FullyRested());
            yield return Delay(.35f);
            Check("retry restores the board and clears the score", !old && FlightPitchCourse.Root && Room.Dive &&
                On(FlightPitchCourse.Start, .08f) && FlightPitchCourse.Passed == 0 && FlightPitchCourse.Rise == 0);

            // 从半空切回厨房，验证不会拿试飞场的高度判摔伤。再从原生高柜起跳。
            Exhaust();
            Room.Assist(Key.T);
            Check("kitchen shelf clears the native sprint lock immediately", FullyRested());
            yield return Delay(.34f);
            Room.Trace($"Dive kitchen feet={Feet():F3} control={rat.CanControlCharacter()}");
            Check("T places a controllable glider on the original kitchen shelf",
                On(new Vector3(1.25f, 3.327f, -7.5f), .20f) && !Movement.NeedsLanding && rat.CanControlCharacter());
            Snapshot("dive-kitchen");
            rat.SprintAmountVar.Value = 1;
            DrillInput.HoldJump = true;
            DrillInput.Move = Vector2.up;
            AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = true;
            float speed = 0;
            for (int i = 0; i < 57; i++)
            {
                Aim(i < 37 ? 48 : LevelView, -90);
                yield return step;
                if (Movement.Gliding)
                    speed = Mathf.Max(speed, body.velocity.magnitude);
            }
            Room.Trace($"Dive kitchen coast feet={Feet():F3} actual speed max={speed:F2}");
            Check("native kitchen jump also enters the glide", speed > 3f && Feet().x < .1f &&
                rat.InFirstPersonVar.Value);
            Release();
            Room.Retry();
            yield return Delay(.32f);
            yield return CheckWallClimb(rat, false);
            old = FlightPitchCourse.Root;
            Room.Select(Course.Flight);
            yield return Delay(.35f);
            Check("regular glider leaves the flight hall", !Room.Dive && !old &&
                Exercises.CurrentJob == Job.Glider && rat.CanControlCharacter());
            Exercises.Assist(Course.Flight);
            DrillInput.Move = Vector2.up;
            DrillInput.HoldJump = true;
            AccessTools.FieldRefAccess<RatController, bool>(rat, "inputJumpStart") = true;
            int wait = 0;
            do
                yield return Fly(LevelView, 1);
            while (!Movement.Gliding && ++wait < 45);
            yield return Fly(LevelView, 35);
            Room.Trace($"Dive regular feet={Feet():F3} v={body.velocity:F3} hall={level:F3}");
            // 这间屋子从 1.8 米起步，再飞约 30 步就碰到台子，等不到完全稳定，稳定值由上面的远台那段查。
            // 这里和试飞场比展翼后同一步的速度。早晚差一个物理步约 0.08 米/秒，下降滑杆差一格约 0.13，容差取在中间。
            Check("the regular lesson flies the same wing at the same descent as the flight hall",
                Movement.Gliding && Vector3.Distance(body.velocity, level) < .10f);
            Release();
            Room.Select(Course.Wildcard, job => job == Job.Glider);
            yield return Delay(.35f);
            Check("a wildcard drawing glider starts with folded wings",
                Jobs.State(rat).Job == Job.Glider && !Room.Dive && !Movement.Gliding);
        }
        finally
        {
            Release();
            DrillInput.Move = null;
        }
    }
}
