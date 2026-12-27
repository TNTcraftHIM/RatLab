using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.API;

/// <summary>房主端普通对抗局的生命周期。合作、派对和测试局不会发事件。</summary>
[HarmonyPatch]
public static class Round
{
    private static readonly Dictionary<ulong, int> LastTaunt = new();
    private static GameManager _game;
    private static NetworkManager _host;

    public static int Id { get; private set; }
    public static event Action<GameManager> Started;
    public static event Action<RatController> Taunted;

    /// <summary>当局已失效，局号仍为刚结束的一局。此时游戏对象可能已经销毁。</summary>
    public static event Action Ended;

    public static bool Active => IsCurrent(GameManager.instance);

    internal static bool Connected(GameManager game)
    {
        var net = NetworkManager.Singleton;
        return game && game.IsSpawned && net && ReferenceEquals(game.NetworkManager, net) &&
            net.IsConnectedClient && !net.ShutdownInProgress;
    }

    internal static bool InVersus(GameManager game) => game.CurrentGameState.Value == GameState.InGame &&
        game.GameModeVar.Value == GameMode.Versus && !game.InTestModeVar.Value &&
        game.CurrentGameResult.Value == GameResult.None;

    private static bool Playing(GameManager game) => Connected(game) && game.IsHost && InVersus(game);

    private static bool IsCurrent(GameManager game) => ReferenceEquals(game, _game) &&
        ReferenceEquals(_host, NetworkManager.Singleton) && Playing(game);

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "InitializeWorld")]
    private static void Begin(GameManager __instance)
    {
        if (!ReferenceEquals(__instance, GameManager.instance))
            return;

        // 直接重开可能赶在下一次 LateUpdate 之前。
        End();
        if (!Playing(__instance))
            return;

        _game = __instance;
        _host = __instance.NetworkManager;
        _host.OnServerStopped += OnStopped;
        Id++;
        Started?.Invoke(__instance);
    }

    private static void OnStopped(bool wasHost) => End();

    internal static void Poll(GameManager game)
    {
        if (_game is not null && !IsCurrent(game))
            End();
    }

    private static void End()
    {
        // 即使 Unity 已销毁原生对象，仍需结清这一次 Started。
        if (_game is null)
            return;

        _host.OnServerStopped -= OnStopped;
        _game = null;
        _host = null;
        LastTaunt.Clear();
        Capture.Reset();
        Ended?.Invoke();
    }

    internal static void Shutdown()
    {
        try
        {
            End();
        }
        finally
        {
            Started = null;
            Ended = null;
            Taunted = null;
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), nameof(RatController.TauntClientRpc))]
    private static void OnTaunt(RatController __instance)
    {
        var rat = __instance;
        if (Taunted == null || !Active || !rat.IsSpawned || rat.TimeSinceTaunt != 0f || rat.IsStunnedOrDead())
            return;

        ulong owner = rat.OwnerClientId;
        if (rat.ControllingClientIdVar.Value != owner || _game.GetControlledPlayerControllerForClient(owner) != rat)
            return;

        // 房主操作自己的角色时，同一次 RPC 可能经过发送和执行两条路径。
        if (LastTaunt.TryGetValue(owner, out int frame) && frame == Time.frameCount)
            return;

        LastTaunt[owner] = Time.frameCount;
        Taunted.Invoke(rat);
    }
}
