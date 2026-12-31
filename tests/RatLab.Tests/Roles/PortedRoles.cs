using System.Runtime.CompilerServices;
using RatLab.Advanced;
using RatLab.API;

namespace RatLab.Tests;

// 搬完的自带职业由登记表交给抽签。单测不启动插件，在这里照登记表各写一行，抽签测试仍按全部职业算。
// Job.Mole 由牧羊人中途策反指派（Recruited = true），不进抽签名单。
internal static class PortedRoles
{
    [ModuleInitializer]
    internal static void Register() => JobDraw.Register(new[]
    {
        new RoleCard(Job.Medium, RoleDuty.Support),
        new RoleCard(Job.Shaman, RoleDuty.Support),
        new RoleCard(Job.Tarot, RoleDuty.Support),
        new RoleCard(Job.Wildcard, RoleDuty.Ranger),
        new RoleCard(Job.Wisp, RoleDuty.Ranger),
        new RoleCard(Job.Glider, RoleDuty.Ranger, repeatable: true),
        new RoleCard(Job.Trickster, RoleDuty.Vanguard, repeatable: true),
        new RoleCard(Job.Fighter, RoleDuty.Vanguard),
        new RoleCard(Job.Scout, RoleDuty.Ranger, repeatable: true),
        new RoleCard(Job.Puppeteer, RoleDuty.Vanguard, minRats: 2),
        new RoleCard(Job.Magician, RoleDuty.Support, minRats: 2)
    }, new[] { (ChefStyle.Scarecrow, 1), (ChefStyle.Gunslinger, 1), (ChefStyle.Exile, 1), (ChefStyle.Gambler, 1), (ChefStyle.Listen, 1), (ChefStyle.Hunter, 1), (ChefStyle.Cloak, 1), (ChefStyle.Shepherd, 3) });
}
