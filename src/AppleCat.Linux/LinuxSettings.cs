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

namespace AppleCat.Linux;

/// <summary>What can be set only on Linux, for the desktop and the terminal.</summary>
public static class LinuxSettings
{
    public static NamedSetting<Preferences> Speech { get; } = Options.OfSystem(
        "speech", "speech_through", "Which screen reader AppleCat speaks through: auto for the one of the desktop or console in front, or none", ChoicesOf<SpeechThrough>());

    public static NamedSetting<Preferences> FenrirSocket { get; } = Options.OfSystem("speech", "fenrir_socket", "The path of Fenrir's socket, or nothing to look for it");

    /// <summary>The core's own setting, under the name that fits here.</summary>
    public static NamedSetting<Preferences> FallbackVoice { get; } = Named(
        "speech_windows_voice", "speech_fallback_voice", "Speaks through Speech Dispatcher when there is no screen reader that AppleCat can speak through");

    public static NamedSetting<Preferences> Sounds { get; } = Options.OfSystem("sounds", "sound_system", "What plays the sounds: auto for the first that works", ChoicesOf<SoundSystem>());

    public static ImmutableArray<NamedSetting<Preferences>> All { get; } = [Speech, FenrirSocket, FallbackVoice, Sounds];

    /// <summary>Uses what the user has chosen.</summary>
    public static void Use(this ScreenReaders readers, Preferences preferences) =>
        (readers.Through, readers.FenrirPlace) = (Of<SpeechThrough>(Speech, preferences), FenrirSocket.Read(preferences));

    public static void Use(this SoundPlayer player, Preferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        (player.Through, player.Device) = (Of<SoundSystem>(Sounds, preferences), preferences.SoundDevice);
    }

    private static NamedSetting<Preferences> Named(string known, string name, string about)
    {
        var setting = Options.Program.Single(o => o.Name == known);
        return setting with { Name = name, About = about, Write = (p, v) => setting.Write(p, v)?.Replace(known, name, StringComparison.Ordinal) };
    }

    private static ImmutableArray<string> ChoicesOf<T>() where T : struct, Enum => [.. Enum.GetNames<T>().Select(n => n.ToLowerInvariant())];

    private static T Of<T>(NamedSetting<Preferences> setting, Preferences preferences) where T : struct, Enum => Enum.Parse<T>(setting.Read(preferences), ignoreCase: true);
}
