using FMODUnity;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只在练习自检中区分铃声和真实动画脚步。保持游戏静音，不写镜头和输入。
    [HarmonyPatch]
    private static class CloakStepProbe
    {
        private static FootstepPlayer _feet;
        private static BellInteractable _bell;
        private static int _chimes, _rings, _steps, _shakes, _extra;
        private static bool _signal;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && !Room.HasArg("-ratlab-kitchen-check");

        internal static void Start()
        {
            _chimes = _steps = _shakes = _extra = 0;
            _bell = Object.FindAnyObjectByType<BellInteractable>(FindObjectsInactive.Include);
            _rings = _bell ? _bell.RingTimesVar.Value : -1;
            _feet = Exercises.Chef.GetComponentInChildren<FootstepPlayer>(true);
            Check("the native chime and footstep are distinct", _feet && !_feet.Sound.IsNull &&
                _bell && !_bell.BellSound.IsNull && _feet.Sound.Guid != _bell.BellSound.Guid);
        }

        internal static void Stop()
        {
            _feet = null;
            _bell = null;
        }

        internal static void Walk(bool audible)
        {
            if (!_feet)
                return;
            int sounds = _steps, shakes = _shakes;
            _feet.FootstepEventLeft(null);
            _feet.FootstepEventRight(null);
            int expected = audible ? 2 : 0;
            Check($"both walking callbacks follow the current cloak phase, audible={audible}",
                _steps == sounds + expected && _shakes == shakes + expected);
        }

        internal static void Verify(int beats)
        {
            Room.Trace($"Cloak chimes={_chimes} steps={_steps} shakes={_shakes} extra={_extra} expected={beats}");
            Check($"the nearby rat receives {beats} spatial chimes without a task ring or extra shake",
                _chimes == beats && _extra == 0 && _bell && _bell.RingTimesVar.Value == _rings);
        }

        [HarmonyPrefix, HarmonyPatch(typeof(CloakSound), nameof(CloakSound.Apply))]
        private static void Begin() => _signal = _feet && Room.Current == Course.Cloak;

        [HarmonyPostfix, HarmonyPatch(typeof(CloakSound), nameof(CloakSound.Apply))]
        private static void End() => _signal = false;

        [HarmonyPostfix, HarmonyPatch(typeof(Extensions), nameof(Extensions.PlayOneShotWithParameters),
            new[] { typeof(EventReference), typeof(Vector3), typeof((string, float)[]) })]
        private static void Bell(EventReference eventReference, Vector3 pos)
        {
            if (_signal && _bell && eventReference.Guid == _bell.BellSound.Guid &&
                Vector3.Distance(pos, Exercises.Chef.CharacterController.transform.position) < .01f)
                _chimes++;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Extensions), nameof(Extensions.PlayOneShotWithParameters),
            new[] { typeof(EventReference), typeof(Vector3), typeof(Vector3), typeof((string, float)[]) })]
        private static void Step(EventReference eventReference)
        {
            if (_feet && Room.Current == Course.Cloak && eventReference.Guid == _feet.Sound.Guid)
            {
                _steps++;
                if (_signal)
                    _extra++;
            }
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GameCamera), nameof(GameCamera.FootstepShake))]
        private static void Before(GameCamera __instance, out float __state) => __state = __instance.Screenshake;

        [HarmonyPostfix, HarmonyPatch(typeof(GameCamera), nameof(GameCamera.FootstepShake))]
        private static void After(GameCamera __instance, float __state)
        {
            if (_signal)
                _extra++;
            if (_feet && Room.Current == Course.Cloak && __instance.Screenshake > __state)
                _shakes++;
        }
    }
}
