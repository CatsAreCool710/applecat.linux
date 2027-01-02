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
using AppleCat.Forms;
using AppleCat.Linux;

namespace AppleCat.Desktop;

/// <summary>
/// Speaks through Orca, Cthulhu or Fenrir, whatever window is in front. Any other screen reader gets it from the
/// window. The system's voice only speaks when the user wants it and none of them is running.
/// </summary>
internal sealed class Speaker : ISpeaker, IDisposable
{
    private readonly ScreenReaders _readers = new(seat: new Seat(desktop: Environment.GetEnvironmentVariable("XDG_VTNR")));
    private readonly SystemVoice _voice = new();

    public Speaker() => (Now, Delivery) = (this, new(_readers));

    /// <summary>Decides what tells the user of messages that are for them.</summary>
    public Delivery Delivery { get; }

    /// <summary>One of our windows is in front.</summary>
    public Func<bool> IsInFront { get; set; } = static () => true;

    /// <summary>What announces things to a screen reader that takes no text by itself.</summary>
    public Gtk.Widget? Window { get; set; }

    public Func<Preferences?> Preferences { get; set; } = static () => null;

    /// <summary>Is told what took each text, and what nothing took.</summary>
    public Hearing? Hearing { get; set; }

    /// <summary>For choosing a voice.</summary>
    public VoiceChoice Voices => new(static () => [], (name, speed, volume, pitch) =>
    {
        _voice.Use(name, speed, volume, pitch, preview: true);
        _voice.Say(VoiceChoice.Example, interrupts: true);
    })
    { More = _voice.NamesAsync };

    /// <summary>The one that the program has.</summary>
    public static Speaker? Now { get; private set; }

    public bool IsHeard => _readers.IsThere;

    /// <summary>A screen reader runs, also when it isn't the one that is spoken through.</summary>
    public bool HasReader { get; private set; }

    /// <summary>A screen reader came or went.</summary>
    public event Action? ReaderChanged;

    public Task WatchAsync()
    {
        ChoiceBox.HasOrca = () => _readers.HasOrca;
        return _readers.WatchAsync();
    }

    /// <summary>Uses what the user has chosen to speak through.</summary>
    public void Use(Preferences preferences)
    {
        _readers.Use(preferences);
        _voice.Enable(preferences.UsesWindowsVoice);
        Delivery.Use(preferences, isTerminal: false);
    }

    /// <summary>Finds out where the user is. This is for the speech and notifications that come next.</summary>
    public void LookAround()
    {
        Delivery.Place = IsInFront() ? Place.Here : _readers.IsOnText ? Place.Console : Place.Desktop;
        _readers.LookFrom(Delivery.Place);
    }

    /// <summary>Call this now and then.</summary>
    public Task TickAsync()
    {
        LookAround();
        if (_readers.IsAnyRunning != HasReader)
        {
            HasReader = !HasReader;
            ReaderChanged?.Invoke();
        }

        return _readers.TickAsync();
    }

    public void Say(string text, bool interrupts) => Say(text, interrupts, null);

    public void Say(string text, bool interrupts, ChatLine? about)
    {
        LookAround();
        if (!Delivery.Hold(text, interrupts, about, isTold =>
        {
            if (!isTold)
            {
                SayNow(text, interrupts);
            }
        }))
        {
            SayNow(text, interrupts);
        }
    }

    private void SayNow(string text, bool interrupts)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (_readers.IsSilent)
        {
            Hearing?.NotTaken(text, "speech_background_through is set to none, and you are somewhere else");
            return;
        }

        if (_readers.Say(text, interrupts))
        {
            Hearing?.TakenBy(_readers.TookLast);
            return;
        }

        var isHeard = false;
        if (_readers.Announces)
        {
            isHeard = HasReader;
            if (isHeard)
            {
                Hearing?.TakenBy("A screen reader that listens to the window");
            }

            Window?.Announce(text, interrupts ? Gtk.AccessibleAnnouncementPriority.High : Gtk.AccessibleAnnouncementPriority.Medium);
        }

        if (Preferences() is { } p && _readers.UsesVoice(p.UsesWindowsVoice, isTerminal: false))
        {
            _voice.Use(p.Voice, p.VoiceSpeed, p.VoiceVolume, p.VoicePitch);
            _voice.Say(text, interrupts);
            Hearing?.TakenBy("The system's voice");
        }
        else if (!isHeard)
        {
            Hearing?.NotTaken(text, _readers.Through == SpeechThrough.None ? "speech_through is set to none" : "no screen reader was found");
        }
    }

    public void Silence()
    {
        _voice.Silence();
        _readers.Silence();
    }

    public void Dispose()
    {
        _readers.Dispose();
        _voice.Dispose();
    }
}
