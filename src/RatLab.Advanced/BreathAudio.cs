using System.Collections.Generic;
using System.Reflection.Emit;
using FMODUnity;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class BreathAudio
{
    // 只替换活鼠分支中由角色状态算出的两项提示。幽灵使用常量，其他音轨和参数仍走原版。
    [HarmonyTranspiler, HarmonyPatch(typeof(MusicPlayer), "Update")]
    private static IEnumerable<CodeInstruction> FilterProximity(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var music = AccessTools.Field(typeof(MusicPlayer), nameof(MusicPlayer.RatMusic));
        var distance = AccessTools.Field(typeof(MusicPlayer), nameof(MusicPlayer.DistanceToChef));
        var seen = AccessTools.Field(typeof(MusicPlayer), "timeSinceChefVisible");
        var setter = AccessTools.Method(typeof(StudioEventEmitter), nameof(StudioEventEmitter.SetParameter),
            new[] { typeof(string), typeof(float), typeof(bool) });
        var helper = AccessTools.Method(typeof(BreathAudio), nameof(SetThreat));
        ReplaceParameter("ChefDistance", distance);
        ReplaceParameter("ChefInView", seen);
        int scare = 0, count = 0;
        for (int i = 1; distance != null && i + 1 < code.Count; i++)
            if (code[i - 1].IsLdarg(0) && code[i].LoadsField(distance) && code[i + 1].Is(OpCodes.Ldc_R4, 10f))
            {
                scare = i;
                count++;
            }
        if (count == 1)
            code.Insert(scare + 1, CodeInstruction.Call(typeof(BreathAudio), nameof(ScareDistance)));
        else
            Debug.LogWarning("[RatLab] Chef jumpscare check changed. Keeping original distance.");
        return code;

        void ReplaceParameter(string name, System.Reflection.FieldInfo source)
        {
            int matches = 0, call = 0;
            for (int i = 2; i + 2 < code.Count; i++)
            {
                if (music == null || source?.FieldType != typeof(float) || setter == null ||
                    !code[i - 2].IsLdarg(0) || !code[i - 1].LoadsField(music) || !code[i].Is(OpCodes.Ldstr, name) ||
                    !code[i + 1].IsLdarg(0) || !code[i + 2].LoadsField(source))
                    continue;
                int end = code.FindIndex(i + 3, op => op.opcode.FlowControl == FlowControl.Call);
                if (end < 0 || !code[end].Calls(setter))
                    continue;
                call = end;
                matches++;
            }
            if (matches == 1)
            {
                code[call].opcode = OpCodes.Call;
                code[call].operand = helper;
            }
            else
                Debug.LogWarning($"[RatLab] RatMusic {name} call site changed. Keeping original parameter.");
        }
    }

    // 左右脚共用这个原生回调。仅完全隐身时阻止脚步和它自带的震动。
    [HarmonyPrefix, HarmonyPatch(typeof(FootstepPlayer), "PlaySound")]
    private static bool PlayFootstep(ChefController ___chefController) => !LocalView.FullyHidden(___chefController);

    private static bool FullyHidden()
    {
        var game = GameManager.instance;
        return game && LocalView.FullyHidden(Stealth.CurrentChef(game));
    }

    private static float ScareDistance(float original) => FullyHidden() ? float.MaxValue : original;

    private static void SetThreat(StudioEventEmitter music, string name, float value, bool ignoreSeekSpeed)
    {
        // 隐身时沿用原版幽灵的远距离和不可见参数，立即清掉上一帧的近身提示。侦察只影响轮廓。
        bool distance = name == "ChefDistance";
        if (FullyHidden())
            music.SetParameter(name, distance ? 1000f : 0f, true);
        else
            music.SetParameter(name, distance ? Distance(value) : value, ignoreSeekSpeed);
    }

    private static float Distance(float original)
    {
        var game = GameManager.instance;
        // 屏息与替身同样属于厨师。鼠刚换身体时，仍按本局有效的场景效果计算距离。
        if ((!Stealth.AnyHidden && !FieldEffects.ChefDouble) || !LocalView.InMatch ||
            game.GetControlledPlayerController() is not RatController rat || !rat.IsSpawned)
            return original;

        var chef = Stealth.CurrentChef(game);
        // 渐变期间仍听得到真实距离，即使之前的屏息结束通知还在路上。
        if (!chef || LocalView.Cloaked(chef))
            return original;
        if (Stealth.Hidden(chef.NetworkObjectId, rat.NetworkManager.ServerTime.Time))
            return 50f;
        var decoy = FieldEffects.DecoyFor(chef.NetworkObjectId);
        return decoy ? System.Math.Min(50f, Vector3.Distance(decoy.position, rat.CharacterController.transform.position)) : original;
    }
}
