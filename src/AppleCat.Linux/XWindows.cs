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

namespace AppleCat.Linux;

/// <summary>How a window of the desktop belongs to a terminal.</summary>
public enum WindowMatch
{
    None,

    /// <summary>The same program has it. That program can have several windows.</summary>
    Program,

    /// <summary>It is the window itself.</summary>
    Window,
}

/// <summary>
/// Asks an X server which window has the keyboard. That needs no window manager. It goes through xcb, as
/// Xlib ends the whole program when the server goes away, and AppleCat can outlive its desktop in tmux or
/// GNU Screen.
/// </summary>
public sealed unsafe partial class XWindows : IDisposable
{
    private const string Library = "libxcb.so.1";
    private const int MostParents = 32;
    private readonly nint _connection;
    private readonly uint _process;

    private XWindows(nint connection)
    {
        _connection = connection;
        var atom = (uint*)xcb_intern_atom_reply(connection, xcb_intern_atom(connection, 1, 11, "_NET_WM_PID"), 0);
        _process = atom == null ? 0 : atom[2];
        free((nint)atom);
    }

    /// <summary>The server can still be asked.</summary>
    public bool IsOpen => xcb_connection_has_error(_connection) == 0;

    /// <param name="authority">The file with what the server asks for, or null for the usual one.</param>
    public static XWindows? Open(string display, string? authority = null)
    {
        try
        {
            if (!string.IsNullOrEmpty(authority))
            {
                // The library only takes it from there. .NET has a copy of its own of all variables.
                _ = setenv("XAUTHORITY", authority, 1);
            }

            var connection = xcb_connect(display, 0);
            if (connection == 0 || xcb_connection_has_error(connection) != 0)
            {
                xcb_disconnect(connection);
                return null;
            }

            return new(connection);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // A system without X.
            return null;
        }
    }

    /// <summary>Whether the window with the keyboard is this one, or one of these programs. Null when no window has it, or nothing tells.</summary>
    public WindowMatch? Match(uint window, IReadOnlySet<int> programs)
    {
        ArgumentNullException.ThrowIfNull(programs);
        var reply = (uint*)xcb_get_input_focus_reply(_connection, xcb_get_input_focus(_connection), 0);
        var focus = reply == null ? 0 : reply[2];
        free((nint)reply);

        // These two mean nothing, and whatever is under the mouse.
        if (focus <= 1 || (window == 0 && programs.Count == 0))
        {
            return null;
        }

        // Terminals name the part with the text, and the keyboard can be with the window around it, or the other way around.
        var above = Parents(focus);
        if (window != 0 && (above.Contains(window) || Parents(window).Contains(focus)))
        {
            return WindowMatch.Window;
        }

        return above.Any(w => programs.Contains(ProcessOf(w))) ? WindowMatch.Program : WindowMatch.None;
    }

    public void Dispose() => xcb_disconnect(_connection);

    /// <summary>A window and those around it, without the one that covers the whole screen.</summary>
    private List<uint> Parents(uint window)
    {
        List<uint> all = [];
        while (window != 0 && all.Count < MostParents)
        {
            var tree = (uint*)xcb_query_tree_reply(_connection, xcb_query_tree(_connection, window), 0);
            if (tree == null)
            {
                break;
            }

            var (root, parent) = (tree[2], tree[3]);
            free((nint)tree);
            if (window == root)
            {
                break;
            }

            all.Add(window);
            window = parent;
        }

        return all;
    }

    private int ProcessOf(uint window)
    {
        if (_process == 0)
        {
            return 0;
        }

        const uint Number = 6;
        var reply = (uint*)xcb_get_property_reply(_connection, xcb_get_property(_connection, 0, window, _process, Number, 0, 1), 0);
        var process = reply != null && reply[4] == 1 && ((byte*)reply)[1] == 32 ? (int)reply[8] : 0;
        free((nint)reply);
        return process;
    }

    // A cookie is a struct with one number, which goes where a number goes. Without a place for an error, the library frees it.

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint xcb_connect(string display, nint screen);

    [LibraryImport(Library)]
    private static partial void xcb_disconnect(nint connection);

    [LibraryImport(Library)]
    private static partial int xcb_connection_has_error(nint connection);

    [LibraryImport(Library, StringMarshalling = StringMarshalling.Utf8)]
    private static partial uint xcb_intern_atom(nint connection, byte onlyIfThere, ushort length, string name);

    [LibraryImport(Library)]
    private static partial nint xcb_intern_atom_reply(nint connection, uint cookie, nint error);

    [LibraryImport(Library)]
    private static partial uint xcb_get_input_focus(nint connection);

    [LibraryImport(Library)]
    private static partial nint xcb_get_input_focus_reply(nint connection, uint cookie, nint error);

    [LibraryImport(Library)]
    private static partial uint xcb_query_tree(nint connection, uint window);

    [LibraryImport(Library)]
    private static partial nint xcb_query_tree_reply(nint connection, uint cookie, nint error);

    [LibraryImport(Library)]
    private static partial uint xcb_get_property(nint connection, byte deletes, uint window, uint property, uint type, uint offset, uint length);

    [LibraryImport(Library)]
    private static partial nint xcb_get_property_reply(nint connection, uint cookie, nint error);

    [LibraryImport("libc")]
    private static partial void free(nint memory);

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int setenv(string name, string value, int replaces);
}
