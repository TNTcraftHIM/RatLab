using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.QoL;

[HarmonyPatch]
internal static class ChefRotation
{
    private static readonly Rotation History = new();
    private static NetworkManager _host;

    // 选角发生在世界初始化中，Round.Active 要到初始化结束才成立。
    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), "GetChefStartClientIds")]
    private static void Choose(GameManager __instance, List<ulong> __result)
    {
        var game = __instance;
        if (!Plugin.RotateChefs || !game.IsHost || game.GameModeVar.Value != GameMode.Versus ||
            game.InTestModeVar.Value || __result.Count != 1)
            return;

        if (!ReferenceEquals(_host, game.NetworkManager))
        {
            Clear();
            _host = game.NetworkManager;
            _host.OnServerStopped += OnStopped;
        }

        // 手动点名也计入轮班，只调整原版的随机结果。
        if (game.ChefClientIdVar.Value == GameManager.CHEF_RANDOM)
            __result[0] = History.Choose(__result[0], _host.ConnectedClientsIds, count => Random.Range(0, count));
    }

    internal static void Record(GameManager game)
    {
        if (Plugin.RotateChefs && ReferenceEquals(game.NetworkManager, _host) && game.ChefControllers.Count == 1)
            History.Record(game.ChefControllers[0].OwnerClientId);
    }

    private static void OnStopped(bool wasHost) => Clear();

    internal static void Clear()
    {
        if (_host is not null)
            _host.OnServerStopped -= OnStopped;
        _host = null;
        History.Clear();
    }
}
