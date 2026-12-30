using UnityEngine;

namespace RatLab.Advanced;

// 客机在两份房主状态之间只播一次。房主拒绝这枪时，下一份同余弹状态也允许重试。
internal static class DuelFlash
{
    private static bool _played;

    internal static void Clear() => _played = false;

    internal static void Play(GunInteractable gun, ChefController chef, DuelRequest request,
        ref float muzzleTime, Material trail)
    {
        if (_played || !Session.Roles || !request.Valid || !gun.IsOwner ||
            gun.NetworkManager.ServerTime.Time >= request.Until)
            return;
        var origin = new Vector3(request.X, request.Y, request.Z);
        if (!DuelStage.Contains(origin))
            return;

        // 只画准星到遮挡物的弹线。命中、扣弹和回场均等房主裁决。
        DuelAim.Hit(origin, new Vector3(request.Dx, request.Dy, request.Dz), chef, out var point);
        _played = true;
        var front = gun.GunFront.position;
        muzzleTime = .05f;
        gun.MuzzleflashTransform.localScale = Vector3.one;
        gun.MuzzleflashLight.intensity = 30f;
        gun.GunTrailRenderer.SetPosition(0, front);
        gun.GunTrailRenderer.SetPosition(1, point);
        var color = trail.color;
        color.a = 1f;
        trail.color = color;
        GameCamera.instance.Screenshake = .3f;
        gun.ShootSound.Play(front);
    }
}
