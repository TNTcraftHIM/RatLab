using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace RatLab;

// 职业搬到职业接口以后，开关和数值由 Roles.All 登记，数值也跟在 Numbers 消息的后一段里发。
// 探针先查 Roles.All，只对尚未迁移的旧职业回退到 [Rats]/[Chef] 与 Tuning。
internal static class RoleBook
{
    private static ConfigFile Config => Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
    private static Type Find(string plugin, string name) =>
        Chainloader.PluginInfos["ratlab." + plugin].Instance.GetType().Assembly.GetType(name, true);

    private static IEnumerable AllRoles() => (IEnumerable)Find("api", "RatLab.API.Roles").GetProperty("All",
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);

    private static object FindRole(string role)
    {
        foreach (object entry in AllRoles())
        {
            var type = entry.GetType();
            if ((string)AccessTools.Field(type, "Guid").GetValue(entry) == "ratlab.advanced" &&
                string.Equals((string)AccessTools.Field(type, "Name").GetValue(entry), role, StringComparison.OrdinalIgnoreCase))
                return entry;
        }
        return null;
    }

    internal static bool Ported(string role) => FindRole(role) != null;

    internal static string NameOf(ulong key)
    {
        foreach (object entry in AllRoles())
        {
            var type = entry.GetType();
            if ((ulong)AccessTools.Field(type, "Key").GetValue(entry) == key)
                return (string)AccessTools.Field(type, "Name").GetValue(entry);
        }
        return null;
    }

    internal static ConfigEntry<bool> Switch(string role)
    {
        if (FindRole(role) is { } registered)
            return (ConfigEntry<bool>)AccessTools.Property(registered.GetType(), "Enabled").GetValue(registered) ??
                throw new InvalidOperationException("No switch for " + role);
        // 仅对尚未迁移的旧职业（Puppeteer、Medium、Gunslinger）回退到 [Rats]/[Chef]。
        if (Config.TryGetEntry("Rats", role, out ConfigEntry<bool> entry) || Config.TryGetEntry("Chef", role, out entry))
            return entry;
        throw new InvalidOperationException("No switch for " + role);
    }

    // 登记职业的一项数值，存的是除以显示倍率之前的整数。
    internal static ConfigEntry<int> Number(string role, string key)
    {
        var registered = FindRole(role) ?? throw new InvalidOperationException($"Role {role} is not registered");
        var numbers = (IList)AccessTools.Field(registered.GetType(), "Numbers").GetValue(registered);
        var settings = (ConfigEntry<int>[])AccessTools.Property(registered.GetType(), "Settings").GetValue(registered);
        for (int i = 0; i < numbers.Count; i++)
            if (string.Equals((string)AccessTools.Property(numbers[i].GetType(), "Key").GetValue(numbers[i]), key, StringComparison.Ordinal))
                return settings[i];
        throw new InvalidOperationException($"No setting for {role} {key}");
    }

    // 本局每个登记职业的数值，按名字排。房主这边抄自设置，客机这边来自 Numbers 消息。没开的职业不在里面。
    internal static string Sheets()
    {
        var sheetFor = AccessTools.Method(Find("advanced", "RatLab.Advanced.RoleRuntime"), "SheetFor");
        return Join(from object role in AllRoles()
                    let sheet = sheetFor.Invoke(null, new[] { role })
                    where sheet != null
                    select new KeyValuePair<string, int[]>((string)AccessTools.Field(role.GetType(), "Name").GetValue(role),
                        (int[])AccessTools.Field(sheet.GetType(), "_values").GetValue(sheet)));
    }

    internal static string Join(IEnumerable<KeyValuePair<string, int[]>> roles) => string.Join(",", roles
        .OrderBy(role => role.Key, StringComparer.Ordinal).Select(role => $"{role.Key}:{string.Join("/", role.Value)}"));

    // 尚未迁移的自带职业参数快照。
    internal static string Tuning() => string.Join("/", Find("advanced", "RatLab.Advanced.Tuning")
        .GetFields(BindingFlags.Public | BindingFlags.Instance).Select(field => field.GetValue(Current("Current"))));

    internal static byte Skill(string field) => Read("Current", field);
    internal static byte SkillDefault(string field) => Read("Defaults", field);

    private static byte Read(string set, string field)
    {
        var info = Find("advanced", "RatLab.Advanced.Tuning").GetField(field)
            ?? throw new InvalidOperationException("Missing Tuning field " + field);
        return (byte)info.GetValue(Current(set));
    }

    private static object Current(string set)
    {
        var type = Find("advanced", "RatLab.Advanced.Tuning");
        return type.GetProperty(set)?.GetValue(null) ?? type.GetField(set).GetValue(null);
    }
}
