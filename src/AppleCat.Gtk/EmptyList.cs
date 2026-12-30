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

using System.Runtime.InteropServices;

namespace AppleCat.Desktop;

/// <summary>
/// Has Tab go to a list with nothing in it. GTK's lists pass Tab on then, and what they scroll in takes the
/// keyboard, which has no name for a screen reader.
/// </summary>
internal static unsafe partial class EmptyList
{
    private const string Gtk4 = "libgtk-4.so.1";

    /// <summary>GTK's own answer to Tab. It has one for all of its lists.</summary>
    private static delegate* unmanaged<nint, int, int> _own;

    /// <param name="list">Any of them. The others follow it.</param>
    public static void TakeTab(Gtk.ListView list)
    {
        if (_own is not null)
        {
            return;
        }

        // Everything of GTK starts with the place of its class.
        var kind = *(nint*)list.Handle.DangerousGetHandle();
        var answer = (delegate* unmanaged<nint, int, int>*)(kind + Marshal.OffsetOf<Gtk.Internal.WidgetClassData>(nameof(Gtk.Internal.WidgetClassData.Focus)));
        _own = *answer;
        *answer = &OnFocus;
    }

    [UnmanagedCallersOnly]
    private static int OnFocus(nint list, int way)
    {
        if (_own(list, way) != 0)
        {
            return 1;
        }

        // From the list itself, Tab goes on.
        var rows = gtk_list_view_get_model(list);
        return (rows == 0 || g_list_model_get_n_items(rows) == 0) && gtk_widget_is_focus(list) == 0 ? gtk_widget_grab_focus(list) : 0;
    }

    [LibraryImport(Gtk4)]
    private static partial nint gtk_list_view_get_model(nint list);

    [LibraryImport(Gtk4)]
    private static partial int gtk_widget_is_focus(nint widget);

    [LibraryImport(Gtk4)]
    private static partial int gtk_widget_grab_focus(nint widget);

    [LibraryImport("libgio-2.0.so.0")]
    private static partial uint g_list_model_get_n_items(nint model);
}
