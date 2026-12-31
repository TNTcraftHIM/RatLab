using System;
using System.Collections.Generic;
using System.Text;
using BepInEx;

namespace RatLab.API;

// 登记成功的一个职业，是 RoleInfo 的定稿副本。运行、联机和设置页都从这里读，外部作者拿不到它。
internal sealed class Role
{
    internal readonly BaseUnityPlugin Plugin;
    internal readonly string Guid, Name;
    // 「插件 GUID.名字」。插件之间不会撞名。
    internal readonly string Id;
    // 联机时代替 Id 的 64 位散列。0 留给「没有职业」。
    internal readonly ulong Key;
    internal readonly TextTable Words;
    internal readonly RoleSide Side;
    internal readonly RoleDuty Duty;
    internal readonly int MinRats;
    internal readonly bool Repeatable, Passive, OwnCooldown;
    internal readonly RoleNumber Cooldown, Duration;
    internal readonly RoleReserve Reserve;
    internal readonly Situation AllowWhile, BlockWhile;
    internal readonly Func<RoleLogic> Logic;
    internal readonly Func<RoleView> View;
    internal readonly Action<RoleSignal> Received;
    // 房主能调的全部数值，冷却、持续时间和储备排在最前。设置页、配置文件和联机都按这个顺序。
    internal readonly IReadOnlyList<RoleNumber> Numbers;

    internal Role(BaseUnityPlugin plugin, string guid, RoleInfo info)
    {
        Plugin = plugin;
        Guid = guid;
        Name = info.Name;
        Id = guid + "." + info.Name;
        Key = Hash(Id);
        Words = info.Words;
        Side = info.Side;
        Duty = info.Duty;
        MinRats = info.MinRats;
        Repeatable = info.Repeatable;
        Passive = info.Passive;
        OwnCooldown = info.OwnCooldown;
        Cooldown = info.Cooldown;
        Duration = info.Duration;
        Reserve = info.Reserve;
        AllowWhile = info.AllowWhile;
        BlockWhile = info.BlockWhile;
        Logic = info.Logic;
        View = info.View;
        Received = info.Received;
        var numbers = new List<RoleNumber>();
        foreach (var number in new[] { Cooldown, Duration, Reserve?.Seconds, Reserve?.Rest, Reserve?.Refill })
            if (number != null)
                numbers.Add(number);
        numbers.AddRange(info.Numbers);
        Numbers = numbers;
    }

    // FNV-1a，64 位。偏移和质数是算法规定的常数，见 https://www.rfc-editor.org/rfc/rfc9923。
    internal static ulong Hash(string id)
    {
        ulong hash = 14695981039346656037;
        foreach (byte value in Encoding.UTF8.GetBytes(id))
            hash = unchecked((hash ^ value) * 1099511628211);
        return hash;
    }
}
