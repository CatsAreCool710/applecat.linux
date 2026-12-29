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
using System.Globalization;
using AppleCat.Core;

namespace AppleCat.Terminal;

/// <summary>What can be set only in the terminal, with /set as everything else.</summary>
internal static class TerminalOptions
{
    private const string Section = "terminal";

    /// <summary>The parts of the status bar, in their usual order.</summary>
    public static readonly string[] Parts = ["window", "network", "nick", "modes", "lag", "typing", "activity", "scripts", "more"];

    public static NamedSetting<Preferences> Layout { get; } = Options.OfSystem(
        Section, "terminal_layout", "windows takes the whole screen, which can be split to see several buffers. plain only writes new messages above the line you type in, and nothing changes afterwards", "windows", "plain");

    /// <summary>What the first start asks. It goes before the others, since it changes them.</summary>
    public static NamedSetting<Preferences> ScreenReader { get; } = WithEffect(Options.OfSystem(
        Section, "screen_reader", "Leaves out what gets in the way of a screen reader. On turns the status bar, the topic bar and the nicks at the side off, and off turns both bars on again. /status, /topic and /names always say what is in them", "off", "on"));

    public static NamedSetting<Preferences> StatusBar { get; } = Options.OfSystem(
        Section, "status_bar", "A status bar above the line you type in", "on", "off");

    public static NamedSetting<Preferences> StatusParts { get; } = Options.OfSystem(
        Section, "status_bar_parts", $"What is in the status bar, in that order: {string.Join(", ", Parts)}, time. Nothing for the usual ones");

    public static NamedSetting<Preferences> TopicBar { get; } = Options.OfSystem(Section, "topic_bar", "With windows, the topic is above the messages", "on", "off");

    public static NamedSetting<Preferences> NickList { get; } = Options.OfSystem(Section, "nick_list_bar", "With windows, the nicks are at the right side of a channel", "off", "on");

    public static NamedSetting<Preferences> NickListWidth { get; } = Options.OfSystem(Section, "nick_list_bar_width", "How many letters wide that is, or nothing for 18");

    public static NamedSetting<Preferences> Mouse { get; } = Options.OfSystem(
        Section, "mouse", "With windows, a click goes to a part of the screen and the wheel scrolls. Selecting text then takes Shift in most terminals", "off", "on");

    public static NamedSetting<Preferences> TypingPlace { get; } = Options.OfSystem(
        Section, "typing_place", "Where it says who is typing, when that is spoken: at the beginning of the line you type in, or as a line between the messages", "line", "messages");

    /// <summary>What isn't chosen by the user is found out from the terminal.</summary>
    public const string Auto = "auto";

    public static NamedSetting<Preferences> Colors { get; } = Options.OfSystem(
        Section, "terminal_colors", "How many colors the terminal has", Auto, "all", "256", "88", "16", "8", "none");

    public static NamedSetting<Preferences> Encoding { get; } = WithCheck(Options.OfSystem(
        Section, "terminal_encoding", "The letters that the terminal can show: utf-8, ascii, or another encoding such as ISO-8859-1. auto or nothing goes by what the system says"));

    public static NamedSetting<Preferences> Background { get; } = Options.OfSystem(
        Section, "terminal_background", "The background of the terminal: its own, or that of the color theme", "own", "theme");

    public static NamedSetting<Preferences> WideSigns { get; } = Options.OfSystem(
        Section, "terminal_wide_signs", "On when the terminal shows signs such as arrows and Greek letters twice as wide, as some do for Chinese, Japanese and Korean", "off", "on");

    public static NamedSetting<Preferences> DetachedAway { get; } = Options.OfSystem(
        Section, "away_when_detached", "Marks you away while GNU Screen or tmux is detached, and back when you attach it again", "off", "on");

    public static ImmutableArray<NamedSetting<Preferences>> All { get; } =
        [ScreenReader, Layout, StatusBar, StatusParts, TopicBar, NickList, NickListWidth, Mouse, TypingPlace, DetachedAway, Colors, Encoding, Background, WideSigns];

    private static NamedSetting<Preferences> WithEffect(NamedSetting<Preferences> setting) => setting with
    {
        Write = (p, value) =>
        {
            if (setting.Write(p, value) is { } problem)
            {
                return problem;
            }

            var isOn = setting.Read(p) == "on";
            var shown = isOn ? "off" : "on";
            return StatusBar.Write(p, shown) ?? TopicBar.Write(p, shown) ?? (isOn ? NickList.Write(p, "off") : null);
        },
    };

    private static NamedSetting<Preferences> WithCheck(NamedSetting<Preferences> encoding) => encoding with
    {
        Write = (p, value) => value.Length == 0 || value.Equals(Auto, StringComparison.OrdinalIgnoreCase) ? encoding.Write(p, "")
            : Charset.Find(value) is { } known ? encoding.Write(p, known.Name) : $"There is no encoding {Wording.Shorten(value, 40)}. Most terminals have utf-8",
    };

    public static bool IsOn(this NamedSetting<Preferences> setting, Preferences preferences) => setting.Read(preferences) is "on" or "windows" or "theme";

    /// <summary>Those that the user chose, without what isn't known.</summary>
    public static IReadOnlyList<string> PartsOf(Preferences preferences)
    {
        var chosen = StatusParts.Read(preferences).ToLowerInvariant().Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Where(p => p == "time" || Parts.Contains(p)).Distinct().ToList();
        return chosen.Count == 0 ? Parts : chosen;
    }

    public static int WidthOf(Preferences preferences) =>
        int.TryParse(NickListWidth.Read(preferences), NumberStyles.None, CultureInfo.InvariantCulture, out var width) ? Math.Clamp(width, 5, 60) : 18;
}
