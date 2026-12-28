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

namespace AppleCat.Terminal;

/// <summary>
/// The rows of the whole screen, for the layout with windows. Only what is different from before is sent, and
/// what only moved up is moved by the terminal. So a slow connection has little to do, and a screen reader
/// finds just the new rows new.
/// </summary>
internal sealed class Frame
{
    private const string Plain = "\e[0m";
    private string[] _drawn = [];

    /// <summary>Forgets what is on the screen, since it was emptied.</summary>
    public void Reset() => _drawn = [];

    /// <summary>What to send so that the screen has these rows. The cursor ends up where it was.</summary>
    /// <param name="moving">The first row of each part that goes across the whole width and moves up when something comes, and how many it has.</param>
    public string Draw(IReadOnlyList<string> rows, IEnumerable<(int Top, int Count)> moving)
    {
        if (_drawn.Length != rows.Count)
        {
            _drawn = [.. Enumerable.Repeat("", rows.Count)];
        }

        var all = new StringBuilder();
        foreach (var (top, count) in moving)
        {
            var step = StepOf(rows, top, count);
            if (step > 0)
            {
                all.Append(CultureInfo.InvariantCulture, $"\e[{top + 1};{top + count}r\e[{top + count};1H").Append('\n', step).Append("\e[r");
                Array.Copy(_drawn, top + step, _drawn, top, count - step);
                Array.Fill(_drawn, "", top + count - step, step);
            }
        }

        var hasOthers = false;
        for (var i = 0; i < rows.Count; i++)
        {
            if (_drawn[i] != rows[i])
            {
                hasOthers |= rows[i].AsSpan().ContainsAnyExceptInRange('\0', '\x7F');

                // Emptied first: after a row that fills the width, that would take its last letter.
                all.Append(CultureInfo.InvariantCulture, $"\e[{i + 1};1H\e[2K").Append(rows[i]);
                _drawn[i] = rows[i];
            }
        }

        // A terminal that shows a letter wider than it should be would go on in the next row.
        return all.Length == 0 ? "" : hasOthers ? $"\e7\e[?7l{all}\e[?7h\e8" : $"\e7{all}\e8";
    }

    /// <summary>By how many rows a part moved up, or 0 when it is another text altogether.</summary>
    private int StepOf(IReadOnlyList<string> rows, int top, int count)
    {
        if (count < 2 || top + count > _drawn.Length || Enumerable.Range(top, count).All(i => _drawn[i] == rows[i]))
        {
            return 0;
        }

        for (var step = 1; step < count; step++)
        {
            var isSame = true;
            var hasText = false;
            for (var i = 0; i < count - step && isSame; i++)
            {
                isSame = _drawn[top + step + i] == rows[top + i];
                hasText |= rows[top + i].Length > 0;
            }

            if (isSame && hasText)
            {
                return step;
            }
        }

        return 0;
    }

    /// <summary>Puts parts of one row beside each other. Those before the last are as wide as they should be.</summary>
    public static string Beside(IReadOnlyList<(string Text, int Width)> parts)
    {
        var (row, at) = (new StringBuilder(), 0);
        for (var i = 0; i < parts.Count; i++)
        {
            row.Append(parts[i].Text);
            if (i < parts.Count - 1)
            {
                var free = Math.Max(0, parts[i].Width - WidthOf(parts[i].Text));
                if (free > 0 && Letters.HasRightToLeft(parts[i].Text))
                {
                    // Terminals that turn such text around would take it and what is beside it for one. After
                    // a space, as GNU Screen can lose the letter that the mark is on.
                    row.Append(' ').Append(Letters.LeftToRight[0]);
                    free--;
                }

                row.Append(' ', free);
                at += parts[i].Width;
                if (parts[i].Text.Any(l => l > '\x7F'))
                {
                    // Terminals don't agree on how wide some letters are.
                    _ = Abilities.Now.GoesToColumns ? row.Append(CultureInfo.InvariantCulture, $"\e[{at + 1}G")
                        : at > 0 ? row.Append(CultureInfo.InvariantCulture, $"\r\e[{at}C") : row.Append('\r');
                }
            }
        }

        return row.ToString();
    }

    /// <summary>How many cells a row takes, with codes for its look or not.</summary>
    public static int WidthOf(string row)
    {
        var width = 0;
        var at = 0;
        while (at < row.Length)
        {
            if (row[at] == '\e')
            {
                at = EndOfCode(row, at);
                continue;
            }

            var next = row.IndexOf('\e', at);
            var letters = StringInfo.GetTextElementEnumerator(next < 0 ? row[at..] : row[at..next]);
            while (letters.MoveNext())
            {
                width += Paint.Width(letters.GetTextElement());
            }

            at = next < 0 ? row.Length : next;
        }

        return width;
    }

    /// <summary>The row with nothing that says how it looks.</summary>
    public static string Bare(string row)
    {
        var text = new StringBuilder();
        for (var at = 0; at < row.Length;)
        {
            if (row[at] == '\e')
            {
                at = EndOfCode(row, at);
            }
            else
            {
                text.Append(row[at++]);
            }
        }

        return text.ToString();
    }

    /// <summary>The same row the other way round, with letters in the color of the background, across a width.</summary>
    public static string Marked(string row, int width)
    {
        var text = Bare(row);
        return $"\e[7m{text}{new string(' ', Math.Max(0, width - WidthOf(text)))}{Plain}";
    }

    /// <summary>As much of a text as fits. It ends with a sign when something is missing.</summary>
    public static string Cut(string text, int width)
    {
        if (WidthOf(text) <= width)
        {
            return text;
        }

        var cut = new StringBuilder();
        var used = 0;
        var letters = StringInfo.GetTextElementEnumerator(text);
        while (letters.MoveNext() && used + Paint.Width(letters.GetTextElement()) is var next && next < width)
        {
            cut.Append(letters.GetTextElement());
            used = next;
        }

        return width > 0 ? cut.Append('+').ToString() : "";
    }

    private static int EndOfCode(string row, int at)
    {
        if (at + 1 < row.Length && row[at + 1] == ']')
        {
            var end = row.IndexOf("\e\\", at + 2, StringComparison.Ordinal);
            return end < 0 ? row.Length : end + 2;
        }

        at += 2;
        while (at < row.Length && row[at] is < '@' or > '~')
        {
            at++;
        }

        return Math.Min(row.Length, at + 1);
    }
}
