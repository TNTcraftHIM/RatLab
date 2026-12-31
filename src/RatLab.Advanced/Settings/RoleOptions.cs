using RatLab.API;

namespace RatLab.Advanced;

// 登记过的职业排在名单最后，点进去调数值。名字、范围和默认值都来自登记表，值存在作者自己的配置文件里。
internal static class RoleOptions
{
    internal static void Draw(Panel panel, RoleSide side, bool reset)
    {
        foreach (var role in Roles.All)
        {
            if (role.Side != side)
                continue;
            bool current = reset ? (bool)role.Enabled.DefaultValue : role.Enabled.Value;
            bool value = panel.Feature(role.Words[role.Name], current, detail => Numbers(detail, role));
            if (value != role.Enabled.Value)
                role.Enabled.Value = value;
        }
    }

    private static void Numbers(Panel panel, Role role)
    {
        bool reset = panel.Button(HostOptions.Text["page.reset"]);
        for (int i = 0; i < role.Numbers.Count; i++)
        {
            var number = role.Numbers[i];
            var setting = role.Settings[i];
            int current = reset ? number.Initial : setting.Value;
            int value = panel.Step(role.Words[role.Name + "." + number.Key], current, number.Min, number.Max, number.Scale);
            // 一格是作者写的步长。现在的步进行只会加减 1，按方向补成一整格。
            if (value != current)
                value = current + System.Math.Sign(value - current) * number.Step;
            if (value != setting.Value && value >= number.Min && value <= number.Max)
                setting.Value = value;
        }
    }
}
