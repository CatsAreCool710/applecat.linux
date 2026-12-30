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

/// <summary>
/// How long the user hasn't touched the keyboard or mouse, in any program. GNOME can be asked, and so
/// can the X server. Other desktops with Wayland don't tell, and there it is the time since AppleCat
/// was used last.
/// </summary>
public sealed partial class IdleTime : IDisposable
{
    private const string Gnome = "org.gnome.Mutter.IdleMonitor";
    private static readonly TimeSpan _often = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _clock;
    private readonly BusWatch _watch;
    private readonly nint _display;
    private readonly nuint _counter;
    private long _usedAt;
    private (TimeSpan Time, long At)? _known;
    private bool _isAsking;
    private long? _askedAt;

    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    /// <param name="usesX">Asks the X server. Under Wayland that only knows about programs that use X.</param>
    public IdleTime(string? address = null, bool? usesX = null, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _watch = new(address, clock);
        _watch.Lost += () => _known = null;
        _usedAt = _clock.GetTimestamp();
        if (usesX ?? string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY")))
        {
            (_display, _counter) = OpenX();
        }
    }

    public TimeSpan Now
    {
        get
        {
            var here = _clock.GetElapsedTime(_usedAt);
            var all = _display != 0 ? FromX() : _known is { } known ? known.Time + _clock.GetElapsedTime(known.At) : null;
            return all < here ? all.Value : here;
        }
    }

    /// <summary>A key or the mouse was used in AppleCat.</summary>
    public void Used() => _usedAt = _clock.GetTimestamp();

    /// <summary>Asks again, now and then.</summary>
    public async Task TickAsync()
    {
        if (_display != 0 || _isAsking || (_askedAt is { } last && _clock.GetElapsedTime(last) < _often))
        {
            return;
        }

        (_isAsking, _askedAt) = (true, _clock.GetTimestamp());
        try
        {
            await _watch.WatchAsync(static _ => Task.CompletedTask);
            if (_watch.Current is not { } bus)
            {
                return;
            }

            var time = await bus.CallMethodAsync(Question(bus), static (Message m, object? _) => m.GetBodyReader().ReadUInt64()).WaitAsync(BusWatch.Limit);
            if (bus == _watch.Current)
            {
                _known = (TimeSpan.FromMilliseconds(time), _clock.GetTimestamp());
            }
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException or TimeoutException)
        {
            if (_watch.Current is { } bus)
            {
                _watch.Forget(bus);
            }
        }
        finally
        {
            _isAsking = false;
        }
    }

    public void Dispose()
    {
        _watch.Dispose();
        if (_display != 0)
        {
            _ = XCloseDisplay(_display);
        }
    }

    private static MessageBuffer Question(DBusConnection bus)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Gnome, "/org/gnome/Mutter/IdleMonitor/Core", Gnome, "GetIdletime", null, MessageFlags.None);
        return writer.CreateMessage();
    }

    // ---- The X server has a counter for it.

    private static unsafe (nint Display, nuint Counter) OpenX()
    {
        nint display = 0;
        try
        {
            display = XOpenDisplay(0);
            if (display != 0 && XSyncQueryExtension(display, out _, out _) != 0 && XSyncInitialize(display, out _, out _) != 0)
            {
                var all = XSyncListSystemCounters(display, out var count);
                nuint found = 0;
                for (var i = 0; i < count; i++)
                {
                    if (Marshal.PtrToStringUTF8(all[i].Name) == "IDLETIME")
                    {
                        found = all[i].Id;
                    }
                }

                if (all != null)
                {
                    XSyncFreeSystemCounterList(all);
                }

                if (found != 0)
                {
                    return (display, found);
                }
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            // A system without X.
        }

        if (display != 0)
        {
            _ = XCloseDisplay(display);
        }

        return default;
    }

    private TimeSpan? FromX() =>
        XSyncQueryCounter(_display, _counter, out var value) != 0 ? TimeSpan.FromMilliseconds(((long)value.High << 32) | value.Low) : null;

    [StructLayout(LayoutKind.Sequential)]
    private struct Value
    {
        public int High;
        public uint Low;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Counter
    {
        public nint Name;
        public nuint Id;
        public Value Resolution;
    }

    [LibraryImport("libX11.so.6")]
    private static partial nint XOpenDisplay(nint name);

    [LibraryImport("libX11.so.6")]
    private static partial int XCloseDisplay(nint display);

    [LibraryImport("libXext.so.6")]
    private static partial int XSyncQueryExtension(nint display, out int events, out int errors);

    [LibraryImport("libXext.so.6")]
    private static partial int XSyncInitialize(nint display, out int major, out int minor);

    [LibraryImport("libXext.so.6")]
    private static unsafe partial Counter* XSyncListSystemCounters(nint display, out int count);

    [LibraryImport("libXext.so.6")]
    private static unsafe partial void XSyncFreeSystemCounterList(Counter* list);

    [LibraryImport("libXext.so.6")]
    private static partial int XSyncQueryCounter(nint display, nuint counter, out Value value);
}
