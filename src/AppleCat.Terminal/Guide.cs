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
using System.Reflection;
using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Terminal;

/// <summary>The guide of the terminal version, which has only what can be typed. It is read part by part.</summary>
internal static partial class Guide
{
    /// <summary>More of what was found isn't listed.</summary>
    public const int Most = 20;

    /// <summary>The chapters in their order. A link outside the guide has its address after it, as there is nothing to press.</summary>
    public static IReadOnlyList<GuideChapter> Chapters => field ??= GuidePages.ReadAll(Assembly.GetExecutingAssembly(),
        t => WebLink().Replace(GuidePages.OnTheWeb(ForSystem(t, OperatingSystem.IsMacOS()), "terminal"), "$1 ($2)"));

    /// <summary>
    /// Takes out what is for the other system. What only Linux has is between two marks, and what only a Mac has is
    /// in a comment, so that the website shows the guide for Linux.
    /// </summary>
    internal static string ForSystem(string text, bool isMac)
    {
        text = text.ReplaceLineEndings("\n");
        return isMac ? OnlyMac().Replace(OnlyLinux().Replace(text, ""), "$1") : OnlyMac().Replace(OnlyLinux().Replace(text, "$1"), "");
    }

    [GeneratedRegex(@"<!-- linux -->\n(.*?\n)<!-- /linux -->\n", RegexOptions.Singleline)]
    private static partial Regex OnlyLinux();

    [GeneratedRegex(@"<!-- mac\n(.*?\n)-->\n", RegexOptions.Singleline)]
    private static partial Regex OnlyMac();

    /// <summary>The chapter with a name, a title or a number. The number counts when it is in the list that was shown.</summary>
    public static GuideChapter? Named(string words) =>
        Numbered(words, Chapters.Count) is { } at ? Chapters[at]
            : Chapters.FirstOrDefault(c => IsSame(c.Name, words.Replace(' ', '-')) || IsSame(c.Title, words));

    /// <summary>The parts with a title, which are listed for a chapter.</summary>
    public static IReadOnlyList<GuidePlace> PartsOf(GuideChapter chapter) => [.. chapter.Places.Where(p => p.Title.Length > 0)];

    /// <summary>What is before the first of them.</summary>
    public static string BeginningOf(GuideChapter chapter) => chapter.Places[0].Title.Length == 0 ? TextOf(chapter, chapter.Places[0]) : "";

    /// <summary>A part with its title.</summary>
    public static string TextOf(GuideChapter chapter, GuidePlace place)
    {
        var next = chapter.Places.FirstOrDefault(p => p.At > place.At)?.At ?? chapter.Text.Length;
        return chapter.Text[place.At..next].Trim();
    }

    public static string TitleOf(GuideChapter chapter, GuidePlace place) => place.Title.Length == 0 ? chapter.Title : $"{place.Title}, in {chapter.Title}";

    /// <summary>The place in a list for a number that was typed.</summary>
    public static int? Numbered(string text, int count) =>
        int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= count ? number - 1 : null;

    [GeneratedRegex(@"\[([^\]]+)\]\((https://[^)]+|ircs://irc\.stormux\.org:6697/applecat)\)")]
    private static partial Regex WebLink();

    private static bool IsSame(string one, string other) => one.Equals(other, StringComparison.OrdinalIgnoreCase);
}
