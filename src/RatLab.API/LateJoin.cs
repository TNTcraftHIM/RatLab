using BepInEx.Bootstrap;
using HarmonyLib;
using Unity.Netcode;

namespace RatLab.API;

/// <summary>需要固定开局名单的玩法仅在本局实际生效期间返回 true。</summary>
public interface IOpeningRoster
{
    bool Locked { get; }
}

public sealed partial class Panel
{
    internal static string LateJoinNotice => Text["match.late"];
}

[HarmonyPatch]
internal static class LateJoin
{
    private const string Reason = "Rat Lab · Match in progress. Please join in the lobby.";

    // NGO 批准后先登记连接，再同步场景。已获批但尚未加载完的玩家仍属开局名单。
    [HarmonyPrefix, HarmonyPatch(typeof(NetworkConnectionManager), "HandleConnectionApproval")]
    private static void CheckJoin(NetworkManager ___NetworkManager, ulong ownerClientId,
        NetworkManager.ConnectionApprovalResponse response, out bool __state)
    {
        __state = false;
        var net = ___NetworkManager;
        if (!response.Approved || !net || !ReferenceEquals(net, NetworkManager.Singleton) || !net.IsHost ||
            ownerClientId == net.LocalClientId || net.ConnectedClients.ContainsKey(ownerClientId))
            return;

        foreach (var info in Chainloader.PluginInfos.Values)
        {
            if (info?.Instance is not IOpeningRoster roster || !info.Instance || !info.Instance.isActiveAndEnabled ||
                !roster.Locked)
                continue;
            __state = net.IsApproved;
            response.Approved = false;
            response.Reason = Reason;
            return;
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(NetworkConnectionManager), "HandleConnectionApproval")]
    private static void KeepHostApproval(NetworkManager ___NetworkManager, bool __state)
    {
        // 当前 NGO 也把远端审批结果写进 LocalClient。只恢复本次拒绝前已获批的房主。
        if (__state && ___NetworkManager.IsHost && !___NetworkManager.IsApproved)
            AccessTools.PropertySetter(typeof(NetworkManager), nameof(NetworkManager.IsApproved))
                .Invoke(___NetworkManager, new object[] { true });
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameCanvas), nameof(GameCanvas.ShowDisconnectedModal))]
    private static void Explain(GameCanvas __instance)
    {
        var net = NetworkManager.Singleton;
        if (net && net.DisconnectReason == Reason)
            __instance.ModalScreen.SetLabel(Panel.LateJoinNotice);
    }
}
