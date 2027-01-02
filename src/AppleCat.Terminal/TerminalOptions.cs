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

    /// <summary>What the top line has besides the parts of the status bar, and by itself unless the user chose others.</summary>
    public const string Topic = "topic";

    /// <summary>The parts of the status bar, in their usual order.</summary>
    public static readonly string[] Parts = ["window", "network", "nick", "modes", "lag", "typing", "activity", "sound", "scripts", "more"];

    public static NamedSetting<Preferences> Layout { get; } = Options.OfSystem(
        Section, "terminal_layout", "windows takes the whole screen, which can be split to see several buffers. plain only writes new messages above the line you type in, and nothing changes afterwards", "windows", "plain");

    /// <summary>What the first start asks. It goes before the others, since it changes them.</summary>
    public static NamedSetting<Preferences> ScreenReader { get; } = WithEffect(Options.OfSystem(
        Section, "screen_reader", "Leaves out what gets in the way of a screen reader. On turns the status bar and the lists of buffers and nicks at the sides off, and off turns the status bar on again. /status, /buffer and /names always say what is in them. The top line stays", "off", "on"));

    public static NamedSetting<Preferences> Front { get; } = FrontOf(OperatingSystem.IsMacOS());

    public static NamedSetting<Preferences> Holds { get; } = HoldsOf(OperatingSystem.IsMacOS());

    private static NamedSetting<Preferences> FrontOf(bool isMac)
    {
        var how = isMac ? "auto for what the terminal says" : "auto for all it can use, terminal or desktop for what that one says";
        return Options.OfSystem("alerts", "detect_front", $"How AppleCat knows whether its terminal is in front: {how}, or off to take it as in front whenever GNU Screen or tmux shows AppleCat", isMac ? ["auto", "off"] : ["auto", "terminal", "desktop", "off"]);
    }

    private static NamedSetting<Preferences> HoldsOf(bool isMac) => Options.OfSystem(
        Section, "hold_lines", "While you are in another window of the desktop, new lines wait and are written when you come back, so that a screen reader in the terminal doesn't read them there" + (isMac ? "" : ". auto is only with Fenrir in the terminal"), isMac ? ["off", "on"] : ["off", "auto", "on"]);

    public static NamedSetting<Preferences> StatusBar { get; } = Options.OfSystem(
        Section, "status_bar", "A status bar above the line you type in", "on", "off");

    public static NamedSetting<Preferences> StatusParts { get; } = Options.OfSystem(
        Section, "status_bar_parts", $"What is in the status bar, in that order: {string.Join(", ", Parts)}, time. Nothing for the usual ones");

    public static NamedSetting<Preferences> TopicBar { get; } = Options.OfSystem(
        Section, "topic_bar", "With windows, the top line of the screen has the topic, or the name of the buffer where there is no topic", "on", "off");

    public static NamedSetting<Preferences> TopicParts { get; } = Options.OfSystem(
        Section, "topic_bar_parts", $"What is in the top line, in that order: {Topic}, {string.Join(", ", Parts)}, time. Nothing for {Topic} alone");

    public static NamedSetting<Preferences> ShortBuffers { get; } = Options.OfSystem(
        Section, "short_buffers", "With windows, where the messages are while they don't fill the screen: bottom is right above the status bar, and new ones move the others up. top is under the topic, and new ones come in below", "bottom", "top");

    public static NamedSetting<Preferences> NickList { get; } = Options.OfSystem(Section, "nick_list_bar", "With windows, the nicks are at the right side of a channel", "off", "on");

    public static NamedSetting<Preferences> NickListWidth { get; } = Options.OfSystem(Section, "nick_list_bar_width", "How many letters wide that is, or nothing for 18");

    public static NamedSetting<Preferences> BufferList { get; } = Options.OfSystem(Section, "buffer_list_bar", "With windows, the buffers are at the left side of the screen, with their numbers and how much is unread", "off", "on");

    public static NamedSetting<Preferences> BufferListWidth { get; } = Options.OfSystem(Section, "buffer_list_bar_width", "How many letters wide that is, or nothing for 18");

    public static NamedSetting<Preferences> Mouse { get; } = Options.OfSystem(
        Section, "mouse", "With windows, a click goes to a part of the screen or opens a buffer or nick at the side, the wheel scrolls, and the lines between the parts can be dragged. Selecting text then takes Shift in most terminals", "off", "on");

    public static NamedSetting<Preferences> TypingPlace { get; } = Options.OfSystem(
        Section, "typing_place", "Where it says who is typing, when that is spoken: at the beginning of the line you type in, as a line between the messages, or at the beginning of the top line", "line", "messages", "top");

    /// <summary>Over SSH, the computer that AppleCat runs on isn't the one that the user hears.</summary>
    public static NamedSetting<Preferences> SshSounds { get; } = Options.OfSystem(
        "sounds", "ssh_sounds", "Over SSH, what you get for sounds: bell rings the bell of your terminal for mentions and private messages, play plays all sounds and the fallback voice on the computer that AppleCat runs on, and off is none", "bell", "play", "off");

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

    public static NamedSetting<Preferences> UsesPager { get; } = Options.OfSystem(
        Section, "use_pager", "What /help, /whats_new, /guide and /shortcuts show is in a pager, instead of in the message list: on is always, and long only when it doesn't fit on the screen. See pager for which one", "off", "long", "on");

    public static NamedSetting<Preferences> Pager { get; } = Installed(Options.OfSystem(
        Section, "pager", "The pager that use_pager opens long texts in, such as less or w3m, with its options after it. Empty uses the one of your system: what the variable PAGER says, or else less or more"));

    public static ImmutableArray<NamedSetting<Preferences>> All { get; } =
        [ScreenReader, Layout, StatusBar, StatusParts, TopicBar, TopicParts, ShortBuffers, BufferList, BufferListWidth, NickList, NickListWidth, Mouse, TypingPlace, UsesPager, Pager, Front, Holds, DetachedAway, SshSounds, Colors, Encoding, Background, WideSigns];

    /// <summary>The same as they are on a Mac, for the website.</summary>
    internal static ImmutableArray<NamedSetting<Preferences>> OfMac() => [.. All.Select(s => s == Front ? FrontOf(isMac: true) : s == Holds ? HoldsOf(isMac: true) : s)];

    private static NamedSetting<Preferences> Installed(NamedSetting<Preferences> setting) => setting with
    {
        Write = (p, value) => value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is [var program, ..] && Programs.Find(program) is null
            ? $"There is no program named {program} here" : setting.Write(p, value),
    };

    private static NamedSetting<Preferences> WithEffect(NamedSetting<Preferences> setting) => setting with
    {
        Write = (p, value) =>
        {
            if (setting.Write(p, value) is { } problem)
            {
                return problem;
            }

            var isOn = setting.Read(p) == "on";
            return StatusBar.Write(p, isOn ? "off" : "on") ?? (isOn ? NickList.Write(p, "off") ?? BufferList.Write(p, "off") : null);
        },
    };

    private static NamedSetting<Preferences> WithCheck(NamedSetting<Preferences> encoding) => encoding with
    {
        Write = (p, value) => value.Length == 0 || value.Equals(Auto, StringComparison.OrdinalIgnoreCase) ? encoding.Write(p, "")
            : Charset.Find(value) is { } known ? encoding.Write(p, known.Name) : $"There is no encoding {Wording.Shorten(value, 40)}. Most terminals have utf-8",
    };

    public static bool IsOn(this NamedSetting<Preferences> setting, Preferences preferences) => setting.Read(preferences) is "on" or "windows" or "theme";

    /// <summary>Those that the user chose, without what isn't known.</summary>
    public static IReadOnlyList<string> PartsOf(Preferences preferences) => Chosen(StatusParts.Read(preferences), ["time", .. Parts]) is { Count: > 0 } chosen ? chosen : Parts;

    /// <summary>Those of the top line. Who is typing comes first where that belongs there, since a long topic is cut off.</summary>
    public static IReadOnlyList<string> TopPartsOf(Preferences preferences)
    {
        var chosen = Chosen(TopicParts.Read(preferences), [Topic, "time", .. Parts]);
        List<string> parts = chosen.Count == 0 ? [Topic] : chosen;
        return TypingPlace.Read(preferences) == "top" && !parts.Contains("typing") ? ["typing", .. parts] : parts;
    }

    private static List<string> Chosen(string text, string[] known) =>
        [.. text.ToLowerInvariant().Split([',', ' '], StringSplitOptions.RemoveEmptyEntries).Where(known.Contains).Distinct()];

    /// <summary>The least and the most letters that a list at the side can be wide.</summary>
    public const int LeastWidth = 5;
    public const int MostWidth = 60;

    /// <summary>How wide a list at the side is.</summary>
    /// <param name="width">The setting for that, such as <see cref="NickListWidth"/>.</param>
    public static int WidthOf(this NamedSetting<Preferences> width, Preferences preferences) =>
        int.TryParse(width.Read(preferences), NumberStyles.None, CultureInfo.InvariantCulture, out var letters) ? Math.Clamp(letters, LeastWidth, MostWidth) : 18;
}
