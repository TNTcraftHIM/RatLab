using System;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.API;

/// <summary>房主端普通对抗局的生命周期。合作、派对和测试局不会发事件。</summary>
[HarmonyPatch]
public static partial class Round
{
    private static readonly Dictionary<ulong, int> LastTaunt = new();
    private static GameManager _game;
    private static NetworkManager _host;
    private static Action<bool> _stopped;
    // 局号只在开局时增加。卸载同样要让调用栈里尚未返回的旧通知失效。
    private static int _revision;

    public static int Id { get; private set; }
    public static event Action<GameManager> Started;
    public static event Action<RatController> Taunted;

    /// <summary>当局已失效，局号仍为刚结束的一局。此时游戏对象可能已经销毁。</summary>
    public static event Action Ended;

    public static bool Active => IsCurrent(GameManager.instance);

    /// <summary>
    /// 查询是否有已启用的插件通过 <c>IGoalOverride</c> 接管整局目标。
    /// 房主在 <c>Started</c> 中确认接管后，RatLab.Advanced 本局停用职业对抗和任务异化（包括扩展任务）。
    /// 通过 <c>Tasks.Register</c> 登记单个任务不会触发接管。
    /// </summary>
    /// <param name="preview">为真时读取 <c>Selected</c> 供设置页预览。为假时读取 <c>Active</c>，客机或对局无效时返回假。</param>
    public static bool GoalsReplaced(bool preview)
    {
        if (!preview && !Active)
            return false;
        foreach (var info in Chainloader.PluginInfos.Values)
            if (info?.Instance is IGoalOverride goals && info.Instance && info.Instance.isActiveAndEnabled &&
                (preview ? goals.Selected : goals.Active))
                return true;
        return false;
    }

    /// <summary>房主查询在线玩家本人拥有并控制的当前角色。各对局模式均可用，无法确认时返回 null。</summary>
    public static PlayerController ControlledPlayer(ulong clientId)
    {
        var game = GameManager.instance;
        if (!Connected(game) || !game.IsHost || !InGame(game) || !game.NetworkManager.ConnectedClients.ContainsKey(clientId))
            return null;

        var player = game.GetControlledPlayerControllerForClient(clientId);
        return player && player.IsSpawned && player.OwnerClientId == clientId &&
            ReferenceEquals(player.NetworkManager, game.NetworkManager) ? player : null;
    }

    internal static bool Connected(GameManager game)
    {
        var net = NetworkManager.Singleton;
        return game && game.IsSpawned && net && ReferenceEquals(game.NetworkManager, net) &&
            net.IsConnectedClient && !net.ShutdownInProgress;
    }

    private static bool InGame(GameManager game) =>
        game.CurrentGameState.Value == GameState.InGame && game.CurrentGameResult.Value == GameResult.None;

    internal static bool InVersus(GameManager game) =>
        InGame(game) && game.GameModeVar.Value == GameMode.Versus && !game.InTestModeVar.Value;

    private static bool Playing(GameManager game) => Connected(game) && game.IsHost && InVersus(game);

    private static bool IsCurrent(GameManager game) => ReferenceEquals(game, _game) &&
        ReferenceEquals(_host, NetworkManager.Singleton) && Playing(game);

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "InitializeWorld")]
    private static void Begin(GameManager __instance)
    {
        if (!ReferenceEquals(__instance, GameManager.instance))
            return;

        try
        {
            // Ended 可能已经同步开了下一局，或卸载了 API。外层不能再登记一次。
            int revision = _revision;
            End();
            if (revision == _revision && ReferenceEquals(__instance, GameManager.instance) && Playing(__instance))
            {
                _game = __instance;
                _host = __instance.NetworkManager;
                Id++;
                // 停服通知的前一位订阅者可能已在同一实例上重开，退订无法撤回正在分发的回调。
                int started = ++_revision;
                _stopped = _ =>
                {
                    if (started == _revision)
                        End();
                };
                _host.OnServerStopped += _stopped;
                Dispatch(nameof(Started), Started, handler => handler(__instance));
            }
        }
        finally
        {
            LobbySync.FinishLoading();
        }
    }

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

        _host.OnServerStopped -= _stopped;
        _stopped = null;
        _game = null;
        _host = null;
        LastTaunt.Clear();
        Capture.Reset();
        ClearOccupied();
        Dispatch(nameof(Ended), Ended, handler => handler());
    }

    // 被拉走的身体记在 Round.Roles.cs。
    static partial void ClearOccupied();

    // 监听器异常不能中断原版加载或嘲讽。每次调用前复核局次，避免重开后继续通知旧局。
    private static void Dispatch<T>(string eventName, T listeners, Action<T> invoke) where T : Delegate
    {
        if (listeners == null)
            return;
        int revision = _revision;
        bool ending = _game is null;
        foreach (T listener in listeners.GetInvocationList())
        {
            if (revision != _revision || (!ending && !Active))
                break;
            try
            {
                invoke(listener);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                var method = listener.Method;
                Debug.LogException(new InvalidOperationException(
                    $"[RatLab] Round.{eventName} listener {method.DeclaringType?.FullName}.{method.Name} failed.", error));
            }
        }
    }

    internal static void Shutdown()
    {
        try
        {
            End();
        }
        finally
        {
            _revision++;
            Started = null;
            Ended = null;
            Taunted = null;
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), nameof(RatController.TauntClientRpc))]
    private static void OnTaunt(RatController __instance)
    {
        var rat = __instance;
        if (Taunted == null || !Active || !rat || rat.TimeSinceTaunt != 0f)
            return;

        ulong owner = rat.OwnerClientId;
        if (ControlledPlayer(owner) != rat || rat.IsStunnedOrDead())
            return;

        // 房主操作自己的角色时，同一次 RPC 可能经过发送和执行两条路径。
        if (LastTaunt.TryGetValue(owner, out int frame) && frame == Time.frameCount)
            return;

        LastTaunt[owner] = Time.frameCount;
        Dispatch(nameof(Taunted), Taunted, handler => handler(rat));
    }
}
