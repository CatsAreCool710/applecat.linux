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
/// The program's icon in a dock or panel: a number on it, whether it asks to be looked at, and what is in
/// its menu besides the usual. Those that know it listen for this signal: Plasma's and Ubuntu's for the
/// number, and Ubuntu's for the menu. For the others, nothing happens.
/// </summary>
public sealed class LauncherIcon : IDisposable
{
    internal const string Interface = "com.canonical.Unity.LauncherEntry";
    private const string Path = "/com/canonical/unity/launcherentry/1";

    private readonly string? _address;
    private Task<DBusConnection?>? _bus;
    private readonly IconMenu _menu = new();
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;
    private (int Count, bool IsAlert)? _told;
    private (int Count, bool IsAlert) _wanted;
    private bool _isTelling;
    private bool _isDisposed;

    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public LauncherIcon(string? address = null)
    {
        _address = address ?? SessionBus.Address;
        _menu.Chosen += entry =>
        {
            if (_context is null)
            {
                entry.Run?.Invoke();
            }
            else
            {
                _context.Post(_ => entry.Run?.Invoke(), null);
            }
        };
    }

    /// <summary>What is in the menu of the icon, for a dock that shows it.</summary>
    public void Show(IReadOnlyList<IconEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (_menu.Show(entries) && _bus is { IsCompletedSuccessfully: true, Result: { } bus })
        {
            bus.TrySendMessage(_menu.News(bus));
        }
    }

    /// <summary>Shows that so many wait, or no number for none. Only what is new is told.</summary>
    public async Task ShowAsync(int count, bool isAlert)
    {
        _wanted = (count, isAlert);
        if (_isTelling || _isDisposed)
        {
            return;
        }

        _isTelling = true;
        try
        {
            while (_wanted != _told && !_isDisposed)
            {
                if (await (_bus ??= ConnectAsync()) is not { } bus)
                {
                    return;
                }

                _told = _wanted;
                using var writer = bus.GetMessageWriter();
                writer.WriteSignalHeader(null, Path, Interface, "Update", "sa{sv}");
                writer.WriteString($"application://{Registration.Id}.desktop");
                writer.WriteDictionary(Values(_wanted.Count, _wanted.IsAlert));
                bus.TrySendMessage(writer.CreateMessage());
            }
        }
        finally
        {
            _isTelling = false;
        }
    }

    internal static Dictionary<string, VariantValue> Values(int count, bool isAlert) => new()
    {
        ["count"] = (long)count,
        ["count-visible"] = count > 0,
        ["urgent"] = isAlert,
        ["quicklist"] = IconMenu.MenuPath,
    };

    public void Dispose()
    {
        // The number goes away with the connection.
        _isDisposed = true;
        if (_bus is { IsCompletedSuccessfully: true, Result: { } bus })
        {
            bus.Dispose();
        }
    }

    private async Task<DBusConnection?> ConnectAsync()
    {
        if (_address is null)
        {
            return null;
        }

        var bus = new DBusConnection(_address);
        try
        {
            await bus.ConnectAsync();
            bus.AddMethodHandler(_menu);
            await bus.WatchSignalAsync(
                "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameOwnerChanged",
                static (message, _) =>
                {
                    var reader = message.GetBodyReader();
                    var name = reader.ReadString();
                    reader.ReadString();
                    return name is "org.kde.plasmashell" or "org.gnome.Shell" or "com.canonical.Unity" && reader.ReadString().Length > 0;
                },
                new Action<Notification<bool>>(change =>
                {
                    if (change is { HasValue: true, Value: true } && !_isDisposed)
                    {
                        // The new dock has never heard the previous count.
                        _told = null;
                        _ = ShowAsync(_wanted.Count, _wanted.IsAlert);
                    }
                }), _context, ObserverFlags.None, null);
            if (_isDisposed)
            {
                bus.Dispose();
                return null;
            }

            return bus;
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException)
        {
            ErrorLog.Write(e);
            bus.Dispose();
            return null;
        }
    }
}
