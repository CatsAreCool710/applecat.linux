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
    private readonly BusWatch _watch;
    private readonly TimeProvider _clock;
    private Desktop? _desktop;
    private string? _token;

    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public Notifications(string? address = null, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        Program = OperatingSystem.IsMacOS() ? "macOS" : null;
        _watch = new(address, _clock);
        _watch.Lost += () =>
        {
            _shown.Clear();
            (_desktop, Program, _token) = (null, null, null);
        };
    }

    /// <summary>What shows them, by its name, or null while that isn't known or there is none.</summary>
    public string? Program { get; private set; }

    /// <summary>Looks for it, so that it is known before the first one.</summary>
    public Task LookAsync() => SendAsync(static _ => Task.CompletedTask);

    /// <summary>One was opened, or one of its buttons pressed: what it was about, what to do ("open", "reply", "read" or "mute"), and what was typed.</summary>
    public event Action<Alert, string, string>? Chosen;

    /// <summary>What the desktop gave with the last click, which allows a window to come to the front. It is good for once.</summary>
    public string? TakeToken() => Interlocked.Exchange(ref _token, null);

    /// <summary>Shows it. Without a desktop that has notifications, nothing happens.</summary>
    /// <param name="isQuiet">It is only kept where notifications can be read later, and doesn't come up. Where the desktop can't do that, nothing happens.</param>
    public async Task ShowAsync(Alert alert, bool hasSeveralNetworks, bool isQuiet = false)
    {
        ArgumentNullException.ThrowIfNull(alert);
        if (OperatingSystem.IsMacOS())
        {
            if (!isQuiet)
            {
                await MacSystem.NotifyAsync(TitleOf(alert, hasSeveralNetworks), alert.Text);
            }

            return;
        }

        await SendAsync(async desktop =>
        {
            if (!isQuiet || desktop.CanBeQuiet)
            {
                var before = _shown.TryGetValue(alert.Conversation, out var shown) ? shown.Id : 0;
                var id = await desktop.Bus.CallMethodAsync(Write(desktop, alert, hasSeveralNetworks, before, isQuiet), static (Message m, object? _) => m.GetBodyReader().ReadUInt32());
                if (desktop == _desktop)
                {
                    _shown[alert.Conversation] = (id, alert);
                }
            }
        });
    }

    /// <summary>Shows something about AppleCat itself.</summary>
    public Task TellAsync(string title, string text) => OperatingSystem.IsMacOS() ? MacSystem.NotifyAsync(title, text) : SendAsync(desktop =>
        desktop.Bus.CallMethodAsync(Write(desktop, title, text, [], 0, isQuiet: false)));

    private async Task SendAsync(Func<Desktop, Task> send)
    {
        // One after the other. The next one of a conversation takes the place of the last, which has to have its number by then.
        await _turn.WaitAsync();
        try
        {
            await _watch.WatchAsync(ConnectAsync);
            if (_desktop is { } desktop)
            {
                try
                {
                    await send(desktop).WaitAsync(BusWatch.Limit, _clock);
                }
                catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException or TimeoutException)
                {
                    ErrorLog.Write(e);
                    _watch.Forget(desktop.Bus, again: true);
                }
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
            if (alert.IsOver)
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

        _watch.Dispose();
    }

    private async Task ConnectAsync(DBusConnection bus)
    {
        await bus.WatchSignalAsync(
            "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameOwnerChanged",
            static (m, _) =>
            {
                var reader = m.GetBodyReader();
                return reader.ReadString() == Service && reader.ReadString().Length > 0;
            },
            new Action<Notification<bool>>(n =>
            {
                if (n is { HasValue: true, Value: true })
                {
                    _watch.Forget(bus, again: true);
                }
            }),
            SynchronizationContext.Current, ObserverFlags.None, null);

        var (owner, able) = await bus.CallMethodAsync(Call(bus, "GetCapabilities"), static (Message m, object? _) =>
            (m.SenderAsString ?? Service, m.GetBodyReader().ReadArrayOfString()));
        var program = await bus.CallMethodAsync(Call(bus, "GetServerInformation"), static (Message m, object? _) => m.GetBodyReader().ReadString());

        // This one comes before the others.
        await WatchAsync(bus, "ActivationToken", (id, token) =>
        {
            if (_shown.Values.Any(s => s.Id == id))
            {
                _token = token;
            }
        });
        await WatchAsync(bus, "ActionInvoked", (id, what) => Used(id, what == "default" ? "open" : what, ""));
        await WatchAsync(bus, "NotificationReplied", (id, text) => Used(id, "reply", text));
        await bus.WatchSignalAsync(
            Service, Path, Service, "NotificationClosed",
            static (m, _) => m.GetBodyReader().ReadUInt32(),
            new Action<Notification<uint>>(n =>
            {
                if (bus == _watch.Current && n.HasValue && _shown.FirstOrDefault(s => s.Value.Id == n.Value).Key is { } where)
                {
                    _shown.Remove(where);
                }
            }),
            SynchronizationContext.Current, ObserverFlags.None, null);
        if (bus == _watch.Current)
        {
            Program = program;
            _desktop = new(bus, owner, able.Contains("body-markup"), able.Contains("actions"), able.Contains("inline-reply"), KeepsQuietly(program));
        }
    }

    private ValueTask<IDisposable> WatchAsync(DBusConnection bus, string signal, Action<uint, string> used) => bus.WatchSignalAsync(
        Service, Path, Service, signal,
        static (m, _) =>
        {
            var reader = m.GetBodyReader();
            return (reader.ReadUInt32(), reader.ReadString());
        },
        new Action<Notification<(uint Id, string Text)>>(n =>
        {
            if (bus == _watch.Current && n.HasValue)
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
        if (_desktop is { } desktop)
        {
            try
            {
                using var writer = desktop.Bus.GetMessageWriter();
                writer.WriteMethodCallHeader(desktop.Owner, Path, Service, "CloseNotification", "u", MessageFlags.NoReplyExpected);
                writer.WriteUInt32(id);
                desktop.Bus.TrySendMessage(writer.CreateMessage());
            }
            catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException)
            {
                // The owner already went away.
            }
        }
    }

    private static MessageBuffer Call(DBusConnection bus, string method)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(Service, Path, Service, method, null, MessageFlags.None);
        return writer.CreateMessage();
    }

    /// <summary>
    /// Whether what isn't urgent is only put in the list of notifications. The specification leaves that
    /// open, and all others show it like the rest.
    /// </summary>
    internal static bool KeepsQuietly(string program) => program == "gnome-shell";

    private static string TitleOf(Alert alert, bool hasSeveralNetworks) =>
        hasSeveralNetworks && alert.Conversation.Kind != ConversationKind.Server ? $"{alert.Title} ({alert.Conversation.Network.Title})" : alert.Title;

    private static MessageBuffer Write(Desktop desktop, Alert alert, bool hasSeveralNetworks, uint before, bool isQuiet)
    {
        var where = alert.Conversation;
        var title = TitleOf(alert, hasSeveralNetworks);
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

        // Others write the text, so nothing in it may count as markup.
        var category = alert.Kind switch
        {
            AlertKind.PrivateMessage or AlertKind.Mention or AlertKind.Message or AlertKind.Test => "im.received",
            AlertKind.Connection => alert.Line.Kind == LineKind.Error ? "network.disconnected" : "network.connected",
            AlertKind.Error => "network.error",
            AlertKind.File => alert.Line.Kind == LineKind.Error ? "transfer.error" : "transfer.complete",
            _ => null,
        };
        return Write(desktop, title, desktop.HasMarkup ? WebUtility.HtmlEncode(alert.Text) : alert.Text, actions, before, isQuiet, category);
    }

    /// <param name="text">With markup already escaped.</param>
    private static MessageBuffer Write(Desktop desktop, string title, string text, List<string> actions, uint before, bool isQuiet, string? category = null)
    {
        using var writer = desktop.Bus.GetMessageWriter();
        writer.WriteMethodCallHeader(desktop.Owner, Path, Service, "Notify", "susssasa{sv}i", MessageFlags.None);
        writer.WriteString("AppleCat");
        writer.WriteUInt32(before);
        writer.WriteString(Registration.Id);
        writer.WriteString(title);
        writer.WriteString(text);
        writer.WriteArray(actions);
        var hints = new Dictionary<string, VariantValue>
        {
            ["desktop-entry"] = Registration.Id,
            ["suppress-sound"] = true,
        };
        if (category is not null)
        {
            hints["category"] = category;
        }

        if (isQuiet)
        {
            hints["urgency"] = (byte)0;
        }

        writer.WriteDictionary(hints);
        writer.WriteInt32(-1);
        return writer.CreateMessage();
    }

    private sealed record Desktop(DBusConnection Bus, string Owner, bool HasMarkup, bool HasActions, bool HasReply, bool CanBeQuiet);
}
