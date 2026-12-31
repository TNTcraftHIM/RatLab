using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace RatLab.LocalTrio;

// Resolves role switches, live synced numbers and wire keys across both ported roles
// (registered through RatLab.API.Roles) and remaining legacy roles (Puppeteer, Medium, Gunslinger).
internal static class RoleBook
{
    private const int PacketHead = sizeof(uint) + sizeof(byte);
    private static ConfigFile Config => Chainloader.PluginInfos["ratlab.advanced"].Instance.Config;
    private static Type Find(string plugin, string name) =>
        Chainloader.PluginInfos["ratlab." + plugin].Instance.GetType().Assembly.GetType(name, true);

    private static object Member(object instance, string name)
    {
        var type = instance as Type ?? instance.GetType();
        object target = instance is Type ? null : instance;
        var prop = type.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
        return prop != null ? prop.GetValue(target) : AccessTools.Field(type, name).GetValue(target);
    }

    private static IEnumerable AllRoles() => (IEnumerable)Member(Find("api", "RatLab.API.Roles"), "All");

    private static object FindRole(string role)
    {
        string lower = role.ToLowerInvariant();
        foreach (object entry in AllRoles())
        {
            if (string.Equals((string)Member(entry, "Name"), lower, StringComparison.Ordinal))
                return entry;
        }
        return null;
    }

    // Checks Roles.All rather than [role] Enabled so recruited roles without a switch (Mole) also count as ported.
    internal static bool Ported(string role) => FindRole(role) != null;

    internal static ulong Key(string role)
    {
        if (FindRole(role) is { } entry)
            return (ulong)Member(entry, "Key");
        var keys = Find("advanced", "RatLab.Advanced.RoleKeys");
        var jobType = Find("advanced", "RatLab.Advanced.Job");
        if (Enum.TryParse(jobType, role, ignoreCase: true, out object job))
            return (ulong)AccessTools.Method(keys, "Of", new[] { jobType }).Invoke(null, new[] { job });
        var styleType = Find("advanced", "RatLab.Advanced.ChefStyle");
        if (Enum.TryParse(styleType, role, ignoreCase: true, out object style))
            return (ulong)AccessTools.Method(keys, "Of", new[] { styleType }).Invoke(null, new[] { style });
        throw new InvalidOperationException("Unknown role " + role);
    }

    internal static ConfigEntry<bool> Switch(string role)
    {
        if (Config.TryGetEntry<bool>(role.ToLowerInvariant(), "Enabled", out var entry) ||
            Config.TryGetEntry("Rats", role, out entry) || Config.TryGetEntry("Chef", role, out entry))
            return entry;
        throw new InvalidOperationException("No switch for " + role);
    }

    internal static ConfigEntry<int> Number(string role, string key) =>
        Config.TryGetEntry<int>(role.ToLowerInvariant(), key, out var entry) ? entry :
            throw new InvalidOperationException($"No setting for {role} {key}");

    internal static bool HasTuning(string field) =>
        !string.IsNullOrEmpty(field) && Find("advanced", "RatLab.Advanced.Tuning").GetField(field) != null;

    internal static byte Skill(string field) => Read("Current", field);
    internal static byte SkillDefault(string field) => Read("Defaults", field);

    private static byte Read(string set, string field) =>
        (byte)Find("advanced", "RatLab.Advanced.Tuning").GetField(field).GetValue(Current(set));

    private static object Current(string set)
    {
        var type = Find("advanced", "RatLab.Advanced.Tuning");
        return type.GetProperty(set)?.GetValue(null) ?? type.GetField(set).GetValue(null);
    }

    private static int NumberIndex(object entry, string key, out int expectedCount)
    {
        var numbers = ((IEnumerable)Member(entry, "Numbers")).Cast<object>().ToArray();
        bool shares = (bool)Member(entry, "SharesCooldown");
        expectedCount = numbers.Length + (shares ? 1 : 0);
        if (key == "{cooldown}")
            return shares ? numbers.Length : -1;
        for (int i = 0; i < numbers.Length; i++)
        {
            if (string.Equals((string)Member(numbers[i], "Key"), key, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    // Reads the raw integer (pre-scale) locked for this match from RoleSheet when ported, or Tuning.Current otherwise.
    internal static int Setting(string role, string key, string legacySkill)
    {
        if (FindRole(role) is { } entry)
        {
            var sheet = AccessTools.Method(Find("advanced", "RatLab.Advanced.RoleRuntime"), "LiveSheet")
                .Invoke(null, new[] { entry });
            if (sheet == null)
                throw new InvalidOperationException($"No active RoleSheet for {role}");
            int index = NumberIndex(entry, key, out int count);
            var values = (int[])Member(sheet, "_values");
            if (index < 0 || values == null || values.Length != count)
                throw new InvalidOperationException($"Invalid RoleSheet layout for {role} {key}");
            return values[index];
        }
        return Skill(legacySkill);
    }

    // Validates one Numbers wire setting: checks the trailing RoleValues entry when ported,
    // or the legacy Tuning byte when unported.
    internal static bool PacketMatches(Packet packet, string role, string key, string legacySkill, int expected)
    {
        if (FindRole(role) is { } entry)
        {
            int index = NumberIndex(entry, key, out int count);
            if (index < 0)
                return false;
            ulong roleKey = (ulong)Member(entry, "Key");
            return TryPacketRoles(packet, out var roles) && roles.TryGetValue(roleKey, out int[] values) &&
                values.Length == count && values[index] == expected;
        }
        return HasTuning(legacySkill) && packet.Get<byte>(legacySkill) == expected;
    }

    private static bool TryPacketRoles(Packet packet, out Dictionary<ulong, int[]> roles)
    {
        roles = new Dictionary<ulong, int[]>();
        if (packet == null || packet.Kind != "Numbers" || !packet.Valid)
            return false;
        byte[] data = (byte[])AccessTools.Field(typeof(Packet), "_data").GetValue(packet);
        int offset = PacketHead + Marshal.SizeOf(Find("advanced", "RatLab.Advanced.Tuning"));
        while (offset < data.Length)
        {
            if (offset + sizeof(ulong) + sizeof(int) > data.Length)
                return false;
            ulong key = BitConverter.ToUInt64(data, offset);
            int count = BitConverter.ToInt32(data, offset + sizeof(ulong));
            offset += sizeof(ulong) + sizeof(int);
            if (count < 0 || offset + count * sizeof(int) > data.Length)
                return false;
            int[] values = new int[count];
            Buffer.BlockCopy(data, offset, values, 0, count * sizeof(int));
            offset += count * sizeof(int);
            if (!roles.TryAdd(key, values))
                return false;
        }
        return offset == data.Length;
    }

    internal static string Sheets()
    {
        var sheetFor = AccessTools.Method(Find("advanced", "RatLab.Advanced.RoleRuntime"), "SheetFor");
        return Join(from object role in AllRoles()
                    let sheet = sheetFor.Invoke(null, new[] { role })
                    where sheet != null
                    select new KeyValuePair<string, int[]>((string)Member(role, "Name"), (int[])Member(sheet, "_values")));
    }

    internal static string Join(IEnumerable<KeyValuePair<string, int[]>> roles) => string.Join(",", roles
        .OrderBy(role => role.Key, StringComparer.Ordinal).Select(role => $"{role.Key}:{string.Join("/", role.Value)}"));
}
