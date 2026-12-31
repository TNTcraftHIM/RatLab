using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static int _issued, _played, _received, _leaks, _gripSteps, _counterSteps;
    private static RatController _watched;
    private static bool _dropped, _lostControl;
    private static float _firstSign, _latestSign, _peakEye, _peakHead, _peakBody;
    private static float _maxHeight, _maxPitch, _maxStep, _baseEye, _baseHead, _baseBody, _basePitch;
    private static Vector3 _initialFeet, _right, _counterOrigin, _firstStep;
    private static float _maxHorizontal, _peakFirstHeight, _fixedDt, _drag;
    private static int _lastStepFrame = -1, _sameFrameSteps, _largestBatch;
    private static int _balance, _seriesSign, _lookFrame = -1, _tugSteps, _freeSteps;
    private static float _atTime, _atTurn, _lookInput, _seriesStart, _tugWalk, _freeWalk;
    private static double _lastPull = -1, _wireStamp = -1;
    private static float _wireSign;
    private static bool Holding(RatController rat) => _chef && rat && _chef.HeldRat == rat && rat.IsHeldByChef &&
        rat.HeldByVar.Value.TryGet(out ChefController holder) && holder == _chef;
    private static bool Held => Holding(_actor);
    private static Transform ChefBody => _chef.CharacterController.transform;
    private static float CameraYaw => GameCamera.instance.Cam.transform.eulerAngles.y;
    private static RatController Passenger(int count) => count > OpeningPulls && count <= OpeningPulls + 5 ? _shell : _actor;

    // A host chef takes the local path. Only a guest chef should get the actual wire event.
    private static bool Receipt(int count) => _issued == (Host ? count : 0) &&
        _played == (Cook ? count : 0) && _received == (Cook && !Host ? count : 0);

    private static void WatchCasts(Harmony harmony)
    {
        Require("tug wire contract", (int)Enum.Parse(Advanced("EffectKind"), "Tug") == TugKind);
        harmony.Patch(AccessTools.Method(_session, "Emit"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveEmit)));
        harmony.Patch(AccessTools.Method(Advanced("FieldEffects"), "Play"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObservePlay)));
        if (GuestCooks)
            InstallPostponement(harmony);
    }

    private static bool IsPull(object cast) => Convert.ToInt32(Read(cast, "Kind")) == TugKind;

    private static void ObserveEmit(object cast, ulong? recipient)
    {
        if (!IsPull(cast))
            return;
        ulong actor = (ulong)Read(cast, "Actor");
        double sent = (double)Read(cast, "Start");
        float x = (float)Read(cast, "X"), y = (float)Read(cast, "Y"), z = (float)Read(cast, "Z"), yaw = (float)Read(cast, "Yaw");
        var passenger = Passenger(++_issued);
        _balance += (int)x;
        _badPacket |= !Host || !Holding(passenger) || actor != passenger.NetworkObjectId || recipient != _chef.OwnerClientId ||
            x is not (-1 or 1) || y != 0 || z != 0 || yaw != 0 || Mathf.Abs(_balance) > 2 ||
            sent != Net.ServerTime.Time || sent < _lastPull + .2 - 1e-9;
        _lastPull = sent;
        _latestSign = x;
        Log($"emit kind={TugKind} count={_issued} epoch={Epoch} recipient={recipient} actor={actor} x={x} y={y} z={z} yaw={yaw} start={sent:R} held={Holding(passenger)}");
    }

    private static void ReadGuestPull(ulong sender, Packet packet)
    {
        uint epoch = packet.Epoch;
        ulong actor = packet.Get<ulong>("Actor");
        double stamp = packet.Get<double>("Start");
        float x = packet.Get<float>("X"), y = packet.Get<float>("Y"), z = packet.Get<float>("Z"), yaw = packet.Get<float>("Yaw");
        var passenger = Passenger(++_received);
        // The last pair and release are sent together. NGO can replicate the empty hand first.
        _badPacket |= !Cook || Host || epoch != Epoch || sender != 0 || actor != passenger.NetworkObjectId ||
            (_received != EscapePull && !Holding(passenger)) || x is not (-1 or 1) || y != 0 || z != 0 || yaw != 0 ||
            !(stamp >= _wireStamp + .2 - 1e-9 && stamp < double.PositiveInfinity);
        _wireStamp = stamp;
        _wireSign = x;
        Log($"wire bytes={packet.Bytes} kind={TugKind} count={_received} epoch={epoch} sender={sender} recipient={Net.LocalClientId} actor={actor} x={x} y={y} z={z} yaw={yaw} start={stamp:R} held={Holding(passenger)}");
    }

    private static void ObservePlay(object cast)
    {
        if (!IsPull(cast))
            return;
        var passenger = Passenger(++_played);
        double stamp = (double)Read(cast, "Start");
        float x = (float)Read(cast, "X");
        _badPacket |= !Cook || (_played != EscapePull && !Holding(passenger)) ||
            _played != (Host ? _issued : _received) || stamp != (Host ? _lastPull : _wireStamp) ||
            (ulong)Read(cast, "Actor") != passenger.NetworkObjectId || x != (Host ? _latestSign : _wireSign) ||
            (float)Read(cast, "Y") != 0 || (float)Read(cast, "Z") != 0 || (float)Read(cast, "Yaw") != 0;
        _latestSign = x;
        if (_played == 1)
        {
            _firstSign = x;
            _firstStamp = stamp;
        }
        if (Host && _played == 2)
        {
            _counterOrigin = Body(_chef);
            _right = ChefBody.right;
            Move = new Vector2(-x, 0);
        }
        if (Host && passenger == _shell)
        {
            if (_played == OpeningPulls + 1)
            {
                _seriesStart = ChefBody.eulerAngles.y;
                Move = Vector2.up;
            }
            _seriesSign += (int)x;
        }
        Log($"play kind={TugKind} count={_played} local={Net.LocalClientId} actor={passenger.NetworkObjectId} start={stamp:R} held={Holding(passenger)}");
    }

    private static void ObserveGrip()
    {
        if (!_watched)
            return;
        _dropped |= !Holding(_watched);
        if (!Cook)
            return;
        _lostControl |= !_chef.CanControlCharacter() || (float)Read(State, "GripLock") != 0;
        if (_played == 1)
            _peakEye = Mathf.Max(_peakEye, _firstSign * Mathf.DeltaAngle(_baseEye, CameraYaw));
    }

    internal static Vector3 BeginFeetStep(ChefController chef) =>
        Cook && _watched && chef == _chef ? Body(chef) : default;

    internal static void FeetStep(ChefController chef, Vector3 before)
    {
        if (!Cook || !_watched || chef != _chef)
            return;
        _dropped |= !Holding(_watched);
        Vector3 feet = Body(chef);
        _maxHeight = Mathf.Max(_maxHeight, Mathf.Abs(feet.y - _initialFeet.y));
        _maxPitch = Mathf.Max(_maxPitch,
            Mathf.Abs(Mathf.DeltaAngle(_basePitch, chef.CameraPositionTransform.localEulerAngles.x)));
        if (_played == 1)
        {
            // One native FixedUpdate measured at its own prefix/postfix, even if
            // the graphics frame contains multiple fixed steps. Keep all three axes.
            var delta = feet - before;
            if (_gripSteps == 0)
            {
                _firstStep = delta;
                _fixedDt = Time.fixedDeltaTime;
                _drag = chef.Drag;
            }
            _sameFrameSteps = _lastStepFrame == Time.frameCount ? _sameFrameSteps + 1 : 1;
            _lastStepFrame = Time.frameCount;
            _largestBatch = Mathf.Max(_largestBatch, _sameFrameSteps);
            _maxStep = Mathf.Max(_maxStep, delta.magnitude);
            _maxHorizontal = Mathf.Max(_maxHorizontal, Vector3.ProjectOnPlane(delta, Vector3.up).magnitude);
            _peakFirstHeight = Mathf.Max(_peakFirstHeight, Mathf.Abs(delta.y));
            _peakHead = Mathf.Max(_peakHead,
                _firstSign * Mathf.DeltaAngle(_baseHead, chef.CameraPositionTransform.eulerAngles.y));
            _peakBody = Mathf.Max(_peakBody, _firstSign * Mathf.DeltaAngle(_baseBody, ChefBody.eulerAngles.y));
            _gripSteps++;
            if (_atTime == 0 && _gripSteps * _fixedDt >= .1f)
            {
                _atTime = _gripSteps * _fixedDt;
                _atTurn = _firstSign * Mathf.DeltaAngle(_baseBody, ChefBody.eulerAngles.y);
            }
        }
        if (!GuestCooks && _issued == 2 && Move.x != 0 && ++_counterSteps * Time.fixedDeltaTime >= .22f)
            Move = Vector2.zero;
        // Equal-duration walks with the same passenger, one at pulse onset and one
        // at rest. Project each native step onto its own heading to remove side force.
        if (!GuestCooks && Move.y > 0 && _watched == _shell)
        {
            float forward = Vector3.Dot(feet - before, ChefBody.forward);
            if (_issued == OpeningPulls + 1)
                _tugWalk += forward;
            else
                _freeWalk += forward;
            if ((_issued == OpeningPulls + 1 ? ++_tugSteps : ++_freeSteps) == 6)
                Move = Vector2.zero;
        }
    }

    // The input guard feeds the same native GetLook path used by a real player.
    // Batch mode need not have a captured mouse. Use a controller for this one edge.
    private static IEnumerable<Func<bool>> CorrectHeading()
    {
        if (Cook)
        {
            var input = InputController.instance;
            var scheme = input.SchemeOverride;
            float kept = _firstSign * Mathf.DeltaAngle(_baseBody, ChefBody.eulerAngles.y);
            float eye = _firstSign * Mathf.DeltaAngle(_baseEye, CameraYaw);
            float peakSpeed = _maxHorizontal / _fixedDt;
            Log($"impulse sample={_atTime:F5} turn={_atTurn:F4} body={kept:F4} eye={eye:F4} peakSpeed={peakSpeed:F4}");
            Require("smooth ten degree turn is retained", _atTime is >= .1f and < .12f && _atTurn is > 5 and < 6.5f &&
                kept is > 9.65f and < 10.35f && eye is > 9.5f and < 10.5f &&
                _peakBody is > 9.65f and < 10.35f && _peakHead is > 9.5f and < 10.5f &&
                _peakEye is > 9.5f and < 10.5f && peakSpeed is > 2.25f and < 2.65f &&
                _peakFirstHeight < .003f && _maxHeight < .005f);
            try
            {
                input.SchemeOverride = ControlScheme.Controller;
                float gain = GameCamera.instance.FirstPersonSensitivity * GameSettings.Current.CurrentCamSettings.Sensitivity;
                Require("native controller sensitivity available", gain > 0 && input.CurrentSchemeIsController);
                _lookInput = -_firstSign * kept / gain;
                _lookFrame = Time.frameCount + 1;
                yield return Delay(.22f);
            }
            finally { input.SchemeOverride = scheme; }
            float bodyError = Mathf.Abs(Mathf.DeltaAngle(_baseBody, ChefBody.eulerAngles.y));
            float eyeError = Mathf.Abs(Mathf.DeltaAngle(_baseEye, CameraYaw));
            Log($"correction input={_lookInput:F5} bodyError={bodyError:F4} eyeError={eyeError:F4} held={Held}");
            Require("native look countersteers the held turn", Held && bodyError < .45f && eyeError < .5f &&
                _chef.CanControlCharacter() && !_lostControl);
        }
        yield return Gate("manual-correction");
    }

    private static IEnumerable<Func<bool>> FirstPull(RatPickupInteractable grip)
    {
        _initialFeet = Body(_chef);
        _right = ChefBody.right;
        _baseBody = ChefBody.eulerAngles.y;
        _baseHead = _chef.CameraPositionTransform.eulerAngles.y;
        _basePitch = _chef.CameraPositionTransform.localEulerAngles.x;
        _baseEye = CameraYaw;
        _watched = _actor;
        if (Cook)
        {
            var cc = _chef.CharacterController;
            float ground = Floor(_initialFeet, 0).y;
            float foot = _initialFeet.y + cc.center.y - cc.height * .5f - ground;
            Log($"placement ground={ground:F6} feet={foot:F6} skin={cc.skinWidth:F6} height={cc.height:F6} minMove={cc.minMoveDistance:F6}");
            Require("chef starts at native contact height", Mathf.Abs(foot - cc.skinWidth) < .002f);
        }
        foreach (var wait in Press("opening", 1, 0))
            yield return wait;
        Require("single F preserves position", Vector3.Distance(Body(_chef), _initialFeet) < .012f &&
            (!Cook || Mathf.Abs(Mathf.DeltaAngle(_baseEye, CameraYaw)) < .45f));
        foreach (var wait in Press("opening", 2, 0))
            yield return wait;
        yield return Delay(.8f);
        var delta = Body(_chef) - _initialFeet;
        float side = Vector3.Dot(delta, _right);
        Log($"single lateral={side:F5} vertical={delta.y:F5} body={_peakBody:F3} head={_peakHead:F3} camera={_peakEye:F3} step={_maxStep:F5} steps={_gripSteps} held={Held}");
        if (Cook)
        {
            float cap = 3.7f * _fixedDt * _drag + .0005f;
            float firstXZ = Vector3.ProjectOnPlane(_firstStep, Vector3.up).magnitude;
            Log($"fixed dt={_fixedDt:F7} drag={_drag:F5} firstXZ={firstXZ:F6} firstY={_firstStep.y:F6} first3D={_firstStep.magnitude:F6} maxXZ={_maxHorizontal:F6} maxY={_peakFirstHeight:F6} height={_maxHeight:F6} cap={cap:F6} stepsInFrame={_largestBatch} control={!_lostControl} drop={grip.CanBeInteractedBy(_chef)}");
            Require("single fixed steps stay level and within drag cap", firstXZ > 0 && _maxHorizontal > 0 &&
                _maxStep <= cap && _peakFirstHeight < .003f && _maxHeight < .005f && _maxPitch < .2f);
        }
        Require("single pull moves the held chef sideways", Held && !_dropped && !_badPacket && !_lostControl &&
            Mathf.Abs(side) is > .34f and < .41f && Mathf.Abs(delta.y) < .005f &&
            (!Cook || side * _firstSign > .355f && _gripSteps > 6 && Applied == _firstStamp && grip.CanBeInteractedBy(_chef)));
        yield return Gate("pull-first-checked");
        foreach (var wait in CorrectHeading())
            yield return wait;
    }
}

[HarmonyPatch]
internal static class TugMotionObserver
{
    [HarmonyPrefix, HarmonyPriority(Priority.First), HarmonyBefore("ratlab.advanced"), HarmonyPatch(typeof(ChefController), "FixedUpdate")]
    private static void BeforeChefStep(ChefController __instance, out Vector3 __state) =>
        __state = TrioProbe.BeginFeetStep(__instance);

    [HarmonyPostfix, HarmonyAfter("ratlab.advanced"), HarmonyPatch(typeof(ChefController), "FixedUpdate")]
    private static void ChefStep(ChefController __instance, Vector3 __state) => TrioProbe.FeetStep(__instance, __state);
}
