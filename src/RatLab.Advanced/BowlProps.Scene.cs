using System.Linq;
using HarmonyLib;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

internal static partial class BowlProps
{
    private const float Diameter = .50f;
    private static readonly Vector3[] Anchors = new Vector3[3];

    internal static Vector3 RatFoot(RatController rat, int slot) => DuelView.Spawn(rat, BowlStage.Point(slot));

    internal static bool Build(ChefController chef, RatController rat)
    {
        if (!chef || !rat || !chef.IsServer || !rat.IsServer || !chef.IsSpawned || !rat.IsSpawned ||
            chef.NetworkManager != rat.NetworkManager || !BowlStage.Root || !Round.Active)
            return false;
        Clear();
        var source = chef.NetworkManager.NetworkConfig.Prefabs.Prefabs.FirstOrDefault(entry =>
            entry.Prefab && entry.Prefab.TryGetComponent<PickUpInteractable>(out var pickup) &&
            pickup.ItemId == "bowl" && pickup.HoldableByChef && pickup.GetComponent<RatEnterable>() &&
            pickup.GetComponent<Rigidbody>());
        if (source == null)
            return false;

        bool ready = false;
        try
        {
            _chef = chef;
            _rat = rat;
            var prefab = source.Prefab.GetComponent<RatEnterable>();
            var rotation = Quaternion.Euler(prefab.EnteredEulerAngles);
            for (int slot = 1; slot <= Slots.Length; slot++)
            {
                var bowl = Object.Instantiate(prefab, BowlStage.Point(slot), rotation);
                try
                {
                    if (!Fit(bowl, slot))
                        return false;
                    // 断线时由本场收尾统一退碗，避免 NGO 在移除控制者时先销毁这只碗。
                    bowl.NetworkObject.DontDestroyWithOwner = true;
                    bowl.NetworkObject.Spawn(destroyWithScene: true);
                    if (!bowl.IsSpawned || !Item(slot).IsSpawned || Item(slot).HeldBy || bowl.EnteredBy)
                        return false;
                    bowl.GetComponent<Rigidbody>().interpolation = RigidbodyInterpolation.None;
                }
                finally
                {
                    if (bowl && !bowl.IsSpawned)
                        Object.Destroy(bowl.gameObject);
                }
            }
            Physics.SyncTransforms();
            ready = true;
            return true;
        }
        finally
        {
            if (!ready)
                Clear();
        }
    }

    // 进场通知和原版生成可能先后抵达。只能按三个指定编号绑定，不能借用餐厅里的碗。
    internal static bool Sync(ulong first, ulong second, ulong third)
    {
        var game = GameManager.instance;
        if (!game || !BowlStage.Root || first == second || first == third || second == third)
            return false;
        var spawns = game.NetworkManager.SpawnManager;
        if (spawns == null)
            return false;
        for (int slot = 1; slot <= Slots.Length; slot++)
        {
            ulong id = slot == 1 ? first : slot == 2 ? second : third;
            var current = At(slot);
            if (current && current.IsSpawned && current.NetworkObjectId == id)
                continue;
            if (game.IsHost || !spawns.SpawnedObjects.TryGetValue(id, out var obj) || !obj || !obj.IsSpawned ||
                !obj.TryGetComponent<RatEnterable>(out var bowl) || !bowl.IsSpawned ||
                !NearTable(bowl) || !Fit(bowl, slot))
                return false;
        }
        return true;
    }

    private static bool NearTable(RatEnterable bowl) =>
        (bowl.transform.position - BowlStage.Point(2)).sqrMagnitude < 2f * 2f;

    // EnteredObject、HeldObject 在原版对全员同步。旁观客机没有备餐间地板，但也需要解析实物。
    [HarmonyPostfix, HarmonyPatch(typeof(RatEnterable), nameof(RatEnterable.OnNetworkSpawn))]
    private static void Spawned(RatEnterable __instance)
    {
        if (!__instance.IsServer && NearTable(__instance) &&
            __instance.TryGetComponent<PickUpInteractable>(out var item) && item.ItemId == "bowl")
            Freeze(__instance);
    }

    private static BoxCollider Freeze(RatEnterable bowl)
    {
        var body = bowl.GetComponent<Rigidbody>();
        var box = bowl.GetComponentInChildren<BoxCollider>();
        if (!body || !box || !box.enabled || box.isTrigger || box.attachedRigidbody != body)
            return null;
        // 原碗是实心盒碰撞。鼠可进入，厨师的原生拾取射线仍打到它。
        box.excludeLayers = LayerMask.GetMask("Rat", "Ghost");
        body.useGravity = false;
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.interpolation = RigidbodyInterpolation.None;
        return box;
    }

    private static bool Fit(RatEnterable bowl, int slot)
    {
        var item = bowl.GetComponent<PickUpInteractable>();
        if (!item || item.ItemId != "bowl" || !item.HoldableByChef)
            return false;
        var box = Freeze(bowl);
        if (!box)
            return false;
        // 客机刚收到了生成时的缩放，先让碰撞体跟上 Transform，再按实际直径校准。
        if (bowl.IsSpawned)
            Physics.SyncTransforms();
        var size = box.bounds.size;
        float width = Mathf.Max(size.x, size.z);
        if (!(width > 0))
            return false;
        bowl.transform.localScale *= Diameter / width;
        Physics.SyncTransforms();
        var bounds = box.bounds;
        var bottom = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        var anchor = BowlStage.Point(slot) + (bowl.transform.position - bottom);
        Anchors[slot - 1] = anchor;
        Slots[slot - 1] = (bowl, item);
        if (!bowl.IsSpawned)
        {
            bowl.transform.position = anchor;
            box.attachedRigidbody.position = anchor;
        }
        return true;
    }

    // HoldOffset 不是 NetworkVariable。两端用同一碗底和鼠胶囊计算，不能拿尚在餐厅的远端模型校准。
    private static void Align(RatController rat, int slot) =>
        At(slot).HoldOffset = Anchors[slot - 1] - RatFoot(rat, slot);

    [HarmonyPrefix, HarmonyPatch(typeof(RatEnterable), nameof(RatEnterable.LateUpdate))]
    private static bool Follow(RatEnterable __instance)
    {
        if (!__instance.IsOwner || !__instance.EnteredBy)
            return true;
        for (int slot = 1; slot <= Slots.Length; slot++)
        {
            if (__instance != At(slot))
                continue;
            var rat = __instance.EnteredBy;
            if (!rat.IsSpawned || !rat.CharacterController || !rat.CharacterController.enabled || !rat.AllVisuals ||
                rat.EnteredObject != __instance || rat.OwnerClientId != __instance.OwnerClientId ||
                !BowlStage.Contains(rat.CharacterController.transform.position) || !BowlStage.Contains(rat.AllVisuals.position))
                return false;
            Align(rat, slot);
            return true;
        }
        // 碗的物权有可能早于进场通知到达，退场则相反。不能把场地碗拖回餐厅。
        return !NearTable(__instance);
    }

    private static bool InReach(ChefController chef, PickUpInteractable item)
    {
        Physics.SyncTransforms();
        var box = item.GetComponentInChildren<BoxCollider>();
        return box && box.enabled && !box.isTrigger &&
            CloakGuard.InReach(chef, box.bounds.center, box.bounds.extents.magnitude);
    }

    private static void Despawn(RatEnterable bowl) => bowl.NetworkObject.Despawn();
}
