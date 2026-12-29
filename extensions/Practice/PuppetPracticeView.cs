using System.Collections.Generic;
using HarmonyLib;

namespace RatLab.Practice;

[HarmonyPatch]
internal static class PuppetPracticeView
{
    internal static bool ThirdPerson { get; private set; }

    internal static void Reset() => ThirdPerson = false;
    internal static void Toggle() => ThirdPerson = !ThirdPerson;

    // 原版 Update 仅在选择视角时读取一次 IsEmoting。加上 T 的选择，镜头跟随、转动和遮挡仍走原版。
    [HarmonyTranspiler, HarmonyPatch(typeof(RatController), nameof(RatController.Update))]
    private static IEnumerable<CodeInstruction> Camera(IEnumerable<CodeInstruction> instructions) =>
        Transpilers.MethodReplacer(instructions, AccessTools.PropertyGetter(typeof(RatController), nameof(RatController.IsEmoting)),
            AccessTools.Method(typeof(PuppetPracticeView), nameof(UseThirdPerson)));

    private static bool UseThirdPerson(RatController rat) => rat.IsEmoting ||
        ((ThirdPerson && TrainingRules.PuppetCourse(Room.Current) || Room.Current == Course.Wisp && WispLesson.Preview) &&
            rat.IsControlled && rat == Exercises.Mice[0] && API.Round.Active);
}
