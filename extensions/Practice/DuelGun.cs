using System;
using System.Collections.Generic;
using HarmonyLib;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RatLab.Practice;

[HarmonyPatch]
internal static class DuelGun
{
    internal static GunInteractable Current { get; private set; }
    internal static Pose Home { get; private set; }
    internal static int OriginalAmmo { get; private set; }
    private static readonly HashSet<NetworkObject> ExistingHoles = new();
    private static PickUpInteractable _pickup;
    private static PlayerController _lastHolder;
    private static bool _firing;
    private static int _bonusLeft;
    internal static int RewardSize => OriginalAmmo < 0 ? 0 :
        Math.Min(RatLab.Advanced.DuelSupply.RewardRounds, int.MaxValue - OriginalAmmo);

    internal static void Equip()
    {
        var chef = Exercises.Chef;
        if (chef.IsHoldingItem)
            throw new InvalidOperationException("Practice chef needs an empty hand.");
        foreach (var gun in Object.FindObjectsByType<GunInteractable>(FindObjectsSortMode.None))
        {
            if (!gun.IsSpawned || !gun.IsServer || !gun.IsOwner || gun.NetworkManager != chef.NetworkManager ||
                !gun.TryGetComponent<PickUpInteractable>(out var pickup) || pickup.HeldBy || !pickup.HoldableByChef ||
                !gun.TryGetComponent<ReloadGunInteractable>(out var reload) || !reload.IsSpawned ||
                !gun.TryGetComponent<NetworkTransform>(out var sync) || !sync.CanCommitToTransform ||
                !gun.TryGetComponent<Rigidbody>(out var body))
                continue;
            // 测试房从餐厅开始，瞄准期间仍可按原版规则装填实弹。
            Current = gun;
            _pickup = pickup;
            Home = new Pose(body.position, body.rotation);
            OriginalAmmo = gun.BulletCountVar.Value;
            _lastHolder = pickup.LastHeldBy;
            ExistingHoles.UnionWith(Holes());
#if !RATLAB_TEST_ROOM
            gun.BulletCountVar.Value = RatLab.Advanced.Gunslinger.Rounds;
#endif
            KeepEquipped();
            if (pickup.HeldBy != chef || chef.HeldObject != pickup)
                throw new InvalidOperationException("Could not equip the restaurant gun.");
            pickup.HardSetPosition();
            pickup.HoldableByChef = false;
            return;
        }
        throw new InvalidOperationException("No free restaurant gun for the solo range.");
    }

    internal static void KeepEquipped()
    {
        if (_pickup && !_pickup.HeldBy && !Exercises.Chef.IsHoldingItem)
            _pickup.CompleteInstantInteraction(Exercises.Chef);
    }

#if RATLAB_TEST_ROOM
    // 单人陪练的靶道与正式决斗房共用场地边界。重新绑定同一把枪，保留刚在餐厅装入的实弹。
    internal static bool BeginRange()
    {
        var chef = Exercises.Chef;
        if (!Current || RatLab.Advanced.DuelGun.Held(chef) != Current || !RatLab.Advanced.DuelGun.Begin(chef, out _))
            return false;
        OriginalAmmo = Current.BulletCountVar.Value;
        return true;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GunInteractable), nameof(GunInteractable.GetText))]
    private static bool Prompt(GunInteractable __instance, ref string __result)
    {
        if (__instance != Current || !DuelLab.Target || DuelLab.Finished)
            return true;
        __result = "interact_shoot".Translate(LocParam.Plural("amount", DuelLab.Ammo));
        return false;
    }
#endif

    internal static void Resolve(bool won)
    {
        ClearHoles();
#if RATLAB_TEST_ROOM
        RatLab.Advanced.DuelGun.Clear();
#else
        Current.BulletCountVar.Value = OriginalAmmo;
#endif
        _pickup.HoldableByChef = true;
        if (won)
        {
            // 单人试射只借原枪，奖励不消耗场上的实体子弹。
            _bonusLeft = RewardSize;
            if (_bonusLeft > 0)
            {
                Current.BulletCountVar.Value += _bonusLeft;
                Current.GetComponent<ReloadGunInteractable>().PlayLoadGunSoundClientRpc();
            }
            return;
        }
        var body = Exercises.Chef.CharacterController;
        var feet = DuelLab.Origin + Vector3.up * (body.center.y - body.height * .5f);
        PutDown(new Pose(feet + body.transform.forward * .55f + Vector3.up * .18f, Home.rotation));
    }

    // 原版拾取请求自身不检查能否控制。只拦这位厨师，陪练鼠仍可捡走掉落的枪。
    [HarmonyPrefix, HarmonyPatch(typeof(PickUpInteractable), nameof(PickUpInteractable.PickupServerRpc))]
    private static bool Grab(NetworkBehaviourReference player) =>
        !DuelLab.Stunned || !player.TryGet(out PlayerController actor) || actor != Exercises.Chef;

    // 练习房只有主机一个连接。左键内的射线、遮挡、扣弹和命中请求都同步完成。
    [HarmonyPrefix, HarmonyPatch(typeof(GunInteractable), nameof(GunInteractable.CompleteInstantInteraction))]
    private static bool BeforeShot(GunInteractable __instance, PlayerController po, out int __state)
    {
        __state = 0;
        if (__instance != Current)
            return true;
        if (po != Exercises.Chef || !po.CanControlCharacter() || po.HeldObject != _pickup || _pickup.HeldBy != po)
            return false;
#if RATLAB_TEST_ROOM
        if (!DuelLab.Finished)
        {
            DuelLab.Fire();
            return false;
        }
#else
        if (!DuelLab.Finished && (!DuelLab.Running || !DuelStage.Contains(GameCamera.instance.Cam.transform.position)))
            return false;
#endif
        if (Current.BulletCountVar.Value <= 0)
            return false;
        Physics.SyncTransforms();
        __state = Current.BulletCountVar.Value;
        _firing = true;
        return true;
    }

    [HarmonyFinalizer, HarmonyPatch(typeof(GunInteractable), nameof(GunInteractable.CompleteInstantInteraction))]
    private static void AfterShot(GunInteractable __instance, int __state)
    {
        if (__instance == Current)
        {
            _firing = false;
            // 回场后先用奖励弹。之后自行装入的普通弹不能在重练时倒扣。
            if (_bonusLeft > 0 && Current.BulletCountVar.Value < __state)
                _bonusLeft--;
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(RatController), nameof(RatController.KillMeServerRpc))]
    private static bool PracticeHit(RatController __instance)
    {
        if (!_firing)
            return true;
        if (__instance == DuelLab.Target)
            DuelLab.Hit();
        return false;
    }

    // 拿枪和击中原本会解锁帽子、成就并写入击杀统计。训练射击不发这些请求。
    [HarmonyPrefix, HarmonyPatch(typeof(GunInteractable), nameof(GunInteractable.Update))]
    private static void PracticePickup(GunInteractable __instance, ref PlayerController ___lastHeldBy)
    {
        if (__instance == Current && _pickup)
            ___lastHeldBy = _pickup.HeldBy;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockHatServerRpc))]
    private static bool AllowHat() => !_firing;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UnlockSteamAchievementForClientRpc))]
    private static bool AllowAchievement() => !_firing;

    [HarmonyPrefix, HarmonyPatch(typeof(GameManager), nameof(GameManager.UpdateScoreDataChefServerRpc))]
    private static bool AllowScore(ScoreDataField_Chef field) => !_firing || field != ScoreDataField_Chef.RatsShot;

    private static void PutDown(Pose at)
    {
        var holder = _pickup.HeldBy;
        if (holder && holder.HeldObject == _pickup)
            _pickup.Drop(holder);
        if (_pickup.HeldBy || !_pickup.IsOwner)
            return;
        var chef = Exercises.Chef;
        if (chef)
        {
            chef.PossibleInteractables.Remove(Current);
            chef.PossibleInteractables.Remove(_pickup);
            chef.LastInteractedInteractables.Remove(Current);
            chef.LastInteractedInteractables.Remove(_pickup);
        }
        var body = _pickup.GetComponent<Rigidbody>();
        if (!body.isKinematic)
            body.linearVelocity = body.angularVelocity = Vector3.zero;
        body.position = at.position;
        body.rotation = at.rotation;
        var sync = _pickup.GetComponent<NetworkTransform>();
        if (sync.CanCommitToTransform)
            sync.Teleport(at.position, at.rotation, _pickup.transform.localScale);
        Physics.SyncTransforms();
    }

    private static IEnumerable<NetworkObject> Holes()
    {
        uint hash = PrefabManager.instance.BulletHolePrefab.GetComponent<NetworkObject>().PrefabIdHash;
        foreach (var obj in Current.NetworkManager.SpawnManager.SpawnedObjects.Values)
            if (obj && obj.PrefabIdHash == hash)
                yield return obj;
    }

    private static void ClearHoles()
    {
        // 单机课中只有这一把枪会打出新弹孔，保留上课前餐厅里已有的弹孔。
        foreach (var hole in new List<NetworkObject>(Holes()))
            if (!ExistingHoles.Contains(hole))
                hole.Despawn();
    }

    internal static void Restore()
    {
        if (Current && Current.IsSpawned && Current.IsServer)
        {
#if !RATLAB_TEST_ROOM
            if (!DuelLab.Finished)
                Current.BulletCountVar.Value = OriginalAmmo;
#endif
            if (_bonusLeft > 0 && Current.BulletCountVar.Value > 0)
                Current.BulletCountVar.Value -= Math.Min(_bonusLeft, Current.BulletCountVar.Value);
            _pickup.HoldableByChef = true;
            PutDown(Home);
            _pickup.LastHeldBy = _lastHolder;
            ClearHoles();
        }
        ExistingHoles.Clear();
        _firing = false;
        _bonusLeft = 0;
        _lastHolder = null;
        _pickup = null;
        Current = null;
    }
}
