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

    internal static void Grant(ChefController chef)
    {
        if (!Current(chef) || chef.IsHoldingItem)
            return;

        // 餐厅预制体本就空膛。选流派期间别人装进去的实弹仍属于这把枪。
        PickUpInteractable gun = null;
        foreach (var candidate in Object.FindObjectsByType<GunInteractable>(FindObjectsSortMode.None))
        {
            if (!candidate.IsSpawned || candidate.NetworkManager != chef.NetworkManager)
                continue;
            if (gun || !candidate.IsOwner || !candidate.TryGetComponent(out gun) ||
                !gun.IsSpawned || gun.HeldBy || !gun.HoldableByChef)
                return;
        }
        if (gun)
            gun.PickupServerRpc(new(chef), chef.OwnerClientId);
    }

    // 原版手动拾取一定先在操控端经过这里。开局由房主直接发拾取请求，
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
