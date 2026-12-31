using RatLab.API;
using UnityEngine;

namespace RatLab.Advanced;

/// <summary>飞鼠：滑翔、爬墙和蹬墙。移动本体仍在 <see cref="Movement"/>，这里只登记数值和画面。</summary>
internal sealed class GliderView : RoleView
{
    protected override float? Fill() => Rat ? Rat.SprintAmountVar.Value : null;

    protected override bool Glow() => Rat && (Movement.Gliding || Movement.Climbing);

    protected override string Blocked()
    {
        if (!Rat)
            return null;
        if (Rat.HeldObject)
            return "blocked.hands";
        return Movement.NeedsLanding ? "blocked.land" : null;
    }

    protected override string Hint()
    {
        if (!Rat || Movement.NeedsLanding || Rat.IsStunnedOrDead() ||
            RoleRuntime.Blocked(RoleRuntime.Of(Job.Glider), Rat) != Situation.None)
            return null;
        if (Movement.Climbing)
            return "glide.climb";
        if (!Movement.Gliding)
            return "glide.ready";
        if (Movement.FastGlide)
            return "glide.fast";
        return Number(Glider.GlideSprint) > 0f ? "glide.sprint" : "glide.wall";
    }

    protected override string Status() => Rat ? Glider.Text.Format("meter.stamina", Mathf.CeilToInt(Rat.SprintAmountVar.Value * 100f)) : null;
}

internal static class Glider
{
    internal static readonly TextTable Text = new(typeof(Glider), "glider");
    internal static readonly RoleNumber GlideCost = new("glide-cost", initial: 18, min: 5, max: 100);
    internal static readonly RoleNumber GlideDescent = new("glide-drop", initial: 6, min: 3, max: 30, scale: 10);
    internal static readonly RoleNumber GlideSpeed = new("glide-speed", initial: 25, min: 0, max: 100);
    internal static readonly RoleNumber GlideSprint = new("glide-sprint", initial: 45, min: 0, max: 100);
    internal static readonly RoleNumber WallCost = new("kick-cost", initial: 25, min: 10, max: 60);

    [BuiltInRole]
    internal static RoleInfo Info => new("glider", Text)
    {
        Duty = RoleDuty.Ranger,
        Repeatable = true,
        Passive = true,
        Numbers = new[] { GlideCost, GlideDescent, GlideSpeed, GlideSprint, WallCost },
        BlockWhile = Situation.Tunnel | Situation.Covered | Situation.Carrying,
        View = () => new GliderView()
    };

    internal static float CostPerSecond => RoleRuntime.Number(Job.Glider, GlideCost) / 100f;
    internal static float DescentPerSecond => RoleRuntime.Number(Job.Glider, GlideDescent);
    internal static float SpeedPercent => RoleRuntime.Number(Job.Glider, GlideSpeed);
    internal static float SprintPercent => RoleRuntime.Number(Job.Glider, GlideSprint);
    internal static float WallCostFraction => RoleRuntime.Number(Job.Glider, WallCost) / 100f;
}
