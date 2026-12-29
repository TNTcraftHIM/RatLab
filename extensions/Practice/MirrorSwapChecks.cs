using System.Collections;
using System.Linq;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    private static IEnumerator CheckMirrorSwap()
    {
        Room.Select(Course.Sprint, trick: TrickMode.MirrorSwap);
        var rat = Exercises.Mice[0];
        var body = rat.CharacterController;
        var eye = rat.FirstPersonCameraPosition;
        var prior = DrillInput.Move;
        var obstacle = new GameObject("Practice mirror obstruction");
        var wall = obstacle.AddComponent<BoxCollider>();
        obstacle.SetActive(false);
        try
        {
            DrillInput.Move = Vector2.zero;
            yield return Delay(.65f);
            Check("A starts in first person without an active double", rat.InFirstPerson() &&
                !MirrorSwapLesson.Active && !Room.ShowSkills && Jobs.State(rat).Job == Job.None);
            rat.TauntServerRpc();
            var echo = MirrorSwapLesson.Anchor;
            Check("first F creates just one visual mirror for four seconds", echo && !MirrorSwapLesson.Swapped &&
                MirrorSwapLesson.Left is > 3.9f and <= 4f && !echo.GetComponentInChildren<Collider>() &&
                !echo.GetComponentInChildren<Animator>() && !echo.GetComponentInChildren<Unity.Netcode.NetworkObject>() &&
                Object.FindObjectsByType<MirrorSwapLesson>(FindObjectsSortMode.None).Length == 1 &&
                !Object.FindAnyObjectByType<FieldEffects>());
            if (!echo)
                yield break;

            var frames = echo.GetComponentsInChildren<MeshFilter>()
                .Where(m => m.transform.parent.name == rat.RatAnimation.Animator.name).Select(m => m.sharedMesh).ToArray();
            yield return Delay(.15f);
            Check("A uses the original mirror spacing and dynamic skins", frames.Length >= 6 &&
                Mathf.Abs(Vector3.Distance(echo.position, rat.AllVisuals.position) - MirrorMotion.Spacing) < .015f);
            CheckSwapCamera(rat);
            Snapshot("mirror-swap-start");
            yield return null;

            var origin = body.transform.position;
            var target = echo.position;
            var facing = eye.rotation;
            Check("a stale floor cannot select another storey", !MirrorLanding.Try(rat,
                target + Vector3.up, out _, out _));

            // 墙只挡中间，不接触两端，拒绝后移开。下次按键应仍能使用这一次换位机会。
            wall.size = new Vector3(.42f, .52f, .012f);
            obstacle.transform.SetPositionAndRotation((origin + target) * .5f, Quaternion.LookRotation(target - origin));
            obstacle.SetActive(true);
            Physics.SyncTransforms();
            rat.TauntServerRpc();
            Check("a wall between valid endpoints refuses F without moving or consuming the swap",
                !MirrorSwapLesson.Swapped && MirrorSwapLesson.Anchor == echo &&
                Vector3.Distance(body.transform.position, origin) < .002f);
            obstacle.SetActive(false);
            Physics.SyncTransforms();
            yield return Delay(.20f);

            float left = MirrorSwapLesson.Left;
            Room.Trace($"Mirror swap before={origin:F3} target={target:F3} capsule={body.bounds} remaining={left:F3}");
            rat.TauntServerRpc();
            Check("second valid F exchanges real positions without replacing the mirror or extending its life",
                MirrorSwapLesson.Swapped && MirrorSwapLesson.Anchor == echo &&
                Vector3.Distance(body.transform.position, target) < .015f && Vector3.Distance(echo.position, origin) < .015f &&
                Mathf.Abs(MirrorSwapLesson.Left - left) < .03f && Quaternion.Angle(facing, eye.rotation) < .2f);
            yield return Delay(.15f);
            rat.TauntServerRpc();
            Check("another F does not swap back and the camera still follows the real rat",
                MirrorSwapLesson.Swapped && MirrorSwapLesson.Anchor == echo && rat.InFirstPersonVar.Value &&
                !rat.InFirstPerson() && rat.CanControlCharacter() && body.isGrounded &&
                Vector3.Distance(body.transform.position, target) < .03f && Vector3.Distance(echo.position, origin) < .03f);
            Snapshot("mirror-swap-exchanged");

            var ahead = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
            DrillInput.Move = Vector2.up;
            float limit = Time.time + .33f;
            while (Vector3.Dot(body.transform.position - target, ahead) < .09f && Time.time < limit)
                yield return new WaitForFixedUpdate();
            DrillInput.Move = Vector2.zero;
            yield return Delay(.12f);
            Check("movement after exchanging still advances both bodies along the mirror",
                echo && Vector3.Dot(body.transform.position - target, ahead) > .05f &&
                Vector3.Dot(echo.position - origin, ahead) > .04f && MirrorSwapLesson.Left < left);

            yield return Delay(MirrorSwapLesson.Left + .12f);
            Check("expiry frees the skins and restores the controlled first-person rat",
                !echo && !MirrorSwapLesson.Active && !MirrorSwapLesson.Swapped && frames.All(m => !m) &&
                OriginalTrickView(rat));

            Room.Select(Room.Current, trick: TrickLesson.Mode);
            yield return Delay(.5f);
            rat.TauntServerRpc();
            yield return null;
            echo = MirrorSwapLesson.Anchor;
            Check("A can cast again after reset", echo && !MirrorSwapLesson.Swapped);
            if (!echo)
                yield break;
            wall.size = new Vector3(.08f, .42f, .08f);
            obstacle.transform.position = echo.position;
            obstacle.SetActive(true);
            Physics.SyncTransforms();
            yield return null;
            yield return null;
            Check("a new obstacle at the double ends the view immediately", !MirrorSwapLesson.Active && rat.InFirstPerson());
            obstacle.SetActive(false);
            Physics.SyncTransforms();

            rat.TauntServerRpc();
            yield return null;
            echo = MirrorSwapLesson.Anchor;
            Room.Select(Room.Current, trick: TrickLesson.Mode);
            Check("R keeps A selected and immediately removes its old double",
                echo && !echo.gameObject.activeSelf && !MirrorSwapLesson.Active && TrickLesson.Mode == TrickMode.MirrorSwap &&
                rat.InFirstPerson());
            yield return Delay(.5f);
            rat.TauntServerRpc();
            yield return null;
            echo = MirrorSwapLesson.Anchor;
            Room.Select(Course.Sprint);
            Check("returning to the original mirror clears the experimental camera and double",
                echo && !echo.gameObject.activeSelf && !MirrorSwapLesson.Active && rat.InFirstPerson() &&
                TrickLesson.Mode == TrickMode.Original && Jobs.State(rat).Job == Job.Trickster && Room.ShowSkills);
        }
        finally
        {
            obstacle.SetActive(false);
            Object.Destroy(obstacle);
            DrillInput.Move = prior;
            MirrorSwapLesson.End();
        }
    }
}
