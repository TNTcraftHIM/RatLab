using System;
using System.Collections.Generic;
using System.Linq;
using FMODUnity;
using HarmonyLib;
using UnityEngine;

namespace RatLab.LocalPair;

public sealed partial class PairProbe
{
    // Independent expectations. Do not derive the schedule from the implementation under test.
    private const double EnterSeconds = 1.5, ExitSeconds = 1.5, RecoverySeconds = 8;
    private static readonly string[] ExpectedSteps =
        { "Entering1", "Entering2", "Leaving1", "Leaving2", "Leaving3", "Entering1", "Entering2" };
    private static readonly List<string> Beats = new();
    private static FootstepPlayer _feet;
    private static MusicPlayer _music;
    private static int _mixMask, _mixErrors;
    private static bool _inSignal, _nativeTest;
    private static int _bellEvents, _leaks, _beatInstances, _shakeCount;
    private static StepSample _step;

    private struct StepSample
    {
        public int Calls, Attempts, Created, Shakes;
        public bool Parameters;
        public Vector3 Point, Sound, Camera;
        public float Delta, Expected;
        public bool Empty => Calls == 0 && Attempts == 0 && Shakes == 0;
    }

    private static Vector3 FootPoint()
    {
        var bounds = _chef.CharacterController.bounds;
        return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
    }

    private static void InstallSteps(Harmony harmony)
    {
        HarmonyMethod Hook(string name) => new(typeof(PairProbe), name);
        harmony.Patch(AccessTools.Method(Advanced("CloakSound"), "Apply"),
            prefix: Hook(nameof(BeginSignal)), postfix: Hook(nameof(EndSignal)));
        harmony.Patch(AccessTools.Method(typeof(Extensions), nameof(Extensions.PlayOneShotWithParameters),
            new[] { typeof(EventReference), typeof(Vector3), typeof(Vector3), typeof((string, float)[]) }),
            prefix: Hook(nameof(StepParameters)));
        harmony.Patch(AccessTools.Method(typeof(Extensions), nameof(Extensions.PlayOneShotWithParameters),
            new[] { typeof(EventReference), typeof(Vector3), typeof((string, float)[]) }),
            prefix: Hook(nameof(BellParameters)));
        harmony.Patch(AccessTools.Method(typeof(StudioEventEmitter), nameof(StudioEventEmitter.SetParameter),
            new[] { typeof(string), typeof(float), typeof(bool) }), prefix: Hook(nameof(ThreatParameter)));
        harmony.Patch(AccessTools.Method(typeof(RuntimeManager), "CreateInstanceWithinMaxDistance",
            new[] { typeof(FMOD.GUID), typeof(Vector3), typeof(FMOD.Studio.EventInstance).MakeByRefType() }),
            postfix: Hook(nameof(AfterSound)));
        harmony.Patch(AccessTools.Method(typeof(GameCamera), nameof(GameCamera.FootstepShake)),
            prefix: Hook(nameof(BeforeShake)), postfix: Hook(nameof(AfterShake)));
    }

    private static void BeginSignal()
    {
        if (!_observing)
            return;
        _inSignal = true;
        _step = default;
    }

    private static bool Measuring()
    {
        if (_inSignal || _nativeTest)
            return true;
        // A normal animation event must not leak a second sound or shake through the guard.
        if (_observing && Phase == "Hidden")
            _leaks++;
        return false;
    }

    // Observe the final FMOD inputs on the live rat. Record both parameters in all five windows.
    private static void ThreatParameter(StudioEventEmitter __instance, string __0, float __1, bool __2)
    {
        if (!_observing || OwnChef || !_music || __instance != _music.RatMusic ||
            __0 is not ("ChefDistance" or "ChefInView") || !Fresh)
            return;
        int phase = Phase switch
        {
            "Entering" => Net.ServerTime.Time - (double)Read(State, "CloakAt") + 1e-6 >= EnterSeconds ? 2 : 1,
            "Hidden" => 2,
            "Leaving" => 3,
            _ => _exit > 0 ? 4 : 0
        };
        bool distance = __0 == "ChefDistance";
        bool hidden = phase == 2;
        float expected = hidden ? (distance ? 1000f : 0f) : distance ? _music.DistanceToChef :
            (float)Read(_music, "timeSinceChefVisible") <= 3f ? 1f : 0f;
        if (__2 != hidden || !(Mathf.Abs(__1 - expected) < .0001f))
            _mixErrors++;
        else
            _mixMask |= 1 << (2 * phase + (distance ? 0 : 1));
    }

    private static void BellParameters(EventReference __0, Vector3 __1, (string, float)[] __2)
    {
        if (!_inSignal || !__0.Guid.Equals(_bell.BellSound.Guid))
            return;
        _step.Calls++;
        _step.Point = __1;
        _step.Parameters = __2?.Length == 0;
    }

    private static void StepParameters(EventReference __0, Vector3 __1, Vector3 __2, (string, float)[] __3)
    {
        if (!_observing || !__0.Guid.Equals(_feet.Sound.Guid) || !Measuring())
            return;
        _step.Calls++;
        _step.Point = __1;
        bool Has(string name, float value) => __3.Count(p => p.Item1 == name && Mathf.Abs(p.Item2 - value) < .0001f) == 1;
        var surface = Game.GetSurfaceDataAtPosition(__1);
        _step.Parameters = __3?.Length == 4 && __2 == Vector3.zero && Has("Crouching", 0f) &&
            Has("Surface", (float)surface.SurfaceType) && Has("Robot", _chef.IsBotVar.Value ? 1f : 0f) &&
            Has("Occlusion", SoundOcclusionManager.GetOcclusion(__1).Occlusion);
    }

    private static void AfterSound(FMOD.GUID __0, Vector3 __1, bool __result)
    {
        if (!_observing)
            return;
        if (__0.Equals(_bell.BellSound.Guid))
        {
            _bellEvents++;
            if (!_inSignal)
            {
                _leaks++;
                return;
            }
        }
        else if (!__0.Equals(_feet.Sound.Guid) || !Measuring())
            return;
        else if (_inSignal)
            _leaks++;
        _step.Attempts++;
        _step.Sound = __1;
        if (__result)
            _step.Created++;
    }

    private static void BeforeShake(GameCamera __instance, out float __state) => __state = __instance.Screenshake;

    private static void AfterShake(GameCamera __instance, Vector3 __0, float __state)
    {
        if (!_observing || !Measuring())
            return;
        _step.Shakes++;
        _step.Camera = __0;
        _step.Delta = __instance.Screenshake - __state;
        float distance = Vector3.Distance(__instance.transform.position, __0);
        _step.Expected = OwnChef ? 0f : __instance.FootstepScreenshake *
            (1f - Mathf.InverseLerp(0f, __instance.MaxFootstepScreenshakeDist, distance));
    }

    private static bool MatchedStep() => _step.Calls == 1 && _step.Attempts == 1 && _step.Created == 1 &&
        _step.Shakes == 1 && _step.Parameters && Vector3.Distance(_step.Point, FootPoint()) < .02f &&
        Vector3.Distance(_step.Point, _step.Sound) < .0001f && Vector3.Distance(_step.Point, _step.Camera) < .0001f &&
        (OwnChef ? _step.Delta == 0 : _step.Delta > 0 && _step.Expected > 0) &&
        Mathf.Abs(_step.Delta - _step.Expected) < .00001f;

    private static void EndSignal()
    {
        if (!_inSignal)
            return;
        _inSignal = false;
        if (_step.Empty)
            return;
        double at = (double)Read(State, "CloakAt");
        double elapsed = Net.ServerTime.Time - at;
        int beat = (int)Read(Advanced("CloakSound"), "_played");
        string key = Phase + beat;
        double interval = Phase == "Entering" ? EnterSeconds / 2 : ExitSeconds / 3;
        double lag = elapsed - (beat - 1) * interval;
        bool timed = Beats.Count < ExpectedSteps.Length && key == ExpectedSteps[Beats.Count] &&
            lag >= -.00001 && lag < .25 && elapsed < (Phase == "Entering" ? EnterSeconds : ExitSeconds);
        float error = Vector3.Distance(_step.Point, _chef.CharacterController.transform.position);
        bool matched = _step.Calls == 1 && _step.Attempts == 1 && _step.Created == 1 && _step.Parameters &&
            _step.Shakes == 0 && error < .02f && Vector3.Distance(_step.Point, _step.Sound) < .0001f;
        Beats.Add(key);
        _beatInstances += _step.Created;
        _shakeCount += _step.Shakes;
        Log($"chime index={Beats.Count} key={key} start={Micros(at)} elapsed={Micros(elapsed)} " +
            $"sourceUm={Micros(error)} params={_step.Parameters} created={_step.Created} " +
            $"shakes={_step.Shakes} matched={matched}");
        Check("on-time spatial chime without extra shake " + key, timed && matched && _bellEvents == Beats.Count &&
            _bell.RingTimesVar.Value == _rings && (ulong)Read(State, "CloakActor") == _chef.NetworkObjectId);
    }

    // A stationary avatar would otherwise never trigger a real walking callback.
    private static void NativeStep(string phase)
    {
        _step = default;
        _nativeTest = true;
        try
        {
            AccessTools.Method(typeof(FootstepPlayer), "PlaySound").Invoke(_feet, new object[] { FootPoint(), Vector3.zero });
        }
        finally
        {
            _nativeTest = false;
        }
        bool matched = phase == "Hidden" ? _step.Empty : MatchedStep();
        Log($"walk phase={phase} created={_step.Created} shakes={_step.Shakes} delta={Micros(_step.Delta)} " +
            $"expected={Micros(_step.Expected)} matched={matched}");
        Require("native walk sound and shake " + phase, Phase == phase && matched);
    }

    private static long Micros(double value) => (long)Math.Round(value * 1000000);
}
