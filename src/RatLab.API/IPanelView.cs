using System;
using System.Collections.Generic;

namespace RatLab.API;

/// <summary>名单行右边的小记号。</summary>
internal enum Mark { None, Changed, Ok, Alert }

/// <summary>房规板的画法。只有随包的设置插件实现它，所以留在内部，以后还能加成员。</summary>
internal interface IPanelView : IDisposable
{
    bool Expanded { get; }
    /// <summary>每帧同步板子和大厅墙贴。可见帧成功开始后，即使绘制抛错也会调用 End。</summary>
    void Begin(bool visible, bool expand, bool lobbyNote);
    void End();

    /// <summary>顶上一排页签。返回这一帧选中的下标。</summary>
    int Tabs(IReadOnlyList<string> titles, IReadOnlyList<bool> changed, int selected);
    /// <summary>选中页签的版式。list 为真是左边名单、右边详情，否则是一张纸。</summary>
    void Layout(string tab, bool list);
    /// <summary>名单里的一行，value 为 null 时没有开关。返回这一帧点了名字，next 是开关的新值。</summary>
    bool Item(string key, string title, bool? value, bool? initial, Mark mark, bool selected, out bool next);
    /// <summary>之后的行画进右边的详情，直到下一个 Item。</summary>
    void Pane(string key, string title);
    /// <summary>开一组。纸面上是一格，详情里是一个小标题。有开关时返回新值。</summary>
    bool Group(string key, string title, bool? value, bool? initial);
    void EndGroup();

    void Note(string text);
    bool Button(string caption);
    bool Toggle(string title, bool value, bool? initial);
    /// <summary>initial 为 −1 表示改过但不知道默认是哪一项，客机只收到当前名称时这样传。</summary>
    int Choice(string title, int value, IReadOnlyList<string> choices, int? initial);
    int Step(string title, int value, int min, int max, int scale, int step, int? initial);
    /// <summary>板子底边的两句话。changes 为 null 时不写。</summary>
    void Footer(string changes, string status, bool alert);
}
