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
/// The row that is typed in, and what to send so that it shows what is in it now. Only what changed is
/// sent, since a screen reader reads what is written there.
/// </summary>
/// <remarks>
/// Readline can draw its line itself, but shows codes for bold and colors as two letters, and counts the
/// cells of emoji in another way than the rest of AppleCat. So it only keeps the text, and says when to draw.
/// </remarks>
internal sealed class InputLine
{
    /// <summary>What is there, or nothing after something else was written over it.</summary>
    private List<Cell> _shown = [];

    /// <summary>The column that the cursor is in.</summary>
    private int _at;

    /// <summary>How much of a long line is left out before what is shown.</summary>
    private int _left;

    /// <summary>One letter in the row. A code is a letter that stands for it, shown in reverse.</summary>
    internal readonly record struct Cell(string Letter, int Width, bool IsCode = false);

    /// <summary>
    /// Shows codes as two letters, such as ^B for bold. A screen reader doesn't tell a letter in reverse from
    /// one that was typed.
    /// </summary>
    public bool HasLongCodes { get; set; }

    /// <summary>The row is empty now, with the cursor at its start.</summary>
    public void Forget() => (_shown, _at, _left) = ([], 0, 0);

    /// <summary>What to send to take away what is there.</summary>
    public string Clear()
    {
        var code = _shown.Count > 0 || _at > 0 ? "\r\e[K" : "";
        Forget();
        return code;
    }

    /// <summary>What to send so that the row has this text in it.</summary>
    /// <param name="caret">Where the cursor is in the text.</param>
    /// <param name="width">How wide the terminal is. The last column stays free, as terminals differ in what they do there.</param>
    public string Show(string prompt, string text, int caret, int width, Abilities can)
    {
        List<Cell> cells = [.. Letters.Of(Letters.Plain(prompt)).Select(l => new Cell(l, Letters.Width(l)))];
        var before = cells.Sum(c => c.Width);
        var at = 0;
        var place = -1;
        foreach (var letter in Letters.Of(text))
        {
            // Readline can stop within a letter, such as before a skin tone. That is as far as it is drawn.
            if (caret < at + letter.Length && place < 0)
            {
                place = before + (caret <= at ? 0 : Math.Min(Letters.Width(letter), Letters.WidthOf(letter[..(caret - at)])));
            }

            var from = cells.Count;
            Add(cells, letter);
            before += cells.Skip(from).Sum(c => c.Width);
            at += letter.Length;
        }

        var row = Cut(cells, place < 0 ? before : place, before, Math.Max(0, width - 1), ref _left, out var column);
        var change = Change(_shown, row, _at, column, can);
        (_shown, _at) = (row, column);
        return change;
    }

    private void Add(List<Cell> cells, string letter)
    {
        foreach (var c in letter.Length == 1 && char.IsControl(letter[0]) || letter == "\r\n" ? letter : "")
        {
            if (c == '\t')
            {
                cells.Add(new(" ", 1));
            }
            else
            {
                cells.AddRange(HasLongCodes ? [new("^", 1, true), new(NameOf(c), 1, true)] : [new(NameOf(c), 1, true)]);
            }

            letter = "";
        }

        cells.AddRange(Letters.Of(Letters.Plain(letter)).Select(l => new Cell(l, Letters.Width(l))));
    }

    /// <summary>The letter for a code: the first one of what it does, where many programs have the same, and otherwise the one it is typed with.</summary>
    internal static string NameOf(char code) => code switch
    {
        '\u0002' => "B",
        '\u0003' => "C",
        '\u0004' => "H",
        '\u000F' => "O",
        '\u0011' => "M",
        '\u0016' => "V",
        '\u001D' => "I",
        '\u001E' => "S",
        '\u001F' => "U",
        < ' ' => ((char)(code + 64)).ToString(),
        _ => "?",
    };

    /// <summary>The part of a long line that has the cursor in it, with signs where there is more.</summary>
    internal static List<Cell> Cut(List<Cell> cells, int caret, int length, int width, ref int left, out int column)
    {
        if (length <= width)
        {
            // The cursor can be in the free column behind it.
            left = 0;
            column = caret;
            return cells;
        }

        // With only a few columns, use every cell for typing. Leave the cursor its own column.
        if (width < 9)
        {
            left = Math.Max(0, caret - width);
            var shortRow = new List<Cell>();
            var start = 0;
            foreach (var cell in cells)
            {
                if (start < left)
                {
                    left = Math.Max(left, start + cell.Width);
                }
                else if (start + cell.Width <= left + width)
                {
                    shortRow.Add(cell);
                }
                else
                {
                    break;
                }

                start += cell.Width;
            }

            column = Math.Max(0, caret - left);
            return shortRow;
        }

        // Going a good way at once, so that it doesn't move with each letter. The cursor is never on a sign.
        if (caret - left > (caret < length ? width - 2 : width))
        {
            left = caret - (width * 2 / 3);
        }
        else if (left > 0 && caret - left < 1)
        {
            left = Math.Max(0, caret - (width / 3));
        }

        var row = new List<Cell>();
        var (at, used, isMore) = (0, 0, false);
        foreach (var cell in cells)
        {
            var end = at + cell.Width;
            if (end > left + width || (end == left + width && end < length))
            {
                isMore = true;
                break;
            }

            // The sign takes the place of the first one, or of the half of it that is still there.
            if (at >= left + (left > 0 ? 1 : 0))
            {
                for (; used < at - left; used++)
                {
                    row.Add(new(used == 0 && left > 0 ? "<" : " ", 1));
                }

                row.Add(cell);
                used += cell.Width;
            }

            at = end;
        }

        if (isMore)
        {
            for (; used < width - 1; used++)
            {
                row.Add(new(" ", 1));
            }

            row.Add(new(">", 1));
        }

        column = caret - left;
        return row;
    }

    /// <summary>What to send so that one row becomes the other.</summary>
    internal static string Change(List<Cell> old, List<Cell> now, int cursor, int column, Abilities can)
    {
        var start = 0;
        while (start < old.Count && start < now.Count && old[start] == now[start])
        {
            start++;
        }

        var code = new StringBuilder();
        var at = cursor;
        if (start < old.Count || start < now.Count)
        {
            var end = 0;
            while (end < old.Count - start && end < now.Count - start && old[^(end + 1)] == now[^(end + 1)])
            {
                end++;
            }

            var place = now.Take(start).Sum(c => c.Width);
            var gone = old.Skip(start).Take(old.Count - start - end).Sum(c => c.Width);
            var came = now.Skip(start).Take(now.Count - start - end).Sum(c => c.Width);
            Go(code, ref at, place);
            var canMove = end > 0 && (came == gone || (came > gone ? can.InsertsLetters : can.RemovesLetters));
            if (canMove && came > gone)
            {
                code.Append(CultureInfo.InvariantCulture, $"\e[{came - gone}@");
            }
            else if (canMove && gone > came)
            {
                code.Append(CultureInfo.InvariantCulture, $"\e[{gone - came}P");
            }

            Write(code, ref at, now.Skip(start).Take(now.Count - start - (canMove ? end : 0)), can);
            if (!canMove && gone > came)
            {
                code.Append("\e[K");
            }
        }

        Go(code, ref at, column);
        return code.ToString();
    }

    private static void Write(StringBuilder code, ref int at, IEnumerable<Cell> cells, Abilities can)
    {
        var isCode = false;
        foreach (var cell in cells)
        {
            if (cell.IsCode != isCode)
            {
                isCode = cell.IsCode;
                code.Append(isCode ? "\e[7m" : "\e[0m");
            }

            code.Append(cell.Letter);
            at += cell.Width;
            if (Letters.IsUncertain(cell.Letter) && can.GoesToColumns)
            {
                // Wherever this terminal is now, what follows comes to its place.
                code.Append(CultureInfo.InvariantCulture, $"\e[{at + 1}G");
            }
        }

        code.Append(isCode ? "\e[0m" : "");
    }

    private static void Go(StringBuilder code, ref int at, int to)
    {
        if (to == 0 && at > 0)
        {
            code.Append('\r');
        }
        else if (to < at && at - to <= 4)
        {
            code.Append('\b', at - to);
        }
        else if (to < at)
        {
            code.Append(CultureInfo.InvariantCulture, $"\e[{at - to}D");
        }
        else if (to > at)
        {
            code.Append(to - at == 1 ? "\e[C" : string.Create(CultureInfo.InvariantCulture, $"\e[{to - at}C"));
        }

        at = to;
    }
}
