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

/// <summary>
/// Selected rows that were taken out of a list. Whoever only changed their place comes back at once,
/// and is selected again. When none does, the row that is there now takes their place.
/// </summary>
internal sealed class LostRows<T>
    where T : class
{
    private readonly List<T> _items = [];

    /// <summary>Where the one was that the keyboard was at, or else the first of them.</summary>
    private int _at = -1;

    public bool IsAny => _items.Count > 0;

    /// <summary>The one that the keyboard was at, or commands were about.</summary>
    public T? Lead { get; private set; }

    /// <summary>The list had the keyboard, and it was at that one.</summary>
    public bool HadFocus { get; private set; }

    /// <param name="lead">The one that the keyboard is at, if it goes too.</param>
    public void Add(IReadOnlyList<T> gone, int at, T? lead, bool hadFocus)
    {
        if (_items.Count == 0 || lead is not null)
        {
            _at = at;
        }

        _items.AddRange(gone);
        if (lead is not null)
        {
            (Lead, HadFocus) = (lead, hadFocus);
        }
    }

    /// <summary>Those that are back, which aren't lost any more.</summary>
    public IReadOnlyList<T> Back(IReadOnlyList<T> added)
    {
        List<T> back = _items.Count == 0 ? [] : [.. added.Where(_items.Contains)];
        back.ForEach(b => _items.Remove(b));
        return back;
    }

    /// <summary>The rest is gone for good. Gives the row to select when nothing else is, or -1.</summary>
    /// <param name="count">How many rows there are now.</param>
    public int End(int count)
    {
        var at = _items.Count > 0 && count > 0 ? Math.Min(_at, count - 1) : -1;
        Clear();
        return at;
    }

    public void Clear()
    {
        _items.Clear();
        (_at, Lead, HadFocus) = (-1, null, false);
    }
}
