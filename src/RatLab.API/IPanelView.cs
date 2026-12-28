using System;

namespace RatLab.API;

/// <summary>可选的房间设置界面。注册后由 Panel 在替换或注销时释放。</summary>
public interface IPanelView : IDisposable
{
    bool Expanded { get; }
    /// <summary>每帧同步面板和大厅墙贴。可见帧成功开始后，即使绘制抛错也会调用 End。</summary>
    void Begin(bool visible, bool expand, bool lobbyNote);
    void End();
    void Title(string text);
    void Note(string text);
    bool Button(string caption);
    bool Toggle(string title, bool value);
    bool Feature(string title, bool value, out bool open);
    int Choice(string title, int value, System.Collections.Generic.IReadOnlyList<string> choices);
    int Step(string title, int value, int min, int max, int scale);
}
