using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class BreathAudio
{
    // 同一距离有两处用途。保留隐行者的接近音乐，只让跳吓判断读到范围外的值。
    [HarmonyTranspiler, HarmonyPatch(typeof(MusicPlayer), "Update")]
    private static IEnumerable<CodeInstruction> FilterProximity(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var music = AccessTools.Field(typeof(MusicPlayer), nameof(MusicPlayer.RatMusic));
        var distance = AccessTools.Field(typeof(MusicPlayer), nameof(MusicPlayer.DistanceToChef));
        Filter(nameof(Distance), i => i >= 4 && music != null && code[i - 4].IsLdarg(0) &&
            code[i - 3].LoadsField(music) && code[i - 2].Is(OpCodes.Ldstr, "ChefDistance"));
        Filter(nameof(ScareDistance), i => code[i + 1].Is(OpCodes.Ldc_R4, 10f));
        return code;

        void Filter(string method, System.Func<int, bool> matchesUse)
        {
            int matches = 0, insertAt = 0;
            for (int i = 1; i + 1 < code.Count; i++)
            {
                if (distance?.FieldType != typeof(float) || !code[i - 1].IsLdarg(0) ||
                    !code[i].LoadsField(distance) || !matchesUse(i))
                    continue;
                matches++;
                insertAt = i + 1;
            }
            if (matches == 1)
                code.Insert(insertAt, CodeInstruction.Call(typeof(BreathAudio), method));
            else
                Debug.LogWarning($"[RatLab] {method} call site changed. Keeping original distance.");
        }
    }

    // 隐身全程拦截左右脚的走路声和震动。进出时由 CloakSound 单独踏响，避免与走路动画重叠。
    [HarmonyPrefix, HarmonyPatch(typeof(FootstepPlayer), "PlaySound")]
    private static bool PlayFootstep(ChefController ___chefController) => !LocalView.Cloaked(___chefController);

    private static float ScareDistance(float original)
    {
        var game = GameManager.instance;
        return game && LocalView.Cloaked(Stealth.CurrentChef(game)) ? float.MaxValue : original;
    }

    private static float Distance(float original)
    {
        var game = GameManager.instance;
        // 屏息与替身同样属于厨师。鼠刚换身体时，仍按本局有效的场景效果计算距离。
        if ((!Stealth.AnyHidden && !FieldEffects.ChefDouble) || !LocalView.InMatch ||
            game.GetControlledPlayerController() is not RatController rat || !rat.IsSpawned)
            return original;

        var chef = Stealth.CurrentChef(game);
        if (!chef || LocalView.Cloaked(chef))
            return original;
        if (Stealth.Hidden(chef.NetworkObjectId, rat.NetworkManager.ServerTime.Time))
            return 50f;
        var decoy = FieldEffects.DecoyFor(chef.NetworkObjectId);
        return decoy ? System.Math.Min(50f, Vector3.Distance(decoy.position, rat.CharacterController.transform.position)) : original;
    }
}
