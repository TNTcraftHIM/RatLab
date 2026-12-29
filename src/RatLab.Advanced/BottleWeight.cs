using HarmonyLib;

namespace RatLab.Advanced;

// 酒瓶原本就保留松手时的进度。整局只按局号定一次快慢，换人接手仍用同一时长。
[HarmonyPatch]
internal static class BottleWeight
{
    private static int Grade
    {
        get
        {
            uint epoch = Session.Epoch;
            return epoch != 0 && Plugin.TaskEnabled(TaskFeatures.Bottle) ? (int)(epoch % 3) : -1;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(PushableBottle), nameof(PushableBottle.InteractionTime), MethodType.Getter)]
    private static void Duration(ref float __result)
    {
        int grade = Grade;
        if (grade > 0)
            __result *= 1f + .25f * grade;
    }

    private static string Label => Grade switch
    {
        0 => Words.Events["bottle.normal"],
        1 => Words.Events["bottle.heavy"],
        2 => Words.Events["bottle.full"],
        _ => null
    };

    [HarmonyPostfix, HarmonyPatch(typeof(PushableBottle), nameof(PushableBottle.GetText))]
    private static void Prompt(ref string __result) => __result = Label ?? __result;

    [HarmonyPostfix, HarmonyPatch(typeof(PushableBottle), nameof(PushableBottle.GetStatusBarText))]
    private static void Progress(ref string __result)
    {
        if (Label is string label)
            __result = Words.Events.Format("bottle.relay", label);
    }
}
