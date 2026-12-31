using System;
using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

// 准星和按键时的镜头，本机查。
internal static class RoleAim
{
    // 和决斗、放逐用同一组会挡视线的层。
    private static readonly int Walls = LayerMask.GetMask("Default", "DontPush", "Cage", "SmellovisionHighlight");
    private static RaycastHit[] _hits = new RaycastHit[16];

    // 用屏幕上实际的镜头，第三人称时准星也指着同一处。
    internal static bool TryView(out Vector3 eye, out Vector3 aim)
    {
        var rig = GameCamera.instance;
        if (!rig || !rig.Cam || !rig.Cam.isActiveAndEnabled)
        {
            eye = aim = default;
            return false;
        }
        eye = rig.Cam.transform.position;
        aim = rig.Cam.transform.forward;
        return true;
    }

    internal static PlayerController Nearest(PlayerController me, float degrees, float metres, Func<PlayerController, bool> fits)
    {
        if (!me || !TryView(out var eye, out var aim))
            return null;
        PlayerController best = null;
        float narrowest = degrees;
        // 夹角按镜头算，距离按身体算。第三人称的镜头在身后，按镜头量会比 OnUse 里量的远一截。
        var here = me.CharacterController.transform.position;
        foreach (var player in GameManager.instance.AllPlayerControllers)
        {
            if (!player || player == me || !player.IsSpawned || !player.CharacterController)
                continue;
            var center = player.CharacterController.bounds.center;
            var line = center - eye;
            float angle = Vector3.Angle(aim, line);
            if (angle > narrowest || Vector3.Distance(here, player.CharacterController.transform.position) > metres ||
                (Round.SituationOf(player) & Situation.Away) != 0 || !fits(player) || !Visible(eye, line, player))
                continue;
            best = player;
            narrowest = angle;
        }
        return best;
    }

    // 玩家之间不互相挡，墙和关着的门挡。
    private static bool Visible(Vector3 eye, Vector3 line, PlayerController target)
    {
        int count = HitQuery.Cast(eye, line, ref _hits, line.magnitude, Walls, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (!_hits[i].collider.GetComponentInParent<PlayerController>())
                return false;
        return true;
    }
}
