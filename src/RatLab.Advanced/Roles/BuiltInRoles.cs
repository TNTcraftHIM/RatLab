using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using RatLab.API;

namespace RatLab.Advanced;

/// <summary>挂在返回登记表的静态属性上，启动时自动登记。加一个自带职业只要加一个文件和一张词表。</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class BuiltInRoleAttribute : Attribute { }

// 自带职业和外部职业走同一个 Roles.Register，这里只是替它们各调一次。
internal static class BuiltInRoles
{
    internal static List<IDisposable> Register(BaseUnityPlugin plugin) => typeof(BuiltInRoles).Assembly.GetTypes()
        .SelectMany(type => type.GetProperties(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public))
        .Where(property => property.IsDefined(typeof(BuiltInRoleAttribute), inherit: false))
        // 反射给出的先后没有保证，排一下名单才固定。
        .OrderBy(property => property.DeclaringType.Name, StringComparer.Ordinal)
        .Select(property => Roles.Register(plugin, (RoleInfo)property.GetValue(null))).ToList();

    /// <summary>这个职业是本插件自己登记的，不是外部作者的。</summary>
    internal static bool Has(Role role) => role.Plugin.GetType().Assembly == typeof(BuiltInRoles).Assembly;
}
