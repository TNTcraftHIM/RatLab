using UnityEngine;

namespace RatLab.Advanced;

/// <summary>各端按服务器时间播放进出隐身的重脚步。普通走路的动画事件仍由 BreathAudio 拦截。</summary>
internal static class CloakSound
{
    private static (ulong Actor, CloakPhase Phase, double At) _sequence;
    private static int _played;

    public static void Reset()
    {
        _sequence = default;
        _played = 0;
    }

    public static void Apply(Frame frame)
    {
        if (frame.Cloak is not (CloakPhase.Entering or CloakPhase.Leaving))
        {
            Reset();
            return;
        }

        var game = GameManager.instance;
        var chef = game ? Stealth.CurrentChef(game) : null;
        if (!chef || chef.NetworkObjectId != frame.CloakActor ||
            !chef.NetworkManager || chef.NetworkManager != game.NetworkManager)
            return;

        var sequence = (frame.CloakActor, frame.Cloak, frame.CloakAt);
        if (_sequence != sequence)
        {
            _sequence = sequence;
            _played = 0;
        }

        // 重复帧不重播，迟到的帧只响当前一拍，避免一次补响多声。
        double elapsed = chef.NetworkManager.ServerTime.Time - frame.CloakAt;
        if (elapsed < 0 || CloakRules.AtTime(frame.Cloak, elapsed) != frame.Cloak)
            return;
        // 与阶段切换使用相同的浮点余量，避免整拍到达时多等一帧。
        int beat = 1 + (int)((elapsed + 1e-6) / CloakRules.Beat);
        if (beat <= _played)
            return;
        _played = beat;
        // 站定、蹲下或趴下也要踏响。用脚底中心取地面材质，镜头距离衰减和厨师本人免震沿用原版。
        var bounds = chef.CharacterController.bounds;
        var point = bounds.center;
        point.y = bounds.min.y;
        if (GameCamera.instance)
            GameCamera.instance.FootstepShake(point);
        var feet = chef.GetComponentInChildren<FootstepPlayer>(true);
        if (!feet || feet.Sound.IsNull)
            return;
        var surface = game.GetSurfaceDataAtPosition(point);
        var occlusion = SoundOcclusionManager.GetOcclusion(point);
        Extensions.PlayOneShotWithParameters(feet.Sound, point, Vector3.zero,
            ("Surface", (float)surface.SurfaceType), ("Crouching", 0f),
            ("Occlusion", occlusion.Occlusion), ("Robot", chef.IsBotVar.Value ? 1f : 0f));
    }
}
