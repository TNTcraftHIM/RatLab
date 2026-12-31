using System;
using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Advanced;

// 名单上的职业。自带职业按 RoleList 的位置排，搬没搬成登记的都在原位；外部职业排在最后。
// 登记过的职业点开在右边调数值：名字、范围和默认值都来自登记表，值存在作者自己的配置文件里。
internal static class RoleOptions
{
    /// <param name="unported">还没搬的自带职业，按名字给出各自那一行的画法。</param>
    /// <param name="more">数值后面的附加内容，塔罗师的抽牌概率用它。</param>
    internal static void Draw(Panel panel, RoleSide side, Dictionary<string, Action<Panel>> unported,
        Action<Panel, Role> more = null)
    {
        string[] order = RoleList.Names(side);
        foreach (string name in order)
            if (unported.TryGetValue(name, out var draw))
                draw(panel);
            else
                foreach (var role in Roles.All)
                    if (role.Side == side && !role.Recruited && role.Name == name && BuiltInRoles.Has(role))
                        One(panel, role, more);
        // 位置表里还没写的自带职业跟在后面，不能因为漏写一个名字就从名单上消失。
        foreach (var pair in unported)
            if (Array.IndexOf(order, pair.Key) < 0)
                pair.Value(panel);
        foreach (var role in Roles.All)
            if (role.Side == side && !role.Recruited && BuiltInRoles.Has(role) && Array.IndexOf(order, role.Name) < 0)
                One(panel, role, more);
        foreach (var role in Roles.All)
            if (role.Side == side && !role.Recruited && !BuiltInRoles.Has(role))
                One(panel, role, more);
    }

    private static void One(Panel panel, Role role, Action<Panel, Role> more)
    {
        string key = BuiltInRoles.Has(role) ? role.Name : role.Id;
        Caption title = role.Words.Label(role.Name);
        bool value = panel.Feature(key, title, role.Enabled.Value, (bool)role.Enabled.DefaultValue,
            detail =>
            {
                Numbers(detail, role);
                more?.Invoke(detail, role);
            });
        if (value != role.Enabled.Value)
            role.Enabled.Value = value;
    }

    private static void Numbers(Panel panel, Role role)
    {
        string note = role.Name + ".note";
        if (role.Words.Contains(note))
            panel.Note(role.Words.Label(note));
        for (int i = 0; i < role.Numbers.Count; i++)
        {
            var number = role.Numbers[i];
            var setting = role.Settings[i];
            int shown = RoleSheet.Normalize(number, setting.Value);
            int value = panel.Step(role.Words.Label(role.Name + "." + number.Key), shown,
                number.Min, number.Max, number.Scale, number.Step, number.Initial);
            if (value != shown)
                setting.Value = value;
        }
    }
}
