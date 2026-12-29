using System.Collections;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckFlightPitch()
    {
        var rat = Exercises.Mice[0];
        var body = rat.CharacterController;
        var step = new WaitForFixedUpdate();
        var old = FlightPitchCourse.Root;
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
        // 只有自检注入视角，试飞时不改摄像机姿态。横滚由升力产生。
        void Aim(float degrees, float yaw = 90f)
        {
            var rotation = Quaternion.Euler(degrees, yaw, 0);
            rat.FirstPersonCameraPosition.rotation = rotation;
            GameCamera.instance.transform.rotation = rotation;
        }
        void Trace(string stage)
        {
            var wing = Movement.Wing;
            Room.Trace($"Dive {stage} feet={Local():F3} v={body.velocity:F3} speed={body.velocity.magnitude:F2} " +
                $"alpha={wing.Alpha:F2} bank={wing.Bank:F2} path={wing.Path:F2} stall={wing.Stalled} " +
                $"energy={rat.SprintAmountVar.Value:F3} rise={FlightPitchCourse.Rise:F2} gates={FlightPitchCourse.Passed}");
        }
        void Release()
        {
            DrillInput.HoldJump = DrillInput.HoldSprint = false;
            DrillInput.Move = Vector2.zero;
        }
        IEnumerator Begin(float down, float yaw)
        {
            Room.Assist(Key.G);
            DrillInput.HoldJump = true;
            DrillInput.Move = Vector2.up;
            int steps = 0;
            do
            {
                Aim(down, yaw);
                yield return step;
                steps++;
            } while (!Movement.Gliding && steps < 30);
            Trace("deploy");
            Check("air start respects original jump grace", Movement.Gliding &&
                (steps - 1) * Time.fixedDeltaTime >= .199f && steps * Time.fixedDeltaTime < .26f);
        }
        try
        {
            Release();
            yield return Delay(.32f);
            Trace("launch");
            Check("first-person glider starts on the launch board",
                Room.Dive && old && rat.InFirstPersonVar.Value && On(FlightPitchCourse.Start, .08f));
            Check("launch view sees both landing pads", Visible(FlightPitchCourse.Near, true) &&
                Visible(FlightPitchCourse.Far, false));
            Snapshot("dive-start");
            DrillInput.HoldJump = true;
            Aim(52);
            yield return step;
            Check("jump held on the ground cannot dive", !Movement.Gliding && rat.IsGroundedOrClimbing);

            yield return Begin(0, 90);
            for (int i = 1; i < 36; i++)
            {
                Aim(0);
                yield return step;
            }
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
            for (int i = 0; i < 12; i++)
            {
                Aim(0);
                yield return step;
            }
            Trace("bank");
            Check("bank changes heading without rolling the first-person camera", Movement.Gliding &&
                Movement.Wing.Bank > 10 && body.velocity.z < -.3f && rat.InFirstPersonVar.Value &&
                Vector3.Dot(rat.FirstPersonCameraPosition.up, Vector3.up) > .99f);
            Release();
            float end = Local().y;
            for (int i = 0; i < 14; i++)
                yield return step;
            Trace("folded");
            Check("releasing jump folds the wings and restores stock gravity", !Movement.Gliding &&
                Local().y < end - .30f && body.velocity.y < -2.8f);

            // 从同一个空投点瞄准青台。先低头，后拉时把视线拉平，滑过第二道门再收翼。
            const float yaw = 97.71f;
            yield return Begin(52, yaw);
            for (int i = 1; i < 36; i++)
            {
                Aim(52, yaw);
                yield return step;
            }
            var dive = body.velocity;
            Trace("full dive");
            Check("dive is visibly lower and faster than the same length glide", Movement.Gliding &&
                dive.magnitude > level.magnitude + 2f && dive.y < -4f && Local().y < levelY - 1.5f);
            Snapshot("dive-low");
            float bottom = Local().y, peak = bottom;
            bool paid = true, first = true;
            int rising = 0;
            DrillInput.Move = Vector2.down;
            for (int i = 0; i < 25; i++)
            {
                Aim(0, yaw);
                float energy = rat.SprintAmountVar.Value;
                yield return step;
                if (i == 0)
                    Check("the first pull step still carries downward momentum", body.velocity.y < -1f && Movement.Gliding);
                bottom = Mathf.Min(bottom, Local().y);
                if (body.velocity.y > 0)
                {
                    peak = Mathf.Max(peak, Local().y);
                    rising++;
                    paid &= Movement.Gliding && rat.SprintAmountVar.Value < energy;
                }
                first &= rat.InFirstPersonVar.Value;
                if (i == 17)
                    Snapshot("dive-pull");
            }
            Trace("pull");
            Check("pull converts airspeed into clear height and costs stamina through ascent",
                rising > 10 && peak - bottom > .75f && body.velocity.magnitude < dive.magnitude && paid && first);
            DrillInput.Move = Vector2.zero;
            for (int i = 0; i < 180 && Local().x < 13.65f && !rat.IsGroundedOrClimbing; i++)
            {
                Aim(0, yaw);
                yield return step;
                if (i == 18)
                    Snapshot("dive-level");
            }
            Trace("approach");
            Check("actual body crosses below gold and over teal", FlightPitchCourse.Passed == 2 &&
                FlightPitchCourse.Rise > .80f && Movement.Gliding);
            Release();
            yield return Delay(.48f);
            Trace("land");
            Check("a single uninterrupted flight lands on the far board", On(FlightPitchCourse.Far, 1.06f) &&
                !Movement.Gliding && rat.InFirstPersonVar.Value);
            Snapshot("dive-land");

            Room.Retry();
            yield return Delay(.35f);
            Check("retry replaces the course and restores movement", !old && FlightPitchCourse.Root && Room.Dive &&
                On(FlightPitchCourse.Start, .08f) && FlightPitchCourse.Passed == 0 && FlightPitchCourse.Rise == 0);
            yield return Begin(-38, 90);
            bool stalled = false;
            float openedAt = Local().y;
            for (int i = 0; i < 64; i++)
            {
                Aim(-38);
                yield return step;
                stalled |= Movement.Wing.Stalled && body.velocity.y < -1;
            }
            Trace("stall");
            Check("air drop momentum permits only a brief rise before stalling", stalled &&
                FlightPitchCourse.Rise < .50f && Local().y < openedAt - .5f);
            rat.SprintAmountVar.Value = .0001f;
            yield return step;
            yield return step;
            Check("stamina exhaustion locks out the wing", Movement.NeedsLanding && !Movement.Gliding);
            Release();

            // 从半空切回厨房，验证不会拿试飞场的高度判摔伤。再从原生高柜起跳。
            Room.Assist(Key.T);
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
                Aim(i < 37 ? 48 : 0, -90);
                yield return step;
                if (Movement.Gliding)
                    speed = Mathf.Max(speed, body.velocity.magnitude);
            }
            Room.Trace($"Dive kitchen coast feet={Feet():F3} actual speed max={speed:F2}");
            Check("native kitchen jump also enters the new glide", speed > 3f && Feet().x < .1f &&
                rat.InFirstPersonVar.Value);
            Release();
            Room.Retry();
            yield return Delay(.32f);
            yield return CheckWallClimb(rat, false);
            old = FlightPitchCourse.Root;
            Room.Select(Course.Flight);
            yield return Delay(.35f);
            Check("regular glider restores controls and removes the course", !Room.Dive && !old &&
                !FlightPitchCourse.Root && Exercises.CurrentJob == Job.Glider && rat.CanControlCharacter());
            Exercises.Assist(Course.Flight);
            DrillInput.Move = Vector2.up;
            DrillInput.HoldJump = true;
            for (int i = 0; i < 23; i++)
            {
                Aim(55);
                yield return step;
            }
            Check("ordinary glider still uses its original sink rate", Movement.Gliding &&
                Mathf.Abs(body.velocity.y + .6f) < .05f);
        }
        finally
        {
            Release();
            DrillInput.Move = null;
        }
    }
}
