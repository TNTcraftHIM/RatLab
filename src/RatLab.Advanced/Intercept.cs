using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>正面近身打断抓取。只影响一名空手厨师，沿用挣脱的禁抓和保护窗口。</summary>
internal static class Intercept
{
    public static bool Try(RatController rat)
    {
        var eye = rat.FirstPersonCameraPosition;
        var forward = Vector3.ProjectOnPlane(eye.forward, Vector3.up).normalized;
        var origin = rat.CharacterController.transform.position;
        ChefController target = null;
        float closest = Balance.InterceptRadius;
        foreach (var chef in GameManager.instance.ChefControllers)
        {
            if (!chef || !chef.IsSpawned || chef.IsHoldingItem || Jobs.EscapeLock(chef.OwnerClientId) > 0 ||
                Listening.CageDistance(chef) <= Listen.SafeRadius)
                continue;
            Vector3 point = chef.CharacterController.transform.position;
            Vector3 delta = Vector3.ProjectOnPlane(point - origin, Vector3.up);
            if (delta.magnitude > closest || Mathf.Abs(point.y - origin.y) > 1.8f ||
                Vector3.Dot(delta.normalized, forward) < .45f ||
                Physics.Linecast(origin, point, LayerMask.GetMask("Default", "Cage"), QueryTriggerInteraction.Ignore))
                continue;
            closest = delta.magnitude;
            target = chef;
        }
        if (!target)
            return false;
        Capture.BlockGrabs(target, Balance.GrabLockSeconds);
        return true;
    }
}
