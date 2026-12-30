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

using System.Text;
using AppleCat.Forms;
using AppleCat.Irc.Text;

namespace AppleCat.Desktop;

/// <summary>Text to read, that can be gone through by letter and copied from.</summary>
internal sealed class TextWindow
{
    public TextWindow(Gtk.Window owner, string title, string text, bool startsAtEnd, IReadOnlyList<TextSpan>? parts = null)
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
        Format(buffer, parts);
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

    /// <summary>GTK counts characters, so that even a letter that needs two code units takes just one place.</summary>
    internal static void Format(Gtk.TextBuffer buffer, IReadOnlyList<TextSpan>? parts)
    {
        if (parts is not { Count: > 0 })
        {
            return;
        }

        var (composer, colors) = Theme.ForReading();
        var tags = new Dictionary<Look, Gtk.TextTag>();
        var offset = 0;
        foreach (var (text, style) in parts)
        {
            var start = offset;
            offset += text.EnumerateRunes().Count();
            var look = composer.ForReading(style);
            if (look == default)
            {
                continue;
            }

            if (!tags.TryGetValue(look, out var tag))
            {
                tag = Gtk.TextTag.New(null);
                if (look.IsBold)
                {
                    tag.Weight = (int)Pango.Weight.Bold;
                }

                if (look.IsItalic)
                {
                    tag.Style = Pango.Style.Italic;
                }

                if (look.IsUnderlined)
                {
                    tag.Underline = Pango.Underline.Single;
                }

                tag.Strikethrough = look.IsStruck;
                if ((look.IsReversed ? colors.Back : look.Front) is { } front)
                {
                    tag.Foreground = Theme.Hex(front);
                    // Keep the pair together even if the desktop changes while this window is open.
                    tag.Background = Theme.Hex(colors.Back);
                }

                if ((look.IsReversed ? colors.Text : look.Back) is { } back)
                {
                    tag.Background = Theme.Hex(back);
                }

                tags.Add(look, tag);
                buffer.GetTagTable().Add(tag);
            }

            buffer.GetIterAtOffset(out var from, start);
            buffer.GetIterAtOffset(out var to, offset);
            buffer.ApplyTag(tag, from, to);
        }
    }
}
