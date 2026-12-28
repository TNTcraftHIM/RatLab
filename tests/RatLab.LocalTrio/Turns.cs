using System.Globalization;
using System.Linq;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static readonly float[] TurnTimes = { 0f, .2f, .5f, 1f };
    private static int _turnFrame = -1, _turnIndex, _rawArrived = -1;
    private static Vector3 _turnTarget, _pilotHeading;
    private static double _turnStamp;
    private static void TrackTurn()
    {
        if (_turnFrame < 0 || Time.frameCount <= _turnFrame || _turnIndex == TurnTimes.Length)
            return;
        if (_turnStamp == 0)
        {
            if (Pilot)
            {
                var dir = GameCamera.instance.Cam.transform.forward;
                Put("turn", string.Join("|", new[] { Net.ServerTime.Time, dir.x, dir.y, dir.z }
                    .Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
            }
            if (!Has(_pilotPeer + "-turn"))
                return;
            var q = Data(_pilotPeer, "turn").Split('|').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            _turnStamp = q[0];
            _turnTarget = new Vector3((float)q[1], (float)q[2], (float)q[3]);
        }
        double age = Net.ServerTime.Time - _turnStamp;
        var eye = _actor.FirstPersonCameraPosition;
        var nt = eye.GetComponent<NetworkTransform>();
        float Error(Vector3 dir) => Vector3.Angle(dir, _turnTarget);
        float camera = Error(GameCamera.instance.Cam.transform.forward);
        float shown = Error(eye.forward);
        float renderedBody = Error(_actor.AllVisuals.forward);
        float raw = shown, current = shown;
        string details = Pilot ? "owner" : "no-eye-network-transform";
        if (!Pilot && nt)
        {
            var goal = Quaternion.Euler((Vector3)Read(nt, "m_TargetRotation"));
            var applied = nt.GetSpaceRelativeRotation(true);
            if (nt.InLocalSpace && eye.parent)
            {
                goal = eye.parent.rotation * goal;
                applied = eye.parent.rotation * applied;
            }
            raw = nt.UseQuaternionSynchronization ? -1f : Error(goal * Vector3.forward);
            current = Error(applied * Vector3.forward);
            var interp = Read(nt, "m_RotationInterpolator");
            string timing = "none";
            if (interp != null)
            {
                var v = Read(interp, "InterpolateState");
                timing = $"duration={Read(v, "TimeToTargetValue"):F4} delta={Read(v, "DeltaTime"):F4} lerpT={Read(v, "LerpT"):F4} reached={Read(v, "TargetReached")}";
            }
            details = $"interp={nt.Interpolate}/{nt.RotationInterpolationType} local={nt.InLocalSpace} quat={nt.UseQuaternionSynchronization} axes={nt.SyncRotAngleX}/{nt.SyncRotAngleY}/{nt.SyncRotAngleZ} smoothing={nt.RotationLerpSmoothing} max={nt.RotationMaxInterpolationTime:F3} {timing}";
            if (_rawArrived == -1 && raw is >= 0f and < 1f)
            {
                _rawArrived = Time.frameCount;
                Log($"goalArrived age={age:F3} error={raw:F3} cameraError={camera:F3}");
            }
            else if (_rawArrived > 0 && Time.frameCount > _rawArrived)
            {
                Log($"goalNextFrame age={age:F3} rawError={raw:F3} cameraError={camera:F3} shownError={shown:F3}");
                _rawArrived = -2;
            }
        }
        while (_turnIndex < TurnTimes.Length && (age >= TurnTimes[_turnIndex] || _turnIndex == 0))
        {
            Log($"turn step={_turnIndex} targetSec={TurnTimes[_turnIndex]:F1} elapsed={age:F3} rawError={raw:F3} currentError={current:F3} eyeError={shown:F3} visualError={renderedBody:F3} cameraError={camera:F3} {details}");
            _turnIndex++;
        }
    }
}
