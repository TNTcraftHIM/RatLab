using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace RatLab.API;

/// <summary>登记由「职业与任务」抽取的餐厅任务。</summary>
public static class Tasks
{
    private static readonly List<TaskEntry> Registered = new();
    private static TaskEntry[] _available = Array.Empty<TaskEntry>();

    internal static IReadOnlyList<TaskEntry> All => _available;
    internal static event Action Changed;
    internal static bool Owns(string guid) => Array.Exists(_available, entry => entry.Guid == guid);

    internal static TaskEntry Find(GameGoal goal)
    {
        foreach (var entry in _available)
            if (entry.Goal == goal)
                return entry;
        return null;
    }

    /// <summary>
    /// 在插件的 Awake 中登记一项任务，卸载时释放返回的句柄。
    /// 同房玩家须安装同版插件。编号由插件 GUID 和任务名决定，与加载顺序无关。
    /// </summary>
    public static IDisposable Register(BaseUnityPlugin plugin, TaskInfo info)
    {
        if (!plugin)
            throw new ArgumentNullException(nameof(plugin));
        if (info == null)
            throw new ArgumentNullException(nameof(info));
        string guid = plugin.Info.Metadata.GUID;
        if (!RoleCheck.ValidGuid(guid))
            throw new ArgumentException($"The plugin GUID '{guid}' is not a valid lobby ID.", nameof(plugin));
        if (!RoleCheck.ValidName(info.Name) || info.Name.Length > RoleCheck.MaxName)
            throw new ArgumentException($"Use 1 to {RoleCheck.MaxName} lowercase letters, digits or hyphens for the task name.", nameof(info));
        if (Registered.Exists(entry => entry.Guid == guid && entry.Name == info.Name))
            throw new ArgumentException($"Task {guid}.{info.Name} is already registered.", nameof(info));
        if (info.Logic == null)
            throw new ArgumentException($"Task {guid}.{info.Name} needs Logic.", nameof(info));
        if (!Enum.IsDefined(typeof(Location), info.Location))
            throw new ArgumentException($"Unknown task location {info.Location}.", nameof(info));
        if (info.ExclusiveGroups == null)
            throw new ArgumentException("ExclusiveGroups cannot be null.", nameof(info));
        var groups = info.ExclusiveGroups.Distinct(StringComparer.Ordinal).ToArray();
        foreach (string group in groups)
            if (!RoleCheck.ValidGuid(group))
                throw new ArgumentException($"Invalid group name '{group}' in ExclusiveGroups.", nameof(info));
        CheckWords(info);

        var entry = new TaskEntry(plugin, info, groups);
        var conflict = Registered.Find(other => other.Goal == entry.Goal);
        if (conflict != null)
            Debug.LogWarning($"[RatLab] Tasks {entry.Id} and {conflict.Id} share ID {(int)entry.Goal}. Neither can be drawn.");
        Registered.Add(entry);
        Refresh();
        return new Registration(entry);
    }

    private static void CheckWords(TaskInfo info)
    {
        if (info.Words == null)
            throw new ArgumentException($"Task {info.Name} needs a text table.", nameof(info));
        string complete = info.Name + ".complete";
        foreach (string key in new[] { info.Name, info.Name + ".detail", complete })
            if (!info.Words.Contains(key))
                throw new ArgumentException($"RatLab.{info.Words.Name}.tsv has no row '{key}'.", nameof(info));

        // 完成通知只传玩家名。空译文会回退到英文，其他语言都要能用同一个参数格式化。
        var row = info.Words.Rows.First(cells => cells[0] == complete);
        for (int i = 1; i < row.Length; i++)
        {
            if (row[i].Length == 0)
                continue;
            try
            {
                if (!string.Format(CultureInfo.InvariantCulture, row[i], "\u0001").Contains("\u0001"))
                    throw new FormatException();
            }
            catch (FormatException error)
            {
                throw new ArgumentException($"RatLab.{info.Words.Name}.tsv row '{complete}', column {i + 1} must format the player name with {{0}}.", nameof(info), error);
            }
        }
    }

    // 同号时两边都停用，不能让不同的加载顺序决定同一个编号对应谁。冲突解除后自动恢复。
    private static void Refresh()
    {
        _available = Registered.GroupBy(entry => entry.Goal)
            .Where(group => group.Count() == 1).Select(group => group.First()).ToArray();
        Changed?.Invoke();
    }

    private sealed class Registration : IDisposable
    {
        private readonly TaskEntry _entry;
        internal Registration(TaskEntry entry) => _entry = entry;

        public void Dispose()
        {
            if (Registered.Remove(_entry))
                Refresh();
        }
    }
}
