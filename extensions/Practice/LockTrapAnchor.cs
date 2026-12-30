using System;
using UnityEngine;

namespace RatLab.Practice;

internal static class LockTrapAnchor
{
    private static readonly int Walls = LayerMask.GetMask("Default", "Cage", "DontPush");

    internal static bool TryAim(ChefController chef, out Pose pose)
    {
        pose = default;
        if (Room.Current != Course.LockTrap || !chef || !chef.IsControlled || !GameCamera.instance || !GameManager.instance)
            return false;
        var cage = GameManager.instance.RatCage;
        if (!cage || !cage.CageDoorInteractable || !cage.CageDoorInteractable.TryGetComponent<Collider>(out var door))
            return false;

        // 沿用 Placeable 的准星射线和距离。单独查门的触发盒，手里的原夹不遮挡，墙和笼身仍挡视线。
        var ray = GameCamera.instance.GetRay();
        if (!door.Raycast(ray, out var hit, 3f) ||
            Physics.Raycast(ray, hit.distance, Walls, QueryTriggerInteraction.Ignore))
            return false;

        // 原门向外转 47°。让夹子横立在门锁上方的固定横杆，底边高 .871 米，留出整扇门的行程。
        var frame = cage.transform;
        pose = new Pose(frame.position - frame.right * .59f + frame.up * .971f - frame.forward * .34f,
            Quaternion.LookRotation(-frame.forward, -frame.right));
        return true;
    }

    internal static Vector3? Preview(ChefController chef, Mousetrap trap, Func<Placeable, Vector3?> ground,
        out Quaternion? rotation)
    {
        rotation = null;
        if (trap != Exercises.PracticeTrap || !TryAim(chef, out var pose))
            return ground?.Invoke(trap.Placeable);
        rotation = pose.rotation;
        return LockTrap.CanMount ? pose.position : null;
    }
}
