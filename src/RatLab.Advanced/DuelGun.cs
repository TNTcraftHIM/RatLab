using HarmonyLib;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>决斗只借餐厅枪的模型、左键和开火效果。弹数由房主写进 DuelState。</summary>
[HarmonyPatch]
internal static class DuelGun
{
    private static GunInteractable _gun;
    private static float _homeFloor;

    internal static GunInteractable Held(ChefController chef)
    {
        if (!chef || !chef.IsSpawned || chef.HeldRat)
            return null;
        var item = chef.HeldObject;
        return item && item.IsSpawned && item.HeldBy == chef && item.OwnerClientId == chef.OwnerClientId &&
            item.TryGetComponent<GunInteractable>(out var gun) && gun.IsSpawned ? gun : null;
    }

    internal static bool Begin(ChefController chef, out ulong gun)
    {
        gun = 0;
        var held = Held(chef);
        if (!held || !held.IsServer || _gun)
            return false;
        _gun = held;
        _homeFloor = chef.CharacterController.bounds.min.y;
        gun = held.NetworkObjectId;
        return true;
    }

    internal static bool Ready(ChefController chef, ulong gun) =>
        _gun && _gun.IsServer && _gun.NetworkObjectId == gun && Held(chef) == _gun;

    internal static void Clear() => _gun = null;

    // 只在房主结算失败时执行。此时两端的身体还在决斗房，不能按当前手的位置放枪。
    internal static void Disarm(ChefController chef, DuelState state)
    {
        if (!Ready(chef, state.Gun))
            return;
        var item = chef.HeldObject;
        var point = Landing(state);
        var facing = Quaternion.Euler(0, state.ChefYaw, 90);
        item.Drop(chef);
        if (!item || !item.IsSpawned || item.HeldBy || !item.IsOwner)
            return;

        // 原版 Drop 同步解除两端引用、收回物权。由新拥有端直接同步落点，跳过从远处飞回的插值。
        item.transform.SetPositionAndRotation(point, facing);
        if (item.TryGetComponent<Rigidbody>(out var body))
        {
            if (!body.isKinematic)
                body.linearVelocity = body.angularVelocity = Vector3.zero;
            body.position = point;
            body.rotation = facing;
        }
        if (item.TryGetComponent<NetworkTransform>(out var sync) && sync.IsSpawned && sync.CanCommitToTransform)
            sync.Teleport(point, facing, item.transform.localScale);
    }

    private static Vector3 Landing(DuelState state)
    {
        // 从脚边向前找同一层的空地。靠墙或站在台阶边时换方向，找不到则落在自己脚下。
        int walls = LayerMask.GetMask("Default", "DontPush", "Cage");
        var foot = new Vector3(state.ChefX, _homeFloor + .22f, state.ChefZ);
        for (int i = 0; i < 4; i++)
        {
            var point = foot + Quaternion.Euler(0, state.ChefYaw + 90 * i, 0) * Vector3.forward * .55f;
            if (Physics.Linecast(foot, point, walls, QueryTriggerInteraction.Ignore) ||
                Physics.CheckSphere(point, .18f, walls, QueryTriggerInteraction.Ignore))
                continue;
            if (Physics.Raycast(point, Vector3.down, out var hit, .4f, walls, QueryTriggerInteraction.Ignore) &&
                hit.normal.y > .7f)
                return point;
        }
        return foot;
    }

    private static bool Active(Interactable item)
    {
        var state = Duel.State;
        return state.Phase == DuelPhase.Active && item.IsSpawned && state.Gun == item.NetworkObjectId;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GunInteractable), nameof(GunInteractable.GetText))]
    private static bool Prompt(GunInteractable __instance, ref string __result)
    {
        if (!Active(__instance))
            return true;
        __result = "interact_shoot".Translate(LocParam.Plural("amount", Duel.State.Ammo));
        return false;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GunInteractable), nameof(GunInteractable.CompleteInstantInteraction))]
    private static bool Shoot(GunInteractable __instance, PlayerController po,
        ref float ___muzzleTime, Material ___gunTrailMaterial)
    {
        if (!Active(__instance))
            return true;
        var state = Duel.State;
        if (po is ChefController chef && chef.NetworkObjectId == state.Chef && Held(chef) == __instance &&
            chef.CanControlCharacter() && DuelAim.TryView(chef, out var request))
        {
            request.Target = state.Gun;
            request.Shot = state.Ammo;
            request.Until = state.Until;
            Session.RequestDuel(ChefStyle.Gunslinger, request);
            if (!__instance.IsServer)
                DuelFlash.Play(__instance, chef, request, ref ___muzzleTime, ___gunTrailMaterial);
        }
        return false;
    }

    // 原版射击会扣实弹、杀鼠、发帽子和成就并记分。连同延迟抵达的物权和装填请求一起挡在入口。
    [HarmonyPrefix, HarmonyPatch(typeof(GunInteractable), nameof(GunInteractable.ShootServerRpc))]
    private static bool LiveRound(GunInteractable __instance)
    {
        var state = Duel.State;
        if (!__instance.IsSpawned || state.Gun != __instance.NetworkObjectId)
            return true;
        // 客机可能刚因倒计时归零回到餐厅，短晕的结果帧还在路上。
        return state.Phase != DuelPhase.Active &&
            (state.Phase != DuelPhase.Lost || __instance.NetworkManager.ServerTime.Time >= state.Until);
    }

    // 只有枪手局允许远程拿枪。房主按请求到达的顺序裁决，不让迟到的拾取或放下覆盖新持有人。
    private static bool RestaurantGun(PickUpInteractable item) =>
        item.IsServer && Plugin.Active && ChefSkills.Gunslinger && item.TryGetComponent<GunInteractable>(out _);

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.DropServerRpc))]
    private static bool Drop(PickUpInteractable __instance, NetworkBehaviourReference player)
    {
        if (BowlProps.Contains(__instance))
            return BowlProps.Dropping(__instance);
        // 鼠已在进场前松口。迟到的原版放下请求会直接清掉新持有人或厨师刚拿到的枪。
        var state = Duel.State;
        if (state.Phase == DuelPhase.Active && __instance.NetworkObjectId == state.Gun)
            return false;
        if ((state.Phase == DuelPhase.Lost && state.Gun == __instance.NetworkObjectId) || RestaurantGun(__instance))
            return player.TryGet(out PlayerController actor) && actor && __instance.HeldBy == actor &&
                actor.HeldObject == __instance;
        return (state.Phase != DuelPhase.Active && Exile.State.Kind == ExileKind.None && Gamble.Idle) ||
            !player.TryGet(out PlayerController holder) || (!Duel.Contains(holder) && !Gamble.Contains(holder));
    }

    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static bool PickUp(PickUpInteractable __instance, NetworkBehaviourReference player, ulong clientId)
    {
        if (Active(__instance))
            return false;
        if (!RestaurantGun(__instance))
            return true;
        return __instance.IsSpawned && __instance.IsOwner && !__instance.HeldBy &&
            player.TryGet(out PlayerController actor) && actor && actor.IsSpawned && actor.OwnerClientId == clientId &&
            !actor.HeldObject && __instance.CanBeInteractedBy(actor);
    }

    [HarmonyPrefix, HarmonyPatch(typeof(ReloadGunInteractable), nameof(ReloadGunInteractable.LoadGunServerRpc))]
    private static bool Load(ReloadGunInteractable __instance) => !Active(__instance);

    // 房主仍要发送原版效果。客机枪手已在按下时播放，房内只给对手鼠播放回传。
    [HarmonyPrefix, HarmonyPatch(typeof(GunInteractable), nameof(GunInteractable.GunEffectClientRpc))]
    private static bool Effect(GunInteractable __instance, Vector3 hitTarget)
    {
        if (__instance.IsServer)
            return true;
        if (Active(__instance))
            return GameManager.instance.GetControlledPlayerController() is RatController rat && Duel.Contains(rat);
        // 结果帧偶尔抢在末枪的效果前。餐厅的下一枪有自己的落点，正常播放。
        var state = Duel.State;
        return state.Phase == DuelPhase.None || state.Gun != __instance.NetworkObjectId || !DuelStage.Contains(hitTarget);
    }

    internal static bool Fire(ChefController chef, RatController rat, DuelRequest request, out bool hit)
    {
        hit = false;
        if (!Ready(chef, request.Target) || !rat || !rat.IsSpawned ||
            !DuelAim.Ray(chef, request, out var origin, out var direction) || !DuelStage.Contains(origin))
            return false;

        hit = DuelAim.Reaches(origin, direction, chef, BeamRules.BulletRadius, rat, out var point);
        var camera = GameCamera.instance;
        float shake = camera.Screenshake;
        _gun.GunEffectClientRpc(point);
        if (!Duel.Contains(GameManager.instance.GetControlledPlayerController()))
            camera.Screenshake = shake;
        return true;
    }
}
