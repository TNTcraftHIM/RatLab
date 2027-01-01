using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using BepInEx;
using BepInEx.Configuration;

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
    // 本机给 Job 和 ChefStyle 用的编号，每次登记都不一样，不能传给别人。
    internal readonly int Index;
    internal readonly TextTable Words;
    internal readonly RoleSide Side;
    internal readonly RoleDuty Duty;
    internal readonly int MinRats;
    internal readonly bool Repeatable, Passive, OwnCooldown, SharesCooldown, Recruited;
    internal readonly RoleNumber Cooldown, Duration;
    internal readonly RoleReserve Reserve;
    internal readonly Situation AllowWhile, BlockWhile;
    internal readonly Func<RoleLogic> Logic;
    internal readonly Func<RoleView> View;
    internal readonly Action<RoleSignal> Received;
    // 房主能调的全部数值，冷却、持续时间和储备排在最前。设置页、配置文件和联机都按这个顺序。
    internal readonly IReadOnlyList<RoleNumber> Numbers;

    internal Role(BaseUnityPlugin plugin, string guid, int index, RoleInfo info)
    {
        Plugin = plugin;
        Guid = guid;
        Name = info.Name;
        Id = guid + "." + info.Name;
        Key = Hash(Id);
        Index = index;
        Words = info.Words;
        Side = info.Side;
        Duty = info.Duty;
        MinRats = info.MinRats;
        Repeatable = info.Repeatable;
        Recruited = info.Recruited;
        Passive = info.Passive;
        OwnCooldown = info.OwnCooldown;
        SharesCooldown = Shares(info);
        Cooldown = info.Cooldown;
        Duration = info.Duration;
        Reserve = info.Reserve;
        AllowWhile = info.AllowWhile;
        BlockWhile = info.BlockWhile;
        Logic = info.Logic;
        View = info.View;
        Received = info.Received;
        Numbers = List(info).ToArray();
    }

    // 只有房主那边的值会用到。值存在作者自己的配置文件里，节名是职业名，卸载后不在我们的文件里留东西。
    internal ConfigEntry<bool> Enabled { get; private set; }
    // 顺序同 Numbers，存的是除以 scale 之前的整数。
    internal ConfigEntry<int>[] Settings { get; private set; }

    internal void Bind(ConfigFile config) => config.BindOptions(file =>
    {
        if (!Recruited)
            Enabled = file.Bind(Name, "Enabled", true, new ConfigDescription(Words[Name]));
        Settings = Numbers.Select(number => file.Bind(Name, number.Key, number.Initial, new ConfigDescription(
            SettingLabel(number), new AcceptableValueRange<int>(number.Min, number.Max)))).ToArray();
    });

    private string SettingLabel(RoleNumber number)
    {
        string label = Words[Name + "." + number.Key];
        if (number.Scale == 1)
            return label;
        return TextTable.Language is "Chinese (Simplified)" or "Chinese (Traditional)"
            ? $"{label} · 游戏内数值 = 配置整数 ÷ {number.Scale}"
            : $"{label} · In-game value = config integer ÷ {number.Scale}";
    }

    // 厨师不填冷却就用房主调的通用冷却。策反来的内鬼报点也用这一份。被动和用储备的没有冷却可填。
    internal static bool Shares(RoleInfo info) =>
        (info.Side == RoleSide.Chef || info.Recruited) && info.Cooldown == null && !info.Passive && info.Reserve == null;

    internal static IEnumerable<RoleNumber> List(RoleInfo info) =>
        new[] { info.Cooldown, info.Duration, info.Reserve?.Seconds, info.Reserve?.Rest, info.Reserve?.Refill }
            .Where(number => number != null).Concat(info.Numbers ?? System.Array.Empty<RoleNumber>());

    // FNV-1a，64 位。偏移和质数是算法规定的常数，见 https://www.rfc-editor.org/rfc/rfc9923。
    internal static ulong Hash(string id)
    {
        ulong hash = 14695981039346656037;
        foreach (byte value in Encoding.UTF8.GetBytes(id))
            hash = unchecked((hash ^ value) * 1099511628211);
        return hash;
    }
}
