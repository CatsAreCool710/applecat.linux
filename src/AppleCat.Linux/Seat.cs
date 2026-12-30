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
using Tmds.DBus.Protocol;

namespace AppleCat.Linux;

/// <summary>
/// Which console of the computer is in front, those that Ctrl+Alt+F1 and so on go to, and whether it
/// is a desktop or text. It decides which screen reader the user hears right now.
/// </summary>
public sealed class Seat : IDisposable
{
    private const string Login = "org.freedesktop.login1";
    private readonly string _active;
    private readonly string? _address;
    private DBusConnection? _bus;
    private bool _hasFailed;
    private int _askedFor;
    private long _askedAt;
    private readonly int _desktop;
    private readonly TimeProvider _clock;

    /// <param name="active">The file that names the console in front, for tests.</param>
    /// <param name="address">The bus to use instead of the system's, for tests.</param>
    /// <param name="desktop">The number of the console where the desktop version has its windows.</param>
    /// <param name="clock">For asking again without waiting in tests.</param>
    public Seat(string active = "/sys/class/tty/tty0/active", string? address = null, string? desktop = null, TimeProvider? clock = null)
    {
        (_active, _address) = (active, address ?? DBusAddress.System ?? "unix:path=/run/dbus/system_bus_socket");
        _desktop = NumberOf("tty" + desktop);
        _clock = clock ?? TimeProvider.System;
    }

    /// <summary>The number of the console in front, or 0 when there are none, such as over SSH or in a container.</summary>
    public int Front
    {
        get
        {
            try
            {
                return NumberOf(File.ReadAllText(_active).Trim());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return 0;
            }
        }
    }

    /// <summary>The one in front shows text and no desktop. Null when that isn't known.</summary>
    public bool? IsText { get; private set; }

    /// <summary>The number in a name such as tty3 or /dev/tty3, or 0 for any other terminal.</summary>
    public static int NumberOf(string? terminal)
    {
        var name = Path.GetFileName(terminal ?? "");
        return name.StartsWith("tty", StringComparison.Ordinal) && int.TryParse(name.AsSpan(3), NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : 0;
    }

    /// <summary>Asks again while it shows text, as a desktop can start on the same console.</summary>
    public async Task TickAsync()
    {
        var front = Front;
        if (front == 0 || (front == _askedFor && (IsText != true || _clock.GetElapsedTime(_askedAt) < TimeSpan.FromSeconds(30))))
        {
            return;
        }

        (_askedFor, _askedAt) = (front, _clock.GetTimestamp());
        if (front == _desktop || _hasFailed)
        {
            IsText = front == _desktop ? false : null;
            return;
        }

        try
        {
            if (_bus is null)
            {
                var bus = new DBusConnection(_address!);
                await bus.ConnectAsync();
                _bus = bus;
            }

            var session = await _bus.CallMethodAsync(Ask(_bus, "/org/freedesktop/login1/seat/seat0", "Seat", "ActiveSession"), static (Message m, object? _) =>
            {
                var reader = m.GetBodyReader();
                return reader.ReadVariantValue().GetItem(1).GetObjectPathAsString();
            });

            // Without anyone logged in there, it asks for a name.
            var text = session == "/" || (await Property("Type") is not ("x11" or "wayland" or "mir") && await Property("Display") == "");
            if (_askedFor == front)
            {
                IsText = text;
            }

            Task<string> Property(string name) => _bus.CallMethodAsync(Ask(_bus, session, "Session", name),
                static (Message m, object? _) => m.GetBodyReader().ReadVariantValue().GetString());
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException or TimeoutException)
        {
            // Another system than systemd. It isn't asked again.
            if (_askedFor == front)
            {
                (_hasFailed, IsText) = (true, null);
            }
        }
    }

    public void Dispose() => _bus?.Dispose();

    private static MessageBuffer Ask(DBusConnection bus, string path, string type, string property)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Login, path, "org.freedesktop.DBus.Properties", "Get", "ss", MessageFlags.None);
        writer.WriteString($"{Login}.{type}");
        writer.WriteString(property);
        return writer.CreateMessage();
    }
}
