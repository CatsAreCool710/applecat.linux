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

/// <summary>
/// Shows suggestions above the message box, which keeps the keyboard. <see cref="Suggestions"/>
/// already speaks what is chosen, so nothing here needs to announce it.
/// </summary>
internal sealed class SuggestionList
{
    private readonly Gtk.Widget _box;
    private readonly Gtk.TextView _view;
    private readonly Action<int> _clicked;
    private readonly Gtk.ListBox _list = Gtk.ListBox.New();
    private readonly Gtk.Label _keys = Widgets.Text("").Margin(6, 4).Styled("dim");
    private readonly Gtk.ScrolledWindow _scrolled;
    private readonly Gtk.Box _inside;
    private Gtk.Popover? _popover;
    private IReadOnlyList<string> _shown = [];

    /// <param name="box">What they are shown above.</param>
    /// <param name="view">The message box that keeps the keyboard.</param>
    /// <param name="clicked">One was clicked.</param>
    public SuggestionList(Gtk.Widget box, Gtk.TextView view, Suggestions suggestions, Action<int> clicked)
    {
        (_box, _view, _clicked) = (box, view, clicked);
        _list.AccessibleRole = Gtk.AccessibleRole.List;
        _list.Named("Suggestions");
        (_list.CanFocus, _list.ActivateOnSingleClick) = (false, true);
        _list.OnRowActivated += (_, e) => _clicked(e.Row.GetIndex());
        _scrolled = Gtk.ScrolledWindow.New();
        _scrolled.SetPolicy(Gtk.PolicyType.Never, Gtk.PolicyType.Automatic);
        _scrolled.SetChild(_list);
        (_scrolled.PropagateNaturalHeight, _scrolled.PropagateNaturalWidth, _scrolled.MaxContentHeight, _scrolled.CanFocus) = (true, true, 220, false);
        _inside = Widgets.Column(0, _scrolled, _keys).Styled("box");
        _inside.WidthRequest = 260;
        suggestions.Changed += Show;
    }

    internal void Show(ShownSuggestions? all)
    {
        if (all is null)
        {
            Widgets.SetSuggestion(_view, null);
            if (_popover is { } old)
            {
                _popover = null;
                old.Popdown();
                old.SetChild(null);
                old.Unparent();
            }

            return;
        }

        if (!all.Rows.SequenceEqual(_shown))
        {
            _shown = all.Rows;
            Widgets.SetSuggestion(_view, null);
            _list.RemoveAll();
            foreach (var row in all.Rows)
            {
                var item = Gtk.ListBoxRow.New();
                item.AccessibleRole = Gtk.AccessibleRole.ListItem;
                item.SetChild(Widgets.Text(row, wraps: false).Margin(6, 2));
                _list.Append(item);
            }
        }

        var chosen = all.Chosen < 0 ? null : _list.GetRowAtIndex(all.Chosen);
        _list.SelectRow(chosen);
        _keys.SetText(all.Keys);
        _keys.Visible = all.Keys.Length > 0;
        if (_popover is null)
        {
            _popover = Gtk.Popover.New();
            (_popover.Autohide, _popover.HasArrow, _popover.Position, _popover.Halign, _popover.CanFocus) = (false, false, Gtk.PositionType.Top, Gtk.Align.Start, false);
            _popover.AccessibleRole = Gtk.AccessibleRole.Group;
            _popover.SetChild(_inside);
            _popover.SetParent(_box);
            _popover.Popup();
        }

        Widgets.SetSuggestion(_view, chosen);

        // The place of a row is only known once it was laid out.
        Widgets.Later(() =>
        {
            if (chosen?.GetParent() is not null && chosen.ComputeBounds(_list, out var place))
            {
                _scrolled.GetVadjustment().ClampPage(place.GetY(), place.GetY() + place.GetHeight());
            }
        });
    }
}
