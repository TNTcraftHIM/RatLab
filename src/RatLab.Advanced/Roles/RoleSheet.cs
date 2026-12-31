using System;
using System.Globalization;
using RatLab.API;

namespace RatLab.Advanced;

// 一个职业本局锁定的数值。房主开局抄一份发给全员，之后两边都只读这一份。
internal sealed class RoleSheet
{
    private readonly int[] _values;

    internal RoleSheet(Role role, int[] values)
    {
        Role = role;
        _values = values;
    }

    internal Role Role { get; }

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

    // {cooldown} 这样的名字换成本局数值，{key} 换成当前按键。没登记过的名字原样留着，一眼能看出写错了。
    internal string Fill(string text, string key)
    {
        text = text.Replace("{key}", key);
        foreach (var number in Role.Numbers)
            text = text.Replace("{" + number.Key + "}", Of(number).ToString("0.##", CultureInfo.InvariantCulture));
        return text;
    }

    internal RoleValues Pack() => new(Role.Key, _values);

    internal static RoleSheet FromSettings(Role role) =>
        new(role, Array.ConvertAll(role.Settings, entry => entry.Value));
}
