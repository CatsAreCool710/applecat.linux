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

using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>Text to read, that can be gone through by letter and copied from.</summary>
internal sealed class TextWindow
{
    public TextWindow(Gtk.Window owner, string title, string text, bool startsAtEnd)
    {
        Window = Gtk.Window.New();
        Window.Title = title;
        Window.SetTransientFor(owner);
        Window.DestroyWithParent = true;
        Window.SetDefaultSize(640, 480);
        var view = Gtk.TextView.New().Named(title);
        view.Editable = false;
        view.AcceptsTab = false;
        view.WrapMode = Gtk.WrapMode.WordChar;
        view.Margin(6);
        var buffer = view.GetBuffer();
        buffer.SetText(text, -1);
        buffer.GetBounds(out var start, out var end);
        buffer.PlaceCursor(startsAtEnd ? end : start);
        var close = Widgets.Button("_Close", Window.Close);
        Window.OnCloseRequest += (_, _) =>
        {
            Window.Empty();
            return false;
        };
        close.Halign = Gtk.Align.End;
        Window.SetChild(Widgets.Column(0, Widgets.Scrolled(view), close.Margin(12, 8)));
        view.GetParent()!.Vexpand = true;
        Window.OnKey(keys =>
        {
            if (keys != new KeyChord("Escape", KeyModifiers.None))
            {
                return false;
            }

            Window.Close();
            return true;
        });
        Activity.Watch(Window);
        view.GrabFocus();
        if (startsAtEnd)
        {
            Widgets.Later(() => view.ScrollToMark(buffer.GetInsert(), 0, false, 0, 0));
        }
    }

    public Gtk.Window Window { get; }
}
