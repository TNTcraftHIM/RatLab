using UnityEngine;

namespace RatLab.Advanced;

internal static class BowlingPoison
{
    public static bool Ready(PickUpInteractable item) =>
        item is RatPoison poison && poison && poison.IsSpawned && poison.UsesLeftVar.Value > 0 &&
        poison.TryGetComponent<Rigidbody>(out _);

    public static bool Throw(ChefController chef, PickUpInteractable item, Vector3 velocity)
    {
        if (!chef || !chef.IsServer || !chef.IsSpawned || !Ready(item) || !item.IsServer ||
            chef.HeldObject != item || item.HeldBy != chef || item.OwnerClientId != chef.OwnerClientId ||
            !item.CanBeInteractedBy(chef) || velocity.sqrMagnitude is not (> 0f and < float.PositiveInfinity))
            return false;

        // 原版 Drop 清空双方的持有关系、归还物权并将速度归零，必须等脱手后再施加速度。
        var body = item.GetComponent<Rigidbody>();
        item.Drop(chef);
        if (chef.HeldObject || item.HeldBy || !item.IsOwner || body.isKinematic)
            return false;

        body.linearVelocity = velocity;
        return true;
    }

    public static bool Hit(PickUpInteractable item, RatController target)
    {
        if (!Ready(item) || !item.IsServer || !item.IsOwner || item.HeldBy ||
            !RatStatus.CanLocate(target) || !target.IsServer)
            return false;

        // 调用方已结束这次飞行。命中才扣一次，落空可捡回。原版仅在鼠的拥有端设置中毒状态。
        ((RatPoison)item).UsesLeftVar.Value--;
        target.PoisonMeClientRpc();
        return true;
    }
}
