using HarmonyLib;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 在第一只镜像已经稳定显示时同步完成。所有取景都执行打过补丁的原版 LateUpdate。
    internal static void CheckSwapCamera(RatController rat)
    {
        var rig = GameCamera.instance;
        var cam = rig.Cam;
        var eye = rat.FirstPersonCameraPosition;
        var origin = rat.CharacterController.transform.position;
        var aim = eye.rotation;
        var position = rig.transform.position;
        var rotation = rig.transform.rotation;
        float shake = rig.Screenshake;
        int layers = cam.cullingMask;
        var update = AccessTools.Method(typeof(GameCamera), "LateUpdate");
        void Frame() => update.Invoke(rig, null);
        static Vector3 Flat(Vector3 vector) => Vector3.ProjectOnPlane(vector, Vector3.up);

        Check("mirror shows the real rat in native orbit and keeps eye-based interactions",
            MirrorSwapLesson.Active && rat.IsControlled && rat.InFirstPersonVar.Value && !rat.InFirstPerson() &&
            VisibleRat(rat) && layers != 0 && rig.ThirdPersonSpotlight.enabled &&
            Mathf.Abs(cam.fieldOfView - rig.RatFov) < .01f && Vector3.Distance(position, eye.position) > .08f);
        var wall = new GameObject("Practice mirror camera wall");
        wall.AddComponent<BoxCollider>().size = new Vector3(1f, 1f, .01f);
        try
        {
            wall.SetActive(false);
            rig.Screenshake = 0;
            eye.rotation = Quaternion.Euler(0, 32f, 0) * aim;
            Frame();
            Check("mirror turn keeps the screen and both movement axes aligned with the eye",
                Vector3.Angle(Flat(eye.forward), Flat(rig.transform.forward)) < 1f &&
                Vector3.Angle(Flat(eye.right), Flat(rig.transform.right)) < 1f &&
                Vector3.Distance(origin, rat.CharacterController.transform.position) < .001f);

            var back = -rig.transform.forward;
            float edge = Mathf.Min(.19f, Vector3.Dot(rig.transform.position - origin, back) * .65f);
            wall.transform.SetPositionAndRotation(origin + back * (edge + .005f), Quaternion.LookRotation(back));
            wall.SetActive(true);
            Physics.SyncTransforms();
            rig.transform.position = origin + back * (edge + .4f);
            Frame();
            float depth = Vector3.Dot(rig.transform.position - origin, back);
            for (int x = 0; x <= 1; x++)
                for (int y = 0; y <= 1; y++)
                {
                    var corner = cam.ViewportToWorldPoint(new Vector3(x, y, cam.nearClipPlane));
                    depth = Mathf.Max(depth, Vector3.Dot(corner - origin, back));
                }
            Room.Trace($"Mirror camera near={cam.nearClipPlane:F3} depth={depth:F3} edge={edge:F3} layers={cam.cullingMask}");
            Check("mirror camera and all four near-plane corners stay inside a thin wall",
                edge > 0 && depth < edge && cam.cullingMask != 0);
            wall.transform.position = origin;
            Physics.SyncTransforms();
            Frame();
            Check("mirror cannot peek when the sweep starts in geometry", cam.cullingMask == 0);
            wall.SetActive(false);
            Physics.SyncTransforms();
            Frame();
            Check("mirror clears the overlap mask on the next safe frame", layers != 0 && cam.cullingMask == layers);
        }
        finally
        {
            wall.SetActive(false);
            Object.Destroy(wall);
            Physics.SyncTransforms();
            eye.rotation = aim;
            Frame();
            rig.transform.SetPositionAndRotation(position, rotation);
            rig.Screenshake = shake;
            cam.cullingMask = layers;
        }
    }
}
