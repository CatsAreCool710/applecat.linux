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

using AppleCat.Core;
using Tmds.DBus.Protocol;

namespace AppleCat.Linux;

/// <summary>Asks the desktop whether the user wants dark or light programs.</summary>
public static class ColorScheme
{
    private const string Portal = "org.freedesktop.portal.Desktop";

    /// <summary>True for dark, false for light, and null when the desktop doesn't say.</summary>
    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public static async Task<bool?> ReadAsync(string? address = null)
    {
        if ((address ?? DBusAddress.Session) is not { } bus)
        {
            return null;
        }

        try
        {
            using var connection = new DBusConnection(bus);
            await connection.ConnectAsync().ConfigureAwait(false);
            MessageBuffer Message()
            {
                using var writer = connection.GetMessageWriter();
                writer.WriteMethodCallHeader(Portal, "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Settings", "ReadOne", "ss");
                writer.WriteString("org.freedesktop.appearance");
                writer.WriteString("color-scheme");
                return writer.CreateMessage();
            }

            var value = await connection.CallMethodAsync(Message(), static (m, _) => m.GetBodyReader().ReadVariantValue(), null)
                .WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            return value.GetUInt32() switch { 1 => true, 2 => false, _ => null };
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException or TimeoutException)
        {
            // Not every desktop has it.
            return null;
        }
    }
}
