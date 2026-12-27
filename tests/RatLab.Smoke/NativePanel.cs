namespace RatLab.API;

// Only the renderer is replaced. Panel.LateUpdate still controls visibility and dispatches real options.
internal sealed class NativePanel
{
    public bool Expanded { get; private set; }

    public void Begin(bool visible, string notice)
    {
        UiProbe.Visible = visible;
        if (visible && UiProbe.Press("panel"))
            Expanded = !Expanded;
        UiProbe.Notice = notice;
    }

    public void End() { }
    public void Note(string text) => UiProbe.Notes.Add(text);
    public bool Toggle(string title, bool value) => UiProbe.Press(title) ? !value : value;

    public int Step(string title, int value, int min, int max)
    {
        if (value > min && UiProbe.Press(title + "-"))
            return value - 1;
        if (value < max && UiProbe.Press(title + "+"))
            return value + 1;
        return value;
    }
}
