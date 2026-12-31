using System;
using RatLab.API;

namespace RatLab.Advanced;

// 登记过的职业排在名单最后，点它就在右边调数值。名字、范围和默认值都来自登记表，值存在作者自己的配置文件里。
internal static class RoleOptions
{
    internal static void Draw(Panel panel, RoleSide side, Action<Panel, Role> more = null)
    {
        foreach (var role in Roles.All)
        {
            if (role.Side != side)
                continue;
            bool value = panel.Feature(role.Words, role.Name, role.Enabled.Value, (bool)role.Enabled.DefaultValue,
                detail =>
                {
                    Numbers(detail, role);
                    more?.Invoke(detail, role);
                });
            if (value != role.Enabled.Value)
                role.Enabled.Value = value;
        }
    }

    private static void Numbers(Panel panel, Role role)
    {
        // 自带职业顶上有一句完整的规则，可以不写。
        string note = role.Name + ".note";
        if (role.Words.Contains(note))
            panel.Note(role.Words.Label(note));
        for (int i = 0; i < role.Numbers.Count; i++)
        {
            var number = role.Numbers[i];
            var setting = role.Settings[i];
            int value = panel.Step(role.Words.Label(role.Name + "." + number.Key), setting.Value,
                number.Min, number.Max, number.Scale, number.Step, number.Initial);
            if (value != setting.Value)
                setting.Value = value;
        }
    }
}
