using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>幽影：越慢越淡，按趴下键静步。身体编号随状态帧发给全员，各端自己算淡到多少。</summary>
internal static class Wisp
{
    internal static readonly TextTable Text = new(typeof(Wisp), "wisp");
    // 站定时的可见度，百分比。
    internal static readonly RoleNumber Resting = new("opacity", initial: 10, min: 0, max: 60);

    [BuiltInRole]
    internal static RoleInfo Info => new("wisp", Text)
    {
        Duty = RoleDuty.Ranger,
        Passive = true,
        Numbers = new[] { Resting },
        // 读条只是更显眼，躲起来或穿洞时才整个显形，和 Opacity 里的判断一致。
        AllowWhile = Situation.Busy,
        BlockWhile = Situation.Tunnel | Situation.Covered,
        View = () => new WispView()
    };

    private static RatController _body;
    private static float _opacity, _at, _stillAt;
    private static uint _epoch;

#if RATLAB_PRACTICE
    internal static void Observe(Interactable action) => InteractionTimer.Observe(action);
#endif

    internal static bool Reading(RatController rat) => Progress(rat).HasValue;

    // 开始长按的当帧，原生交互可能比 InteractionTimer 先看到读条。按键仍由 QuietStep 处理。
    internal static bool CanShowStep(RatController rat) => rat && GameCamera.instance && rat.CanControlCharacter() &&
        !SelfCare.Active && !rat.GetCurrentInteractable() && !Reading(rat) && RatStatus.CanLocate(rat);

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
        float resting = RoleRuntime.Number(Job.Wisp, Resting) / 100f;
        float target = WispRules.Opacity(strength, WispRules.Standing(now - _stillAt, resting));
        _opacity = reveal || fresh ? target : WispRules.Step(_opacity, target, now - _at, resting);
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

internal sealed class WispView : RoleView
{
    private (int Percent, string Label) _shown;

    // 和厨师看到的鼠身是同一个值。
    private float Seen => Wisp.Opacity(Rat);

    protected override float? Fill() => Rat ? Seen : null;
    protected override bool Glow() => Rat && Seen < 1f;

    protected override string Status()
    {
        if (!Rat)
            return null;
        int percent = Mathf.RoundToInt(Seen * 100f);
        if (_shown.Label == null || _shown.Percent != percent)
            _shown = (percent, Wisp.Text.Format("wisp.visibility", percent));
        return _shown.Label;
    }

    protected override string Hint()
    {
        if (!Wisp.CanShowStep(Rat))
            return null;
        if (QuietStep.On(Rat))
            return "wisp.quiet";
        return Rat.HeldObject ? "wisp.item" : null;
    }
}
