using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace RatLab.API;

// 保存登记时的内容。房主和客机只通过原版清单里的 GameGoal 识别同一项任务。
internal sealed class TaskEntry
{
    internal readonly BaseUnityPlugin Plugin;
    internal readonly string Guid, Name, Id;
    internal readonly GameGoal Goal;
    internal readonly TextTable Words;
    internal readonly Location Location;
    internal readonly Func<TaskLogic> Logic;
    internal readonly Func<GameManager, bool> CanOffer;
    internal readonly IReadOnlyList<string> ExclusiveGroups;
    internal readonly Func<Vector3, Component> Nearest;
    internal readonly ConfigEntry<bool> Enabled;

    internal TaskEntry(BaseUnityPlugin plugin, TaskInfo info, IReadOnlyList<string> exclusiveGroups)
    {
        Plugin = plugin;
        Guid = plugin.Info.Metadata.GUID;
        Name = info.Name;
        Id = Guid + "." + Name;
        // 保留正整数的高半区，避开原版、自带任务和已退役的编号。
        Goal = (GameGoal)(0x40000000 | (int)(Role.Hash(Id) & 0x3fffffff));
        Words = info.Words;
        Location = info.Location;
        Logic = info.Logic;
        CanOffer = info.CanOffer;
        ExclusiveGroups = exclusiveGroups;
        Nearest = info.Nearest;
        // 同一插件可以有同名职业和任务，两者的开关分开保存。
        Enabled = plugin.Config.Bind("Task." + Name, "Enabled", true, new ConfigDescription(Words[Name]));
    }
}
