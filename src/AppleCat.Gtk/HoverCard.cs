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

namespace AppleCat.Desktop;

/// <summary>A card the user can move the pointer onto to read with a magnifier.</summary>
internal sealed class HoverCard
{
    private static HoverCard? _open;
    private readonly Gtk.Widget _source;
    private readonly Func<int, int, (object Key, Func<Task<Gtk.Widget?>> Read)?> _find;
    private readonly Gtk.EventControllerMotion _motion = Gtk.EventControllerMotion.New();
    private Gtk.Popover? _card;
    private object? _key;
    private bool _onCard;
    private bool _onSource;
    private int _change;

    public HoverCard(Gtk.Widget source, Func<int, int, (object Key, Func<Task<Gtk.Widget?>> Read)?> find)
    {
        (_source, _find) = (source, find);
        _motion.OnMotion += (_, e) => Move((int)e.X, (int)e.Y);
        _motion.OnLeave += (_, _) => Leave();
        source.AddController(_motion);
        source.OnUnmap += Hidden;
    }

    public static bool Escape(Gtk.Window window)
    {
        if (_open is not { } open || open._source.GetRoot() != window)
        {
            return false;
        }

        open.Close();
        return true;
    }

    private void Hidden(Gtk.Widget sender, EventArgs e) => Close();

    public void End()
    {
        Close();
        _source.OnUnmap -= Hidden;
        _source.RemoveController(_motion);
    }

    private void Move(int x, int y)
    {
        if (_find(x, y) is not var (key, read))
        {
            Leave();
            return;
        }

        if (Equals(key, _key))
        {
            _onSource = true;
            return;
        }

        Close();
        _onSource = true;
        _key = key;
        var change = ++_change;
        GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 450, () =>
        {
            if (change == _change && _onSource)
            {
                _ = ShowAsync();
            }

            return false;
        });

        async Task ShowAsync()
        {
            if (await read() is not { } content || change != _change || !_onSource || !_source.GetMapped())
            {
                return;
            }

            _open?.Close();
            _open = this;
            var popover = Gtk.Popover.New();
            _card = popover;
            popover.CanFocus = false;
            popover.Autohide = false;
            popover.SetChild(content);
            popover.SetParent(_source);
            using var place = new Gdk.Rectangle { X = x, Y = y, Width = 1, Height = 1 };
            popover.SetPointingTo(place);
            var motion = Gtk.EventControllerMotion.New();
            motion.OnEnter += (_, _) => _onCard = true;
            motion.OnLeave += (_, _) =>
            {
                _onCard = false;
                CloseIfAway();
            };
            popover.Watch(motion);
            popover.Popup();
        }
    }

    private void Leave()
    {
        if (_onSource)
        {
            _onSource = false;
            CloseIfAway();
        }
    }

    private void CloseIfAway()
    {
        if (_card is null)
        {
            Close();
            return;
        }

        var change = ++_change;
        GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, 300, () =>
        {
            if (!_onCard && !_onSource && change == _change)
            {
                Close();
            }

            return false;
        });
    }

    public void Close()
    {
        _change++;
        _onSource = false;
        _key = null;
        if (_card is { } card)
        {
            _open = null;
            _card = null;
            _onCard = false;
            card.Popdown();
            Widgets.TakeApart(card);
            Widgets.TakeApart(card.GetChild());
            card.SetChild(null);
            card.Unparent();
        }
    }
}
