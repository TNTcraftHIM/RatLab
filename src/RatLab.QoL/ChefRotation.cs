using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.QoL;

[HarmonyPatch]
internal static class ChefRotation
{
    private static readonly Rotation History = new();
    private static NetworkManager _host;

    // 选角发生在世界初始化中，Round.Active 要到初始化结束才成立。
    [HarmonyPostfix, HarmonyPriority(Priority.Last), HarmonyPatch(typeof(GameManager), "GetChefStartClientIds")]
    private static void Choose(GameManager __instance, List<ulong> __result)
    {
        var game = __instance;
        if (!Plugin.RotateChefs || !game.IsHost || game.GameModeVar.Value != GameMode.Versus || game.InTestModeVar.Value)
            return;

        if (_host != game.NetworkManager)
        {
            Clear();
            _host = game.NetworkManager;
            _host.OnServerStopped += OnStopped;
            Round.Started += Record;
        }

        History.Apply(__result, _host.ConnectedClientsIds, game.ChefClientIdVar.Value == GameManager.CHEF_RANDOM,
            count => Random.Range(0, count));
    }

    private static void Record(GameManager game) =>
        History.Record(game.ChefControllers.Select(chef => chef.OwnerClientId));

    private static void OnStopped(bool wasHost) => Clear();

    internal static void Clear()
    {
        if (_host)
            _host.OnServerStopped -= OnStopped;
        _host = null;
        Round.Started -= Record;
        History.Clear();
    }
}
