using System;
using System.Linq;
using RatLab.Advanced;
using RatLab.API;
using Xunit;

namespace RatLab.Tests;

// 自带职业搬成登记的以后，名单上的位置和图都留在原处，靠登记名找回来。
public sealed class RoleListTests
{
    private const string Prefix = "RoleArt.";
    // guide/roles 里的图。图集照它们编出来，eng/role-icons.cjs 会核对图集的键和这些文件一一对应。
    private static readonly string[] Art = typeof(RoleListTests).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal)).Select(name => name.Substring(Prefix.Length)).ToArray();

    [Fact]
    public void EveryBuiltInRoleFindsItsPictureInTheAtlas()
    {
        Assert.NotEmpty(Art);
        foreach (var side in new[] { RoleSide.Rats, RoleSide.Chef })
            foreach (string name in RoleList.Names(side))
                Assert.Contains(RoleList.Art(side, name), Art);
    }

    [Fact]
    public void EveryBuiltInRoleHasAPlaceOnTheList()
    {
        // 抽签认得的全部自带职业：还没搬的，加上单测照登记表补的（PortedRoles）。
        Assert.Empty(JobDraw.Roles.Select(job => job.ToString().ToLowerInvariant()).Except(RoleList.Names(RoleSide.Rats)));
        Assert.Empty(JobDraw.Styles.Select(style => style.ToString().ToLowerInvariant()).Except(RoleList.Names(RoleSide.Chef)));
    }

    [Fact]
    public void ThePortedShamanStaysBetweenTheMediumAndTheMagician()
    {
        string[] rats = RoleList.Names(RoleSide.Rats);
        int shaman = Array.IndexOf(rats, "shaman");
        Assert.Equal("medium", rats[shaman - 1]);
        Assert.Equal("magician", rats[shaman + 1]);
    }
}
