using System;
using System.Collections.Generic;
using BepInEx;

namespace RatLab.API;

/// <summary>登记新职业的入口，老鼠和厨师都从这里登记。</summary>
public static class Roles
{
    // 自带职业的旧编号到 14 为止，从 32 起不会撞上。只增不减，注销后重新登记也拿新号。
    internal const int FirstIndex = 32;
    private static int _next = FirstIndex;
    private static readonly List<Role> Registered = new();

    // 按登记先后排。对局开始时由运行底子抄一份，中途注销的用到本局结束。
    internal static IReadOnlyList<Role> All => Registered;

    // 登记过职业的插件要进大厅清单，不用另外写 [LobbyModule]。
    internal static bool Owns(string guid) => Registered.Exists(role => role.Guid == guid);

    // 名单变了，设置页和抽签重新读 All。
    internal static event Action Changed;

    /// <summary>
    /// 登记一个职业，在插件的 <c>Awake</c> 里调。表填错了会当场抛异常，什么都不留下。
    /// 没装「职业与任务」时照样成功，只是没人来抽。
    /// </summary>
    /// <param name="plugin">自己的插件，写 <c>this</c>。它的 GUID 加上职业名就是这个职业的编号，数值存在它的配置文件里。</param>
    /// <param name="role">登记表，会复制一份，之后再改不生效。</param>
    /// <returns>释放它就注销这个职业。对局中注销的用到本局结束。</returns>
    public static IDisposable Register(BaseUnityPlugin plugin, RoleInfo role)
    {
        if (!plugin)
            throw new ArgumentNullException(nameof(plugin));
        if (role == null)
            throw new ArgumentNullException(nameof(role));
        string guid = plugin.Info.Metadata.GUID;
        var problems = RoleCheck.Problems(guid, role);
        var entry = new Role(plugin, guid, _next, role);
        // 编号相同就是同一个插件里重名。
        if (Registered.Exists(other => other.Key == entry.Key))
            problems.Add("This name is already registered.");
        if (problems.Count > 0)
            throw new ArgumentException($"Role {entry.Id} cannot be registered.\n- " + string.Join("\n- ", problems), nameof(role));
        entry.Bind(plugin.Config);
        _next++;
        Registered.Add(entry);
        Changed?.Invoke();
        return new Registration(entry);
    }

    private sealed class Registration : IDisposable
    {
        private readonly Role _role;
        internal Registration(Role role) => _role = role;

        public void Dispose()
        {
            if (Registered.Remove(_role))
                Changed?.Invoke();
        }
    }
}
