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
/// The program whose window is active, as the accessibility system of the desktop tells it, on X11 and
/// Wayland alike. It only knows of programs that a screen reader can read. When one without that comes
/// to the front, all it says is that the one before is no longer there.
/// </summary>
public sealed class ActiveProgram : IDisposable
{
    private const string Events = "org.a11y.atspi.Event.Window";
    private const string Registry = "org.a11y.atspi.Registry";
    private readonly string? _address;
    private DBusConnection? _bus;
    private string _sender = "";

    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public ActiveProgram(string? address = null) => _address = address ?? SessionBus.Address;

    /// <summary>The number of its process, or null when that isn't known.</summary>
    public int? Process { get; private set; }

    /// <summary>Starts to listen. Without such a system nothing happens, and it isn't started for this.</summary>
    public async Task WatchAsync()
    {
        if (_address is null)
        {
            return;
        }

        try
        {
            string address;
            using (var session = new DBusConnection(_address))
            {
                await session.ConnectAsync().ConfigureAwait(false);
                if (!(await session.ListServicesAsync().ConfigureAwait(false)).Contains("org.a11y.Bus"))
                {
                    return;
                }

                address = await session.CallMethodAsync(AskAddress(session), static (Message m, object? _) => m.GetBodyReader().ReadString()).ConfigureAwait(false);
            }

            var bus = new DBusConnection(address);
            _bus = bus;
            await bus.ConnectAsync().ConfigureAwait(false);
            foreach (var isActive in new[] { true, false })
            {
                await bus.AddMatchAsync(
                    new MatchRule { Type = MessageType.Signal, Interface = Events, Member = isActive ? "Activate" : "Deactivate" },
                    static (m, _) => m.SenderAsString ?? "",
                    new Action<Notification<string>>(n =>
                    {
                        if (n.HasValue)
                        {
                            _ = ChangedAsync(bus, n.Value, isActive);
                        }
                    }),
                    false, ObserverFlags.None, null).ConfigureAwait(false);
            }

            // Programs only tell what someone wants to know.
            foreach (var one in new[] { "window:activate", "window:deactivate" })
            {
                await bus.CallMethodAsync(Want(bus, one)).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException)
        {
            ErrorLog.Write(e);
        }
    }

    public void Dispose() => _bus?.Dispose();

    private async Task ChangedAsync(DBusConnection bus, string sender, bool isActive)
    {
        if (!isActive)
        {
            // The next one can have told already.
            Process = sender == _sender ? null : Process;
            return;
        }

        _sender = sender;
        try
        {
            var process = (int)await bus.CallMethodAsync(AskProcess(bus, sender), static (Message m, object? _) => m.GetBodyReader().ReadUInt32()).ConfigureAwait(false);
            Process = sender == _sender ? process : Process;
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException)
        {
            // It ended just now.
            Process = null;
        }
    }

    private static MessageBuffer AskAddress(DBusConnection bus)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader("org.a11y.Bus", "/org/a11y/bus", "org.a11y.Bus", "GetAddress", null, MessageFlags.NoAutoStart);
        return writer.CreateMessage();
    }

    private static MessageBuffer AskProcess(DBusConnection bus, string sender)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "GetConnectionUnixProcessID", "s", MessageFlags.None);
        writer.WriteString(sender);
        return writer.CreateMessage();
    }

    private static MessageBuffer Want(DBusConnection bus, string what)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Registry, "/org/a11y/atspi/registry", Registry, "RegisterEvent", "s", MessageFlags.None);
        writer.WriteString(what);
        return writer.CreateMessage();
    }
}
