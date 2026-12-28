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
using AppleCat.Core;

namespace AppleCat.Terminal;

/// <summary>The colors that a terminal has by number, and which of them comes closest to another.</summary>
internal sealed class Palette
{
    /// <summary>The usual values of the sixteen colors that nearly every terminal has.</summary>
    public static readonly Rgb[] Usual = Read(
        0x000000, 0xCD0000, 0x00CD00, 0xCDCD00, 0x0000EE, 0xCD00CD, 0x00CDCD, 0xE5E5E5,
        0x7F7F7F, 0xFF0000, 0x00FF00, 0xFFFF00, 0x5C5CFF, 0xFF00FF, 0x00FFFF, 0xFFFFFF);

    /// <summary>Those of the Linux console.</summary>
    public static readonly Rgb[] OfConsole = Read(
        0x000000, 0xAA0000, 0x00AA00, 0xAA5500, 0x0000AA, 0xAA00AA, 0x00AAAA, 0xAAAAAA,
        0x555555, 0xFF5555, 0x55FF55, 0xFFFF55, 0x5555FF, 0xFF55FF, 0x55FFFF, 0xFFFFFF);

    private readonly ColorDepth _depth;
    private readonly bool _boldIsBright;

    /// <summary>With few to choose from, which color it is counts more than how light it is.</summary>
    private readonly double _lightness;

    /// <summary>The first sixteen, which users change. Those of the terminal itself, as far as it told.</summary>
    private readonly Rgb[] _first;

    /// <summary>What to choose from. The first sixteen are only among them when there are no others, since only of the others the value is certain.</summary>
    private readonly (int Number, Rgb Color, Lab Lab)[] _all;

    private readonly Dictionary<(Rgb, Rgb?, double, bool), int?> _known = [];

    /// <param name="boldIsBright">Bold text in one of the first eight colors is surely shown in the bright one.</param>
    public Palette(ColorDepth depth, Rgb[]? first = null, bool boldIsBright = false)
    {
        (_depth, _boldIsBright) = (depth, boldIsBright);
        _first = [.. first ?? (boldIsBright ? OfConsole : Usual)];
        IEnumerable<(int, Rgb)> all = depth switch
        {
            ColorDepth.Eight => _first.Take(boldIsBright ? 16 : 8).Index(),
            ColorDepth.Sixteen => _first.Index(),
            ColorDepth.EightyEight => Cube(16, 0, 0x8B, 0xCD, 0xFF).Concat(Grays(80, 0x2E, 0x5C, 0x73, 0x8B, 0xA2, 0xB9, 0xD0, 0xE7)),
            ColorDepth.Many => Cube(16, 0, 0x5F, 0x87, 0xAF, 0xD7, 0xFF).Concat(Grays(232, [.. Enumerable.Range(0, 24).Select(i => (byte)(8 + (i * 10)))])),
            _ => [],
        };
        _lightness = depth is ColorDepth.Eight or ColorDepth.Sixteen ? 0.3 : 1;
        _all = [.. all.Select(c => (c.Item1, c.Item2, Lab.Of(c.Item2)))];
    }

    /// <summary>What to send for text of a color, or nothing when the terminal's usual color is best.</summary>
    /// <param name="back">What is behind it on this terminal, or null where nobody is meant to read it.</param>
    /// <param name="needsOne">The terminal's usual color may not be readable there, so when none is readable enough it is the one that is best.</param>
    public string Front(Rgb color, Rgb? back, double enough, bool isBold, bool needsOne = false) => _depth == ColorDepth.All ? Exact(color, 38)
        : (Nearest(color, back, enough, isBold) ?? (needsOne && back is { } behind ? _all.MaxBy(c => ReadableColors.Contrast(c.Color, behind)).Number : null)) is { } number ? Code(number, isBack: false) : "";

    public string Back(Rgb color) => _depth == ColorDepth.All ? Exact(color, 48) : Code(Behind(color), isBack: true);

    /// <summary>What a background looks like on this terminal.</summary>
    public Rgb Shown(Rgb back) => _depth is ColorDepth.All or ColorDepth.None ? back : ColorOf(Behind(back));

    private Rgb ColorOf(int number) => number < 16 ? _first[number] : Array.Find(_all, c => c.Number == number).Color;

    /// <summary>Bright backgrounds aren't there where bright means bold.</summary>
    private int Behind(Rgb color)
    {
        var lab = Lab.Of(color);
        return (_depth == ColorDepth.Eight ? _all.Take(8) : _all).MinBy(c => c.Lab.DistanceTo(lab, _lightness)).Number;
    }

    /// <summary>The closest one that can be read on what is behind it, as it will really look.</summary>
    private int? Nearest(Rgb color, Rgb? back, double enough, bool isBold)
    {
        if (_known.TryGetValue((color, back, enough, isBold), out var known))
        {
            return known;
        }

        var lab = Lab.Of(color);
        int? nearest = null;
        var least = double.MaxValue;
        foreach (var (number, its, itsLab) in _all)
        {
            var distance = itsLab.DistanceTo(lab, _lightness);
            if (distance < least && (back is not { } behind || IsReadable(number, its, behind, enough, isBold)))
            {
                (nearest, least) = (number, distance);
            }
        }

        if (_known.Count > 5000)
        {
            _known.Clear();
        }

        return _known[(color, back, enough, isBold)] = nearest;
    }

    private bool IsReadable(int number, Rgb color, Rgb behind, double enough, bool isBold)
    {
        // Many terminals show the first eight in the bright ones when the text is bold, and some don't.
        var bright = number < 8 && isBold ? _first[number + 8] : color;
        return (_boldIsBright && number < 8 && isBold ? enough : ReadableColors.Contrast(color, behind)) >= enough && ReadableColors.Contrast(bright, behind) >= enough;
    }

    private string Code(int number, bool isBack) => number >= 16 ? $"{(isBack ? 48 : 38)};5;{number}"
        : number < 8 ? ((isBack ? 40 : 30) + number).ToString(CultureInfo.InvariantCulture)
        : _depth == ColorDepth.Eight ? $"1;{22 + number}"
        : ((isBack ? 92 : 82) + number).ToString(CultureInfo.InvariantCulture);

    private static string Exact(Rgb color, int kind) => $"{kind};2;{color.R};{color.G};{color.B}";

    private static Rgb[] Read(params int[] colors) => [.. colors.Select(Rgb.From)];

    private static IEnumerable<(int, Rgb)> Cube(int start, params byte[] levels) =>
        from r in levels.Index()
        from g in levels.Index()
        from b in levels.Index()
        select (start + (((r.Index * levels.Length) + g.Index) * levels.Length) + b.Index, new Rgb(r.Item, g.Item, b.Item));

    private static IEnumerable<(int, Rgb)> Grays(int start, params byte[] levels) => levels.Index().Select(l => (start + l.Index, new Rgb(l.Item, l.Item, l.Item)));

    /// <summary>A color as the eye takes it (Oklab, by Björn Ottosson): how light it is, and how green or red and blue or yellow.</summary>
    private readonly record struct Lab(double L, double A, double B)
    {
        public static Lab Of(Rgb color)
        {
            static double Part(byte value)
            {
                var part = value / 255.0;
                return part <= 0.04045 ? part / 12.92 : Math.Pow((part + 0.055) / 1.055, 2.4);
            }

            var (r, g, b) = (Part(color.R), Part(color.G), Part(color.B));
            var l = Math.Cbrt((0.4122214708 * r) + (0.5363325363 * g) + (0.0514459929 * b));
            var m = Math.Cbrt((0.2119034982 * r) + (0.6806995451 * g) + (0.1073969566 * b));
            var s = Math.Cbrt((0.0883024619 * r) + (0.2817188376 * g) + (0.6299787005 * b));
            return new((0.2104542553 * l) + (0.7936177850 * m) - (0.0040720468 * s), (1.9779984951 * l) - (2.4285922050 * m) + (0.4505937099 * s), (0.0259040371 * l) + (0.7827717662 * m) - (0.8086757660 * s));
        }

        public double DistanceTo(Lab other, double lightness) => ((L - other.L) * (L - other.L) * lightness) + ((A - other.A) * (A - other.A)) + ((B - other.B) * (B - other.B));
    }
}
