using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RatLab.API;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>搬笼冷却按厨师计算，笼门和数独保留原状态。</summary>
[HarmonyPatch]
internal static class CageMove
{
    private static readonly Dictionary<ulong, float> ReadyAt = new();
    private static (ChefController Chef, CageDoorInteractable Door, int Frame) _aim;
    internal static int LastSite { get; private set; }

    public static float Distance(ChefController chef)
    {
        var cage = GameManager.instance.RatCage;
        return cage ? Vector3.Distance(chef.CharacterController.transform.position, cage.transform.position) : float.PositiveInfinity;
    }

    public static float Remaining(ulong ownerClientId)
    {
        if (!Plugin.MovingCage)
            return -1;
        return ReadyAt.TryGetValue(ownerClientId, out float readyAt) ? Mathf.Max(0f, readyAt - Time.time) : 0;
    }

    public static void Reset()
    {
        _aim = default;
        CageHint.Observe(null, null);
        LastSite = 0;
        ReadyAt.Clear();
    }

    // 厨师的原版射线扫到笼身时会询问能否关鼠。让它继续找抓鼠、拾取等目标。
    [HarmonyPostfix, HarmonyPatch(typeof(TrapRatInteractable), nameof(TrapRatInteractable.CanBeInteractedBy))]
    private static void AimAtCage(TrapRatInteractable __instance, PlayerController po, bool __result)
    {
        if (!__result && po is ChefController chef && chef.IsControlled)
            _aim = (chef, __instance.CageDoorInteractable, Time.frameCount);
    }

    // 原版找到目标（包括笼门）时不追加。笼身和笼门共用一次长按，移开即由原版取消。
    internal static void OfferBody(ChefController chef)
    {
        var (actor, door, frame) = _aim;
        _aim = default;
        if (actor != chef || frame != Time.frameCount || !door || !door.isActiveAndEnabled)
            return;
        if (chef.PossibleInteractables.Count == 0 && door.CanBeInteractedBy(chef))
            chef.PossibleInteractables.Add(door);
        else if (chef.HeldObject)
            CageHint.Observe(chef, "cage.hands");
    }

    private static bool Available(TrapRatInteractable cage, ChefController chef, out string reason)
    {
        reason = null;
        if (!cage || !cage.IsSpawned)
            return false;
        reason = chef.IsHoldingItem ? "cage.hands" :
            cage.CageDoorInteractable.IsOpenVar.Value ? "cage.open" :
            !(Distance(chef) <= Balance.CageMoveReach) ? "cage.closer" :
            cage.GetRatReport().CaughtCount != 0 ? "cage.occupied" :
            GameManager.instance.ChefControllers.Exists(c => c && c.HeldRat) ? "cage.hands" : null;
        return reason == null;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CageDoorInteractable), nameof(CageDoorInteractable.CanBeInteractedBy))]
    private static void Offer(CageDoorInteractable __instance, PlayerController po, ref bool __result)
    {
        if (__result || po is not ChefController chef || !chef.IsControlled)
            return;
        var cage = GameManager.instance.RatCage;
        if (!cage || cage.CageDoorInteractable != __instance)
            return;
        string reason = null;
        if (LocalView.CanMoveCage(chef))
        {
            if (__instance.IsTimingVar.Value && __instance.InteractingPlayer != chef)
                reason = "cage.busy";
            else
                __result = Available(cage, chef, out reason);
        }
        CageHint.Observe(chef, reason);
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CageDoorInteractable), nameof(CageDoorInteractable.GetText))]
    private static void Caption(PlayerController po, ref string __result)
    {
        if (po is ChefController chef && LocalView.CanMoveCage(chef))
            __result = Words.Events["cage.move"];
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CageDoorInteractable), nameof(CageDoorInteractable.InteractionTime), MethodType.Getter)]
    private static void Duration(CageDoorInteractable __instance, ref float __result)
    {
        if (__instance.IsTimingVar.Value && __instance.InteractingPlayer is ChefController)
            __result = .8f;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CageDoorInteractable), nameof(CageDoorInteractable.GetStatusBarText))]
    private static void Progress(CageDoorInteractable __instance, ref string __result)
    {
        if (__instance.InteractingPlayer is ChefController)
            __result = Words.Events["cage.moving"];
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CageDoorInteractable), nameof(CageDoorInteractable.CompleteStatusInteraction))]
    private static bool Finish(CageDoorInteractable __instance, PlayerController po)
    {
        if (po is not ChefController chef)
            return true;
        // 原版的完成回调会开门并记救援分。这里只结束本次读条，移动条件由房主重新检查。
        if (__instance.IsServer && __instance.IsTimingVar.Value && __instance.InteractingPlayer == chef)
        {
            __instance.IsTimingVar.Value = false;
            __instance.FillAmountVar.Value = 0f;
            var cage = GameManager.instance.RatCage;
            if (cage && cage.CageDoorInteractable == __instance)
                TryMove(chef);
        }
        return false;
    }

    public static bool TryMove(ChefController chef)
    {
        if (!Plugin.Active || !chef || Round.ControlledPlayer(chef.OwnerClientId) != chef)
            return false;

        var game = GameManager.instance;
        var cage = game.RatCage;
        if (Remaining(chef.OwnerClientId) != 0 || Cloak.IsActive(chef) ||
            !Available(cage, chef, out _) || cage.CageDoorInteractable.IsTimingVar.Value)
            return false;

        var spots = Object.FindObjectsByType<CageSpawn>(FindObjectsSortMode.None)
            .Where(s => !(s.Location == Location.StorageRoom && Seating.Uses(Restaurant.Layout, 3)) &&
                Vector3.Distance(s.transform.position, cage.transform.position) > 2f &&
                !CageMoveRules.ExileReturnBlocks(s.transform.position.x, s.transform.position.y, s.transform.position.z,
                    Exile.State, game.NetworkManager.ServerTime.Time) &&
                !game.AllPlayerControllers.Exists(p => p && p.IsSpawned && p is not GhostController &&
                    Vector3.Distance(p.CharacterController.transform.position, s.transform.position) < 1.8f)).ToArray();
        if (spots.Length == 0)
        {
            Session.Emit(new Cast
            {
                Kind = EffectKind.NoCageSite,
                Actor = chef.NetworkObjectId,
                Start = chef.NetworkManager.ServerTime.Time
            }, chef.OwnerClientId);
            return false;
        }

        var spot = spots[Random.Range(0, spots.Length)];
        cage.GetComponent<NetworkTransform>().Teleport(spot.transform.position, cage.transform.rotation, cage.transform.localScale);
        cage.LocationVar.Value = spot.Location;
        LastSite = (int)spot.Location;
        ReadyAt[chef.OwnerClientId] = Time.time + Tuning.Current.CageCd;
        return true;
    }

    internal static string Name(int site) => (Location)site switch
    {
        Location.Kitchen => Words.Events["room.kitchen"],
        Location.StorageRoom => RestaurantMap.RoomName(Location.StorageRoom) ?? Words.Events["room.storage"],
        Location.MainRestaurant => Words.Events["room.dining"],
        Location.Hearth => Words.Events["room.hearth"],
        Location.Bar => Words.Events["room.bar"],
        Location.BackOffice => RestaurantMap.RoomName(Location.BackOffice) ?? Words.Events["room.office"],
        _ => Words.Events["room.unknown"]
    };
}
