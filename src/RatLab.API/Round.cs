using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RatLab.API;

/// <summary>房主端普通对抗局的生命周期。合作、派对和测试局不会发事件。</summary>
[HarmonyPatch]
public static class Round
{
    private static readonly Dictionary<ulong, int> LastTaunt = new();

    public static int Id { get; private set; }
    public static event Action<GameManager> Started;
    public static event Action<RatController> Taunted;

    public static bool Active
    {
        get
        {
            var game = GameManager.instance;
            return game && game.IsHost && game.CurrentGameState.Value == GameState.InGame
                && game.GameModeVar.Value == GameMode.Versus && !game.InTestModeVar.Value
                && game.CurrentGameResult.Value == GameResult.None;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "InitializeWorld")]
    private static void Begin(GameManager __instance)
    {
        Id++;
        LastTaunt.Clear();
        Capture.Reset();
        if (Active)
            Started?.Invoke(__instance);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(RatController), nameof(RatController.TauntServerRpc))]
    private static void OnTaunt(RatController __instance)
    {
        var rat = __instance;
        if (Taunted == null || !Active || !rat.IsSpawned || rat.TimeSinceTaunt != 0f || rat.IsStunnedOrDead())
            return;

        // 房主操作自己的角色时，同一次 RPC 可能经过发送和执行两条路径。
        if (LastTaunt.TryGetValue(rat.OwnerClientId, out int frame) && frame == Time.frameCount)
            return;

        LastTaunt[rat.OwnerClientId] = Time.frameCount;
        Taunted.Invoke(rat);
    }
}
