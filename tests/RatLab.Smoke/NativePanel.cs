namespace RatLab.Config;

internal static class LobbyNote
{
    public static void Clear() => UiProbe.LobbyNoteClears++;
    public static void Update(bool enabled)
    {
        UiProbe.LobbyNote = enabled;
        if (enabled && UiProbe.Press("lobby note"))
            RatLab.API.Panel.OpenSettings();
    }
}

// Only the renderer is replaced. Panel.LateUpdate still controls visibility and dispatches real options.
internal sealed class NativePanel : RatLab.API.IPanelView
{
    public bool Expanded => UiProbe.Expanded;

    public void Begin(bool visible, bool expand, bool lobbyNote)
    {
        UiProbe.Notes.Clear();
        UiProbe.Toggles.Clear();
        UiProbe.Steps.Clear();
        UiProbe.Scales.Clear();
        UiProbe.Visible = visible;
        LobbyNote.Update(lobbyNote);
        if (!visible || expand)
            UiProbe.Expanded = visible;
        else if (UiProbe.Press("panel"))
            UiProbe.Expanded = !Expanded;
    }

    public void End() { }
    public void Note(string text) => UiProbe.Notes.Add(text);
    public void Title(string text) => Note(text);
    public bool Button(string caption) => UiProbe.Press(caption);
    public bool Toggle(string title, bool value) => UiProbe.Toggles[title] = UiProbe.Press(title) ? !value : value;

    public int Step(string title, int value, int min, int max, int scale)
    {
        UiProbe.Scales[title] = scale;
        if (value > min && UiProbe.Press(title + "-"))
            value--;
        else if (value < max && UiProbe.Press(title + "+"))
            value++;
        return UiProbe.Steps[title] = value;
    }
}
