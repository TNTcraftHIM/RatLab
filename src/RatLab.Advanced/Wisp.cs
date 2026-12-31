using UnityEngine;

namespace RatLab.Advanced;

internal static class Wisp
{
    private static RatController _body;
    private static float _opacity, _at, _stillAt;
    private static uint _epoch;

#if RATLAB_PRACTICE
    internal static void Observe(Interactable action) => InteractionTimer.Observe(action);
#endif

    internal static bool Reading(RatController rat) => Progress(rat).HasValue;

    private static float? Progress(RatController rat)
    {
        float? progress = null;
        var timers = InteractionTimer.Active;
        for (int i = 0; i < timers.Count; i++)
            if (timers[i].InteractingPlayer == rat)
                progress = Mathf.Max(progress ?? 0f, timers[i].FillAmountVar.Value);
        return progress;
    }

    internal static void Reset() => _body = null;

    // 原版每步先加推力再乘阻力，稳定后每秒走 推力 × 阻力 ÷（1 − 阻力）米。现版本走路 1.2，冲刺 1.68。
    internal static float Pace(float thrust, float drag) => thrust * drag / (1f - drag);

    // 本人的提示和各端外观取同一份原版动画速度。叼的物品另有原生模型。
    internal static float Opacity(RatController rat)
    {
        bool reveal = !RatStatus.CanLocate(rat) || Shepherd.IsMole(Plugin.Seat(rat)) ||
            !(rat.IsServer ? RatStatus.CurrentBody(rat) : rat.ControllingClientIdVar.Value == rat.OwnerClientId);
        float strength = reveal ? 1f : WispRules.Strength(rat.SyncedVelocity.Value.magnitude,
            Pace(rat.Movement.SprintAcceleration, rat.Movement.Drag), Progress(rat));
        // 同帧重读不推进渐变。
        float now = Time.unscaledTime;
        bool fresh = _body != rat || _epoch != Session.Epoch;
        if (fresh || !WispRules.Still(strength))
            _stillAt = now;
        float target = WispRules.Opacity(strength, WispRules.Standing(now - _stillAt));
        _opacity = reveal || fresh ? target : WispRules.Step(_opacity, target, now - _at);
        _at = now;
        _body = rat;
        _epoch = Session.Epoch;
        return _opacity;
    }

    internal static RatController Target(in Frame state)
    {
        if (state.WispActorPlusOne == 0 || state.Phase != Phase.Match ||
            !GameManager.instance || !GameCamera.instance || !GameCanvas.instance)
            return null;
        var rat = Find(state.WispActorPlusOne - 1);
        // 原版按本机实际镜头判断，远端鼠自己的第一人称设置不影响旁人。
        return rat && !rat.InFirstPerson() ? rat : null;
    }

    private static RatController Find(ulong id)
    {
        if (_body && _body.IsSpawned && _body.NetworkObjectId == id)
            return _body;
        foreach (var candidate in GameManager.instance.RatControllers)
            if (candidate && candidate.IsSpawned && candidate.NetworkObjectId == id)
                return candidate;
        return null;
    }
}
