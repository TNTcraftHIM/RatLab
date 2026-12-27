using UnityEngine;

namespace RatLab.Advanced;

/// <summary>钟声只在各端播放，既不操作任务钟，也不发送交互或警报。</summary>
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
        float duration = frame.Cloak == CloakPhase.Entering ? CloakRules.EnterSeconds : CloakRules.ExitSeconds;
        if (elapsed < 0 || elapsed >= duration)
            return;
        int beat = 1 + (int)(elapsed / CloakRules.Beat);
        if (beat <= _played)
            return;
        _played = beat;
        var bell = Object.FindAnyObjectByType<BellInteractable>();
        if (bell)
            bell.BellSound.Play(chef.CharacterController.transform.position);
    }
}
