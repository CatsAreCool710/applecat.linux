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

using System.Collections.Immutable;
using AppleCat.Core;
using Tmds.DBus.Protocol;

namespace AppleCat.Linux;

/// <summary>
/// Gives text straight to the screen reader, in speech and braille, whatever program is in front.
/// Orca has this since version 49, and under another name since version 51. Cthulhu comes from Orca
/// and takes text the same way, also under two names.
/// </summary>
public sealed class Orca : IDisposable
{
    private static readonly string[] _names =
    [
        "org.gnome.Orca1.Service", "org.gnome.Orca.Service",
        "org.stormux.Cthulhu1.Service", "org.stormux.Cthulhu.Service",
    ];

    /// <summary>What the desktop's settings and the screen readers themselves tell all programs.</summary>
    private const string Status = "org.a11y.Status";
    private const string StatusName = "org.a11y.Bus";
    private const string StatusPath = "/org/a11y/bus";
    private readonly BusWatch _watch;
    private readonly Lock _lock = new();
    private ImmutableHashSet<string> _there = [];

    /// <param name="address">The bus to use instead of the session's, for tests.</param>
    public Orca(string? address = null) : this(address, TimeProvider.System)
    {
    }

    internal Orca(string? address, TimeProvider clock)
    {
        _watch = new(address, clock);
        _watch.Lost += () =>
        {
            _there = [];
            IsReaderOn = false;
        };
    }

    /// <summary>One of them is running, and takes text.</summary>
    public bool IsThere => !_there.IsEmpty;

    /// <summary>The desktop says that a screen reader is on, whichever it is.</summary>
    public bool IsReaderOn { get; private set; }

    /// <summary>The one that is running, or none.</summary>
    public SpeechThrough Which => Of(_there);

    /// <summary>Cthulhu takes Orca's name too, for programs that only know that one. So Orca's name alone means Orca.</summary>
    internal static SpeechThrough Of(IReadOnlySet<string> names) =>
        names.Any(n => n.Contains("Cthulhu", StringComparison.Ordinal)) ? SpeechThrough.Cthulhu
        : names.Any(n => n.Contains("Orca", StringComparison.Ordinal)) ? SpeechThrough.Orca : SpeechThrough.None;

    public bool Has(SpeechThrough reader) => NameOf(reader) is not null;

    /// <summary>Starts to look out for them, as they can come and go.</summary>
    public Task WatchAsync() => _watch.WatchAsync(ListenAsync, now: true);

    internal Task TickAsync() => _watch.WatchAsync(ListenAsync);

    private async Task ListenAsync(DBusConnection bus)
    {
        await bus.WatchSignalAsync(
            "org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "NameOwnerChanged",
            static (m, _) =>
            {
                var reader = m.GetBodyReader();
                var name = reader.ReadString();
                reader.ReadString();
                return (Name: name, Owner: reader.ReadString());
            },
            new Action<Notification<(string Name, string Owner)>>(n =>
            {
                if (bus == _watch.Current && n.HasValue && _names.Contains(n.Value.Name))
                {
                    ImmutableInterlocked.Update(ref _there, (all, one) => one.Owner.Length > 0 ? all.Add(one.Name) : all.Remove(one.Name), n.Value);
                }
            }),
            ObserverFlags.None, false, null).ConfigureAwait(false);
        var there = await bus.ListServicesAsync().ConfigureAwait(false);
        if (bus != _watch.Current)
        {
            return;
        }

        ImmutableInterlocked.Update(ref _there, (all, found) => all.Union(found), _names.Where(there.Contains));
        await bus.WatchSignalAsync(
            StatusName, StatusPath, "org.freedesktop.DBus.Properties", "PropertiesChanged",
            static (m, _) => m.GetBodyReader().ReadString() == Status,
            new Action<Notification<bool>>(n =>
            {
                if (bus == _watch.Current && n is { HasValue: true, Value: true })
                {
                    _ = LookAtStatusAsync(bus);
                }
            }),
            ObserverFlags.None, false, null).ConfigureAwait(false);
        await LookAtStatusAsync(bus).ConfigureAwait(false);
    }

    private async Task LookAtStatusAsync(DBusConnection bus)
    {
        bool on;
        try
        {
            on = await bus.CallMethodAsync(Ask(bus), static (m, _) => m.GetBodyReader().ReadVariantValue().GetBool(), null).WaitAsync(BusWatch.Limit).ConfigureAwait(false);
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException or TimeoutException)
        {
            // A desktop without it.
            on = false;
        }

        if (bus == _watch.Current)
        {
            IsReaderOn = on;
        }

        static MessageBuffer Ask(DBusConnection bus)
        {
            using var writer = bus.GetMessageWriter();
            writer.WriteMethodCallHeader(StatusName, StatusPath, "org.freedesktop.DBus.Properties", "Get", "ss", MessageFlags.NoAutoStart);
            writer.WriteString(Status);
            writer.WriteString("ScreenReaderEnabled");
            return writer.CreateMessage();
        }
    }

    /// <summary>Speaks, or returns false when none is there.</summary>
    public bool Say(string text, SpeechThrough reader = SpeechThrough.Auto) =>
        NameOf(reader == SpeechThrough.Auto ? Which : reader) is { } name && Call(name, PathOf(name), name, "PresentMessage", "s", (ref MessageWriter w) => w.WriteString(text));

    /// <summary>Stops what they say.</summary>
    public void Silence()
    {
        foreach (var name in _there)
        {
            if (name.EndsWith("Orca1.Service", StringComparison.Ordinal))
            {
                Call(name, PathOf(name) + "/SpeechManager", "org.gnome.Orca1.SpeechManager", "InterruptSpeech", "b", (ref MessageWriter w) => w.WriteBool(false));
                continue;
            }

            if (name.EndsWith("Cthulhu1.Service", StringComparison.Ordinal))
            {
                Call(name, PathOf(name), name, "CancelSpeech", null, null);
                continue;
            }

            // It had another name in the first version with this. What isn't there is ignored.
            foreach (var part in new[] { "/SpeechManager", "/SpeechAndVerbosityManager" })
            {
                Call(name, PathOf(name) + part, name.Replace(".Service", ".Module", StringComparison.Ordinal), "ExecuteCommand", "sb", (ref MessageWriter w) =>
                {
                    w.WriteString("InterruptSpeech");
                    w.WriteBool(false);
                });
            }
        }
    }

    public void Dispose() => _watch.Dispose();

    private delegate void Fill(ref MessageWriter writer);

    private static string PathOf(string name) => "/" + name.Replace('.', '/');

    private string? NameOf(SpeechThrough reader) => reader switch
    {
        SpeechThrough.Orca => Array.Find(_names, n => n.Contains("Orca", StringComparison.Ordinal) && _there.Contains(n)),
        SpeechThrough.Cthulhu => Array.Find(_names, n => n.Contains("Cthulhu", StringComparison.Ordinal) && _there.Contains(n)),
        _ => null,
    };

    private bool Call(string name, string path, string type, string method, string? takes, Fill? fill)
    {
        if (_watch.Current is not { } bus)
        {
            return false;
        }

        try
        {
            lock (_lock)
            {
                var writer = bus.GetMessageWriter();
                try
                {
                    writer.WriteMethodCallHeader(name, path, type, method, takes, MessageFlags.NoReplyExpected);
                    fill?.Invoke(ref writer);
                    if (bus.TrySendMessage(writer.CreateMessage()))
                    {
                        return true;
                    }
                }
                finally
                {
                    writer.Dispose();
                }
            }
        }
        catch (Exception e) when (e is DBusExceptionBase or InvalidOperationException or IOException)
        {
            // The desktop went away before the reader could take it.
        }

        _watch.Forget(bus);
        return false;
    }
}
