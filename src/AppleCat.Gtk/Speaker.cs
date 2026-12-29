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
    private readonly ScreenReaders _readers = new();
    private readonly SystemVoice _voice = new();

    public Speaker() => Now = this;

    /// <summary>What announces things to a screen reader that takes no text by itself.</summary>
    public Gtk.Widget? Window { get; set; }

    public Func<Preferences?> Preferences { get; set; } = static () => null;

    /// <summary>For choosing a voice.</summary>
    public VoiceChoice Voices => new(_voice.Names(), (name, speed, volume, pitch) =>
    {
        _voice.Use(name, speed, volume, pitch);
        _voice.Say(VoiceChoice.Example, interrupts: true);
    });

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
    public void Use(Preferences preferences) => _readers.Use(preferences);

    /// <summary>Call this now and then.</summary>
    public Task TickAsync()
    {
        if (_readers.IsAnyRunning != HasReader)
        {
            HasReader = !HasReader;
            ReaderChanged?.Invoke();
        }

        return _readers.TickAsync();
    }

    /// <summary>Has Fenrir remember a message, if the user wants all of them there.</summary>
    public void Keep(Alert alert) => _readers.Keep(alert);

    public void Say(string text, bool interrupts) => Say(text, interrupts, null);

    public void Say(string text, bool interrupts, ChatLine? about)
    {
        if (text.Length == 0 || _readers.Say(text, interrupts, about))
        {
            return;
        }

        if (_readers.Through != SpeechThrough.None)
        {
            Window?.Announce(text, interrupts ? Gtk.AccessibleAnnouncementPriority.High : Gtk.AccessibleAnnouncementPriority.Medium);
        }

        if (Preferences() is { UsesWindowsVoice: true } p)
        {
            _voice.Use(p.Voice, p.VoiceSpeed, p.VoiceVolume, p.VoicePitch);
            _voice.Say(text, interrupts);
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
