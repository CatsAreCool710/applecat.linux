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

using System.Globalization;
using System.Text;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Terminal;

/// <summary>How many colors the terminal has.</summary>
internal enum ColorDepth
{
    None,
    Sixteen,
    Many,
    All,
}

/// <summary>Turns text with colors into rows for the terminal.</summary>
/// <param name="hasLinks">The terminal knows links that say where they go. One that doesn't would show them wrong.</param>
internal sealed class Paint(ColorDepth depth, bool hasLinks)
{
    /// <summary>The usual values of the sixteen colors that every terminal has.</summary>
    private static readonly Rgb[] _sixteen = [.. new[]
    {
        0x000000, 0xCD0000, 0x00CD00, 0xCDCD00, 0x0000EE, 0xCD00CD, 0x00CDCD, 0xE5E5E5,
        0x7F7F7F, 0xFF0000, 0x00FF00, 0xFFFF00, 0x5C5CFF, 0xFF00FF, 0x00FFFF, 0xFFFFFF,
    }.Select(Rgb.From)];

    public bool HasColors => depth != ColorDepth.None;

    /// <summary>What the terminal can do, from what it tells programs that start in it.</summary>
    public static Paint For(Func<string, string?> variable)
    {
        var term = variable("TERM") ?? "";
        var depth = variable("NO_COLOR") is { Length: > 0 } || term is "" or "dumb" || term.EndsWith("-m", StringComparison.Ordinal) || term.EndsWith("-mono", StringComparison.Ordinal) ? ColorDepth.None
            : variable("COLORTERM") is "truecolor" or "24bit" || term.EndsWith("-direct", StringComparison.Ordinal) ? ColorDepth.All
            : term.Contains("256color", StringComparison.Ordinal) ? ColorDepth.Many
            : ColorDepth.Sixteen;
        return new(depth, term is not ("" or "dumb" or "linux" or "vt100" or "vt220"));
    }

    /// <summary>
    /// Breaks text between words into rows of <paramref name="width"/> cells. Rows after the first start
    /// <paramref name="indent"/> cells further in.
    /// </summary>
    public List<string> Rows(IReadOnlyList<Piece> pieces, int width, int indent = 0)
    {
        indent = indent > width / 2 ? 0 : indent;
        var rows = new List<string>();
        var row = new StringBuilder();
        var used = 0;
        var look = default(Look);

        void Change(Look to)
        {
            if (to != look)
            {
                row.Append(Code(look, to));
                look = to;
            }
        }

        void Break()
        {
            var next = look;
            Change(default);
            rows.Add(row.ToString());
            row.Clear();
            row.Append(' ', indent);
            used = indent;
            Change(next);
        }

        // The spaces before a word are left out where a row begins.
        var gap = new List<(string Letter, Look Look)>();
        foreach (var word in Words(pieces))
        {
            if (word[0].Letter == " ")
            {
                gap = word;
                continue;
            }

            var length = word.Sum(l => Width(l.Letter));
            if (used > indent && used + gap.Count + length > width)
            {
                gap = [];
                Break();
            }

            foreach (var (letter, its) in gap.Concat(word))
            {
                // A word that is longer than a row, such as an address.
                if (used + Width(letter) > width)
                {
                    Break();
                }

                Change(its);
                row.Append(letter);
                used += Width(letter);
            }

            gap = [];
        }

        Change(default);
        rows.Add(row.ToString());
        return rows;
    }

    /// <summary>One row, across the whole width if it is a bar. What doesn't fit is left out, and a sign says so.</summary>
    public string Row(IReadOnlyList<Piece> pieces, int width, bool fills = true)
    {
        var letters = Words(pieces).SelectMany(w => w).ToList();
        var isCut = letters.Sum(l => Width(l.Letter)) > width;
        var (row, used, look) = (new StringBuilder(), 0, default(Look));
        void Put(string letter, Look its)
        {
            if (its != look)
            {
                row.Append(Code(look, its));
                look = its;
            }

            row.Append(letter);
            used += Width(letter);
        }

        foreach (var (letter, its) in letters)
        {
            if (used + Width(letter) > width - (isCut ? 1 : 0))
            {
                break;
            }

            Put(letter, its);
        }

        if (isCut && width > 0)
        {
            Put("+", look);
        }

        if (fills && used < width)
        {
            row.Append(' ', width - used);
        }

        return row.Append(Code(look, default)).ToString();
    }

    /// <summary>How many cells a letter takes: as many as the C library says, which Readline goes by too.</summary>
    internal static int Width(string letter)
    {
        if (letter.Length == 1 && letter[0] is >= ' ' and < '\x7F')
        {
            return 1;
        }

        // What follows a wide one in the same letter, such as a skin tone, is drawn on top of it. After
        // others it can have a place of its own, as vowels of Hindi and Thai and the second half of a flag do.
        var width = Native.wcwidth(letter.EnumerateRunes().First().Value);
        return width < 0 ? 1 : width == 2 ? 2
            : width == 1 && letter.Contains('\uFE0F', StringComparison.Ordinal) ? 2
            : width + letter.EnumerateRunes().Skip(1).Sum(r => Math.Max(0, Native.wcwidth(r.Value)));
    }

    private static IEnumerable<List<(string Letter, Look Look)>> Words(IReadOnlyList<Piece> pieces)
    {
        var word = new List<(string Letter, Look Look)>();
        foreach (var piece in pieces)
        {
            var letters = StringInfo.GetTextElementEnumerator(Screen.Plain(piece.Text));
            while (letters.MoveNext())
            {
                var letter = letters.GetTextElement();
                if (word.Count > 0 && word[0].Letter == " " != (letter == " "))
                {
                    yield return word;
                    word = [];
                }

                word.Add((letter, piece.Look));
            }
        }

        if (word.Count > 0)
        {
            yield return word;
        }
    }

    private string Code(Look old, Look to)
    {
        var code = new StringBuilder();
        if (old.Link != to.Link && hasLinks)
        {
            code.Append(CultureInfo.InvariantCulture, $"\e]8;;{Address(to.Link ?? "")}\e\\");
        }

        if ((old with { Link = null }) == (to with { Link = null }))
        {
            return code.ToString();
        }

        code.Append("\e[0");
        void Add(bool isOn, string number)
        {
            if (isOn)
            {
                code.Append(';').Append(number);
            }
        }

        Add(to.IsBold, "1");
        Add(to.IsItalic, "3");
        Add(to.IsUnderlined, "4");
        Add(to.IsReversed, "7");
        Add(to.IsStruck, "9");
        Add(to.Front is not null && HasColors, Color(to.Front ?? default, isBack: false));
        Add(to.Back is not null && HasColors, Color(to.Back ?? default, isBack: true));
        return code.Append('m').ToString();
    }

    /// <summary>Only what may be in an address. The rest is written as numbers.</summary>
    private static string Address(string link) => string.Concat(Encoding.UTF8.GetBytes(link).Select(b => b is > 0x20 and < 0x7F ? ((char)b).ToString() : $"%{b:X2}"));

    private string Color(Rgb color, bool isBack)
    {
        switch (depth)
        {
            case ColorDepth.All:
                return $"{(isBack ? 48 : 38)};2;{color.R};{color.G};{color.B}";
            case ColorDepth.Many:
                // A cube of 6 by 6 by 6 colors, and 24 grays.
                static int Step(byte part) => part < 48 ? 0 : part < 115 ? 1 : (part - 35) / 40;
                static byte Level(int step) => (byte)(step == 0 ? 0 : 55 + (40 * step));
                var (r, g, b) = (Step(color.R), Step(color.G), Step(color.B));
                var gray = Math.Clamp((((color.R + color.G + color.B) / 3) - 3) / 10, 0, 23);
                var shade = (byte)(8 + (gray * 10));
                var isGray = Distance(color, new(shade, shade, shade)) < Distance(color, new(Level(r), Level(g), Level(b)));
                return $"{(isBack ? 48 : 38)};5;{(isGray ? 232 + gray : 16 + (36 * r) + (6 * g) + b)}";
            default:
                var nearest = Enumerable.Range(0, 16).MinBy(i => Distance(color, _sixteen[i]));
                return ((nearest < 8 ? 30 : 82) + nearest + (isBack ? 10 : 0)).ToString(CultureInfo.InvariantCulture);
        }
    }

    private static int Distance(Rgb a, Rgb b) => ((a.R - b.R) * (a.R - b.R)) + ((a.G - b.G) * (a.G - b.G)) + ((a.B - b.B) * (a.B - b.B));
}
