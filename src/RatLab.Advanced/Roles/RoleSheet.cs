using System;
using System.Globalization;
using System.Linq;
using RatLab.API;

namespace RatLab.Advanced;

// 一个职业本局锁定的数值。房主开局抄一份发给全员，之后两边都只读这一份。
internal sealed class RoleSheet
{
    // 冷却没填的厨师用通用冷却，接在 Numbers 后面一起发给全员，两边的 {cooldown} 才填得出来。
    private const string Shared = "{cooldown}";
    private readonly int[] _values;

    internal RoleSheet(Role role, int[] values)
    {
        Role = role;
        _values = values;
    }

    internal Role Role { get; }

    // 本局的冷却值。老鼠没填就是没有冷却。
    internal float Cooldown => Role.Cooldown != null ? Of(Role.Cooldown) : Role.SharesCooldown ? _values[^1] : 0f;

    internal float Of(RoleNumber number)
    {
        int index = -1;
        for (int i = 0; i < Role.Numbers.Count; i++)
            if (Role.Numbers[i] == number)
                index = i;
        // 作者忘了把它写进 Numbers。房主调不到它，也没有值可以给。
        if (index < 0)
            throw new ArgumentException($"{Role.Id} did not register this RoleNumber.");
        return _values[index] / (float)number.Scale;
    }

    // 技能键在游戏里的动作名。
    internal static string InputOf(Role role) => role.Side == RoleSide.Chef ? "Sprint" : "Taunt";

    // {cooldown} 这样的名字换成本局数值，{key} 换成技能键，{Jump} 换成那个动作的键。binding 按动作名给出当前按键。
    // 没登记过的名字原样留着，一眼能看出写错了。
    internal string Fill(string text, Func<string, string> binding)
    {
        text = Bind(text, "{key}", InputOf(Role), binding);
        foreach (string input in RoleCheck.Inputs)
            text = Bind(text, "{" + input + "}", input, binding);
        foreach (var number in Role.Numbers)
            text = text.Replace("{" + number.Key + "}", Of(number).ToString("0.##", CultureInfo.InvariantCulture));
        return Role.SharesCooldown ? text.Replace(Shared, Cooldown.ToString(CultureInfo.InvariantCulture)) : text;
    }

    private static string Bind(string text, string name, string input, Func<string, string> binding) =>
        text.Contains(name) ? text.Replace(name, binding(input)) : text;

    internal RoleValues Pack() => new(Role.Key, _values);

    // 手填了不在步长上的值时，开局向下取到最近的档位，不改写原配置文件。
    internal static int Normalize(RoleNumber number, int value)
    {
        int clamped = Math.Max(number.Min, Math.Min(number.Max, value));
        return clamped - (clamped - number.Min) % number.Step;
    }

    // chefCooldown 是按开局鼠数算好的通用冷却，整秒。
    internal static RoleSheet FromSettings(Role role, int chefCooldown)
    {
        var values = role.Numbers.Select((number, i) => Normalize(number, role.Settings[i].Value));
        return new(role, (role.SharesCooldown ? values.Append(chefCooldown) : values).ToArray());
    }
}
