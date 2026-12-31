using System;
using RatLab.API;

namespace RatLab.Advanced;

// 选项、开局提示和技能条共享名称。只缓存稳定键，不缓存当前语言的显示文本。
internal static class Words
{
    internal static readonly TextTable Events = new(typeof(Words), "events");
    internal static readonly TextTable Names = new(typeof(Words), "roles");
    internal static readonly TextTable Cards = new(typeof(Words), "tarot");
    private static readonly string[] CardNames = Array.ConvertAll(Enum.GetNames(typeof(TarotCard)),
        name => name.ToLowerInvariant() + ".name");
    private static readonly string[] Jobs = Keys(typeof(Job), "job.");
    private static readonly string[] Styles = Keys(typeof(ChefStyle), "style.");
    private static readonly string[] ChefNotes = Keys(typeof(ChefStyle), "chef.");

    private static string[] Keys(Type type, string prefix) =>
        Array.ConvertAll(Enum.GetNames(type), name => prefix + name.ToLowerInvariant());

    internal static string CardKey(TarotCard card) => CardNames[(int)card];
    // 登记过的职业从登记时排的号起，不在枚举里，用它自己的编号当键。
    internal static string JobKey(Job job) => (int)job < Jobs.Length ? Jobs[(int)job] : RoleRuntime.Of(job).Id;
    internal static string StyleKey(ChefStyle style) => (int)style < Styles.Length ? Styles[(int)style] : RoleRuntime.Of(style).Id;
    internal static string WildcardKey => RoleRuntime.WildcardRole.Id;
    internal static string ChefNoteKey(ChefStyle style) => ChefNotes[(int)style];
    internal static string JobName(Job job) => RoleName(RoleRuntime.Of(job)) ?? Names[JobKey(job)];
    internal static string StyleName(ChefStyle style) => RoleName(RoleRuntime.Of(style)) ?? Names[StyleKey(style)];
    internal static string WildcardName => RoleName(RoleRuntime.WildcardRole);
    private static string RoleName(Role role) => role?.Words[role.Name];
    internal static string Duty(Job job) => Names[JobDraw.Duty(job)];
}
