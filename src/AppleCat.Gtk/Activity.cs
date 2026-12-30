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

/// <summary>Whether the user is in one of our windows, and in which.</summary>
internal static class Activity
{
    private static readonly List<Gtk.Window> Windows = [];

    public static event Action? Changed;

    public static bool IsAny { get; private set; }

    /// <summary>The window of ours that is in front, or was last.</summary>
    public static Gtk.Window? Front => Windows.LastOrDefault();

    public static void Forget(Gtk.Window window) => Windows.Remove(window);

    public static void Watch(Gtk.Window window)
    {
        Windows.Insert(0, window);
        window.OnNew("is-active", () =>
        {
            if (window.GetIsActive() && Windows.Remove(window))
            {
                // The last one is the one in front.
                Windows.Add(window);
            }

            // Going from one of our windows to another, there is a moment without any.
            Widgets.Later(Look);
        });
        window.OnDestroy += (_, _) => Windows.Remove(window);
    }

    /// <summary>Looks again. Questions that the toolkit shows don't tell when they come and go.</summary>
    public static void Look()
    {
        var all = Gtk.Window.GetToplevels();
        var isAny = false;
        for (var i = 0u; i < all.GetNItems() && !isAny; i++)
        {
            isAny = all.GetObject(i) is Gtk.Window window && window.GetIsActive();
        }

        if (isAny != IsAny)
        {
            IsAny = isAny;
            Changed?.Invoke();
        }
    }
}
