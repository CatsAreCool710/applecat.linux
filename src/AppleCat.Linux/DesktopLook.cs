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
/// What the desktop says about how programs should look: dark or light, and its accent color. It says so
/// again whenever the user changes that. Not every desktop does.
/// </summary>
public sealed class DesktopLook : IDisposable
{
    private const string Portal = "org.freedesktop.portal.Desktop";
    private const string Settings = "org.freedesktop.portal.Settings";
    private const string Group = "org.freedesktop.appearance";

    private readonly Lock _lock = new();
    private DBusConnection? _bus;
    private bool _isDisposed;

    /// <summary>True for dark, false for light, and null when the desktop doesn't say.</summary>
    public bool? IsDark { get; private set; }

    /// <summary>Null when the desktop has none, or doesn't say.</summary>
    public Rgb? Accent { get; private set; }

    /// <summary>One of them is another now. It can come from any thread.</summary>
    public event Action? Changed;

    /// <summary>Asks for both, and hears of changes from then on. Nothing happens where there is nothing to ask.</summary>
    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public async Task WatchAsync(string? address = null)
    {
        if ((address ?? SessionBus.Address) is not { } at)
        {
            return;
        }

        var bus = new DBusConnection(at);
        try
        {
            await bus.ConnectAsync().ConfigureAwait(false);
            await bus.WatchSignalAsync(
                Portal, "/org/freedesktop/portal/desktop", Settings, "SettingChanged",
                static (m, _) =>
                {
                    var reader = m.GetBodyReader();
                    return (Group: reader.ReadString(), Key: reader.ReadString(), Value: reader.ReadVariantValue());
                },
                new Action<Notification<(string Group, string Key, VariantValue Value)>>(n =>
                {
                    if (n.HasValue && n.Value.Group == Group && Take(n.Value.Key, n.Value.Value))
                    {
                        Changed?.Invoke();
                    }
                }),
                null, ObserverFlags.None, null).ConfigureAwait(false);
            var isNew = false;
            foreach (var (key, value) in await bus.CallMethodAsync(Ask(bus), static (m, _) => Read(m), null).WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false))
            {
                isNew |= Take(key, value);
            }

            lock (_lock)
            {
                if (_isDisposed)
                {
                    bus.Dispose();
                    return;
                }

                _bus = bus;
            }

            if (isNew)
            {
                Changed?.Invoke();
            }
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException or TimeoutException)
        {
            bus.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _isDisposed = true;
            _bus?.Dispose();
            _bus = null;
        }
    }

    /// <summary>Three parts from 0 to 1. Anything outside of that means that there is no accent color.</summary>
    internal static Rgb? ColorOf(double red, double green, double blue)
    {
        static bool IsPart(double part) => part is >= 0 and <= 1;
        static byte Of(double part) => (byte)Math.Round(part * 255);
        return IsPart(red) && IsPart(green) && IsPart(blue) ? new Rgb(Of(red), Of(green), Of(blue)) : null;
    }

    /// <summary>All at once: the way to ask for one of them isn't the same on every desktop, and this is.</summary>
    private static MessageBuffer Ask(DBusConnection bus)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Portal, "/org/freedesktop/portal/desktop", Settings, "ReadAll", "as");
        writer.WriteArray(new[] { Group });
        return writer.CreateMessage();
    }

    private static Dictionary<string, VariantValue> Read(Message message)
    {
        var reader = message.GetBodyReader();
        Dictionary<string, VariantValue> found = [];
        var end = reader.ReadDictionaryStart();
        while (reader.HasNext(end))
        {
            var group = reader.ReadString();
            var its = reader.ReadDictionaryOfStringToVariantValue();
            found = group == Group ? its : found;
        }

        return found;
    }

    /// <summary>Keeps one of them. True when it is another than before.</summary>
    private bool Take(string key, VariantValue value)
    {
        lock (_lock)
        {
            var before = (IsDark, Accent);
            if (key == "color-scheme" && value.Type == VariantValueType.UInt32)
            {
                IsDark = value.GetUInt32() switch { 1 => true, 2 => false, _ => null };
            }
            else if (key == "accent-color" && value is { Type: VariantValueType.Struct, Count: 3 } && value.GetItem(0).Type == VariantValueType.Double)
            {
                Accent = ColorOf(value.GetItem(0).GetDouble(), value.GetItem(1).GetDouble(), value.GetItem(2).GetDouble());
            }

            return before != (IsDark, Accent);
        }
    }
}
