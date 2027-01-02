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


using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using AppleCat.Core;
using Microsoft.Win32.SafeHandles;
using Tmds.DBus.Protocol;

namespace AppleCat.Linux;

/// <summary>
/// Keeps the computer from going to sleep by itself while a network is connected, for the terminal, where no
/// desktop can be asked. The system itself ends it when AppleCat is gone, however that happened.
/// </summary>
public sealed class Awake(ChatApp app) : IDisposable
{
    private IDisposable? _held;
    private bool _isAsking;
    private bool _hasFailed;

    /// <summary>Whether the user wants it now.</summary>
    public static bool IsWanted(ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Preferences.KeepsAwake && app.Networks.Any(n => n.IsConnected);
    }

    /// <summary>Call once a second or so.</summary>
    public void Tick()
    {
        if (!IsWanted(app))
        {
            Dispose();
        }
        else if (_held is null && !_isAsking && !_hasFailed)
        {
            _ = HoldAsync();
        }
    }

    public void Dispose()
    {
        _held?.Dispose();
        _held = null;
    }

    /// <summary>The program for it ends when this one does, or when it is ended here.</summary>
    private static Caffeinated? HoldOnMac()
    {
        try
        {
            using var nothing = File.OpenNullHandle();
            return new(Process.Start(SystemPrograms.Apart("/usr/bin/caffeinate", ["-i", "-w", Environment.ProcessId.ToString(CultureInfo.InvariantCulture)], nothing, nothing))!);
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException)
        {
            ErrorLog.Write(e);
            return null;
        }
    }

    private sealed class Caffeinated(Process process) : IDisposable
    {
        public void Dispose()
        {
            try
            {
                process.Kill();
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                // It has ended already.
            }

            process.Dispose();
        }
    }

    private async Task HoldAsync()
    {
        if (OperatingSystem.IsMacOS())
        {
            _held = HoldOnMac();
            _hasFailed = _held is null;
            return;
        }

        _isAsking = true;
        try
        {
            using var bus = new DBusConnection(DBusAddress.System ?? "unix:path=/run/dbus/system_bus_socket");
            await bus.ConnectAsync();
            MessageBuffer Message()
            {
                using var writer = bus.GetMessageWriter();
                writer.WriteMethodCallHeader("org.freedesktop.login1", "/org/freedesktop/login1", "org.freedesktop.login1.Manager", "Inhibit", "ssss");
                writer.WriteString("idle");
                writer.WriteString("AppleCat");
                writer.WriteString("Connected to a network");
                writer.WriteString("block");
                return writer.CreateMessage();
            }

            // It lasts for as long as this is open.
            _held = await bus.CallMethodAsync(Message(), static (m, _) => m.GetBodyReader().ReadHandle<SafeFileHandle>(), null);
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException)
        {
            // Not every system has it, and asking again would be the same.
            _hasFailed = true;
            ErrorLog.Write(e);
        }
        finally
        {
            _isAsking = false;
        }
    }
}
