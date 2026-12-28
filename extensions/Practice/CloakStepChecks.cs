using FMODUnity;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Practice;

internal static partial class RoomChecks
{
    // 只在练习自检中读实际脚步事件和震动增量。保持游戏静音，不写镜头和输入。
    [HarmonyPatch]
    private static class CloakStepProbe
    {
        private static FootstepPlayer _feet;
        private static int _sounds, _shakes;

        [HarmonyPrepare]
        private static bool Prepare() => Room.HasArg("-ratlab-verify") && !Room.HasArg("-ratlab-kitchen-check");

        internal static void Start()
        {
            _sounds = _shakes = 0;
            _feet = Exercises.Chef.GetComponentInChildren<FootstepPlayer>(true);
            Check("native chef footstep event is assigned", _feet && !_feet.Sound.IsNull);
        }

        internal static void Stop() => _feet = null;

        internal static void Walk()
        {
            if (!_feet)
                return;
            _feet.FootstepEventLeft(null);
            _feet.FootstepEventRight(null);
        }

        internal static void Verify(int beats)
        {
            Room.Trace($"Cloak footsteps={_sounds} shakes={_shakes} expected={beats}");
            Check($"the nearby rat receives {beats} footstep events with matching camera impulses",
                _sounds == beats && _shakes == beats);
        }

        [HarmonyPostfix, HarmonyPatch(typeof(Extensions), nameof(Extensions.PlayOneShotWithParameters),
            new[] { typeof(EventReference), typeof(Vector3), typeof(Vector3), typeof((string, float)[]) })]
        private static void Step(EventReference eventReference)
        {
            if (_feet && Room.Current == Course.Cloak && eventReference.Guid == _feet.Sound.Guid)
                _sounds++;
        }

        [HarmonyPrefix, HarmonyPatch(typeof(GameCamera), nameof(GameCamera.FootstepShake))]
        private static void Before(GameCamera __instance, out float __state) => __state = __instance.Screenshake;

        [HarmonyPostfix, HarmonyPatch(typeof(GameCamera), nameof(GameCamera.FootstepShake))]
        private static void After(GameCamera __instance, float __state)
        {
            if (_feet && Room.Current == Course.Cloak && __instance.Screenshake > __state)
                _shakes++;
        }
    }
}
