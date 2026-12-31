using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace RatLab;

// 职业搬到职业接口以后，开关和数值换了配置节，数值也跟在 Numbers 消息的后一段里发。
// 探针都按枚举里的名字从这里问，再搬一个职业不用改读法。
internal static class RoleBook
{
    private static ConfigFile Config => Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
    private static Type Find(string plugin, string name) =>
        Chainloader.PluginInfos["ratlab." + plugin].Instance.GetType().Assembly.GetType(name, true);

    internal static bool Ported(string role) => Config.TryGetEntry<bool>(role.ToLowerInvariant(), "Enabled", out _);

    internal static ConfigEntry<bool> Switch(string role)
    {
        if (Config.TryGetEntry<bool>(role.ToLowerInvariant(), "Enabled", out var entry) ||
            Config.TryGetEntry("Rats", role, out entry) || Config.TryGetEntry("Chef", role, out entry))
            return entry;
        throw new InvalidOperationException("No switch for " + role);
    }

    // 登记职业的一项数值，存的是除以显示倍率之前的整数。
    internal static ConfigEntry<int> Number(string role, string key) =>
        Config.TryGetEntry<int>(role.ToLowerInvariant(), key, out var entry) ? entry :
            throw new InvalidOperationException($"No setting for {role} {key}");

    // 本局每个登记职业的数值，按名字排。房主这边抄自设置，客机这边来自 Numbers 消息。没开的职业不在里面。
    internal static string Sheets()
    {
        var sheetFor = AccessTools.Method(Find("advanced", "RatLab.Advanced.RoleRuntime"), "SheetFor");
        var all = (IEnumerable)Find("api", "RatLab.API.Roles").GetProperty("All",
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).GetValue(null);
        return Join(from object role in all
                    let sheet = sheetFor.Invoke(null, new[] { role })
                    where sheet != null
                    select new KeyValuePair<string, int[]>((string)AccessTools.Field(role.GetType(), "Name").GetValue(role),
                        (int[])AccessTools.Field(sheet.GetType(), "_values").GetValue(sheet)));
    }

    internal static string Join(IEnumerable<KeyValuePair<string, int[]>> roles) => string.Join(",", roles
        .OrderBy(role => role.Key, StringComparer.Ordinal).Select(role => $"{role.Key}:{string.Join("/", role.Value)}"));

    // 自带职业的参数，还没搬的从这里读。搬走的留在原位，永远是默认值。
    internal static string Tuning() => string.Join("/", Find("advanced", "RatLab.Advanced.Tuning")
        .GetFields(BindingFlags.Public | BindingFlags.Instance).Select(field => field.GetValue(Current("Current"))));

    internal static byte Skill(string field) => Read("Current", field);
    internal static byte SkillDefault(string field) => Read("Defaults", field);

    private static byte Read(string set, string field) => (byte)Find("advanced", "RatLab.Advanced.Tuning").GetField(field).GetValue(Current(set));
    private static object Current(string set)
    {
        var type = Find("advanced", "RatLab.Advanced.Tuning");
        return type.GetProperty(set)?.GetValue(null) ?? type.GetField(set).GetValue(null);
    }
}
