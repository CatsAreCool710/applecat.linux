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
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>As much of a terminal as <see cref="Screen"/> uses.</summary>
internal sealed class SmallTerminal(int width, int height)
{
    private readonly List<char[]> _rows = [.. Enumerable.Range(0, height).Select(_ => Empty(width))];
    private (int Row, int Column) _at;
    private (int Row, int Column) _saved;
    private (int Top, int Bottom) _region = (0, height - 1);

    public List<string> Scrollback { get; } = [];

    public string[] Rows => [.. _rows.Select(r => new string(r).TrimEnd())];

    public void Write(string text)
    {
        for (var i = 0; i < text.Length; i++)
        {
            switch (text[i])
            {
                case '\r':
                    _at.Column = 0;
                    break;
                case '\n' when _at.Row == _region.Bottom:
                    if (_region == (0, height - 1))
                    {
                        Scrollback.Add(new string(_rows[0]).TrimEnd());
                    }

                    _rows.RemoveAt(_region.Top);
                    _rows.Insert(_region.Bottom, Empty(width));
                    break;
                case '\n':
                    _at.Row++;
                    break;
                case '\e' when text[i + 1] == '7':
                    _saved = _at;
                    i++;
                    break;
                case '\e' when text[i + 1] == '8':
                    _at = _saved;
                    i++;
                    break;
                case '\e':
                    var end = i + 2;
                    while (!char.IsAsciiLetter(text[end]))
                    {
                        end++;
                    }

                    Command(text[end], [.. text[(i + 2)..end].Split(';').Select(n => int.TryParse(n, CultureInfo.InvariantCulture, out var number) ? number : 1)]);
                    i = end;
                    break;
                default:
                    _rows[_at.Row][_at.Column++] = text[i];
                    break;
            }
        }
    }

    private static char[] Empty(int width) => [.. new StringBuilder().Append(' ', width).ToString()];

    private void Command(char letter, int[] numbers)
    {
        switch (letter)
        {
            case 'A':
                _at.Row = Math.Max(0, _at.Row - numbers[0]);
                break;
            case 'H':
                _at = (Math.Min(height, numbers[0]) - 1, numbers[1] - 1);
                break;
            case 'L':
                for (var i = 0; i < numbers[0]; i++)
                {
                    _rows.RemoveAt(height - 1);
                    _rows.Insert(_at.Row, Empty(width));
                }

                break;
            case 'K':
                _rows[_at.Row].AsSpan(numbers is [2] ? 0 : Math.Min(_at.Column, width)).Fill(' ');
                break;
            case 'r':
                _region = numbers.Length == 2 ? (numbers[0] - 1, numbers[1] - 1) : (0, height - 1);
                _at = default;
                break;
            case 'm':
                break;
            default:
                throw new InvalidOperationException("Not in here: " + letter);
        }
    }
}
