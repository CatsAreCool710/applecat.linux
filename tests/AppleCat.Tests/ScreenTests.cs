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

/// <summary>What is sent to the terminal, read by a small terminal.</summary>
public sealed class ScreenTests
{
    [Fact]
    public void New_rows_go_above_the_line_that_is_typed_in()
    {
        var screen = new SmallTerminal(20, 5);
        screen.Write(Screen.ToBottom + "#cats> hal");
        screen.Write(Screen.Insert(["one", "two"], 5));
        screen.Write("lo");
        Assert.Equal(["", "", "one", "two", "#cats> hallo"], screen.Rows);
        screen.Write(Screen.Insert(["three", "four", "five", "six", "seven", "eight"], 5));
        Assert.Equal(["five", "six", "seven", "eight", "#cats> hallo"], screen.Rows);
        Assert.Equal(["one", "two", "three", "four"], screen.Scrollback.Where(r => r.Length > 0));
    }

    [Fact]
    public void The_status_bar_stays_above_that_line()
    {
        var screen = new SmallTerminal(12, 5);
        screen.Write(Screen.ToBottom + "\n" + Screen.Bar("#cats", 12) + "[#cats] ha");
        screen.Write(Screen.Insert(["one", "two"], 5, below: 2));
        screen.Write("y");
        Assert.Equal(["", "one", "two", "#cats", "[#cats] hay"], screen.Rows);
        screen.Write(Screen.Bar("#cats | unread", 12));
        screen.Write(Screen.Insert(["three", "four", "five", "six"], 5, below: 2));
        Assert.Equal(["four", "five", "six", "#cats | unre"], screen.Rows[..4]);
        screen.Write(Screen.NoBar);
        Assert.Equal("", screen.Rows[3]);
    }

    [Fact]
    public void The_line_that_is_typed_in_isnt_written_again() =>
        Assert.DoesNotContain("hallo", Screen.Insert(["one"], 5), StringComparison.Ordinal);

    [Fact]
    public void Text_cant_command_the_terminal()
    {
        Assert.Equal("a\uFFFD[2Jb c\uFFFD\uFFFD", Screen.Plain("a\e[2Jb\tc\u009b\a"));
        Assert.DoesNotContain('\e', Screen.Title("x\e]0;y\a")[4..^1]);
        Assert.Equal("Ünïcödé 日本 👍", Screen.Plain("Ünïcödé 日本 👍"));
    }

    [Theory]
    [InlineData("No topic", "No topic", "Cats")]
    [InlineData("", "ann joined", "ann joined #cats")]
    [InlineData("", "#cats: ann joined", "ann joined")]
    [InlineData("3 users", "3 users. Cats and more", "Cats and more")]
    [InlineData("2 networks", "2 networks. one: connected. two: not connected.", "one: connected", "two: not connected")]
    [InlineData("", "/part: Parts a channel. It is closed. See also /help join.", "/part: Parts a channel", "It is closed.", "See also /help join")]
    [InlineData("", "Test: Connected", "Connected")]
    [InlineData("", "proxy: off", "proxy = off. Goes through a proxy")]
    [InlineData("proxy: on", "proxy: on", "proxy = off. Goes through a proxy")]
    [InlineData("cats is new. Its file is /cats.js", "cats is new. Its file is /cats.js", "/cats.js")]
    public void What_is_said_is_only_written_when_it_isnt_there(string expected, string said, params string[] written) =>
        Assert.Equal(expected, TerminalApp.Unwritten(said, written));

    [Theory]
    [InlineData("Not connected", "13:44 Not connected")]
    [InlineData("Not connected", "Not connected, 13:44")]
    [InlineData("Not connected. No links here.", "13:44 Not connected. 13:44 No links here.")]
    [InlineData("Not connected. No links here.", "Not connected, 13:44. No links here, 13:44.")]
    [InlineData("13:44 Something else", "13:44 Something else")]
    public void The_time_that_is_read_with_an_answer_isnt_new(string expected, string said) =>
        Assert.Equal(expected, TerminalApp.Untimed(said, [("Not connected", "13:44"), ("No links here", "13:44")]));

    [Theory]
    [InlineData(true, "@ann, bob, cat")]
    [InlineData(true, "13:44 @ann, bob, cat")]
    [InlineData(true, "@ann, bob, cat, 13:44")]
    [InlineData(false, "@ann, dog")]
    [InlineData(false, "3 users")]
    public void Nicks_in_columns_are_not_written_again(bool expected, string said) =>
        Assert.Equal(expected, TerminalApp.IsInColumns(said, "13:44", ["@ann, cat", "bob"]));

    [Fact]
    public void Rows_break_between_words()
    {
        Native.UseUtf8();
        var paint = new Paint(ColorDepth.None, hasLinks: false);
        Assert.Equal(["the cat sat", "on the mat"], paint.Rows([new("the cat sat on the mat")], 11));
        Assert.Equal(["ann the", "    cat", "    sat"], paint.Rows([new("ann the cat sat")], 9, 4));
        Assert.Equal(["abcdefgh", "ij k"], paint.Rows([new("abcdefghij k")], 8));
        Assert.Equal([""], paint.Rows([], 8));
        Assert.Equal(["日本語日", "本"], paint.Rows([new("日本語日本")], 9));
    }

    [Fact]
    public void Every_row_ends_plain_and_goes_on_as_it_was()
    {
        var rows = new Paint(ColorDepth.Sixteen, hasLinks: false).Rows([new("one two", new(IsBold: true))], 4);
        Assert.Equal(["\e[0;1mone\e[0m", "\e[0;1mtwo\e[0m"], rows);
    }

    [Theory]
    [InlineData((int)ColorDepth.All, "38;2;250;0;0")]
    [InlineData((int)ColorDepth.Many, "38;5;196")]
    [InlineData((int)ColorDepth.Sixteen, "91")]
    [InlineData((int)ColorDepth.None, "")]
    public void Colors_are_what_the_terminal_has(int depth, string code)
    {
        var row = Assert.Single(new Paint((ColorDepth)depth, hasLinks: false).Rows([new("x", new(Front: new(250, 0, 0)))], 9));
        Assert.Equal(code.Length == 0 ? "\e[0mx\e[0m" : $"\e[0;{code}mx\e[0m", row);
    }

    [Fact]
    public void A_link_says_where_it_goes_and_nothing_else()
    {
        var row = Assert.Single(new Paint(ColorDepth.None, hasLinks: true).Rows([new("site", new(Link: "https://example.org/a b\e\\"))], 9));
        Assert.Equal("\e]8;;https://example.org/a%20b%1B\\\e\\site\e]8;;\e\\", row);
    }

    [Theory]
    [InlineData("xterm-256color", null, null, 2)]
    [InlineData("xterm-256color", "truecolor", null, 3)]
    [InlineData("linux", null, null, 1)]
    [InlineData("xterm-256color", "truecolor", "1", 0)]
    public void The_terminal_says_what_it_can(string term, string? colors, string? none, int depth)
    {
        var paint = Paint.For(name => name switch { "TERM" => term, "COLORTERM" => colors, "NO_COLOR" => none, _ => null });
        Assert.Equal(depth != 0, paint.HasColors);
    }

    /// <summary>As much of a terminal as <see cref="Screen"/> uses.</summary>
    private sealed class SmallTerminal(int width, int height)
    {
        private readonly List<char[]> _rows = [.. Enumerable.Range(0, height).Select(_ => Empty(width))];
        private (int Row, int Column) _at;
        private (int Row, int Column) _saved;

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
                    case '\n' when _at.Row == height - 1:
                        Scrollback.Add(new string(_rows[0]).TrimEnd());
                        _rows.RemoveAt(0);
                        _rows.Add(Empty(width));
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
                    _rows[_at.Row] = Empty(width);
                    break;
                case 'm':
                    break;
                default:
                    throw new InvalidOperationException("Not in here: " + letter);
            }
        }
    }
}
