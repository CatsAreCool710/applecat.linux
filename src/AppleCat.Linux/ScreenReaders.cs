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

namespace AppleCat.Linux;

/// <summary>What speaks what the screen reader doesn't read by itself.</summary>
public enum SpeechThrough
{
    /// <summary>The screen reader that the user hears right now.</summary>
    Auto,
    Orca,
    Cthulhu,
    Fenrir,

    /// <summary>No screen reader is spoken to.</summary>
    None,
}

/// <summary>When Fenrir remembers mentions and private messages.</summary>
public enum FenrirNotifications
{
    /// <summary>Those that AppleCat tells it, as they aren't on the screen in front.</summary>
    Background,

    /// <summary>All but those in the open buffer, also when they aren't spoken otherwise, or another screen reader speaks them.</summary>
    Always,
    Off,
}

/// <summary>
/// The screen readers that take text from a program: Orca and Cthulhu on the desktop, and Fenrir on the
/// console. More than one can run, and then the console in front decides.
/// </summary>
public sealed class ScreenReaders : IDisposable
{
    private readonly Orca _desktop;
    private readonly Fenrir _fenrir;
    private readonly Seat _seat;
    private readonly bool _isOnConsole;

    /// <param name="isOnConsole">AppleCat runs on a console itself. This counts when the system doesn't say what is in front.</param>
    public ScreenReaders(bool isOnConsole = false, Orca? desktop = null, Fenrir? fenrir = null, Seat? seat = null) =>
        (_isOnConsole, _desktop, _fenrir, _seat) = (isOnConsole, desktop ?? new Orca(), fenrir ?? new Fenrir(), seat ?? new Seat());

    public SpeechThrough Through { get; set; }

    /// <summary>Where Fenrir has its socket, or nothing to look for it.</summary>
    public string FenrirPlace
    {
        get => _fenrir.Place;
        set => _fenrir.Place = value;
    }

    /// <summary>Any screen reader runs, whatever is spoken through, and also one that takes no text from programs.</summary>
    public bool IsAnyRunning => _desktop.IsThere || _desktop.IsReaderOn || _fenrir.IsThere;

    /// <summary>One of them is there, and takes text.</summary>
    public bool IsThere => Chosen().Any();

    /// <summary>It is Orca, which leaves out what changes in a terminal after some keys.</summary>
    public bool IsOrca => Chosen().FirstOrDefault() == SpeechThrough.Orca;

    /// <summary>It is Fenrir, which also reads what goes away.</summary>
    public bool IsFenrir => Chosen().FirstOrDefault() == SpeechThrough.Fenrir;

    /// <summary>It is one of the desktop, which can take text at any time.</summary>
    public bool IsOfDesktop => Chosen().FirstOrDefault() is SpeechThrough.Orca or SpeechThrough.Cthulhu;

    /// <summary>Orca runs, whatever is spoken through.</summary>
    public bool HasOrca => _desktop.Has(SpeechThrough.Orca);

    /// <summary>Starts to look out for them, as they can come and go.</summary>
    public Task WatchAsync() => _desktop.WatchAsync();

    /// <summary>Call this now and then.</summary>
    public Task TickAsync() => Task.WhenAll(_seat.TickAsync(), _fenrir.TickAsync());

    /// <summary>Which messages Fenrir remembers in its list of notifications.</summary>
    public FenrirNotifications Notifies { get; set; }

    /// <summary>Speaks, or returns false when none of them takes it.</summary>
    /// <param name="about">The message that it is, if it is one. Fenrir can remember those that are meant for the user.</param>
    public bool Say(string text, bool interrupts, ChatLine? about = null) =>
        Chosen().Any(r => r == SpeechThrough.Fenrir ? SayToFenrir(text, interrupts, about) : _desktop.Say(text, r));

    private bool SayToFenrir(string text, bool interrupts, ChatLine? about)
    {
        var keeps = !interrupts && Notifies != FenrirNotifications.Off && IsForUser(about);
        if (!_fenrir.Say(text, interrupts, keeps))
        {
            return false;
        }

        _kept = keeps ? about : _kept;
        return true;
    }

    private ChatLine? _kept;

    /// <summary>
    /// Has Fenrir remember a message that it wasn't told, if the user wants all of them there: one that it reads
    /// from the screen by itself, that isn't spoken in the background, or that Orca speaks. Fenrir can't do so
    /// without speaking.
    /// </summary>
    public void Keep(string text, ChatLine? about)
    {
        if (Notifies == FenrirNotifications.Always && Through is (SpeechThrough.Auto or SpeechThrough.Fenrir) && about != _kept && IsForUser(about))
        {
            _ = SayToFenrir(text, interrupts: false, about);
        }
    }

    /// <summary>The same for what the core tells of, whether it is spoken or not.</summary>
    public void Keep(Alert alert)
    {
        ArgumentNullException.ThrowIfNull(alert);
        if (!alert.IsSeen && alert.Kind is (AlertKind.Mention or AlertKind.PrivateMessage))
        {
            Keep($"{alert.Title}: {alert.Line.ShownPlainText}", alert.Line);
        }
    }

    /// <summary>Puts text on the clipboard of Fenrir, for where there is no other. Returns whether it is there.</summary>
    public Task<bool> CopyAsync(string text) => IsFenrir ? _fenrir.CopyAsync(text) : Task.FromResult(false);

    /// <summary>Encrypted messages that notifications may show. Others stay out of the memory of another program.</summary>
    public bool KeepsEncrypted { get; set; }

    /// <summary>A mention or a private message from someone else.</summary>
    private bool IsForUser(ChatLine? line) => line is { IsChat: true, IsOwn: false, IsHistory: false } && (KeepsEncrypted || !line.IsEncrypted)
        && (line.IsMention || line.IsPrivateInChannel || (line.Level & (Levels.Msgs | Levels.DccMsgs)) != Levels.None);

    public void Silence()
    {
        foreach (var reader in Chosen().ToList())
        {
            if (reader == SpeechThrough.Fenrir)
            {
                _fenrir.Silence();
            }
            else
            {
                _desktop.Silence();
            }
        }
    }

    public void Dispose()
    {
        _desktop.Dispose();
        _fenrir.Dispose();
        _seat.Dispose();
    }

    /// <summary>Those that are there, the one that the user hears first.</summary>
    private IEnumerable<SpeechThrough> Chosen() => Through switch
    {
        SpeechThrough.Auto when _seat.IsText ?? _isOnConsole => There(SpeechThrough.Fenrir, _desktop.Which),
        SpeechThrough.Auto => There(_desktop.Which, SpeechThrough.Fenrir),
        SpeechThrough.None => [],
        var one => There(one),
    };

    private IEnumerable<SpeechThrough> There(params SpeechThrough[] all) =>
        all.Where(r => r != SpeechThrough.None && (r == SpeechThrough.Fenrir ? _fenrir.IsThere : _desktop.Has(r)));
}
