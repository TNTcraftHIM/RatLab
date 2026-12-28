using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalTrio;

public sealed partial class TrioProbe
{
    private static int _quickF = -1, _issued, _played, _leaks, _soloSteps, _gripSteps, _counterSteps;
    private static bool _measuringRun, _watchGrip, _dropped, _lostControl;
    private static float _lastRunX, _soloTime, _firstSign, _latestSign, _peakEye, _peakHead, _peakBody;
    private static float _maxHeight, _maxPitch, _maxStep, _baseEye, _baseHead, _baseBody, _basePitch;
    private static Vector3 _initialFeet, _right, _counterOrigin, _firstStep;
    private static float _maxHorizontal, _peakFirstHeight, _fixedDt, _drag;
    private static int _lastStepFrame = -1, _sameFrameSteps, _largestBatch;
    private static int _balance, _seriesSign, _lookFrame = -1, _tugSteps, _freeSteps;
    private static float _atTime, _atTurn, _lookInput, _seriesStart, _tugWalk, _freeWalk;
    private static double _lastPull = -1, _firstRequest, _earlyGap;
    private static bool Held => _chef && _actor && _chef.HeldRat == _actor && _actor.IsHeldByChef &&
        _actor.HeldByVar.Value.TryGet(out ChefController holder) && holder == _chef;
    private static Transform ChefBody => _chef.CharacterController.transform;
    private static float CameraYaw => GameCamera.instance.Cam.transform.eulerAngles.y;

    // The chef hosts this round. A correctly addressed pull is delivered locally by
    // Session.Emit, never over the wire. Observe both endpoints as well as each peer's
    // original Receive. The server must not broadcast even when the chef is local.
    private static void WatchCasts(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(_session, "Emit"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObserveEmit)));
        harmony.Patch(AccessTools.Method(Advanced("FieldEffects"), "Play"),
            prefix: new HarmonyMethod(typeof(TrioProbe), nameof(ObservePlay)));
        if (GuestCooks)
            InstallPostponement(harmony);
    }

    private static bool IsPull(object cast) =>
        Read(cast, "Kind").ToString() == "Rush" && (float)Read(cast, "Yaw") == 4;

    private static void ObserveEmit(object cast, ulong? recipient)
    {
        if (GuestCooks)
        {
            GuestEmit(cast, recipient);
            return;
        }
        if (Read(cast, "Kind").ToString() == "Rush" && (float)Read(cast, "Yaw") == 1)
        {
            float metres = (float)Read(cast, "Y");
            _badPacket |= !Host || recipient != _chef.OwnerClientId || (ulong)Read(cast, "Actor") != _chef.NetworkObjectId ||
                metres != DefaultShove || Mathf.Abs((float)Read(cast, "X") - 1f) > .001f || Mathf.Abs((float)Read(cast, "Z")) > .001f;
            Log($"pushCast recipient={recipient} metres={metres:F3}");
            return;
        }
        if (!IsPull(cast))
            return;
        ulong actor = (ulong)Read(cast, "Actor");
        double sent = (double)Read(cast, "Start");
        double gap = _lastPull < 0 ? 0 : sent - _lastPull;
        float side = (float)Read(cast, "X"), y = (float)Read(cast, "Y"), z = (float)Read(cast, "Z");
        _issued++;
        _badPacket |= !Host || !Held || !_watchGrip || actor != _actor.NetworkObjectId ||
            recipient != _chef.OwnerClientId || side is not (-1 or 1) || y != 0 || z != 0 ||
            sent != Net.ServerTime.Time || (_lastPull >= 0 && gap + 1e-9 < .2) ||
            _aimed != (_issued == 1 ? 4 : 4 + _issued);
        _lastPull = sent;
        _latestSign = side;
        _balance += (int)side;
        _badPacket |= Mathf.Abs(_balance) > 2;
        if (_issued == 1)
            _firstSign = side;
        if (_issued == 2)
        {
            _counterOrigin = Body(_chef);
            _right = ChefBody.right;
            Move = new Vector2(-side, 0);
        }
        if (_issued == 4)
        {
            _seriesStart = ChefBody.eulerAngles.y;
            Move = Vector2.up;
        }
        if (_issued >= 4)
            _seriesSign += (int)side;
        Log($"emit kind=13 phase=4 count={_issued} request={_aimed} recipient={recipient} actor={actor} x={side} y={y} z={z} start={sent:R} gap={gap:F5} held={Held}");
    }

    private static void ObservePlay(object cast)
    {
        if (GuestCooks)
        {
            GuestPlay(cast);
            return;
        }
        if (!IsPull(cast))
            return;
        ++_played;
        _badPacket |= !Host || !Held || _played != _issued || (double)Read(cast, "Start") != _lastPull ||
            (ulong)Read(cast, "Actor") != _actor.NetworkObjectId || (float)Read(cast, "X") != _latestSign;
        Log($"play phase=4 count={_played} local={Net.LocalClientId} held={Held} start={_lastPull:R}");
    }

    private static void RecordRequest()
    {
        if (_aimed == 3)
            _firstRequest = Net.ServerTime.Time;
        if (_aimed == 4)
            _earlyGap = Net.ServerTime.Time - _firstRequest;
        if (_aimed >= 3)
            _badPacket |= !Host || !_watchGrip || !Held;
    }

    private static void ObserveGrip()
    {
        if (!_watchGrip)
            return;
        _dropped |= !Held;
        if (!Cook)
            return;
        _lostControl |= !_chef.CanControlCharacter() || (float)Read(State, "GripLock") != 0;
        if (GuestCooks ? _received == 1 : _issued == 1)
            _peakEye = Mathf.Max(_peakEye, _firstSign * Mathf.DeltaAngle(_baseEye, CameraYaw));
    }

    internal static Vector3 BeginFeetStep(ChefController chef) =>
        Cook && _watchGrip && chef == _chef ? Body(chef) : default;

    internal static void FeetStep(ChefController chef, Vector3 before)
    {
        if (!Cook || !_watchGrip || chef != _chef)
            return;
        _dropped |= !Held;
        Vector3 feet = Body(chef);
        _maxHeight = Mathf.Max(_maxHeight, Mathf.Abs(feet.y - _initialFeet.y));
        _maxPitch = Mathf.Max(_maxPitch,
            Mathf.Abs(Mathf.DeltaAngle(_basePitch, chef.CameraPositionTransform.localEulerAngles.x)));
        if (GuestCooks ? _received == 1 : _issued == 1)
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
        if (!GuestCooks && Move.y > 0 && _issued is 4 or PaidPulls)
        {
            float forward = Vector3.Dot(feet - before, ChefBody.forward);
            if (_issued == 4)
                _tugWalk += forward;
            else
                _freeWalk += forward;
            if ((_issued == 4 ? ++_tugSteps : ++_freeSteps) == 6)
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

    internal static void RunStep(RatController rat)
    {
        if (!_measuringRun || rat != _actor || !Strong)
            return;
        float x = Body(rat).x;
        if (x - _lastRunX > .001f)
        {
            ++_soloSteps;
            _soloTime += Time.fixedDeltaTime;
        }
        _lastRunX = x;
    }

    private static IEnumerable<Func<bool>> RunClearLane()
    {
        if (Strong)
            yield return Until("third charge ready", () => Fresh && Power == 100 && Wait == 0 &&
            _actor.CanControlCharacter() && _actor.IsGroundedOrClimbing && !_actor.HeldObject);
        yield return Gate("solo-ready");
        Vector3 before = Body(_actor), chef = Body(_chef), witness = Body(_shell);
        if (Strong)
        {
            _actor.FirstPersonCameraPosition.rotation = Quaternion.Euler(-5, 90, 0);
            GameCamera.instance.HardsetPosition();
            _lastRunX = before.x;
            _measuringRun = true;
            _f = Time.frameCount + 1;
        }
        yield return Until("free flight arrives", () => Body(_actor).x - before.x > 1.88f &&
            (!Strong || _taunts == 3 && _charges == 3 && _stops == 3 && Wait > 0 && Power == AfterCharge) &&
            (!Host || _aimed == 3), 4);
        _measuringRun = false;
        yield return Delay(.24f);
        Vector3 end = Body(_actor);
        yield return Delay(.17f);
        Vector3 delta = end - before;
        float drift = Vector3.ProjectOnPlane(Body(_actor) - end, Vector3.up).magnitude;
        float other = Mathf.Max(Vector3.ProjectOnPlane(Body(_chef) - chef, Vector3.up).magnitude,
            Vector3.ProjectOnPlane(Body(_shell) - witness, Vector3.up).magnitude);
        Log($"solo metres={delta.x:F4} side={delta.z:F4} steps={_soloSteps} duration={_soloTime:F4} drift={drift:F4} other={other:F4} energy={Power} wait={Wait:F3}");
        Require("two metre free charge and natural stop", !_badPacket && Mathf.Abs(delta.x - 2f) < .06f &&
            Mathf.Abs(delta.z) < .06f && drift < .04f && other < .06f &&
            (!Strong || Mathf.Abs(_soloTime - .28f) <= Time.fixedDeltaTime + .001f && _soloSteps > 2 &&
                Mathf.Abs(Mathf.DeltaAngle(_castYaw, 90)) < .3f && Power == AfterCharge && Wait > 0));
        yield return Gate("solo-finished");
    }

    private static IEnumerable<Func<bool>> Pulls()
    {
        var grip = _actor.GetComponentInChildren<RatPickupInteractable>();
        var at = Lane + Vector3.right * 1.35f;
        float ground = Floor(at, 0).y;
        if (Host)
        {
            _chef.TeleportTo(ChefFloor(at), Quaternion.identity);
            _chef.CameraPositionTransform.localEulerAngles = Vector3.zero;
            Physics.SyncTransforms();
            GameCamera.instance.HardsetPosition();
            Require("real chef can pick up strongman", !_chef.IsBotVar.Value && _chef.IsOwner &&
                _chef.IsControlled && grip.CanBeInteractedBy(_chef));
            grip.StartInteract(_chef);
        }
        yield return Until("strongman captured", () => Held && (!Strong || _actor.CanControlCharacter()));
        yield return Until("stock release becomes available", () => grip.CanDropVar.Value);
        yield return Delay(.18f);
        _initialFeet = Body(_chef);
        _right = ChefBody.right;
        _baseBody = ChefBody.eulerAngles.y;
        _baseHead = _chef.CameraPositionTransform.eulerAngles.y;
        _basePitch = _chef.CameraPositionTransform.localEulerAngles.x;
        _baseEye = CameraYaw;
        _watchGrip = true;
        if (Host)
        {
            var cc = _chef.CharacterController;
            float foot = _initialFeet.y + cc.center.y - cc.height * .5f - ground;
            Log($"placement ground={ground:F6} feet={foot:F6} skin={cc.skinWidth:F6} height={cc.height:F6} minMove={cc.minMoveDistance:F6}");
            Require("chef starts at native contact height", Mathf.Abs(foot - cc.skinWidth) < .002f);
        }
        float cd = Wait;
        Require("held while charge cooling", Held && Power == (Strong ? AfterCharge : 0) && (!Strong || cd > 0));
        Hud("pull-ready");
        CheckPullMeter("opening", 0, AfterCharge);
        yield return Gate("pull-ready");
        if (Strong)
        {
            _f = Time.frameCount + 1;
            _quickF = _f + 1;
        }
        yield return Until("two fast edges and one accepted pull", () =>
            (!Host || _aimed == 5 && _issued == 1 && _played == 1) &&
            (!Strong || _taunts == 5 && Power == Reserve(1)), 3);
        yield return Gate("pull-one");
        yield return Delay(.8f);
        float side = Vector3.Dot(Body(_chef) - _initialFeet, _right);
        Log($"single lateral={side:F5} sign={_firstSign} body={_peakBody:F3} head={_peakHead:F3} camera={_peakEye:F3} step={_maxStep:F5} steps={_gripSteps} earlyGap={_earlyGap:F5} energy={Power} wait={cd:F3}->{Wait:F3} held={Held}");
        if (Host)
        {
            float cap = 3.7f * _fixedDt * _drag + .0005f;
            float firstXZ = Vector3.ProjectOnPlane(_firstStep, Vector3.up).magnitude;
            Log($"fixed dt={_fixedDt:F7} drag={_drag:F5} firstXZ={firstXZ:F6} firstY={_firstStep.y:F6} first3D={_firstStep.magnitude:F6} maxXZ={_maxHorizontal:F6} maxY={_peakFirstHeight:F6} height={_maxHeight:F6} cap={cap:F6} stepsInFrame={_largestBatch} control={!_lostControl} drop={grip.CanBeInteractedBy(_chef)}");
            Require("single fixed steps stay level and within drag cap",
                firstXZ > 0 && _maxHorizontal > 0 && _maxHorizontal <= cap &&
                _peakFirstHeight < .003f && _maxHeight < .005f);
        }
        Require("one billed pull during cooldown and fast repeat refused", !_badPacket && !_dropped && Held &&
            (Strong ? Power == Reserve(1) && Wait > 0 && Wait < cd && _charges == 3 : Power == 0) &&
            (!Host || _issued == 1 && _played == 1 && _earlyGap is >= 0 and < .2));
        Require("single pull moves the held chef sideways", Mathf.Abs(side) is > .34f and < .41f &&
            (!Host || side * _firstSign > .355f && _maxStep > 0 && _maxStep <= 3.7f * _fixedDt * _drag + .0005f &&
                _gripSteps > 6 && !_lostControl && grip.CanBeInteractedBy(_chef)));
        yield return Gate("pull-first-checked");
        foreach (var wait in CorrectHeading())
            yield return wait;

        // Hold the opposing native movement direction for the first 220 ms of pulse two.
        if (Strong)
            _f = Time.frameCount + 1;
        yield return Until("counter pulse billed", () => (!Host || _aimed == 6 && _played == 2) &&
            (!Strong || _taunts == 6 && Power == Reserve(2)), 3);
        if (Strong)
            Log($"debit accepted=2 energy={Power} wait={Wait:F3} held={Held}");
        yield return Gate("counter-billed");
        yield return Delay(.72f);
        if (Host)
        {
            float resisted = Vector3.Dot(Body(_chef) - _counterOrigin, _right) * -_latestSign;
            Log($"counter opposite={resisted:F5} steps={_counterSteps} control={_chef.CanControlCharacter()} drop={grip.CanBeInteractedBy(_chef)}");
            Require("native opposing walk and interaction still work", resisted > .15f && _counterSteps >= 10 &&
                Move == Vector2.zero && !_lostControl && grip.CanBeInteractedBy(_chef));
        }
        foreach (var wait in DropDuringPull(grip))
            yield return wait;
        yield return Gate("pull-many");
        if (Strong)
        {
            for (int count = 4; count <= PaidPulls; ++count)
            {
                _f = Time.frameCount + 1;
                yield return Until("pulse debit " + count, () =>
                    _taunts == count + 4 && Power == Reserve(count), 3);
                Log($"debit accepted={count} energy={Power} wait={Wait:F3} held={Held}");
                Require("pulse " + count + " costs five", Held && _charges == 3 && !_dropped);
                yield return Delay(.215f);
            }
            _f = Time.frameCount + 1;
            yield return Until("attempt with no energy", () => _taunts == AllPresses);
        }
        if (Host)
            yield return Until("received final unfunded attempt", () => _aimed == AllPresses, 12);
        yield return Gate("empty-tap");
        yield return Delay(.7f);
        var feetAfter = Body(_chef);
        float afterTurn = ChefBody.eulerAngles.y;
        yield return Delay(.25f);
        float residual = Vector3.Distance(Body(_chef), feetAfter);
        float yawDrift = Mathf.Abs(Mathf.DeltaAngle(afterTurn, ChefBody.eulerAngles.y));
        Log($"pulls issued={_issued} played={_played} leaked={_leaks} taps={_taunts} aimed={_aimed} energy={Power} wait={Wait:F3} held={Held} lost={_dropped} drift={residual:F5} yawDrift={yawDrift:F3} height={_maxHeight:F5} pitch={_maxPitch:F4}");
        Require("paid pulls exhaust reserve without escape leakage or drift", !_badPacket && Held && !_dropped &&
            !_lostControl && _leaks == 0 && Power == 0 && residual < .035f &&
            _issued == (Host ? PaidPulls : 0) && _played == _issued && (!Strong || _taunts == AllPresses && _charges == 3 && Wait == 0) &&
            (!Host || _aimed == AllPresses && yawDrift < .2f && _maxHeight < .005f && _maxPitch < .2f && grip.CanBeInteractedBy(_chef)));
        Hud("pull-empty");
        CheckPullMeter("empty", PaidPulls - 3, 0);
        if (Host)
        {
            float seriesTurn = Mathf.DeltaAngle(_seriesStart, ChefBody.eulerAngles.y);
            Log($"series balance={_balance} afterRegrab={_seriesSign} turn={seriesTurn:F4}");
            Require("bounded random signs accumulate after regrab", Mathf.Abs(_balance) <= 2 &&
                Mathf.Abs(seriesTurn - _seriesSign * 10) < .65f);
            Move = Vector2.up;
            yield return Until("matching unforced walk", () => _freeSteps == 6, 2);
            Log($"walk tug={_tugWalk:F6} free={_freeWalk:F6} steps={_tugSteps}/{_freeSteps} ratio={_tugWalk / _freeWalk:F4} held={Held}");
            Require("pull reduces forward inertia without disabling walking", Held && !_lostControl &&
                _tugSteps == _freeSteps && _freeWalk > .12f && _tugWalk > .02f && _tugWalk < _freeWalk * .85f);
        }
        _watchGrip = false;
        yield return Gate("drop-explicitly");
        if (Host)
            grip.StartInteract(_chef);
        yield return Until("native release", () => !_chef.HeldRat && !_actor.IsHeldByChef);
        yield return Delay(.3f);
        Require("only explicit native drop releases the strongman", !_chef.HeldRat && !_actor.IsHeldByChef &&
            Power == 0 && !Paired && (!_chef.IsOwner || grip.CanBeInteractedBy(_chef)));
        yield return Gate("release-complete");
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

    [HarmonyPostfix, HarmonyAfter("ratlab.advanced"), HarmonyPatch(typeof(RatController), "FixedUpdate")]
    private static void RatStep(RatController __instance) => TrioProbe.RunStep(__instance);
}
