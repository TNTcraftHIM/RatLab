using System;
using RatLab.API;

namespace RatLab.Advanced;

// 选项、开局提示和技能条共享名称。只缓存稳定键，不缓存当前语言的显示文本。
internal static class Words
{
    internal static readonly TextTable Events = new(typeof(Words), "events");
    private static readonly TextTable Names = new(typeof(Words), "roles");
    private static readonly string[] Jobs = Keys(typeof(Job), "job.");
    private static readonly string[] Styles = Keys(typeof(ChefStyle), "style.");

    private static string[] Keys(Type type, string prefix) =>
        Array.ConvertAll(Enum.GetNames(type), name => prefix + name.ToLowerInvariant());

    internal static string JobName(Job job) => Names[Jobs[(int)job]];
    internal static string StyleName(ChefStyle style) => Names[Styles[(int)style]];
    internal static string Duty(Job job) => Names[JobDraw.Duty(job)];
}
