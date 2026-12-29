using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class DuelSupply
{
    private static readonly System.WeakReference<PickUpInteractable> RequestedGun = new(null);

    private static bool Current(ChefController chef) => chef && chef.IsServer && chef.IsSpawned &&
        !chef.IsBotVar.Value && Round.ControlledPlayer(chef.OwnerClientId) == chef;

    internal static bool Grant(ChefController chef)
    {
        if (!Current(chef) || chef.IsHoldingItem)
            return false;

        // 开局配枪和召回都只拿餐厅里唯一的原枪。实弹随枪保留。
        GunInteractable gun = null;
        foreach (var candidate in Object.FindObjectsByType<GunInteractable>(FindObjectsSortMode.None))
        {
            if (!candidate.IsSpawned || candidate.NetworkManager != chef.NetworkManager)
                continue;
            if (gun)
                return false;
            gun = candidate;
        }
        if (!gun || !gun.IsOwner || !gun.TryGetComponent<PickUpInteractable>(out var item) ||
            !item.IsSpawned || item.HeldBy || !item.HoldableByChef)
            return false;

        // 房主本地的 RPC 返回前已写入双向持握和物权。被拦截的请求不消耗召回。
        item.PickupServerRpc(new(chef), chef.OwnerClientId);
        return gun && DuelGun.Held(chef) == gun;
    }

    // 原版手动拾取一定先在操控端经过这里。配枪或召回由房主直接发拾取请求，
    // 物权可能早于客机的首份职业帧到达，不能依赖该帧识别自动配枪。
    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.CompleteInstantInteraction))]
    private static void Requested(PickUpInteractable __instance, PlayerController po)
    {
        if (po is ChefController chef && chef.IsOwner && !__instance.HeldBy &&
            __instance.TryGetComponent<GunInteractable>(out _))
            RequestedGun.SetTarget(__instance);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GunInteractable), nameof(GunInteractable.Update))]
    private static void Equip(GunInteractable __instance, PickUpInteractable ___myPickupInteractable,
        ref PlayerController ___lastHeldBy)
    {
        if (!__instance.IsOwner || !___myPickupInteractable || ___myPickupInteractable.HeldBy is not ChefController chef ||
            chef == ___lastHeldBy || !chef.IsOwner || chef.IsBotVar.Value)
            return;
        if (RequestedGun.TryGetTarget(out var requested) && requested == ___myPickupInteractable)
        {
            RequestedGun.SetTarget(null);
            return;
        }
        var game = GameManager.instance;
        if (game && game.GameModeVar.Value == GameMode.Versus && !game.InTestModeVar.Value &&
            (Session.Roles || (!game.IsHost && Session.Epoch == 0 && GameCanvas.instance && GameCanvas.instance.ShowLoadingScreen)))
            ___lastHeldBy = chef;
    }

    internal static void Reward(ChefController chef, Vector3 home)
    {
        if (!Current(chef))
            return;
        var gun = DuelGun.Held(chef);
        // 原版 LoadGunServerRpc 消耗一枚实体弹并直接加一，没有额外的弹匣上限。
        if (gun && gun.BulletCountVar.Value < int.MaxValue &&
            gun.TryGetComponent<ReloadGunInteractable>(out var reload) && reload.IsSpawned)
        {
            gun.BulletCountVar.Value++;
            reload.PlayLoadGunSoundClientRpc();
            return;
        }

        // 客机身体还可能在决斗房。以开战时记下的原地生成，拾取失败也留在餐厅。
        var bullet = Object.Instantiate(PrefabManager.instance.BulletPrefab, home + Vector3.up * .2f, Quaternion.identity);
        bullet.NetworkObject.Spawn(destroyWithScene: true);
        if (!bullet.IsSpawned)
            Object.Destroy(bullet.gameObject);
        else if (!chef.IsHoldingItem)
            bullet.GetComponent<PickUpInteractable>().PickupServerRpc(new(chef), chef.OwnerClientId);
    }
}
