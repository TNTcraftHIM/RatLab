using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

[HarmonyPatch]
internal static class DuelSupply
{
    // 改这个数要同步改 gunslinger 文案：gunslinger.tip 和 gunslinger.note 里写死了 2 发。
    internal const int RewardRounds = 2;
    private static readonly System.WeakReference<PickUpInteractable> RequestedGun = new(null);

    private static bool Current(ChefController chef) => chef && chef.IsServer && chef.IsSpawned &&
        !chef.IsBotVar.Value && Round.ControlledPlayer(chef.OwnerClientId) == chef;

    // 幽灵手里的枪也能召回。只按本机已同步的持有关系提示，是否成功仍由房主定。
    internal static bool HeldByAnother(ChefController chef)
    {
        foreach (var player in GameManager.instance.AllPlayerControllers)
        {
            if (!player || !player.IsSpawned || player is GhostController || player.OwnerClientId == chef.OwnerClientId)
                continue;
            var item = player.HeldObject;
            if (PropPickup.Held(player, item) && item.TryGetComponent<GunInteractable>(out var gun) && gun.IsSpawned)
                return true;
        }
        return false;
    }

    // from 是枪在召回前的位置。
    internal static bool Grant(ChefController chef, out Vector3 from, bool recall)
    {
        from = default;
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
        if (!gun || !gun.TryGetComponent<PickUpInteractable>(out var item) || !item.IsSpawned || !item.HoldableByChef)
            return false;

        int round = Round.Id;
        from = gun.transform.position;
        // 只在主动召回时让幽灵松手。通灵师离体也控制原版幽灵，仍看实际持枪的身体。
        if (recall && item.HeldBy is GhostController ghost)
        {
            if (!PropPickup.Held(ghost, item) || Round.ControlledPlayer(ghost.OwnerClientId) != ghost)
                return false;
            item.Drop(ghost);
            // 放下会进入原版回调。换局、换手或物件已被收走时，不能接着拾取。
            if (!Plugin.Active || round != Round.Id || !Current(chef) || chef.IsHoldingItem ||
                !ghost || ghost.HeldObject || !gun || !gun.IsSpawned || !item || !item.IsSpawned)
                return false;
        }
        if (!gun.IsOwner || item.HeldBy)
            return false;

        // 房主本地的 RPC 返回前已写入双向持握和物权。被拦截的请求不消耗召回。
        item.PickupServerRpc(new(chef), chef.OwnerClientId);
        return round == Round.Id && gun && DuelGun.Held(chef) == gun;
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
        int loaded = 0;
        // 原版没有弹匣上限。一次写入能装下的奖励，只响一次装填声。
        if (gun && gun.BulletCountVar.Value is >= 0 and < int.MaxValue &&
            gun.TryGetComponent<ReloadGunInteractable>(out var reload) && reload.IsSpawned)
        {
            loaded = System.Math.Min(RewardRounds, int.MaxValue - gun.BulletCountVar.Value);
            gun.BulletCountVar.Value += loaded;
            reload.PlayLoadGunSoundClientRpc();
        }

        // 客机身体还可能在决斗房。余弹在开战原地错开生成，空手时最多拿一枚。
        for (int i = 0; i < RewardRounds - loaded; i++)
        {
            var point = home + Vector3.up * (.2f + i * .1f);
            var bullet = Object.Instantiate(PrefabManager.instance.BulletPrefab, point, Quaternion.identity);
            bullet.NetworkObject.Spawn(destroyWithScene: true);
            if (!bullet.IsSpawned)
                Object.Destroy(bullet.gameObject);
            else if (!chef.IsHoldingItem)
                bullet.GetComponent<PickUpInteractable>().PickupServerRpc(new(chef), chef.OwnerClientId);
        }
    }
}
