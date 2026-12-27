using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch(typeof(MusicPlayer), "Update")]
internal static class BreathAudio
{
    // 只过滤活鼠传给 FMOD 的这一个距离值。原字段仍供跳吓判定使用，幽灵分支写的是常量。
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> FilterProximity(IEnumerable<CodeInstruction> instructions)
    {
        var code = new List<CodeInstruction>(instructions);
        var music = typeof(MusicPlayer).GetField(nameof(MusicPlayer.RatMusic));
        var distance = typeof(MusicPlayer).GetField(nameof(MusicPlayer.DistanceToChef));
        int matches = 0, insertAt = 0;
        for (int i = 1; i + 2 < code.Count; i++)
        {
            if (!code[i - 1].LoadsField(music) || !code[i].Is(OpCodes.Ldstr, "ChefDistance") ||
                !code[i + 1].IsLdarg(0) || !code[i + 2].LoadsField(distance))
                continue;
            matches++;
            insertAt = i + 3;
        }
        if (matches == 1)
        {
            var filter = typeof(BreathAudio).GetMethod(nameof(Filter), BindingFlags.NonPublic | BindingFlags.Static);
            code.Insert(insertAt, new CodeInstruction(OpCodes.Call, filter));
        }
        else
        {
            Debug.LogWarning("[RatLab] ChefDistance call site changed. Keeping original proximity audio.");
        }
        return code;
    }

    private static float Filter(float original)
    {
        var game = GameManager.instance;
        if (!game || !(game.GetControlledPlayerController() is RatController rat) ||
            !LocalView.TryGetState(rat, out var state))
            return original;

        bool stealth = state.HiddenUntil > rat.NetworkManager.ServerTime.Time;
        if (!stealth && !FieldEffects.ChefDouble)
            return original;
        var pos = rat.CharacterController.transform.position;
        bool hiddenFound = false;
        float nearest = 50f;
        foreach (var chef in game.ChefControllers)
        {
            if (!chef || !chef.IsSpawned || !chef.CharacterController)
                continue;
            if (stealth && chef.NetworkObjectId == state.HiddenActor)
            {
                hiddenFound = true;
                continue;
            }
            var source = FieldEffects.DecoyFor(chef.NetworkObjectId);
            if (source)
                hiddenFound = true;
            nearest = System.Math.Min(nearest, Vector3.Distance(source ? source.position : chef.CharacterController.transform.position, pos));
        }
        return hiddenFound ? nearest : original;
    }
}
