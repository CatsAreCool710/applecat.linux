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
using AppleCat.Core;
using Tmds.DBus.Protocol;

namespace AppleCat.Linux;

/// <summary>A picture for desktops that don't find the icon by its name.</summary>
/// <param name="Colors">Four bytes for each point: how solid it is, red, green and blue.</param>
public sealed record TrayPicture(int Width, int Height, byte[] Colors);

/// <summary>
/// AppleCat's icon in the tray, with a menu. It goes by the interface that the desktops have agreed on,
/// StatusNotifierItem, and the menu by that of libdbusmenu. Some desktops have no tray, and one can come
/// and go while AppleCat runs, so this looks out for it.
/// </summary>
public sealed class Tray : IDisposable
{
    private const string Watcher = "org.kde.StatusNotifierWatcher";
    private const string WatcherPath = "/StatusNotifierWatcher";

    private readonly TrayItem _item;
    private readonly IconMenu _menu = new();
    private readonly string? _address;
    private readonly SynchronizationContext? _context = SynchronizationContext.Current;

    /// <summary>For looking out. The icon has one of its own, since ending that takes the icon away everywhere.</summary>
    private readonly BusWatch _watch;
    private DBusConnection? _shown;
    private bool _isWanted;
    private bool _isSettling;
    private bool _isOld;
    private bool _isDisposed;

    /// <param name="hasIcon">The desktop knows the icon by the program's id.</param>
    /// <param name="open">What a click on the icon does.</param>
    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public Tray(string name, bool hasIcon, TrayPicture? picture, Action open, string? address = null)
    {
        _address = address;
        _watch = new(address);
        _watch.Lost += () =>
        {
            Hide();
            if (IsThere)
            {
                IsThere = false;
                if (!_isDisposed)
                {
                    Changed?.Invoke();
                }
            }
        };
        _item = new(name, hasIcon ? Registration.Id : "", picture);
        _item.Clicked += () => Here(open);
        _menu.Chosen += entry => Here(() => entry.Run?.Invoke());
    }

    /// <summary>The desktop has a tray that shows icons.</summary>
    public bool IsThere { get; private set; }

    /// <summary>A tray came or went.</summary>
    public event Action? Changed;

    /// <summary>The icon is to be in the tray, if there is one.</summary>
    public bool IsWanted
    {
        get => _isWanted;
        set
        {
            if (value != _isWanted)
            {
                _isWanted = value;
                _ = SettleAsync();
            }
        }
    }

    /// <summary>What is in the menu of the icon.</summary>
    public void Show(IReadOnlyList<IconEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (_menu.Show(entries) && _shown is { } bus)
        {
            bus.TrySendMessage(_menu.News(bus));
        }
    }

    /// <summary>Whether the icon asks to be looked at.</summary>
    public void Alert(bool isOn)
    {
        if (_item.Alert(isOn) && _shown is { } bus)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteSignalHeader(null, TrayItem.ItemPath, TrayItem.Item, "NewStatus", "s");
            writer.WriteString(_item.Status);
            bus.TrySendMessage(writer.CreateMessage());
        }
    }

    /// <summary>What the desktop gave with the last click, which allows a window to come to the front. It is good for once.</summary>
    public string? TakeToken() => _item.TakeToken();

    /// <summary>Starts to look out for a tray.</summary>
    public Task WatchAsync() => _watch.WatchAsync(ListenAsync);

    private async Task ListenAsync(DBusConnection bus)
    {
        await bus.AddMatchAsync(
            new MatchRule { Sender = "org.freedesktop.DBus", Interface = "org.freedesktop.DBus", Member = "NameOwnerChanged", Arg0 = Watcher },
            n => Here(() =>
            {
                if (_watch.Current != bus)
                {
                    return;
                }

                // A new one doesn't know the icon.
                Hide();
                _ = SettleAsync();
            }), false, ObserverFlags.None, null);
        foreach (var signal in new[] { "StatusNotifierHostRegistered", "StatusNotifierHostUnregistered" })
        {
            await bus.AddMatchAsync(new MatchRule { Interface = Watcher, Path = WatcherPath, Member = signal }, n => Here(() => _ = SettleAsync()), false, ObserverFlags.None, null);
        }

        await SettleAsync();
    }

    public void Dispose()
    {
        _isDisposed = true;
        Hide();
        _watch.Dispose();
    }

    private void Here(Action what)
    {
        if (_context is null)
        {
            what();
        }
        else
        {
            _context.Post(_ => what(), null);
        }
    }

    /// <summary>Looks whether there is a tray, and has the icon in it if that is wanted.</summary>
    private async Task SettleAsync()
    {
        if (_isSettling)
        {
            _isOld = true;
            return;
        }

        _isSettling = true;
        try
        {
            do
            {
                _isOld = false;
                var current = _watch.Current;
                var isThere = current is not null && await HasTrayAsync(current) && current == _watch.Current;
                if (isThere && _isWanted && _shown is null && !_isDisposed)
                {
                    await ShowAsync();
                }
                else if (!_isWanted)
                {
                    Hide();
                }

                if (current == _watch.Current && isThere != IsThere)
                {
                    IsThere = isThere;
                    Changed?.Invoke();
                }
            }
            while (_isOld && !_isDisposed);
        }
        finally
        {
            _isSettling = false;
        }
    }

    /// <summary>The service alone isn't enough: on some desktops it always runs, whether something shows the icons or not.</summary>
    private static async Task<bool> HasTrayAsync(DBusConnection bus)
    {
        try
        {
            return await bus.CallMethodAsync(Ask(bus), static (Message m, object? _) => m.GetBodyReader().ReadVariantValue() is { Type: VariantValueType.Bool } has && has.GetBool()).WaitAsync(BusWatch.Limit);
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or TimeoutException)
        {
            // There is none. That isn't a mistake.
            return false;
        }

        static MessageBuffer Ask(DBusConnection bus)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Watcher, WatcherPath, "org.freedesktop.DBus.Properties", "Get", "ss", MessageFlags.NoAutoStart);
            writer.WriteString(Watcher);
            writer.WriteString("IsStatusNotifierHostRegistered");
            return writer.CreateMessage();
        }
    }

    private async Task ShowAsync()
    {
        if (_watch.Current is not { } current || (_address ?? SessionBus.Address) is not { } address)
        {
            return;
        }

        var bus = new DBusConnection(address);
        try
        {
            await BusWatch.ConnectAsync(bus).WaitAsync(BusWatch.Limit);
            bus.AddMethodHandlers([_item, _menu]);
            var name = string.Create(CultureInfo.InvariantCulture, $"org.kde.StatusNotifierItem-{Environment.ProcessId}-1");
            await bus.RequestNameAsync(name, RequestNameOptions.None);
            await bus.CallMethodAsync(Register(bus, name)).WaitAsync(BusWatch.Limit);
            if (_isWanted && !_isDisposed && current == _watch.Current)
            {
                _shown = bus;
                return;
            }
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException or TimeoutException)
        {
            ErrorLog.Write(e);
        }

        bus.Dispose();

        static MessageBuffer Register(DBusConnection bus, string name)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Watcher, WatcherPath, Watcher, "RegisterStatusNotifierItem", "s", MessageFlags.NoAutoStart);
            writer.WriteString(name);
            return writer.CreateMessage();
        }
    }

    private void Hide()
    {
        _shown?.Dispose();
        _shown = null;
    }
}
