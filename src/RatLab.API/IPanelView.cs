namespace RatLab.API;

/// <summary>可选的房间设置界面。底座负责判定入口和分派绘制事件。</summary>
public interface IPanelView
{
    bool Expanded { get; }
    /// <summary>每帧同步面板和大厅墙贴，仅在面板可见时调用 End。</summary>
    void Begin(bool visible, bool expand, bool lobbyNote);
    void End();
    void Title(string text);
    void Note(string text);
    bool Button(string caption);
    bool Toggle(string title, bool value);
    int Step(string title, int value, int min, int max, int scale);
}
