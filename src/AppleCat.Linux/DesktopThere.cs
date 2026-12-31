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

/// <summary>Whether there is a desktop that windows can be shown on.</summary>
public static partial class DesktopThere
{
    [LibraryImport("libwayland-client.so.0", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint wl_display_connect(string? name);

    [LibraryImport("libwayland-client.so.0")]
    private static partial void wl_display_disconnect(nint display);

    [LibraryImport("libX11.so.6", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint XOpenDisplay(string? name);

    [LibraryImport("libX11.so.6")]
    private static partial int XCloseDisplay(nint display);

    /// <summary>
    /// It is tried, because what the environment says can be from before, as in a terminal that was left
    /// running and is looked at from another computer. GTK itself can't be asked before it has started.
    /// </summary>
    /// <param name="value">Reads the environment.</param>
    public static bool IsThere(Func<string, string?> value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!NativeLibrary.TryLoad("libgtk-4.so.1", out _))
        {
            return false;
        }

        if (value("GDK_BACKEND") is { Length: > 0 } backends && !backends.Split(',').Any(b => b is "*" or "wayland" or "x11"))
        {
            // Someone chose a way that isn't known here, so it is GTK's to say.
            return true;
        }

        // Without a name, Wayland would also find the desktop of someone who only came in over SSH.
        return (value("WAYLAND_DISPLAY") is { Length: > 0 } wayland && Opens(() => wl_display_connect(wayland), wl_display_disconnect))
            || (value("DISPLAY") is { Length: > 0 } x && Opens(() => XOpenDisplay(x), d => _ = XCloseDisplay(d)));
    }

    private static bool Opens(Func<nint> open, Action<nint> close)
    {
        try
        {
            var display = open();
            if (display != 0)
            {
                close(display);
            }

            return display != 0;
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }
}
