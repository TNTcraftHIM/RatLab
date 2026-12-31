using System;
using System.Collections.Generic;
using UnityEngine;

namespace RatLab.API;

/// <summary>名单行右边的小记号。</summary>
internal enum Mark { None, Changed, Ok, Alert }

/// <summary>名单和详情顶上的小图，是一张大图里的一块。</summary>
internal readonly struct Icon
{
    public readonly Texture Texture;
    public readonly Rect Area;

    public Icon(Texture texture, Rect area)
    {
        Texture = texture;
        Area = area;
    }
}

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
    /// <returns>名单顶上这一帧按了「全开」是 true，「全关」是 false，都没按是 null。</returns>
    bool? Layout(string tab, bool list);
    /// <summary>名单里的一行，value 为 null 时没有开关。返回这一帧点了名字，next 是开关的新值。</summary>
    bool Item(string key, string title, Icon? icon, bool? value, bool? initial, Mark mark, bool selected, out bool next);
    /// <summary>之后的行画进右边的详情，直到下一个 Item。reset 是恢复键上的字，null 时不画；返回这一帧按了它。</summary>
    bool Pane(string key, string title, Icon? icon, string reset);
    /// <summary>开一组。纸面上是一格，详情里是一个小标题。有开关时返回新值。</summary>
    /// <remarks>带 initial 的行改过以后，由画法自己画图钉和「默认 X」键，按下时把 initial 当新值交回。</remarks>
    bool Group(string key, string title, bool? value, bool? initial);
    void EndGroup();

    void Note(string text);
    bool Button(string caption);
    bool Toggle(string title, bool value, bool? initial);
    /// <summary>initial 为 −1 表示改过但不知道默认是哪一项，客机只收到当前名称时这样传。</summary>
    int Choice(string title, int value, IReadOnlyList<string> choices, int? initial);
    int Step(string title, int value, int min, int max, int scale, int step, int? initial);
    /// <summary>板子底边的两句话。note 为 null 时不写，changed 为真时在它前面钉图钉，reset 为 null 时不画恢复键。返回这一帧按了恢复键。</summary>
    bool Footer(string note, bool changed, string reset, string status, bool alert);
}
