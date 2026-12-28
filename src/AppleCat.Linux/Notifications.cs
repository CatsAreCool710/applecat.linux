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

using System.Net;
using AppleCat.Core;
using Tmds.DBus.Protocol;

namespace AppleCat.Linux;

/// <summary>
/// The notifications of the desktop: one for each conversation, with buttons, and with a box to reply
/// in where the desktop has that. They go away once the conversation is read, and all of them when
/// AppleCat ends.
/// </summary>
public sealed class Notifications : IDisposable
{
    private const string Service = "org.freedesktop.Notifications";
    private const string Path = "/org/freedesktop/Notifications";

    private readonly Dictionary<Conversation, (uint Id, Alert Alert)> _shown = [];
    private readonly SemaphoreSlim _turn = new(1);
    private readonly string? _address;
    private readonly TimeProvider _clock;
    private Task<Desktop?>? _desktop;
    private long _askedAt;

    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public Notifications(string? address = null, TimeProvider? clock = null) => (_address, _clock) = (address ?? SessionBus.Address, clock ?? TimeProvider.System);

    /// <summary>One was opened, or one of its buttons pressed: what it was about, what to do ("open", "reply", "read" or "mute"), and what was typed.</summary>
    public event Action<Alert, string, string>? Chosen;

    /// <summary>Shows it. Without a desktop that has notifications, nothing happens.</summary>
    public async Task ShowAsync(Alert alert, bool hasSeveralNetworks)
    {
        ArgumentNullException.ThrowIfNull(alert);

        // One after the other. The next one of a conversation takes the place of the last, which has to have its number by then.
        await _turn.WaitAsync();
        try
        {
            if (_desktop is { IsCompletedSuccessfully: true, Result: null } && _clock.GetElapsedTime(_askedAt) >= TimeSpan.FromMinutes(1))
            {
                // It may have started later than AppleCat.
                _desktop = null;
            }

            if (_desktop is null)
            {
                (_desktop, _askedAt) = (ConnectAsync(), _clock.GetTimestamp());
            }

            if (await _desktop is not { } desktop)
            {
                return;
            }

            var before = _shown.TryGetValue(alert.Conversation, out var shown) ? shown.Id : 0;
            var id = await desktop.Bus.CallMethodAsync(Write(desktop, alert, hasSeveralNetworks, before), static (Message m, object? _) => m.GetBodyReader().ReadUInt32());
            _shown[alert.Conversation] = (id, alert);
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException)
        {
            ErrorLog.Write(e);
            if (e is DBusConnectionException or ObjectDisposedException && _desktop is { IsCompletedSuccessfully: true, Result: { } lost })
            {
                // What was there went away with it.
                lost.Bus.Dispose();
                _shown.Clear();
                _desktop = Task.FromResult<Desktop?>(null);
            }
        }
        finally
        {
            _turn.Release();
        }
    }

    /// <summary>Takes away those about what was read since.</summary>
    public void Clean(bool isActive)
    {
        foreach (var (where, (id, alert)) in _shown.ToList())
        {
            if (where.IsTalk ? (where.Unread == 0 && alert.Kind != AlertKind.Reaction) || (isActive && where == where.Network.App.Current) : isActive)
            {
                _shown.Remove(where);
                Close(id);
            }
        }
    }

    public void Dispose()
    {
        foreach (var (id, _) in _shown.Values)
        {
            Close(id);
        }

        _shown.Clear();
        if (_desktop is { IsCompletedSuccessfully: true, Result: { } desktop })
        {
            desktop.Bus.Dispose();
        }
    }

    private async Task<Desktop?> ConnectAsync()
    {
        if (_address is null)
        {
            return null;
        }

        var bus = new DBusConnection(_address);
        try
        {
            await bus.ConnectAsync();
            var able = await bus.CallMethodAsync(Call(bus, "GetCapabilities"), static (Message m, object? _) => m.GetBodyReader().ReadArrayOfString());
            await WatchAsync(bus, "ActionInvoked", (id, what) => Used(id, what == "default" ? "open" : what, ""));
            await WatchAsync(bus, "NotificationReplied", (id, text) => Used(id, "reply", text));
            return new(bus, able.Contains("body-markup"), able.Contains("actions"), able.Contains("inline-reply"));
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException)
        {
            // No desktop, or one without notifications.
            ErrorLog.Write(e);
            bus.Dispose();
            return null;
        }
    }

    private static ValueTask<IDisposable> WatchAsync(DBusConnection bus, string signal, Action<uint, string> used) => bus.WatchSignalAsync(
        Service, Path, Service, signal,
        static (m, _) =>
        {
            var reader = m.GetBodyReader();
            return (reader.ReadUInt32(), reader.ReadString());
        },
        new Action<Notification<(uint Id, string Text)>>(n =>
        {
            if (n.HasValue)
            {
                used(n.Value.Id, n.Value.Text);
            }
        }),
        SynchronizationContext.Current, ObserverFlags.None, null);

    private void Used(uint id, string what, string text)
    {
        if (_shown.FirstOrDefault(s => s.Value.Id == id) is { Key: { } where, Value.Alert: { } alert })
        {
            _shown.Remove(where);
            Close(id);
            Chosen?.Invoke(alert, what, text);
        }
    }

    private void Close(uint id)
    {
        if (_desktop is { IsCompletedSuccessfully: true, Result: { } desktop })
        {
            using var writer = desktop.Bus.GetMessageWriter();
            writer.WriteMethodCallHeader(Service, Path, Service, "CloseNotification", "u", MessageFlags.NoReplyExpected);
            writer.WriteUInt32(id);
            desktop.Bus.TrySendMessage(writer.CreateMessage());
        }
    }

    private static MessageBuffer Call(DBusConnection bus, string method)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, Path, Service, method, null, MessageFlags.None);
        return writer.CreateMessage();
    }

    private static MessageBuffer Write(Desktop desktop, Alert alert, bool hasSeveralNetworks, uint before)
    {
        var where = alert.Conversation;
        var title = hasSeveralNetworks && where.Kind != ConversationKind.Server ? $"{alert.Title} ({where.Network.Title})" : alert.Title;
        List<string> actions = [];
        if (desktop.HasActions)
        {
            actions.AddRange(["default", "Open"]);
            if (alert.CanReply && desktop.HasReply)
            {
                actions.AddRange(["inline-reply", "Reply"]);
            }

            if (where.IsTalk)
            {
                actions.AddRange(["read", "Mark as read", "mute", "Mute for 1 hour"]);
            }
        }

        using var writer = desktop.Bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, Path, Service, "Notify", "susssasa{sv}i", MessageFlags.None);
        writer.WriteString("AppleCat");
        writer.WriteUInt32(before);
        writer.WriteString(Registration.Id);
        writer.WriteString(title);

        // Others write the text, so nothing in it may count as markup.
        writer.WriteString(desktop.HasMarkup ? WebUtility.HtmlEncode(alert.Text) : alert.Text);
        writer.WriteArray(actions);
        writer.WriteDictionary(new Dictionary<string, VariantValue>
        {
            ["category"] = "im.received",
            ["desktop-entry"] = Registration.Id,
            ["suppress-sound"] = true,
        });
        writer.WriteInt32(-1);
        return writer.CreateMessage();
    }

    private sealed record Desktop(DBusConnection Bus, bool HasMarkup, bool HasActions, bool HasReply);
}
