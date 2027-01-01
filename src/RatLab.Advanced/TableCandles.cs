using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace RatLab.Advanced;

// 回头点灯复用桌烛的原生交互。烧餐巾也用同一份碰撞检查。
[HarmonyPatch]
internal static partial class TableCandles
{
    private static readonly List<Collider> Colliders = new();

    internal static bool HasCollider(CandleInteractable c)
    {
        // 侦察每帧查桌烛。复用容器，仍按当下的开关和父节点判定。
        c.GetComponentsInChildren(false, Colliders);
        bool found = false;
        foreach (var hit in Colliders)
            if (hit.enabled && hit.gameObject.activeInHierarchy && hit.GetComponentInParent<CandleInteractable>() == c)
            {
                found = true;
                break;
            }
        Colliders.Clear();
        return found;
    }

    internal static bool Current(CandleInteractable c, ulong id) =>
        c && c.isActiveAndEnabled && c.IsSpawned && c.NetworkObjectId == id;

    [HarmonyPostfix, HarmonyPatch(typeof(CandleInteractable), nameof(CandleInteractable.CanBeInteractedBy))]
    private static void Offer(CandleInteractable __instance, PlayerController po, ref bool __result)
    {
        // 原版对熄灭的烛返回 false。点灯阶段仍用这支烛的原碰撞和按键。
        if (Relight.Selected)
            __result = Relight.CanUse(__instance, po);
        else
            OfferTrial(__instance, po, ref __result);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CandleInteractable), nameof(CandleInteractable.GetText))]
    private static void Text(CandleInteractable __instance, PlayerController po, ref string __result)
    {
        if (!__instance.IsOnVar.Value && Relight.Selected && Relight.CanUse(__instance, po))
            __result = "interact_light".Translate();
    }

    // 原版 RPC 会无条件增加普通吹烛计数，只在回头点灯入选时改由它处理火焰和音效。
    [HarmonyPrefix, HarmonyPatch(typeof(CandleInteractable), "__rpc_handler_1968221274")]
    private static bool Blow(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams)
    {
        if (Relight.Selected)
        {
            Relight.Receive(target, reader, rpcParams);
            return false;
        }
        bool original = true;
        BlowTrial(target, reader, rpcParams, ref original);
        return original;
    }

    static partial void OfferTrial(CandleInteractable candle, PlayerController actor, ref bool offered);
    static partial void BlowTrial(NetworkBehaviour target, FastBufferReader reader, __RpcParams rpcParams, ref bool original);
}
