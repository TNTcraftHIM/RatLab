using HarmonyLib;
using UnityEngine;

namespace RatLab.Advanced;

// 只接管开启房规这一局的原版法阵。余量仍由原版网络变量同步。
[HarmonyPatch]
internal static class RitualUses
{
    private static Pentagram _altar;

    internal static void Start(GameManager game, int rats)
    {
        Reset();
        if (!Plugin.Active || !game || !game.IsServer)
            return;
        var altar = Object.FindAnyObjectByType<Pentagram>();
        if (!altar || !altar.IsSpawned || !altar.IsServer || altar.NetworkManager != game.NetworkManager)
            return;
        _altar = altar;
        altar.UsesLeftVar.Value = rats / 2;
    }

    internal static void Reset() => _altar = null;

    // 原版先发无参扣次，再单独请求复活。房主改在同一次复活里复核和结算。
    [HarmonyPrefix, HarmonyPatch(typeof(Pentagram), nameof(Pentagram.MarkAsUsedServerRpc))]
    private static bool Mark(Pentagram __instance) =>
        _altar != __instance || !__instance.IsServer || !Plugin.Active;

    internal static bool CanRevive(GhostController ghost, bool current, out int uses)
    {
        uses = 0;
        if (!_altar || TarotAngel.Reviving == ghost)
            return true;
        if (!current || !_altar.IsSpawned || !_altar.CanBeInteractedBy(ghost))
            return false;
        uses = _altar.UsesLeftVar.Value;
        return uses > 0;
    }

    internal static void Spend(int uses)
    {
        // 房主本机的发送和执行会嵌套。内层成功扣过一次，外层不再动它。
        if (uses > 0 && _altar && _altar.IsSpawned && _altar.UsesLeftVar.Value == uses)
            _altar.UsesLeftVar.Value = uses - 1;
    }
}
