using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>欺诈师：放出跟着自己动的假鼠，碗下放假碗，同时冲刺变快。</summary>
internal sealed class Trickster : RoleLogic
{
    internal static readonly TextTable Text = new(typeof(Trickster), "trickster");
    // 默认值和范围见 docs/design.md 的可调数值表。
    private static readonly RoleNumber Decoy = new("decoy", initial: 30, min: 5, max: 100, scale: 10);
    internal static readonly RoleNumber Acceleration = new("acceleration", initial: 35, min: 5, max: 100);

    [BuiltInRole]
    internal static RoleInfo Info => new("trickster", Text)
    {
        Duty = RoleDuty.Vanguard,
        Repeatable = true,
        Cooldown = new RoleNumber("cooldown", initial: 30, min: 5, max: 120),
        Duration = new RoleNumber("boost", initial: 3, min: 1, max: 10),
        Numbers = new[] { Decoy, Acceleration },
        AllowWhile = Situation.Busy,
        // 假鼠手里是空的，也只会贴地走。
        BlockWhile = Situation.Tunnel | Situation.Carrying | Situation.Airborne,
        Logic = () => new Trickster(),
        View = () => new TricksterView()
    };

    // 假身在每台电脑上各自到点消失。本局数值开局就发给了全员，都读那一份。
    internal static float DecoySeconds => RoleRuntime.Number(Job.Trickster, Decoy);

    protected override bool OnUse(in RoleUse use)
    {
        if (!RatStatus.CanDecoy(Rat))
            return false;
        if (FieldEffects.TryDecoy(Rat, Heading(Rat, use.Aim), out bool blocked))
            return true;
        if (blocked)
            Refuse("trickster.no-room");
        return false;
    }

    // 队形朝着鼠身的正前方。快速转身时，房主这边的客机鼠会慢半拍，改用按下那一刻的镜头。
    // 躲在碗下时镜头绕着碗转，和鼠身的朝向无关。
    private static float Heading(RatController rat, Vector3 aim) => rat.IsOwner || !rat.InFirstPersonVar.Value
        ? rat.FirstPersonCameraPosition.eulerAngles.y : Mathf.Atan2(aim.x, aim.z) * Mathf.Rad2Deg;
}

internal sealed class TricksterView : RoleView
{
    // 叼着东西、钻进洞口或离开碗的那一刻就不再加速。
    private bool Faster => Active && Rat && !Rat.HeldObject && RatStatus.CanDecoy(Rat);

    // 只加在原版的冲刺上，体力照扣。力竭后按住冲刺也不加。
    protected override void OnTick() => Boost = Faster && Rat.IsSprinting && Rat.SprintAmountVar.Value > 0f
        ? Number(Trickster.Acceleration) / 100f : 0f;

    protected override string Blocked() =>
        Rat && Rat.EnteredObject && !RatStatus.CanDecoy(Rat) ? "trickster.hidden" : null;

    protected override string Hint() => Active ? Faster ? "trickster.active" : null :
        Wait > 0f || !Rat ? null : Rat.EnteredObject ? "trickster.bowl" : "trickster.ready";

    protected override string Status() => Active || Wait > 0f || !Rat ? null :
        Trickster.Text[Rat.EnteredObject ? "trickster.action-bowl" : "trickster.action"];
}
