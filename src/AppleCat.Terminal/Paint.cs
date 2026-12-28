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

/// <summary>Turns text with colors into rows for the terminal.</summary>
internal sealed class Paint
{
    private readonly Abilities _usual;
    private readonly Rgb?[] _told = new Rgb?[16];
    private Palette _palette;

    public Paint(Abilities can)
    {
        (_usual, Can) = (can, can);
        _palette = NewPalette();
    }

    /// <param name="hasLinks">The terminal knows links that say where they go. One that doesn't would show them wrong.</param>
    public Paint(ColorDepth depth, bool hasLinks)
        : this(new Abilities { Depth = depth, HasLinks = hasLinks })
    {
    }

    /// <summary>What the terminal can do, with what the user chose instead.</summary>
    public Abilities Can { get; private set; }

    public bool HasColors => Can.Depth != ColorDepth.None;

    /// <summary>What is behind text that has no background of its own.</summary>
    public Rgb Background { get; set; } = Rgb.Black;

    /// <summary>The contrast that text needs.</summary>
    public double Enough { get; set; } = ReadableColors.Enough;

    /// <summary>What the terminal can do, from what it tells programs that start in it.</summary>
    public static Paint For(Func<string, string?> variable) => new(Abilities.Of(variable, Terminfo.Read(variable("TERM") ?? "")));

    /// <summary>Uses as many colors as the user wants, or with null as many as there are.</summary>
    public void Use(ColorDepth? depth)
    {
        if ((depth ?? _usual.Depth) != Can.Depth)
        {
            Can = Can with { Depth = depth ?? _usual.Depth };
            _palette = NewPalette();
        }
    }

    /// <summary>Takes what the terminal says about one of its first sixteen colors, such as 4;1;rgb:cdcd/0000/0000. False when it is about something else.</summary>
    public bool Learn(string answer)
    {
        if (answer.Split(';') is not ["4", var number, var color] || !int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var which) || which > 15 || ReadColor(color) is not { } its)
        {
            return false;
        }

        _told[which] = its;
        _palette = NewPalette();
        return true;
    }

    /// <summary>Reads a color as terminals say it, such as rgb:1e1e/1e1e/1e1e. Null for anything else.</summary>
    public static Rgb? ReadColor(string text)
    {
        static byte? Part(string part) => part.Length is >= 1 and <= 4 && int.TryParse(part, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value)
            ? (byte)Math.Round(value * 255.0 / ((1 << (4 * part.Length)) - 1)) : null;
        var at = text.IndexOf(':', StringComparison.Ordinal);
        return at > 0 && text[..at] is "rgb" or "rgba" && text[(at + 1)..].Split('/') is [var r, var g, var b, ..] && Part(r) is { } red && Part(g) is { } green && Part(b) is { } blue
            ? new(red, green, blue) : null;
    }

    private Palette NewPalette()
    {
        var usual = Can.BoldIsBright ? Palette.OfConsole : Palette.Usual;
        return new(Can.Depth, [.. usual.Select((c, i) => _told[i] ?? c)], Can.BoldIsBright);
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
            // What comes in the next row has its own look with it.
            Change(default);
            rows.Add(row.ToString());
            row.Clear();
            row.Append(' ', indent);
            used = indent;
        }

        // The spaces before a word are left out where a row begins.
        var gap = new List<(string Letter, Look Look)>();
        foreach (var word in Words(pieces))
        {
            if (Letters.IsSpace(word[0].Letter))
            {
                gap = word;
                continue;
            }

            var length = gap.Concat(word).Sum(l => Letters.Room(l.Letter));
            if (used > indent && used + length > width)
            {
                gap = [];
                Break();
            }

            foreach (var (letter, its) in gap.Concat(word))
            {
                if (letter == Letters.MayBreak)
                {
                    continue;
                }

                // A word that is longer than a row, such as an address.
                if (used + Letters.Room(letter) > width && used > indent)
                {
                    Break();
                }

                Change(its);
                row.Append(letter);
                used += Letters.Room(letter);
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
            var rest = (pieces.Count > 0 ? pieces[0].Look : default) with { IsUnderlined = false };
            Put(" ", rest);
            row.Append(' ', width - used);
        }

        return row.Append(Code(look, default)).ToString();
    }

    /// <summary>How many cells a letter takes.</summary>
    internal static int Width(string letter) => Letters.Width(letter);

    /// <summary>What stays together in a row, and the spaces between.</summary>
    private static IEnumerable<List<(string Letter, Look Look)>> Words(IReadOnlyList<Piece> pieces)
    {
        var word = new List<(string Letter, Look Look)>();
        foreach (var piece in pieces)
        {
            foreach (var letter in Letters.Of(Letters.Plain(piece.Text, keepsBreaks: true)))
            {
                if (word.Count > 0 && (Letters.IsSpace(word[0].Letter) != Letters.IsSpace(letter) || (!Letters.IsSpace(letter) && Letters.CanPart(word[^1].Letter, letter))))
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

    /// <summary>What to send before text that looks like this, whatever was before it.</summary>
    public string Code(Look look)
    {
        var code = new StringBuilder("\e[0");
        void Add(bool isOn, string number)
        {
            if (isOn && number.Length > 0)
            {
                code.Append(';').Append(number);
            }
        }

        var (front, back) = HasColors ? Colors(look) : ("", "");
        Add(look.IsBold && !front.StartsWith("1;", StringComparison.Ordinal), "1");
        Add(look.IsItalic && Can.HasItalic, "3");

        // Text in italics is underlined where there are none, as on a typewriter.
        Add((look.IsUnderlined || (look.IsItalic && !Can.HasItalic)) && Can.HasUnderline && !(Can.UnderlinesByColor && front.Length > 0), "4");
        Add(look.IsReversed, "7");
        Add(look.IsStruck && Can.HasStrike, "9");
        Add(true, front);
        Add(true, back);
        return code.Append('m').ToString();
    }

    private string Code(Look old, Look to)
    {
        var link = old.Link != to.Link && Can.HasLinks ? $"\e]8;;{Address(to.Link ?? "")}\e\\" : "";

        // Two looks can be the same here, when the terminal lacks what makes them different.
        return Code(to) is var code && code != Code(old) ? link + code : link;
    }

    /// <summary>The colors of the terminal for those of the text. They were made readable before, but the closest ones that there are may not be.</summary>
    private (string Front, string Back) Colors(Look look)
    {
        var back = look.Back is { } behind ? _palette.Back(behind) : "";
        if (look.Front is not { } front)
        {
            return ("", back);
        }

        // Text in the color of its background is hidden on purpose.
        return (look.Back is not { } its ? _palette.Front(front, Background, Enough, look.IsBold)
            : front == its ? _palette.Front(_palette.Shown(its), null, Enough, look.IsBold)
            : _palette.Front(front, _palette.Shown(its), Enough, look.IsBold, needsOne: true), back);
    }

    /// <summary>Only what may be in an address. The rest is written as numbers.</summary>
    private static string Address(string link) => string.Concat(Encoding.UTF8.GetBytes(link).Select(b => b is > 0x20 and < 0x7F ? ((char)b).ToString() : $"%{b:X2}"));
}
