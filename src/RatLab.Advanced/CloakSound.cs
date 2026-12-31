using UnityEngine;

namespace RatLab.Advanced;

/// <summary>各端按服务器时间在厨师身边播放两声渐隐、三声渐显的提示铃。</summary>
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

        double elapsed = chef.NetworkManager.ServerTime.Time - frame.CloakAt;
        if (!CloakRules.TakeBeat(frame.Cloak, elapsed, Phantom.EnterSeconds, Phantom.ExitSeconds, ref _played))
            return;
        // 只借用普通铃声。定位播放沿用原版距离衰减和遮挡，不触发任务、警报或震动。
        var bell = Object.FindAnyObjectByType<BellInteractable>(FindObjectsInactive.Include);
        if (bell && !bell.BellSound.IsNull)
            bell.BellSound.Play(chef.CharacterController.transform.position);
    }
}
