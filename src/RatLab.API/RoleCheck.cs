using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace RatLab.API;

// 登记表只在登记时查这一次，之后全都相信它。一次列出全部问题，作者不用改一处启动一次。
internal static class RoleCheck
{
    // 大厅的模块清单只收这么长的 GUID，见 LobbySync。更长的插件报不上去，它的职业永远抽不到。
    // 设置页的键是「GUID.职业名」，最长 128 个字符，所以职业名最多 63。读数最多写三位小数，所以 scale 到 1000 为止。
    private const int MaxGuid = 64, MaxScale = 1000;
    internal const int MaxName = 63;

    // 文案里已经有意思的名字，数值不能再用。发布后不再加长。
    private static readonly string[] Reserved = { "key", "target", "distance", "use", "tip", "note", "card" };

    // 文案里能写的其他按键，就是游戏自己的输入名。数值键只许小写，不会撞名。
    internal static readonly string[] Inputs =
        { "Sprint", "Jump", "Prone", "Taunt", "Interact_Use", "Interact_Use_2", "Interact_LMB", "Interact_RMB" };
    private static readonly Regex Slot = new(@"\{([A-Za-z][^{}]*)\}");

    internal static List<string> Problems(string guid, RoleInfo role)
    {
        var problems = new List<string>();
        if (guid.Length > MaxGuid)
            problems.Add($"The plugin GUID has {guid.Length} characters. The lobby accepts at most {MaxGuid}.");
        else if (!ValidGuid(guid))
            problems.Add($"The plugin GUID '{guid}' is not a valid lobby ID.");
        if (!ValidName(role.Name))
            problems.Add($"The role name '{role.Name}' may only use a-z, 0-9 and hyphens.");
        else if (role.Name.Length > MaxName)
            problems.Add($"The role name '{role.Name}' has {role.Name.Length} characters. The maximum is {MaxName}.");
        if (role.Side is not (RoleSide.Rats or RoleSide.Chef))
            problems.Add($"Side must be Rats or Chef. Got {role.Side}.");
        if (role.Side == RoleSide.Rats && role.Duty is not (RoleDuty.Vanguard or RoleDuty.Ranger or RoleDuty.Support))
            problems.Add($"Duty must be Vanguard, Ranger or Support for a rat. Got {role.Duty}.");
        if (role.MinRats < 1)
            problems.Add("MinRats must be at least 1.");
        if (!role.Passive && role.Logic == null)
            problems.Add("An active role needs Logic. Set Passive for a role without a key.");
        if (role.Passive && (role.Cooldown != null || role.Duration != null || role.Reserve != null || role.OwnCooldown))
            problems.Add("A passive role has no Cooldown, Duration or Reserve.");
        if (role.Reserve != null && (role.Cooldown != null || role.Duration != null || role.OwnCooldown))
            problems.Add("Reserve replaces Cooldown, Duration and OwnCooldown. Remove them.");

        CheckNumbers(role, problems);
        if (ValidName(role.Name))
            CheckWords(role, problems);
        return problems;
    }

    private static void CheckNumbers(RoleInfo role, List<string> problems)
    {
        var used = new HashSet<string>();
        foreach (var number in Role.List(role))
        {
            if (number == null)
            {
                problems.Add("Numbers contains null.");
                continue;
            }
            if (!used.Add(number.Key))
                problems.Add($"The number key '{number.Key}' is used twice. Cooldown, Duration and Reserve are already included.");
            else if (!ValidName(number.Key) || System.Array.IndexOf(Reserved, number.Key) >= 0 ||
                (number.Key == "cooldown" && number != role.Cooldown))
                problems.Add($"The number key '{number.Key}' may only use a-z, 0-9 and hyphens, and may not be {string.Join(", ", Reserved.Concat(new[] { "cooldown" }))}.");
            if (number.Min >= number.Max || number.Initial < number.Min || number.Initial > number.Max)
                problems.Add($"{number.Key}: {number.Initial} must lie between {number.Min} and {number.Max}, and the range may not be empty.");
            if (number.Step < 1 || number.Scale is < 1 or > MaxScale)
                problems.Add($"{number.Key}: step starts at 1 and scale must be between 1 and {MaxScale}.");
            // 不然滑条从最小值走起，回不到默认值。
            else if (((long)number.Initial - number.Min) % number.Step != 0 || ((long)number.Max - number.Min) % number.Step != 0)
                problems.Add($"{number.Key}: {number.Initial} and {number.Max} must be whole steps of {number.Step} from {number.Min}.");
        }

        foreach (var seconds in new[] { role.Cooldown, role.Duration, role.Reserve?.Rest })
            if (seconds?.Min < 0)
                problems.Add($"{seconds.Key}: a time cannot be negative.");
        if (role.Reserve is not { } reserve)
            return;
        if (reserve.Seconds == null || reserve.Rest == null || reserve.Refill == null)
        {
            problems.Add("Reserve needs seconds, rest and refill.");
            return;
        }
        if (reserve.Refill.Min < 1)
            problems.Add($"{reserve.Refill.Key}: refilling must take some time.");
        // 房主可能把容量调到最小，那时也要开得出来。
        if (!(reserve.MinStart > 0 && reserve.MinStart * reserve.Seconds.Scale <= reserve.Seconds.Min) ||
            reserve.MinSpend is not (>= 0 and < float.PositiveInfinity))
            problems.Add($"{reserve.Seconds.Key}: minStart must be above 0 and fit the smallest reserve, and minSpend cannot be negative.");
    }

    private static void CheckWords(RoleInfo role, List<string> problems)
    {
        if (role.Words == null)
        {
            problems.Add("The role needs a text table.");
            return;
        }
        var needed = new List<string> { role.Name };
        if (!role.Passive)
            needed.Add(role.Name + ".use");
        foreach (var number in Role.List(role))
            if (number != null)
                needed.Add(role.Name + "." + number.Key);
        foreach (string key in needed)
            if (!role.Words.Contains(key))
                problems.Add($"RatLab.{role.Words.Name}.tsv has no row '{key}'.");
        CheckSlots(role, problems);
    }

    // 名字写错时没有东西可填，玩家会看到花括号原文。每种语言都查，译文里写错的作者自己看不见。
    private static void CheckSlots(RoleInfo role, List<string> problems)
    {
        var known = new HashSet<string>(Inputs) { "key", "target", "distance" };
        foreach (var number in Role.List(role))
            if (number != null)
                known.Add(number.Key);
        if (Role.Shares(role))
            known.Add("cooldown");
        foreach (var row in role.Words.Rows)
            if (row[0] == role.Name || row[0].StartsWith(role.Name + ".", System.StringComparison.Ordinal))
                for (int i = 1; i < row.Length; i++)
                    foreach (Match slot in Slot.Matches(row[i]))
                        // 设置页那一句要原样发给客机换语言，不填名字。
                        if (row[0] == role.Name + ".note")
                            problems.Add($"RatLab.{role.Words.Name}.tsv, row '{row[0]}' is shown as it is written. Remove {slot.Value}.");
                        else if (!known.Contains(slot.Groups[1].Value))
                            problems.Add($"RatLab.{role.Words.Name}.tsv, row '{row[0]}': nothing fills in {slot.Value}. " +
                                $"Use key, target, distance, the key of one of its numbers, or an input: {string.Join(", ", Inputs)}.");
    }

    // 大厅报告用竖线和等号分隔，GUID 里不能有。「ratlab.」是自带插件的前缀，不能单独当名字。
    internal static bool ValidGuid(string id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > MaxGuid || id == "ratlab.")
            return false;
        foreach (char c in id)
            if (c is not (>= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-' or '_'))
                return false;
        return true;
    }

    internal static bool ValidName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return false;
        foreach (char letter in name)
            if (letter is not (>= 'a' and <= 'z' or >= '0' and <= '9' or '-'))
                return false;
        return true;
    }
}
