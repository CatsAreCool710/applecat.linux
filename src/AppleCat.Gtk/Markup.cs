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
using System.Text.RegularExpressions;
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>Writes pieces of text in the way that GTK's labels take them.</summary>
internal static partial class Markup
{
    public static string Of(IEnumerable<Piece> pieces)
    {
        var all = new StringBuilder();
        foreach (var (text, look) in pieces)
        {
            if (text.Length > 0)
            {
                Add(all, text, look);
            }
        }

        return all.ToString();
    }

    /// <summary>What others write can have anything in it, and one wrong letter would leave the label empty.</summary>
    public static string Escape(string text)
    {
        var safe = new StringBuilder(text.Length);
        foreach (var letter in text.EnumerateRunes())
        {
            _ = letter.Value switch
            {
                '&' => safe.Append("&amp;"),
                '<' => safe.Append("&lt;"),
                '>' => safe.Append("&gt;"),
                '"' => safe.Append("&quot;"),
                '\'' => safe.Append("&#39;"),
                '\t' or '\n' => safe.Append(letter),
                < 0x20 or (>= 0x7F and < 0xA0) or 0xFFFE or 0xFFFF => safe.Append('\uFFFD'),
                _ => safe.Append(letter),
            };
        }

        return safe.ToString();
    }

    private static void Add(StringBuilder all, string text, Look look)
    {
        var (front, back) = look.IsReversed ? (look.Back ?? Rgb.White, look.Front ?? Rgb.Black) : (look.Front, look.Back);
        var attributes = new StringBuilder();
        void Say(string name, string value) => attributes.Append(CultureInfo.InvariantCulture, $" {name}=\"{value}\"");
        if (front is { } f)
        {
            Say("foreground", Hex(f));
        }

        if (back is { } b)
        {
            Say("background", Hex(b));
        }

        if (look.IsLarge)
        {
            Say("size", "200%");
        }

        if (look.IsBold)
        {
            Say("weight", "bold");
        }

        if (look.IsItalic)
        {
            Say("style", "italic");
        }

        if (look.IsUnderlined)
        {
            Say("underline", "single");
        }

        if (look.IsStruck)
        {
            Say("strikethrough", "true");
        }

        var inside = attributes.Length == 0 ? Escape(text) : $"<span{attributes}>{Escape(text)}</span>";
        all.Append(look.Link is null ? inside : $"<a href=\"{Escape(look.Link)}\" title=\"{(look.Link == LineComposer.More ? "" : Escape(Escape(look.Link)))}\">{inside}</a>");
    }

    /// <summary>The same text for Pango by itself, which has no links. Those are something of GTK's.</summary>
    public static string WithoutLinks(string markup) => Links().Replace(markup, "");

    // In the text and in the address there is no < and no > but those of the markup.
    [GeneratedRegex("</?a( [^>]*)?>")]
    private static partial Regex Links();

    private static string Hex(Rgb color) => string.Create(CultureInfo.InvariantCulture, $"#{color.R:x2}{color.G:x2}{color.B:x2}");
}
