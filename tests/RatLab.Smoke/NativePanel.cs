using System.Collections.Generic;

namespace RatLab.Config;

// Only the renderer is replaced. Panel.LateUpdate still controls visibility and dispatches real options.
internal sealed class NativePanel : RatLab.API.IPanelView
{
    private string _pressed;
    private bool _disposed;
    public bool Expanded => UiProbe.Expanded;

    public void Dispose()
    {
        _disposed = true;
        UiProbe.Visible = UiProbe.Expanded = UiProbe.LobbyNote = false;
        UiProbe.LobbyNoteClears++;
    }

    public void Begin(bool visible, bool expand, bool lobbyNote)
    {
        if (_disposed)
            throw new System.ObjectDisposedException(nameof(NativePanel));
        UiProbe.Notes.Clear();
        UiProbe.PageRows.Clear();
        UiProbe.Buttons.Clear();
        UiProbe.Navigation.Clear();
        UiProbe.Toggles.Clear();
        UiProbe.Steps.Clear();
        UiProbe.Scales.Clear();
        UiProbe.MapChoices = null;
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

    public void Note(string text)
    {
        UiProbe.PageRows.Add(text);
        UiProbe.Notes.Add(text);
    }
    public void Title(string text)
    {
        UiProbe.PageRows.Clear(); // Keep the page body separate from the back button and title.
        UiProbe.Notes.Add(text);
    }
    public bool Button(string caption)
    {
        UiProbe.PageRows.Add(caption);
        UiProbe.Buttons.Add(caption);
        UiProbe.Navigation.Add(caption);
        return Pressed(caption);
    }
    public bool Toggle(string title, bool value)
    {
        UiProbe.PageRows.Add(title);
        if (!RatLab.API.Panel.ReadOnly && Pressed(title))
            value = !value;
        UiProbe.Toggles.Add(title, value);
        return value;
    }

    public bool Feature(string title, bool value, out bool open)
    {
        open = Button(title + " ›");
        return Toggle(title, value);
    }

    public int Step(string title, int value, int min, int max, int scale)
    {
        UiProbe.Scales[title] = scale;
        return Adjust(title, value, min, max);
    }

    public int Choice(string title, int value, IReadOnlyList<string> choices)
    {
        // The native read-only renderer gets one localized value, never the host's editable list.
        if (RatLab.API.Panel.ReadOnly && (choices.Count != 1 || value != 0))
            throw new System.InvalidOperationException("Unexpected editable choices on the guest panel: " + title);
        if (title is "地图" or "Map")
            UiProbe.MapChoices = choices;
        value = Adjust(title, value, 0, choices.Count - 1);
        UiProbe.Notes.Add(choices[value]);
        return value;
    }

    private int Adjust(string title, int value, int min, int max)
    {
        UiProbe.PageRows.Add(title);
        if (!RatLab.API.Panel.ReadOnly)
        {
            if (value > min && Pressed(title + "-"))
                value--;
            else if (value < max && Pressed(title + "+"))
                value++;
        }
        // Begin clears the probe. A duplicate on this page should fail instead of hiding the first row.
        UiProbe.Steps.Add(title, value);
        return value;
    }
}
