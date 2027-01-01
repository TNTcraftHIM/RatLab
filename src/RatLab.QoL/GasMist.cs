using System.Collections.Generic;
using HarmonyLib;

namespace RatLab.QoL;

#if !RATLAB_PRACTICE
[HarmonyPatch]
#endif
internal static class GasMist
{
    private const int CloudLimit = 25;
    private const float DialRate = 10f / 3f;

    // 练习房只在煤气对照里手动调用，先测原版，再测正式插件的设置。
#if !RATLAB_PRACTICE
    [HarmonyPostfix, HarmonyPatch(typeof(GasLeakGoal), "Awake")]
#endif
    internal static void Tune(GasLeakGoal __instance, List<FurnaceDialInteractable> ___furnaceDials)
    {
        // 主雾的发射率由原版每帧随开阀比例更新，只限制同时存在的粒子数。
        if (__instance.MainLeakSystem)
        {
            var main = __instance.MainLeakSystem.main;
            if (main.maxParticles > CloudLimit)
                main.maxParticles = CloudLimit;
        }

        // Awake 已收集本灶台全部旋钮。保留每股雾的三秒寿命和喷射速度，开阀后约十颗可见。
        foreach (var dial in ___furnaceDials)
        {
            if (!dial || !dial.LeakParticleSystem)
                continue;
            var emission = dial.LeakParticleSystem.emission;
            if (emission.rateOverTimeMultiplier > DialRate)
                emission.rateOverTimeMultiplier = DialRate;
        }
    }
}
