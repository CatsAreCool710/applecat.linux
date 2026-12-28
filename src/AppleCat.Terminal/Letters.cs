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

using System.Buffers;
using System.Globalization;
using System.Text;

namespace AppleCat.Terminal;

/// <summary>
/// Text in letters as people see them, each with everything that belongs to it: how many cells it takes,
/// where a row can end, and what of it may go to the terminal.
/// </summary>
internal static class Letters
{
    /// <summary>A place where a word can be cut, which is not seen. Thai and Khmer have it, as they write without spaces.</summary>
    public const string MayBreak = "\u200B";

    /// <summary>Goes after text from right to left, so that brackets and numbers behind it stay where they belong. It isn't seen.</summary>
    public const string LeftToRight = "\u200E";

    /// <summary>More marks on one letter than any language has are there to cover the rows around it.</summary>
    private const int MostMarks = 8;

    /// <summary>
    /// What isn't seen but changes how the rest of the row is shown: turning the direction around, which could
    /// go on past the end of the text, and characters without a width that terminals draw as boxes.
    /// </summary>
    private static readonly SearchValues<char> _unseen = SearchValues.Create("\u00AD\u034F\u115F\u1160\u17B4\u17B5\u180B\u180C\u180D\u180E\u2060\u2061\u2062\u2063\u2064\u2065\u206A\u206B\u206C\u206D\u206E\u206F\u202A\u202B\u202C\u202D\u202E\u2066\u2067\u2068\u2069\uFEFF\uFFF9\uFFFA\uFFFB");

    /// <summary>What may not begin a row in Chinese and Japanese.</summary>
    private static readonly SearchValues<char> _notFirst = SearchValues.Create(
        "、。，．・：；？！」』）］｝〉》】〕〗〙〛〟｠»ー゛゜ヽヾゝゞ々〻ぁぃぅぇぉっゃゅょゎゕゖァィゥェォッャュョヮヵヶㇰㇱㇲㇳㇴㇵㇶㇷㇸㇹㇺㇻㇼㇽㇾㇿ…‥〜～％‰℃°′″–’”)]}>,.:;!?%");

    /// <summary>What may not end one.</summary>
    private static readonly SearchValues<char> _notLast = SearchValues.Create("「『（［｛〈《【〔〖〘〚〝｟«‘“￥＄￡([{<$#@");

    /// <summary>Signs that some terminals set to Chinese, Japanese or Korean show twice as wide (Unicode, East Asian Width A).</summary>
    private static readonly int[] _ambiguous =
    [
        0xA1, 0xA1, 0xA4, 0xA4, 0xA7, 0xA8, 0xAA, 0xAA, 0xAE, 0xAE, 0xB0, 0xB4, 0xB6, 0xBA, 0xBC, 0xBF, 0xC6, 0xC6, 0xD0, 0xD0, 0xD7, 0xD8, 0xDE, 0xE1, 0xE6, 0xE6, 0xE8, 0xEA,
        0xEC, 0xED, 0xF0, 0xF0, 0xF2, 0xF3, 0xF7, 0xFA, 0xFC, 0xFC, 0xFE, 0xFE, 0x101, 0x101, 0x111, 0x111, 0x113, 0x113, 0x11B, 0x11B, 0x126, 0x127, 0x12B, 0x12B, 0x131, 0x133,
        0x138, 0x138, 0x13F, 0x142, 0x144, 0x144, 0x148, 0x14B, 0x14D, 0x14D, 0x152, 0x153, 0x166, 0x167, 0x16B, 0x16B, 0x1CE, 0x1CE, 0x1D0, 0x1D0, 0x1D2, 0x1D2, 0x1D4, 0x1D4,
        0x1D6, 0x1D6, 0x1D8, 0x1D8, 0x1DA, 0x1DA, 0x1DC, 0x1DC, 0x251, 0x251, 0x261, 0x261, 0x2C4, 0x2C4, 0x2C7, 0x2C7, 0x2C9, 0x2CB, 0x2CD, 0x2CD, 0x2D0, 0x2D0, 0x2D8, 0x2DB,
        0x2DD, 0x2DD, 0x2DF, 0x2DF, 0x391, 0x3A1, 0x3A3, 0x3A9, 0x3B1, 0x3C1, 0x3C3, 0x3C9, 0x401, 0x401, 0x410, 0x44F, 0x451, 0x451, 0x2010, 0x2010, 0x2013, 0x2016,
        0x2018, 0x2019, 0x201C, 0x201D, 0x2020, 0x2022, 0x2024, 0x2027, 0x2030, 0x2030, 0x2032, 0x2033, 0x2035, 0x2035, 0x203B, 0x203B, 0x203E, 0x203E, 0x2074, 0x2074,
        0x207F, 0x207F, 0x2081, 0x2084, 0x20AC, 0x20AC, 0x2103, 0x2103, 0x2105, 0x2105, 0x2109, 0x2109, 0x2113, 0x2113, 0x2116, 0x2116, 0x2121, 0x2122, 0x2126, 0x2126,
        0x212B, 0x212B, 0x2153, 0x2154, 0x215B, 0x215E, 0x2160, 0x216B, 0x2170, 0x2179, 0x2189, 0x2189, 0x2190, 0x2199, 0x21B8, 0x21B9, 0x21D2, 0x21D2, 0x21D4, 0x21D4,
        0x21E7, 0x21E7, 0x2200, 0x2200, 0x2202, 0x2203, 0x2207, 0x2208, 0x220B, 0x220B, 0x220F, 0x220F, 0x2211, 0x2211, 0x2215, 0x2215, 0x221A, 0x221A, 0x221D, 0x2220,
        0x2223, 0x2223, 0x2225, 0x2225, 0x2227, 0x222C, 0x222E, 0x222E, 0x2234, 0x2237, 0x223C, 0x223D, 0x2248, 0x2248, 0x224C, 0x224C, 0x2252, 0x2252, 0x2260, 0x2261,
        0x2264, 0x2267, 0x226A, 0x226B, 0x226E, 0x226F, 0x2282, 0x2283, 0x2286, 0x2287, 0x2295, 0x2295, 0x2299, 0x2299, 0x22A5, 0x22A5, 0x22BF, 0x22BF, 0x2312, 0x2312,
        0x2460, 0x24E9, 0x24EB, 0x254B, 0x2550, 0x2573, 0x2580, 0x258F, 0x2592, 0x2595, 0x25A0, 0x25A1, 0x25A3, 0x25A9, 0x25B2, 0x25B3, 0x25B6, 0x25B7, 0x25BC, 0x25BD,
        0x25C0, 0x25C1, 0x25C6, 0x25C8, 0x25CB, 0x25CB, 0x25CE, 0x25D1, 0x25E2, 0x25E5, 0x25EF, 0x25EF, 0x2605, 0x2606, 0x2609, 0x2609, 0x260E, 0x260F, 0x261C, 0x261C,
        0x261E, 0x261E, 0x2640, 0x2640, 0x2642, 0x2642, 0x2660, 0x2661, 0x2663, 0x2665, 0x2667, 0x266A, 0x266C, 0x266D, 0x266F, 0x266F, 0x269E, 0x269F, 0x26BF, 0x26BF,
        0x26C6, 0x26CD, 0x26CF, 0x26D3, 0x26D5, 0x26E1, 0x26E3, 0x26E3, 0x26E8, 0x26E9, 0x26EB, 0x26F1, 0x26F4, 0x26F4, 0x26F6, 0x26F9, 0x26FB, 0x26FC, 0x26FE, 0x26FF,
        0x273D, 0x273D, 0x2776, 0x277F, 0x2B56, 0x2B59, 0x3248, 0x324F, 0xFFFD, 0xFFFD, 0x1F100, 0x1F10A, 0x1F110, 0x1F12D, 0x1F130, 0x1F169, 0x1F170, 0x1F18D,
        0x1F18F, 0x1F190, 0x1F19B, 0x1F1AC,
    ];

    /// <summary>The terminal shows those signs twice as wide.</summary>
    public static bool HasWideSigns { get; set; }

    /// <summary>The line between parts of the screen that are beside each other.</summary>
    public static string Beside => HasWideSigns ? "|" : "│";

    /// <summary>The letters of a text, one after the other.</summary>
    public static IEnumerable<string> Of(string text)
    {
        var letters = StringInfo.GetTextElementEnumerator(text);
        while (letters.MoveNext())
        {
            yield return letters.GetTextElement();
        }
    }

    /// <summary>
    /// Text as it can go to the terminal: without anything that it would take as a command or that changes
    /// what is around the text, and in letters that it can show.
    /// </summary>
    /// <param name="keepsBreaks">Leaves <see cref="MayBreak"/> in it, for whoever breaks it into rows.</param>
    public static string Plain(string text, bool keepsBreaks = false)
    {
        if (!text.AsSpan().ContainsAnyExceptInRange(' ', '~'))
        {
            return text;
        }

        var plain = new StringBuilder(text.Length);
        foreach (var letter in Of(text))
        {
            AddPlain(plain, letter, keepsBreaks);
        }

        return plain.ToString();
    }

    private static void AddPlain(StringBuilder to, string letter, bool keepsBreaks)
    {
        if (letter.Length == 1 && letter[0] is >= ' ' and <= '~')
        {
            to.Append(letter);
            return;
        }

        if (letter.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'))
        {
            // Only a line end can be two of them in one.
            foreach (var c in letter)
            {
                to.Append(c is '\t' or '\n' or '\r' or '\u2028' or '\u2029' ? ' ' : char.IsControl(c) ? '\uFFFD' : c);
            }

            return;
        }

        if (letter == MayBreak)
        {
            to.Append(keepsBreaks ? letter : "");
            return;
        }

        var seen = Seen(Whole(letter));
        if (seen.Length == 0)
        {
            return;
        }

        // A mark with nothing under it would go onto what is before the text, such as a bracket.
        if (to.Length == 0 && Rune.GetRuneAt(seen, 0) is var first && Rune.GetUnicodeCategory(first) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark)
        {
            seen = '\u25CC' + seen;
        }

        if (seen.Length > 1)
        {
            // As few characters as there can be for a letter, since some terminals are bad at putting them together.
            var whole = seen.Normalize();
            seen = whole.Length < seen.Length ? whole : seen;
        }

        to.Append(Charset.Now.Fit(seen));
    }

    /// <summary>
    /// The letter with the sign for what can't be shown in place of half a character, and of the two that
    /// Unicode says are none. A text with those can't be brought into another form.
    /// </summary>
    public static string Whole(string letter)
    {
        if (!letter.AsSpan().ContainsAnyInRange('\uD800', '\uDFFF') && letter.AsSpan().IndexOfAny('\uFFFE', '\uFFFF') < 0)
        {
            return letter;
        }

        return string.Concat(letter.EnumerateRunes()).Replace('\uFFFE', '\uFFFD').Replace('\uFFFF', '\uFFFD');
    }

    /// <summary>A letter without what isn't seen, and without more marks than letters have.</summary>
    private static string Seen(string letter)
    {
        // Joiners, and the letters that make the flags of countries' parts, mean something only within an emoji.
        var isEmoji = letter.Length > 1 && letter.EnumerateRunes().First().Value is >= 0x1F000 and < 0x20000 or >= 0x2190 and < 0x2C00;
        if (letter.AsSpan().IndexOfAny(_unseen) < 0 && letter.Length <= MostMarks && letter is not ("\u200C" or "\u200D") && letter is not ['\uDB40', ..])
        {
            return letter;
        }

        var seen = new StringBuilder();
        var marks = 0;
        foreach (var rune in letter.EnumerateRunes())
        {
            var isMark = Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;
            if ((rune.IsBmp && _unseen.Contains((char)rune.Value)) || (isMark && !isEmoji && ++marks > MostMarks) || (seen.Length == 0 && rune.Value is 0x200C or 0x200D or (>= 0xE0000 and < 0xE1000)))
            {
                continue;
            }

            seen.Append(rune);
        }

        return seen.ToString();
    }

    /// <summary>How many cells a letter takes: as many as the C library says, which most terminals go by.</summary>
    public static int Width(string letter)
    {
        if (letter.Length == 1 && letter[0] is >= ' ' and < '\x7F')
        {
            return 1;
        }

        // What follows a wide one in the same letter, such as a skin tone, is drawn on top of it. After
        // others it can have a place of its own, as vowels of Hindi and Thai and the second half of a flag do.
        var width = Width(letter.EnumerateRunes().First());
        return width == 2 ? 2
            : width == 1 && letter.Contains('\uFE0F', StringComparison.Ordinal) ? 2
            : width + letter.EnumerateRunes().Skip(1).Sum(Width);
    }

    /// <summary>
    /// The most cells that any terminal gives a letter. Older ones draw the parts of an emoji side by side.
    /// A row that turned out longer than the terminal is wide would push the others out of place. GNU Screen
    /// 5.0 goes on by a cell for each mark while it is shown.
    /// </summary>
    public static int Room(string letter)
    {
        if (letter is [>= ' ' and <= '~'])
        {
            return 1;
        }

        var isInScreen = Abilities.Now.Inside == Multiplexer.Screen && letter != MayBreak;
        return Math.Max(Width(letter), letter.EnumerateRunes().Sum(r => Width(r) is 0 && isInScreen ? 1 : Width(r)));
    }

    /// <summary>Terminals don't agree on how wide it is.</summary>
    public static bool IsUncertain(string letter) => letter.Length > 1 && (letter.Contains('\uFE0F', StringComparison.Ordinal) || Room(letter) != Width(letter));

    public static int WidthOf(string text) => Of(text).Sum(Width);

    private static int Width(Rune rune)
    {
        var width = Native.wcwidth(rune.Value);

        // Emoji that are newer than the C library.
        return width < 0 ? (rune.Value is >= 0x1F300 and < 0x1FB00 ? 2 : 1) : width == 1 && HasWideSigns && IsAmbiguous(rune.Value) ? 2 : width;
    }

    private static bool IsAmbiguous(int letter)
    {
        // The numbers are pairs of first and last, so the place of one that is between them is odd.
        var at = Array.BinarySearch(_ambiguous, letter);
        return at >= 0 || (~at & 1) == 1;
    }

    /// <summary>Words are apart there, and it can be left out where a row begins.</summary>
    public static bool IsSpace(string letter) => letter is " " or MayBreak or "\u3000" or "\u1680" or [>= '\u2000' and <= '\u2006' or >= '\u2008' and <= '\u200A' or '\u205F'];

    /// <summary>
    /// A row can end between two letters without a space. Chinese and Japanese have no spaces, but some signs
    /// stay with what is before or after them. Korean has spaces, and its words stay whole.
    /// </summary>
    public static bool CanPart(string before, string after) => (IsAlone(before) || IsAlone(after)) && !_notFirst.Contains(after[0]) && !_notLast.Contains(before[^1]);

    /// <summary>A sign that is a word by itself, as far as rows go: Chinese and Japanese ones, and emoji.</summary>
    private static bool IsAlone(string letter) => letter[0] >= '\u2600' && Rune.GetRuneAt(letter, 0).Value is (>= 0x2E80 and < 0x3100) or (>= 0x31A0 and < 0xA4D0)
        or (>= 0xF900 and < 0xFB00) or (>= 0xFF01 and < 0xFF66) or (>= 0x1F000 and < 0x1FB00) or (>= 0x20000 and < 0x40000) || (letter[0] is >= '\u2600' and < '\u2C00' && Width(letter) == 2);

    /// <summary>Some of it is written from right to left.</summary>
    public static bool HasRightToLeft(string text)
    {
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is (>= 0x590 and < 0x900) or 0x200F or (>= 0xFB1D and < 0xFE00) or (>= 0xFE70 and < 0xFEFF) or (>= 0x10800 and < 0x11000) or (>= 0x1E800 and < 0x1F000))
            {
                return true;
            }
        }

        return false;
    }
}
