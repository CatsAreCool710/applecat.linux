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

/// <summary>
/// Gives text straight to the screen reader, in speech and braille, whatever program is in front.
/// Orca has this since version 49, and under another name since version 51. Cthulhu comes from Orca
/// and takes text the same way, also under two names.
/// </summary>
public sealed class Orca : IDisposable
{
    private static readonly string[] _names =
    [
        "org.gnome.Orca1.Service", "org.gnome.Orca.Service",
        "org.stormux.Cthulhu1.Service", "org.stormux.Cthulhu.Service",
    ];
    private readonly string? _address;
    private readonly Lock _lock = new();
    private DBusConnection? _bus;
    private volatile string? _name;

    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public Orca(string? address = null) => _address = address ?? DBusAddress.Session;

    /// <summary>One of them is running, and takes text.</summary>
    public bool IsThere => _name is not null;

    /// <summary>Starts to look out for them, as they can come and go.</summary>
    public async Task WatchAsync()
    {
        if (_address is null)
        {
            return;
        }

        var bus = new DBusConnection(_address);
        try
        {
            await bus.ConnectAsync().ConfigureAwait(false);
            await bus.WatchSignalAsync(
                "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameOwnerChanged",
                static (m, _) =>
                {
                    var reader = m.GetBodyReader();
                    var name = reader.ReadString();
                    reader.ReadString();
                    return (Name: name, Owner: reader.ReadString());
                },
                new Action<Notification<(string Name, string Owner)>>(n =>
                {
                    if (n.HasValue && _names.Contains(n.Value.Name))
                    {
                        _name = n.Value.Owner.Length > 0 ? n.Value.Name : _name == n.Value.Name ? null : _name;
                    }
                }),
                ObserverFlags.None, false, null).ConfigureAwait(false);
            var there = await bus.ListServicesAsync().ConfigureAwait(false);
            _name ??= Array.Find(_names, n => there.Contains(n));
            _bus = bus;
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException)
        {
            // No session bus, such as over SSH.
            ErrorLog.Write(e);
            bus.Dispose();
        }
    }

    /// <summary>Speaks, or returns false when none is there.</summary>
    public bool Say(string text)
    {
        if (_bus is not { } bus || _name is not { } name)
        {
            return false;
        }

        lock (_lock)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(name, "/" + name.Replace('.', '/'), name, "PresentMessage", "s", MessageFlags.NoReplyExpected);
            writer.WriteString(text);
            return bus.TrySendMessage(writer.CreateMessage());
        }
    }

    public void Dispose() => _bus?.Dispose();
}
