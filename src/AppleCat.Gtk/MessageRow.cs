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

using System.Globalization;
using AppleCat.Core;
using AppleCat.Forms;
using AppleCat.Irc.Protocol;

namespace AppleCat.Desktop;

/// <summary>How messages look, by the settings. It is made again when they change.</summary>
internal sealed record MessageLook(Preferences Preferences, bool IsDark, Func<ChatLine, ServerRules> Rules, Func<string, ChatLine, bool> Open)
{
    public LineComposer Composer { get; } = new(Preferences, hasColors: true, Theme.Background(Preferences, IsDark));
}

/// <summary>A message in the list.</summary>
internal sealed class MessageRow : IRow<ChatLine>
{
    private readonly Func<MessageLook> _look;
    private readonly Gtk.Label _time = Widgets.Text("", wraps: false).Styled("time");
    private readonly Gtk.Label _head = Widgets.Text("", wraps: false);
    private readonly Gtk.Label _text = Widgets.Text("");
    private readonly Gtk.Box _first;
    private readonly Gtk.Box _whole;
    private ChatLine? _line;

    public MessageRow(Func<MessageLook> look)
    {
        _look = look;
        _time.Valign = Gtk.Align.Start;
        _head.Valign = Gtk.Align.Start;
        _text.Hexpand = true;
        _first = Widgets.Row(6, _time, _head, _text);
        _whole = Widgets.Column(0, _first).Styled("message");
        foreach (var label in new[] { _head, _text })
        {
            // Links open with the mouse. By keyboard, Enter opens those of the message, so that Tab doesn't stop at each.
            label.CanFocus = false;
            label.OnActivateLink += (_, e) => _line is { } line && _look().Open(e.Uri, line);
        }
    }

    public Gtk.Widget Widget => _whole;

    public void Show(ChatLine line)
    {
        _line = line;
        var look = _look();
        var p = look.Preferences;
        var (time, head, text) = look.Composer.Compose(line, look.Rules(line));
        var isGrouped = p.Layout == MessageLayout.Grouped && line.IsChat;
        if (line.Kind == LineKind.NewMessages)
        {
            _whole.AddCssClass("unread");
        }
        else
        {
            _whole.RemoveCssClass("unread");
        }

        _time.SetText(time);
        _time.Visible = time.Length > 0;
        _head.SetMarkup(Markup.Of(head));
        _head.Visible = head.Count > 0 || (p.Layout == MessageLayout.Columns && line.IsChat);
        _head.WidthRequest = p.Layout == MessageLayout.Columns ? (int)(p.NickColumnWidth * p.TextScale) : -1;
        _head.Xalign = p.Layout == MessageLayout.Columns ? 1 : 0;
        _head.Ellipsize = p.Layout == MessageLayout.Columns ? Pango.EllipsizeMode.End : Pango.EllipsizeMode.None;
        var markup = Markup.Of(text);
        _text.SetMarkup(p.LineHeight == 100 ? markup : string.Create(CultureInfo.InvariantCulture, $"<span line_height=\"{p.LineHeight / 100d}\">{markup}</span>"));
        PutText(isGrouped);
        if (p.ShadesRows && line.IsShaded)
        {
            _whole.AddCssClass("shaded");
        }
        else
        {
            _whole.RemoveCssClass("shaded");
        }
    }

    /// <summary>Beside the nick, or below it.</summary>
    private void PutText(bool isBelow)
    {
        var place = isBelow ? _whole : _first;
        if (_text.GetParent() is Gtk.Box now && now != place)
        {
            now.Remove(_text);
            place.Append(_text);
        }
    }
}
