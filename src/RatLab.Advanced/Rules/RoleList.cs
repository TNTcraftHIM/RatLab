using RatLab.API;

namespace RatLab.Advanced;

// 自带职业在名单上的位置和图。一个职业搬成登记的以后，位置和图都不变，靠登记名找回来。
internal static class RoleList
{
    // 老鼠按先锋、游侠、支援排，厨师按流派加入的先后排，和搬之前一样。新加的自带职业在这里添名字。
    // 没添的排在自带职业的末尾，外部职业再排在后面。
    private static readonly string[] Rats =
    {
        "trickster", "fighter", "puppeteer", "scout", "glider", "wildcard", "wisp", "medium", "shaman", "magician", "tarot"
    };
    private static readonly string[] Chefs =
    {
        "listen", "scarecrow", "cloak", "shepherd", "hunter", "gunslinger", "exile", "gambler"
    };

    internal static string[] Names(RoleSide side) => side == RoleSide.Rats ? Rats : Chefs;

    /// <summary>自带职业在图集里的键，也是 guide/roles 里那张图的文件名。</summary>
    internal static string Art(RoleSide side, string name) => (side == RoleSide.Rats ? "job." : "style.") + name;
}
