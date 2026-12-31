using RatLab.API;

namespace RatLab.Advanced;

/// <summary>百变鼠没有自己的技能，只保留一个会换招的席位。</summary>
internal static class Wildcard
{
    internal static readonly TextTable Text = new(typeof(Wildcard), "wildcard");
    internal static readonly RoleNumber Rotation = new("rotation", initial: 30, min: 10, max: 90);

    [BuiltInRole]
    internal static RoleInfo Info => new("wildcard", Text)
    {
        Duty = RoleDuty.Ranger,
        Passive = true,
        Numbers = new[] { Rotation }
    };
}
