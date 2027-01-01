using System;
using System.Collections.Generic;
using RatLab.API;

namespace RatLab.Config;

// Only the renderer is replaced. Panel.LateUpdate still controls visibility, walks the real options
// and decides which tabs, entries and rows count as changed.
//
// A scenario presses one key per frame through UiProbe.Click:
//   "panel"        the sticker that unfolds the board, or its close key
//   "lobby note"   the note on the lobby wall
//   "tab:<title>"  a tab
//   "<title> ›"    the name of a list entry, which shows its details on the next frame
//   "<title>"      the switch of an entry, a group or a row
//   "<title>+"     the plus or next key of a number or a choice, "<title>-" the other one
// Every other key is pressed by its caption.
internal sealed class Board : IPanelView
{
    private const string ChangesCard = "changes";
    // Groups open at this point of the frame, and the cards already headed on a sheet of paper.
    private readonly List<string> _groups = new();
    private readonly HashSet<string> _cards = new();
    private string _pressed;
    private bool _disposed, _bulk;
    private int _switches;
    public bool Expanded => UiProbe.Expanded;
    public bool Muted { private get; set; }
    // What Muted was before each open group. A group that is off fades its own rows.
    private readonly List<bool> _muted = new();

    public void Dispose()
    {
        _disposed = true;
        UiProbe.Visible = UiProbe.Expanded = UiProbe.LobbyNote = false;
        UiProbe.LobbyNoteClears++;
    }

    public void Begin(bool visible, bool expand, bool lobbyNote)
    {
        if (_disposed)
            throw new ObjectDisposedException(nameof(Board));
        UiProbe.Notes.Clear();
        UiProbe.PageRows.Clear();
        UiProbe.Buttons.Clear();
        UiProbe.Toggles.Clear();
        UiProbe.Steps.Clear();
        UiProbe.Scales.Clear();
        UiProbe.Tabs.Clear();
        UiProbe.ChangedTabs.Clear();
        UiProbe.Items.Clear();
        UiProbe.Marks.Clear();
        UiProbe.Pins.Clear();
        UiProbe.Changes.Clear();
        UiProbe.Faded.Clear();
        UiProbe.Tab = UiProbe.Pane = UiProbe.Footer = UiProbe.Status = null;
        UiProbe.Listing = UiProbe.StatusAlert = UiProbe.FooterPin = false;
        UiProbe.MapChoices = null;
        UiProbe.Visible = visible;
        UiProbe.LobbyNote = lobbyNote;
        _groups.Clear();
        _muted.Clear();
        _cards.Clear();
        _switches = 0;
        if (lobbyNote && UiProbe.Press("lobby note"))
            Panel.OpenSettings();
        if (!visible || expand)
        {
            _pressed = null;
            UiProbe.Expanded = visible;
        }
        else if (Pressed("panel"))
            UiProbe.Expanded = !Expanded;
    }

    // Like the board, keep the click until End, even when the next frame has no new input.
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
        // The board offers the two bulk keys to a host whose list has more than one switch. They work from the next frame.
        _bulk = Expanded && UiProbe.Listing && _switches > 1 && !Panel.ReadOnly;
        if (!_bulk)
            return;
        UiProbe.Buttons.Add(Plugin.Copy["board.all-on"]);
        UiProbe.Buttons.Add(Plugin.Copy["board.all-off"]);
    }

    public int Tabs(IReadOnlyList<string> titles, IReadOnlyList<bool> changed, int selected)
    {
        for (int i = 0; i < titles.Count; i++)
        {
            UiProbe.Tabs.Add(titles[i]);
            if (changed[i])
                UiProbe.ChangedTabs.Add(titles[i]);
            if (Pressed("tab:" + titles[i]))
                selected = i;
        }
        UiProbe.Tab = titles[selected];
        return selected;
    }

    public bool? Layout(string tab, bool list)
    {
        UiProbe.Listing = list;
        Muted = false;
        if (!_bulk)
            return null;
        if (Pressed(Plugin.Copy["board.all-on"]))
            return true;
        if (Pressed(Plugin.Copy["board.all-off"]))
            return false;
        return null;
    }

    public bool Item(string key, string title, Icon? icon, bool? value, bool? initial, Mark mark, bool selected, out bool next)
    {
        UiProbe.Items.Add(title);
        // Two players may share a display name, so a later mark replaces an earlier one.
        if (mark != Mark.None)
            UiProbe.Marks[title] = mark.ToString();
        next = value ?? false;
        if (value.HasValue)
        {
            _switches++;
            if (!Panel.ReadOnly && Pressed(title))
                next = !next;
            // Begin clears the probe. A duplicate on this page should fail instead of hiding the first row.
            UiProbe.Toggles.Add(title, next);
            if (Muted)
                UiProbe.Faded.Add(title);
        }
        return Pressed(title + " ›");
    }

    public bool Pane(string key, string title, Icon? icon, string reset)
    {
        UiProbe.Pane = title;
        return Key(reset);
    }

    public bool Group(string key, string title, bool? value, bool? initial)
    {
        // Modules share a card of a paper tab by its key, and only the first one writes the heading.
        bool shared = !UiProbe.Listing && _groups.Count == 0 && !_cards.Add(key);
        _groups.Add(key);
        _muted.Add(Muted);
        bool on = value ?? false;
        if (shared || key == ChangesCard || (title.Length == 0 && !value.HasValue))
            return on;
        UiProbe.PageRows.Add(title);
        if (!value.HasValue)
            return on;
        on = Switch(title, on, initial);
        Muted |= !on;
        return on;
    }

    public void EndGroup()
    {
        _groups.RemoveAt(_groups.Count - 1);
        Muted = _muted[_muted.Count - 1];
        _muted.RemoveAt(_muted.Count - 1);
    }

    // The note of changes on the Match tab is read on its own, apart from the rules around it.
    private bool InChanges => _groups.Contains(ChangesCard);

    public void Note(string text)
    {
        if (InChanges)
        {
            UiProbe.Changes.Add(text);
            return;
        }
        UiProbe.PageRows.Add(text);
        UiProbe.Notes.Add(text);
    }

    public bool Button(string caption)
    {
        if (!InChanges)
            UiProbe.PageRows.Add(caption);
        return Key(caption);
    }

    // A key outside the rows, or a button row. A null caption means the board does not draw it.
    private static void Record(string caption) => UiProbe.Buttons.Add(caption);

    private bool Key(string caption)
    {
        if (caption == null)
            return false;
        Record(caption);
        return Pressed(caption);
    }

    public bool Toggle(string title, bool value, bool? initial)
    {
        UiProbe.PageRows.Add(title);
        return Switch(title, value, initial);
    }

    private bool Switch(string title, bool value, bool? initial)
    {
        int? start = initial.HasValue ? initial.Value ? 1 : 0 : null;
        if (!Panel.ReadOnly && Pressed(title))
            value = !value;
        UiProbe.Toggles.Add(title, value);
        if (Muted)
            UiProbe.Faded.Add(title);
        Pin(title, value ? 1 : 0, start);
        return value;
    }

    public int Step(string title, int value, int min, int max, int scale, int step, int? initial)
    {
        UiProbe.Scales[title] = scale;
        return Adjust(title, value, min, max, step, initial);
    }

    public int Choice(string title, int value, IReadOnlyList<string> choices, int? initial)
    {
        // The guest gets one localized value, never the host's editable list.
        if (Panel.ReadOnly && (choices.Count != 1 || value != 0))
            throw new InvalidOperationException("Unexpected editable choices on the guest board: " + title);
        if (title is "地图" or "Map")
            UiProbe.MapChoices = choices;
        value = Adjust(title, value, 0, choices.Count - 1, 1, initial);
        UiProbe.Notes.Add(choices[value]);
        return value;
    }

    private int Adjust(string title, int value, int min, int max, int step, int? initial)
    {
        UiProbe.PageRows.Add(title);
        if (!Panel.ReadOnly)
        {
            if (value > min && Pressed(title + "-"))
                value = Math.Max(min, value - step);
            else if (value < max && Pressed(title + "+"))
                value = Math.Min(max, value + step);
        }
        UiProbe.Steps.Add(title, value);
        if (Muted)
            UiProbe.Faded.Add(title);
        Pin(title, value, initial);
        return value;
    }

    // A changed row carries a pin that names its default. A guest's choice arrives with −1: changed, default unknown.
    private static void Pin(string title, int value, int? initial)
    {
        if (initial.HasValue && initial.Value != value)
            UiProbe.Pins.Add(title, initial.Value);
    }

    public bool Footer(string note, bool changed, string reset, string status, bool alert)
    {
        UiProbe.Footer = note;
        UiProbe.FooterPin = changed;
        UiProbe.Status = status;
        UiProbe.StatusAlert = alert;
        return Key(reset);
    }
}
