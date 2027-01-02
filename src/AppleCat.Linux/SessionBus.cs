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
using Tmds.DBus.Protocol;

namespace AppleCat.Linux;

/// <summary>Where the user's message bus is, over which programs of the desktop talk to each other.</summary>
public static partial class SessionBus
{
    /// <summary>
    /// Its address, or null when there is none. It isn't always told, such as over SSH, on a console
    /// or in a terminal multiplexer that was started before the desktop. It still has its usual place.
    /// </summary>
    public static string? Address => OperatingSystem.IsMacOS() ? null : Find(DBusAddress.Session, Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"), UsualFolder);

    /// <summary>Where systemd puts what lasts as long as the session.</summary>
    internal static string UsualFolder => $"/run/user/{getuid()}";

    internal static string? Find(string? told, string? folder, string usual)
    {
        if (!string.IsNullOrEmpty(told))
        {
            return told;
        }

        var bus = Path.Combine(string.IsNullOrEmpty(folder) ? usual : folder, "bus");
        return File.Exists(bus) ? "unix:path=" + bus : null;
    }

    [LibraryImport("libc")]
    private static partial uint getuid();
}
