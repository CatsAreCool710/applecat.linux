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

    public static NamedSetting<Preferences> Behind { get; } = Options.OfSystem(
        "speech", "speech_background_through", "The same while you are somewhere else: same for what speech_through says, or voice for the fallback voice", ChoicesOf<SpeechBehind>());

    public static NamedSetting<Preferences> SpeaksToo { get; } = Options.OfSystem(
        "speech", "speech_notified", "Also speaks messages that became a notification. This is for a desktop where no screen reader reads notifications", "off", "on");

    public static NamedSetting<Preferences> Fenrir { get; } = Options.OfSystem(
        "alerts", "fenrir_notifications", "Mentions and private messages go in Fenrir's list of notifications: background for where notify_through says so, always for all but those in the open buffer, or off. Fenrir speaks what goes there", ChoicesOf<NotifyWhen>());

    public static NamedSetting<Preferences> Desktop { get; } = Options.OfSystem(
        "alerts", "desktop_notifications", "Mentions and private messages are notifications of the desktop: background for where notify_through says so, always for all but those in the open buffer, or off", ChoicesOf<NotifyWhen>());

    /// <summary>What tells of messages in general, and in each place. The desktop version has no terminal, and is never detached.</summary>
    public static ImmutableArray<(Place? Place, NamedSetting<Preferences> Setting)> Ways { get; } = WaysOf(isTerminal: false);

    public static ImmutableArray<(Place? Place, NamedSetting<Preferences> Setting)> TerminalWays { get; } = WaysOf(isTerminal: true, OperatingSystem.IsMacOS());

    public static NamedSetting<Preferences> Sounds { get; } = Options.OfSystem("sounds", "sound_system", "What plays the sounds: auto for the first that works", [.. ChoicesOf<SoundSystem>().Where(s => s != "coreaudio")]);

    public static ImmutableArray<NamedSetting<Preferences>> All { get; } = AllWith(Ways);

    /// <summary>The same for the terminal version, which has more ways and places.</summary>
    public static ImmutableArray<NamedSetting<Preferences>> OfTerminal { get; } = OperatingSystem.IsMacOS() ? OfMac() : AllWith(TerminalWays);

    /// <summary>The same on a Mac, which has neither Fenrir nor text consoles, and only one way to play sounds.</summary>
    internal static ImmutableArray<NamedSetting<Preferences>> OfMac() =>
    [
        Options.OfSystem("speech", "speech_background_through", "What speaks while you are somewhere else: voice for the fallback voice, none for nothing, or same for whatever speaks while you are in AppleCat", "same", "voice", "none"),
        Options.OfSystem("speech", "speech_notified", "The fallback voice also speaks messages that became a notification", "off", "on"),
        .. WaysOf(isTerminal: true, isMac: true).Select(w => w.Setting),
        Options.OfSystem("alerts", "desktop_notifications", "Mentions and private messages are notifications of macOS: background for where notify_through says so, always for all but those in the open buffer, or off", ChoicesOf<NotifyWhen>()),
    ];

    /// <summary>Uses what the user has chosen.</summary>
    public static void Use(this ScreenReaders readers, Preferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        (readers.Through, readers.FenrirPlace) = (Of<SpeechThrough>(Speech, preferences), FenrirSocket.Read(preferences));
        readers.Behind = Of<SpeechBehind>(Behind, preferences);
    }

    public static void Use(this Delivery delivery, Preferences preferences, bool isTerminal = true)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        (delivery.Fenrir, delivery.Desktop) = (Of<NotifyWhen>(Fenrir, preferences), Of<NotifyWhen>(Desktop, preferences));
        (delivery.HasDesktop, delivery.KeepsEncrypted, delivery.SpeaksToo) = (preferences.ShowsNotifications, preferences.NotifiesEncrypted, SpeaksToo.Read(preferences) == "on");
        var ways = isTerminal ? TerminalWays : Ways;
        var everywhere = WaysIn(ways.Single(w => w.Place is null).Setting.Read(preferences));
        delivery.Chosen = Enum.GetValues<Place>().ToDictionary(p => p, p =>
            ways.FirstOrDefault(w => w.Place == p).Setting?.Read(preferences) is { } own and not Same ? WaysIn(own) : everywhere);
    }

    public static void Use(this SoundPlayer player, Preferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        (player.Through, player.Device) = (Of<SoundSystem>(Sounds, preferences), preferences.SoundDevice);
    }

    private const string Same = "same";
    private const string Auto = "auto";

    private static ImmutableArray<NamedSetting<Preferences>> AllWith(ImmutableArray<(Place? Place, NamedSetting<Preferences> Setting)> ways) =>
        [Speech, Behind, SpeaksToo, FenrirSocket, .. ways.Select(w => w.Setting), Fenrir, Desktop, Sounds];

    private static ImmutableArray<(Place? Place, NamedSetting<Preferences> Setting)> WaysOf(bool isTerminal, bool isMac = false)
    {
        string[] ways = [.. Enum.GetValues<NotifyWays>().Where(w => w != NotifyWays.None && (isTerminal || w <= NotifyWays.Desktop) && (!isMac || w != NotifyWays.Fenrir)).Select(w => w.ToString().ToLowerInvariant())];
        var which = $"{string.Join(", ", ways[..^1])} and {ways[^1]}";
        NamedSetting<Preferences> Way(string name, string about, params string[] first) => Several(name, about, [.. first, Auto, "none"], ways);
        NamedSetting<Preferences> At(string name, string where) => Way(name, $"The same while {where}. same is what notify_through says", Same);
        return
        [
            (null, Way("notify_through", $"What tells you of messages for you: auto for what suits where you are, none, or one or more of {which}, with commas between them")),
            .. isTerminal ? [(Place.Window, At("notify_through_window", "you are in another window of GNU Screen or tmux"))] : Array.Empty<(Place?, NamedSetting<Preferences>)>(),
            (Place.Desktop, At("notify_through_desktop", $"you are in another window {(isMac ? "of the Mac" : "of the desktop")}")),
            .. isMac ? Array.Empty<(Place?, NamedSetting<Preferences>)>() : [(Place.Console, At("notify_through_console", "you are on a console with text"))],
            .. isTerminal ? [(Place.Detached, At("notify_through_detached", "GNU Screen or tmux is detached"))] : Array.Empty<(Place?, NamedSetting<Preferences>)>(),
        ];
    }

    /// <summary>One word, or one or more of others.</summary>
    /// <param name="words">The first is what it is by itself.</param>
    private static NamedSetting<Preferences> Several(string name, string about, ImmutableArray<string> words, string[] parts)
    {
        var setting = Options.OfSystem("alerts", name, about);
        return setting with
        {
            Choices = [.. words, .. parts, .. parts.Length == 2 ? [string.Join(",", parts)] : Array.Empty<string>()],
            Read = Read,
            Write = (p, value) =>
            {
                string[] typed = [.. value.ToLowerInvariant().Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Distinct()];
                if (typed is [] || (typed is [var word] && words.Contains(word)))
                {
                    return setting.Write(p, typed is [] || typed[0] == words[0] ? "" : typed[0]);
                }

                return typed.All(parts.Contains) ? setting.Write(p, string.Join(",", parts.Where(typed.Contains)))
                    : $"{name} is {string.Join(", ", words)}, or one or more of {string.Join(", ", parts[..^1])} and {parts[^1]} with commas between them";
            },
        };

        string Read(Preferences p)
        {
            var saved = setting.Read(p);
            if (saved.Length == 0)
            {
                return words[0];
            }

            if (words.FirstOrDefault(w => w.Equals(saved, StringComparison.OrdinalIgnoreCase)) is { } word)
            {
                return word;
            }

            // Each program only uses the ways it knows. Leave the saved choice for the other one.
            var chosen = saved.Split(',', StringSplitOptions.TrimEntries);
            var here = string.Join(",", parts.Where(part => chosen.Contains(part, StringComparer.OrdinalIgnoreCase)));
            return here.Length == 0 ? Auto : here;
        }
    }

    private static NotifyWays? WaysIn(string text) => text == Auto ? null
        : text.Split(',').Aggregate(NotifyWays.None, (all, one) => all | (Enum.TryParse<NotifyWays>(one, ignoreCase: true, out var way) ? way : 0));

    private static ImmutableArray<string> ChoicesOf<T>() where T : struct, Enum => [.. Enum.GetNames<T>().Select(n => n.ToLowerInvariant())];

    private static T Of<T>(NamedSetting<Preferences> setting, Preferences preferences) where T : struct, Enum => Enum.Parse<T>(setting.Read(preferences), ignoreCase: true);
}
