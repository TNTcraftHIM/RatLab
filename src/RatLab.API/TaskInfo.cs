using System;
using System.Collections.Generic;
using UnityEngine;

namespace RatLab.API;

/// <summary>交给 <see cref="Tasks.Register"/> 的餐厅任务登记表。登记时复制，之后再修改不生效。</summary>
public sealed class TaskInfo
{
    /// <param name="name">插件内唯一的任务名，只用小写字母、数字和连字符。发布后请勿更改。</param>
    /// <param name="words">包含任务名、<c>名字.detail</c> 和 <c>名字.complete</c>。完成提示中的 <c>{0}</c> 是玩家名。</param>
    public TaskInfo(string name, TextTable words)
    {
        Name = name;
        Words = words;
    }

    internal string Name { get; }
    internal TextTable Words { get; }

    /// <summary>必填。房主为本局新建任务规则。</summary>
    public Func<TaskLogic> Logic { get; set; }

    /// <summary>房主抽签前检查现场是否具备条件。检查时不要改动场景。省略时允许参与抽签。</summary>
    public Func<GameManager, bool> CanOffer { get; set; }

    /// <summary>
    /// 互斥组名，区分大小写。房主抽签时，共用任一组名的任务不能同时入选。默认不参加任何组。
    /// 每个组名沿用插件 GUID 的字符和长度限制。登记后修改原列表不会改变已登记的分组。
    /// </summary>
    public IReadOnlyList<string> ExclusiveGroups { get; set; } = Array.Empty<string>();

    /// <summary>按观察者的位置寻找最近的任务目标。各端只查询本机已有的物件，找不到返回 null。</summary>
    public Func<Vector3, Component> Nearest { get; set; }

    /// <summary>未指定地点（<c>Location.None</c>）时，任务书显示多个地点（<c>Location.Multiple</c>），短清单省略地点。</summary>
    public Location Location { get; set; } = Location.None;
}
