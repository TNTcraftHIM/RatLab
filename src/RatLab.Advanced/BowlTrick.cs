using UnityEngine;

namespace RatLab.Advanced;

internal static class BowlTrick
{
    public static bool IsUnderBowl(RatController rat) =>
        rat && rat.IsSpawned && OccupiedBy(rat.EnteredObject, rat, out _);

    private static bool OccupiedBy(RatEnterable bowl, RatController rat, out PickUpInteractable pickup)
    {
        pickup = null;
        return bowl && bowl.IsSpawned && bowl.isActiveAndEnabled && bowl.EnteredBy == rat &&
            bowl.OwnerClientId == rat.OwnerClientId && bowl.TryGetComponent(out pickup) &&
            pickup.ItemId == "bowl" && pickup.IsSpawned && pickup.isActiveAndEnabled && !pickup.HeldBy;
    }

    public static bool TryUse(RatController rat)
    {
        if (!rat || !rat.IsHost || !rat.IsSpawned || rat.ControllingClientIdVar.Value != rat.OwnerClientId ||
            rat.IsStunnedOrDead() || rat.IsHeldByChef || rat.HeldObject || !rat.IsGroundedVar.Value ||
            rat.MovementStateVar.Value != RatController.RatMovementState.Normal ||
            rat.GetCurrentTeleport() || rat.TeleporterFadeProgress > .05f || rat.GetCurrentDeathZone())
            return false;

        var bowl = rat.EnteredObject;
        if (!OccupiedBy(bowl, rat, out var pickup) || !bowl.TryGetComponent(out Rigidbody body) ||
            !body.detectCollisions || (bowl.IsOwner && body.isKinematic))
            return false;

        // 刚入碗或传送后，物权可能已移交而碗还没跟上。不隔空推碗。
        var offset = bowl.transform.position - (rat.AllVisuals.position + bowl.HoldOffset);
        var velocity = rat.SyncedVelocity.Value;
        if (!(offset.sqrMagnitude <= 1f) || !BowlRules.TrySlide(velocity.x, velocity.z, out float x, out float z) ||
            !ClearPath(body, pickup, new Vector3(x, 0f, z)))
            return false;

        // 原版房主同步清除双方占用并收回物权。成功离碗即计费，错过这次写入就不再补推。
        bowl.LetRatLeaveServerRpc();
        if (rat.EnteredObject == bowl)
            return false;
        if (bowl && bowl.IsSpawned && bowl.IsOwner && !bowl.EnteredBy && pickup && !pickup.HeldBy &&
            body && !body.isKinematic && body.detectCollisions)
            body.linearVelocity = new Vector3(x, body.linearVelocity.y, z);
        return true;
    }

    private static bool ClearPath(Rigidbody body, PickUpInteractable pickup, Vector3 slide)
    {
        // 原版夹子和可搬任务物都有 PickUpInteractable。保留墙壁、桌腿与碗的正常碰撞。
        var start = body.worldCenterOfMass;
        var end = start + slide.normalized * 1.25f;
        foreach (var hit in Physics.OverlapCapsule(start, end, Mathf.Max(.15f, pickup.HoldRadius * 2f),
            Physics.AllLayers, QueryTriggerInteraction.Collide))
        {
            var other = hit.GetComponentInParent<PickUpInteractable>();
            if (other && other != pickup)
                return false;
        }
        return true;
    }
}
