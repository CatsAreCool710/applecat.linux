// AppleCat, an accessible IRC client for Linux
// Copyright (C) 2026 Jeremiah Ticket
//
// This program is free software: you can redistribute it and/or modify it under
// the terms of the GNU General Public License as published by the Free Software
// Foundation, either version 3 of the License, or (at your option) any later
// version.
//
// This program is distributed in the hope that it will be useful, but WITHOUT ANY
// WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A
// PARTICULAR PURPOSE. See the GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License along with
// this program. If not, see <https://www.gnu.org/licenses/>.
//
// SPDX-License-Identifier: GPL-3.0-or-later

using AppleCat.Core;
using AppleCat.Forms;
using AppleCat.Irc.Text;

namespace AppleCat.Desktop;

/// <summary>
/// Buttons for how the text in the message box looks. Tab stops once at all of them, and the arrows go
/// from one to the next. After each, the keyboard is back in the message box, to go on typing.
/// </summary>
internal sealed class FormatBar
{
    private readonly WriteBox _box;
    private readonly Gtk.Box _row;
    private readonly List<(Gtk.Button Button, char Code)> _buttons = [];

    /// <param name="use">Does something as if the user were at this message box. A screen reader can press a button from anywhere.</param>
    public FormatBar(WriteBox box, ChatActions actions, Action<Action> use)
    {
        _box = box;

        // What it is can only be said while it is made.
        _row = Gtk.Box.NewWithProperties([new("accessible-role", new GObject.Value(Gtk.AccessibleRole.Toolbar))]);
        _row.Spacing = 2;
        _row.Margin(4, 0).Styled("format-bar").Named("Formatting");
        foreach (var (action, sign, code) in actions.FormatBar)
        {
            var id = action.Id;
            var button = code == '\0' ? Gtk.Button.New() : Gtk.ToggleButton.New();

            // The one for emoji comes with GTK, and not every system has a font with emoji.
            Gtk.Widget face = id == "emoji" ? Gtk.Image.NewFromIconName("face-smile-symbolic") : Gtk.Label.New(sign).Styled("format-" + id);
            face.AccessibleRole = Gtk.AccessibleRole.Presentation;
            button.SetChild(face);
            button.Named(action.Name);
            button.OnClicked += (_, _) => use(() => Press(actions, id));
            button.Focusable = _buttons.Count == 0;
            _buttons.Add((button, code));
            _row.Append(button);
        }

        _row.OnKey(keys => keys.ToString() switch
        {
            "Right" => Move(1),
            "Left" => Move(-1),
            "Home" => Move(-_buttons.Count),
            "End" => Move(_buttons.Count),
            _ => false,
        });
        ShowKeys(actions);
        box.Moved += Update;
    }

    public Gtk.Widget Widget => _row;

    /// <summary>The keys that do the same are in the tips, and the user can change them.</summary>
    public void ShowKeys(ChatActions actions)
    {
        foreach (var ((button, _), (action, _, _)) in _buttons.Zip(actions.FormatBar))
        {
            button.TooltipText = actions.KeysOf(action) is { } keys ? $"{action.Name} ({keys.Shown})" : action.Name;
            Widgets.SetDescription(button, actions.KeysOf(action)?.Shown ?? "");
        }
    }

    /// <summary>Shows which styles there are at the caret, or in all of what is selected.</summary>
    public void Update()
    {
        if (!_row.Visible)
        {
            return;
        }

        var style = _box.Writing.StyleNow;
        foreach (var (button, code) in _buttons)
        {
            if (button is Gtk.ToggleButton toggle && IsOn(style, code) is var isOn && toggle.Active != isOn)
            {
                toggle.Active = isOn;
            }
        }
    }

    internal static bool IsOn(TextStyle style, char code) => code switch
    {
        '\u0002' => style.Bold,
        '\u001d' => style.Italic,
        '\u001f' => style.Underline,
        '\u001e' => style.Strikethrough,
        _ => false,
    };

    private void Press(ChatActions actions, string id)
    {
        if (actions.All.FirstOrDefault(a => a.Id == id) is not { } action || !action.CanRun())
        {
            // The button has changed already.
            Update();
            return;
        }

        var (start, length) = _box.Selection;
        action.Run();
        if (length > 0 && _box.Selection is (var caret, 0) && caret > start)
        {
            // It stays selected, for one more style.
            _box.Select(start, caret - start);
        }

        Update();
    }

    private bool Move(int by)
    {
        var at = _buttons.FindIndex(b => b.Button.HasFocus);
        var to = Math.Clamp(at + by, 0, _buttons.Count - 1);
        if (at >= 0 && to != at)
        {
            _buttons[to].Button.Focusable = true;
            _buttons[to].Button.GrabFocus();
            _buttons[at].Button.Focusable = false;
        }

        return at >= 0;
    }
}
