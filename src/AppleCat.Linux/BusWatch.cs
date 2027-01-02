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

/// <summary>The desktop can go away while the terminal keeps running. Look up the address again on each try.</summary>
internal sealed class BusWatch(string? address, TimeProvider? clock = null) : IDisposable
{
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private bool _opening;
    private bool _disposed;
    private bool _told;
    private static int _missing;
    private long? _triedAt;
    private volatile DBusConnection? _bus;

    public DBusConnection? Current => _bus;
    public event Action? Lost;

    public async Task WatchAsync(Func<DBusConnection, Task> prepare, bool now = false, Func<string, Task<string?>>? find = null)
    {
        lock (_gate)
        {
            if (_disposed || _opening || _bus is not null || (!now && _triedAt is { } at && _clock.GetElapsedTime(at) < TimeSpan.FromMinutes(1)))
            {
                return;
            }

            _opening = true;
            _triedAt = _clock.GetTimestamp();
        }

        DBusConnection? bus = null;
        try
        {
            if ((address ?? SessionBus.Address) is not { } session)
            {
                if (Interlocked.Exchange(ref _missing, 1) == 0 && !OperatingSystem.IsMacOS())
                {
                    ErrorLog.Write("There is no desktop session bus");
                }

                return;
            }

            if ((find is null ? session : await find(session).WaitAsync(Limit)) is not { } target)
            {
                return;
            }

            bus = new DBusConnection(target);
            await ConnectAsync(bus).WaitAsync(Limit);
            lock (_gate)
            {
                if (_disposed)
                {
                    bus.Dispose();
                    return;
                }

                _bus = bus;
            }

            await prepare(bus).WaitAsync(Limit);
            _ = WatchEndAsync(bus);
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException or TimeoutException or System.Net.Sockets.SocketException)
        {
            if (!_told && !_disposed && e is not DBusErrorReplyException { ErrorName: "org.freedesktop.DBus.Error.ServiceUnknown" })
            {
                _told = true;
                ErrorLog.Write(e);
            }

            if (bus is not null)
            {
                if (Current == bus)
                {
                    Forget(bus);
                }
                else
                {
                    bus.Dispose();
                }
            }
        }
        finally
        {
            lock (_gate)
            {
                _opening = false;
            }
        }
    }

    internal static async Task ConnectAsync(DBusConnection bus) => await bus.ConnectAsync();

    private async Task WatchEndAsync(DBusConnection bus)
    {
        await bus.DisconnectedAsync();
        Forget(bus);
    }

    public void Forget(DBusConnection bus, bool again = false)
    {
        lock (_gate)
        {
            if (bus != _bus)
            {
                return;
            }

            _bus = null;
            _triedAt = again ? null : _clock.GetTimestamp();
        }

        Lost?.Invoke();
        bus.Dispose();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
        }

        if (_bus is { } bus)
        {
            Forget(bus);
        }
    }
}
