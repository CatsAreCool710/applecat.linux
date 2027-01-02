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

using System.Diagnostics;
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

/// <summary>The same while the user is somewhere else.</summary>
public enum SpeechBehind
{
    /// <summary>Whatever it is while the user is in AppleCat.</summary>
    Same,
    Auto,
    Orca,
    Cthulhu,
    Fenrir,

    /// <summary>The fallback voice, also when it is off otherwise.</summary>
    Voice,
    None,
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
    public bool IsAnyRunning => HasVoiceOver || _desktop.IsThere || _desktop.IsReaderOn || _fenrir.IsThere;

    /// <summary>One of them is there, and takes text.</summary>
    public bool IsThere => Chosen().Any();

    /// <summary>
    /// Nothing takes text for the user, so a screen reader of theirs only has what is new on the screen. Over SSH that one is at
    /// their own computer, and nobody here can tell whether there is one.
    /// </summary>
    /// <param name="saidSo">The user said that they have one.</param>
    public bool ReadsOnlyScreen(bool saidSo) => IsOverSsh ? !HasFenrirHere : !IsThere && (IsAnyRunning || saidSo);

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
    public Task TickAsync()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return TickReadersAsync();
        }

        if (_lookedAt is not { } at || Stopwatch.GetElapsedTime(at) > TimeSpan.FromSeconds(5))
        {
            (_lookedAt, HasVoiceOver) = (Stopwatch.GetTimestamp(), MacSystem.HasVoiceOver());
        }

        return Task.CompletedTask;
    }

    private long? _lookedAt;

    /// <summary>VoiceOver runs on this Mac. It reads the terminal by itself, and takes no text from a program in one.</summary>
    public bool HasVoiceOver { get; internal set; }

    private Task TickReadersAsync() => Task.WhenAll(_seat.TickAsync(), _fenrir.TickAsync(), _desktop.TickAsync());

    /// <summary>What speaks while the user is somewhere else.</summary>
    public SpeechBehind Behind { get; set; }

    /// <summary>Where the user is, which decides who is heard there.</summary>
    public Place Place { get; private set; }

    /// <summary>A console with text is in front, as far as that is known.</summary>
    public bool IsOnText => !IsRemote && !(Place == Place.Here && _fenrir.IsHere) && (_seat.IsText ?? _isOnConsole);

    /// <summary>The user is at another computer, so the console of this one says nothing about them.</summary>
    public bool IsRemote { get; set; }

    /// <summary>The user sits at another computer. In WSL, they don't, though the window belongs to Windows.</summary>
    public bool IsOverSsh { get; set; }

    /// <summary>Fenrir runs, wherever.</summary>
    public bool HasFenrir => _fenrir.IsThere;

    /// <summary>Fenrir reads the terminal that AppleCat is in.</summary>
    public bool HasFenrirHere => _fenrir.IsThere && (_fenrir.IsHere || IsOnText);

    /// <summary>Why Fenrir took nothing the last time, or nothing.</summary>
    public string FenrirTrouble => _fenrir.Trouble;

    public bool IsCthulhuThere => _desktop.Has(SpeechThrough.Cthulhu);

    /// <summary>The desktop has a screen reader, also one that takes no text from programs.</summary>
    public bool IsAnyOfDesktop => HasVoiceOver || _desktop.IsThere || _desktop.IsReaderOn;

    /// <summary>The fallback voice is to speak what comes in while the user is somewhere else.</summary>
    public bool WantsVoice => Place != Place.Here && Behind == SpeechBehind.Voice;

    /// <summary>The user wants no speech while doing something else.</summary>
    public bool IsSilent => Place != Place.Here && Behind == SpeechBehind.None;

    /// <summary>A reader that takes no text by itself can still hear the window.</summary>
    public bool Announces => !IsSilent && Through != SpeechThrough.None && !WantsVoice;

    /// <summary>In the terminal, a reader may have spoken the text from the screen already.</summary>
    public bool UsesVoice(bool enabled, bool isTerminal) => !IsSilent && (WantsVoice || (enabled && !HasVoiceOver && (!isTerminal || !IsThere)));

    /// <summary>Tells where the user is, and what AppleCat's terminal is if it is in one.</summary>
    public void LookFrom(Place place, uint window = 0, IReadOnlySet<int>? programs = null)
    {
        Place = place;
        _fenrir.Find(window, programs ?? new HashSet<int>());
        _fenrir.Aim(IsOnText);
    }

    /// <summary>Those that were found, in words, or nothing.</summary>
    public string Found => string.Join(" and ", new[]
    {
        HasVoiceOver ? "VoiceOver" : "",
        _desktop.Which is SpeechThrough.Orca or SpeechThrough.Cthulhu ? _desktop.Which.ToString() : "",
        !_desktop.IsThere && _desktop.IsReaderOn ? "one of the desktop that takes no text from programs" : "",
        !_fenrir.IsThere ? "" : _fenrir.IsHere ? "Fenrir in this terminal" : "Fenrir on the console",
    }.Where(n => n.Length > 0));

    /// <summary>Speaks, or returns false when none of them takes it.</summary>
    public bool Say(string text, bool interrupts)
    {
        foreach (var reader in Chosen())
        {
            if (reader == SpeechThrough.Fenrir ? _fenrir.Say(text, interrupts) : _desktop.Say(text, reader))
            {
                TookLast = reader.ToString();
                return true;
            }
        }

        return false;
    }

    /// <summary>The screen reader that took the last text.</summary>
    public string TookLast { get; private set; } = "";

    /// <summary>Has Fenrir speak a message and keep it in its list, whatever else is spoken through.</summary>
    public bool Notify(string text) => _fenrir.Say(text, interrupts: false, keeps: true);

    /// <summary>Puts text on the clipboard of Fenrir, for where there is no other. Returns whether it is there.</summary>
    public Task<bool> CopyAsync(string text) => IsFenrir ? _fenrir.CopyAsync(text) : Task.FromResult(false);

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
    private IEnumerable<SpeechThrough> Chosen() => (Place == Place.Here ? SpeechBehind.Same : Behind) switch
    {
        SpeechBehind.Same => Of(Through),
        SpeechBehind.Auto => Of(SpeechThrough.Auto),
        SpeechBehind.Orca => Of(SpeechThrough.Orca),
        SpeechBehind.Cthulhu => Of(SpeechThrough.Cthulhu),
        SpeechBehind.Fenrir => Of(SpeechThrough.Fenrir),
        _ => [],
    };

    private IEnumerable<SpeechThrough> Of(SpeechThrough through) => through switch
    {
        SpeechThrough.Auto when IsFenrirHeard(IsOnText, _fenrir.IsHere, Place) => There(SpeechThrough.Fenrir, _desktop.Which),
        SpeechThrough.Auto => There(_desktop.Which, SpeechThrough.Fenrir),
        SpeechThrough.None => [],
        var one => There(one),
    };

    /// <summary>Fenrir is the one that the user hears: on a console, and in the terminal that it reads, whatever else runs on the desktop.</summary>
    internal static bool IsFenrirHeard(bool isOnText, bool isHere, Place place) => isOnText || (isHere && (place is Place.Here or Place.Window));

    private IEnumerable<SpeechThrough> There(params SpeechThrough[] all) =>
        all.Where(r => r != SpeechThrough.None && (r == SpeechThrough.Fenrir ? _fenrir.IsThere : _desktop.Has(r)));
}
