namespace RatLab.Config;

// Only the renderer is replaced. Panel.LateUpdate still controls visibility and dispatches real options.
internal sealed class NativePanel : RatLab.API.IPanelView
{
    private string _pressed;
    public bool Expanded => UiProbe.Expanded;

    public void Dispose()
    {
        UiProbe.Visible = UiProbe.Expanded = UiProbe.LobbyNote = false;
        UiProbe.LobbyNoteClears++;
    }

    public void Begin(bool visible, bool expand, bool lobbyNote)
    {
        UiProbe.Notes.Clear();
        UiProbe.Buttons.Clear();
        UiProbe.Toggles.Clear();
        UiProbe.Steps.Clear();
        UiProbe.Scales.Clear();
        UiProbe.Visible = visible;
        UiProbe.LobbyNote = lobbyNote;
        if (lobbyNote && UiProbe.Press("lobby note"))
            RatLab.API.Panel.OpenSettings();
        if (!visible || expand)
        {
            _pressed = null;
            UiProbe.Expanded = visible;
        }
        else if (Pressed("panel"))
            UiProbe.Expanded = !Expanded;
    }

    // Like NativePanel, keep the click until End, even when the next frame has no new input.
    private bool Pressed(string caption)
    {
        if (UiProbe.Press(caption))
            _pressed = caption;
        return _pressed == caption;
    }

    public void End()
    {
        _pressed = null;
        UiProbe.PanelEnds++;
    }

    public void Note(string text) => UiProbe.Notes.Add(text);
    public void Title(string text) => Note(text);
    public bool Button(string caption)
    {
        UiProbe.Buttons.Add(caption);
        return Pressed(caption);
    }
    public bool Toggle(string title, bool value) =>
        UiProbe.Toggles[title] = !RatLab.API.Panel.ReadOnly && Pressed(title) ? !value : value;

    public int Step(string title, int value, int min, int max, int scale)
    {
        UiProbe.Scales[title] = scale;
        if (RatLab.API.Panel.ReadOnly)
            return UiProbe.Steps[title] = value;
        if (value > min && Pressed(title + "-"))
            value--;
        else if (value < max && Pressed(title + "+"))
            value++;
        return UiProbe.Steps[title] = value;
    }
}
