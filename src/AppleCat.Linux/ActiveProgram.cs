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
    private readonly BusWatch _watch;
    private string _sender = "";

    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public ActiveProgram(string? address = null)
    {
        _watch = new(address);
        _watch.Lost += () =>
        {
            _sender = "";
            Process = null;
        };
    }

    /// <summary>The number of its process, or null when that isn't known.</summary>
    public int? Process { get; private set; }

    /// <summary>Starts to listen. Without such a system nothing happens, and it isn't started for this.</summary>
    public Task WatchAsync() => _watch.WatchAsync(ListenAsync, now: true, FindAsync);

    public Task TickAsync() => _watch.WatchAsync(ListenAsync, find: FindAsync);

    private static async Task<string?> FindAsync(string address)
    {
        using var session = new DBusConnection(address);
        await BusWatch.ConnectAsync(session).WaitAsync(BusWatch.Limit).ConfigureAwait(false);
        if (!(await session.ListServicesAsync().WaitAsync(BusWatch.Limit).ConfigureAwait(false)).Contains("org.a11y.Bus"))
        {
            return null;
        }

        return await session.CallMethodAsync(AskAddress(session), static (Message m, object? _) => m.GetBodyReader().ReadString()).WaitAsync(BusWatch.Limit).ConfigureAwait(false);
    }

    private async Task ListenAsync(DBusConnection bus)
    {
        foreach (var isActive in new[] { true, false })
        {
            await bus.AddMatchAsync(
                new MatchRule { Type = MessageType.Signal, Interface = Events, Member = isActive ? "Activate" : "Deactivate" },
                static (m, _) => m.SenderAsString ?? "",
                new Action<Notification<string>>(n =>
                {
                    if (bus == _watch.Current && n.HasValue)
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

    public void Dispose() => _watch.Dispose();

    private async Task ChangedAsync(DBusConnection bus, string sender, bool isActive)
    {
        if (!isActive)
        {
            // The next one can have told already.
            if (sender == _sender)
            {
                _sender = "";
                Process = null;
            }
            return;
        }

        _sender = sender;
        try
        {
            var process = (int)await bus.CallMethodAsync(AskProcess(bus, sender), static (Message m, object? _) => m.GetBodyReader().ReadUInt32()).ConfigureAwait(false);
            if (bus == _watch.Current && sender == _sender)
            {
                Process = process;
            }
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException)
        {
            // It ended just now.
            if (bus == _watch.Current && sender == _sender)
            {
                Process = null;
            }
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
