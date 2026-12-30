using System.Collections.Generic;
using HarmonyLib;
using RatLab.Advanced;
using UnityEngine;

namespace RatLab.Practice;

[HarmonyPatch]
internal static class PuppetPracticeView
{
    private static RatController _propViewer;
    internal static bool ThirdPerson { get; private set; }

    internal static void Reset()
    {
        ThirdPerson = false;
        _propViewer = null;
    }

    internal static void Toggle() => ThirdPerson = !ThirdPerson;

    // 原版只在决定视角时读取一次 IsEmoting。披物和藏碗走同一段绕身逻辑，不改变 T 的选择。
    [HarmonyTranspiler, HarmonyPatch(typeof(RatController), nameof(RatController.Update))]
    private static IEnumerable<CodeInstruction> Camera(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions, AccessTools.PropertyGetter(typeof(RatController), nameof(RatController.IsEmoting)),
            AccessTools.Method(typeof(PuppetPracticeView), nameof(UseThirdPerson)));

    private static bool UseThirdPerson(RatController rat) => rat.IsEmoting || Puppet.IsPropActor(rat) ||
        ((ThirdPerson && TrainingRules.PuppetCourse(Room.Current) || Room.Current == Course.Wisp && WispLesson.Preview) &&
            rat.IsControlled && rat == Exercises.Mice[0] && API.Round.Active);

    [HarmonyPostfix, HarmonyPatch(typeof(GameCamera), "LateUpdate")]
    private static void PropCamera(GameCamera __instance, ref Vector3 ___camVelo)
    {
        var actor = Puppet.PropActor;
        var rat = actor ? actor : _propViewer;
        _propViewer = null;
        if (!rat || !rat.IsSpawned || !rat.IsControlled || !rat.CharacterController ||
            __instance.InFreeModeOrEndOfGame || GameCanvas.instance.CurrentScreen is CustomizationScreen ||
            GameManager.instance.GetControlledPlayerController() != rat)
            return;

        // 脱身可能晚于本帧原版 Update。等鼠眼接回最后的水平朝向，再跳到眼位，避免从墙后插值回来。
        if (!actor && rat.InFirstPersonVar.Value)
        {
            __instance.HardsetPosition();
            ___camVelo = Vector3.zero;
        }
        else if (actor || !(rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.EnteredObject || UseThirdPerson(rat)))
            _propViewer = rat;
        else
            return;

        if (SwapCamera.GuardPosition(rat.CharacterController.transform.position, __instance.Cam))
            ___camVelo = Vector3.zero;
    }
}
