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
    [Theory]
    [InlineData(5, 3)]
    [InlineData(80, 1)]
    public void The_line_being_typed_keeps_its_row_in_a_tiny_terminal(int width, int height)
    {
        var display = new Display();
        var screen = new SmallTerminal(width, height);
        var size = Readline.Dimensions(height, width);
        display.Measure(size.Rows, size.Columns);
        display.Add(["cat"]);
        var rows = display.TakeRows();
        Assert.Empty(rows);
        var line = new InputLine();
        screen.Write(Screen.ToBottom + line.Show("#cats> ", "hello", 5, size.Columns, Abilities.Now));
        Assert.EndsWith("lo", screen.Rows[^1], StringComparison.Ordinal);
        Assert.All(screen.Rows[..^1], Assert.Empty);
        Assert.Empty(screen.Scrollback);

        display.Measure(4, 50);
        screen = new SmallTerminal(50, 4);
        line.Forget();
        screen.Write(Screen.ToBottom + line.Show("#cats> ", "hello", 5, display.Width, Abilities.Now));
        screen.Write(display.TakeRows());
        Assert.Equal(["", "", "cat", "#cats> hello"], screen.Rows);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void The_typed_line_fits_even_with_only_a_few_columns(int width)
    {
        var line = new InputLine();
        var screen = new SmallTerminal(width, 2);
        var code = line.Show("#cats> ", "hello", 5, width, Abilities.Now);
        Assert.True(code.Length < width);
        screen.Write(Screen.ToBottom + code);
        Assert.Equal("", screen.Rows[0]);
        Assert.Equal("hello"[^(width - 1)..], screen.Rows[1]);
    }

    [Fact]
    public void Held_lines_and_prompt_wait_through_two_resizes()
    {
        var output = new List<string>();
        var width = 32;
        var display = new Display(output.Add, () => (5, width), () => output.Add("clear"), prompt => output.Add("typing " + prompt));
        display.Measure(5, width);
        display.IsHeld = true;
        display.Add(["one two three"]);
        width = 19;
        display.Resized();
        display.Prompt("#dogs");
        width = 10;
        display.Resized();
        display.Prompt("#cats");
        Assert.Equal(width, display.Width);
        Assert.Empty(output);

        display.IsHeld = false;
        display.IsHeld = false;
        Assert.Equal(["typing #cats"], output.Where(w => w.StartsWith("typing ", StringComparison.Ordinal)));
        var screen = new SmallTerminal(width, 5);
        foreach (var written in output.Where(w => w.Contains('\e')))
        {
            screen.Write(written);
        }

        Assert.Equal(["one", "two", "three"], string.Join(' ', screen.Rows).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    [Theory]
    [InlineData(null, "/bin/less", true, "+12 help")]
    [InlineData("cat", "/bin/less", true, "+12 help")]
    [InlineData("less -R", "/bin/less", true, "-R +12 help")]
    [InlineData("/opt/more", "/opt/more", true, "+12 help")]
    [InlineData("most -s", "/bin/most", false, "-s help")]
    [InlineData("gone", "/bin/less", true, "+12 help")]
    [InlineData("w3m", "/bin/w3m", true, "+12 help")]
    public void The_pager_is_the_one_of_the_user(string? chosen, string program, bool takesLine, string arguments)
    {
        var pager = Pager.Find([chosen], name => name == "gone" ? null : name[0] == '/' ? name : "/bin/" + name)!;
        Assert.Equal((program, takesLine, arguments), (pager.Program, pager.TakesLine, string.Join(' ', pager.ArgumentsFor("help", 12))));
        Assert.Null(Pager.Find([chosen], _ => null));
        Assert.Equal("/bin/w3m", Pager.Find(["w3m", chosen], name => "/bin/" + name)!.Program);
    }

    [Fact]
    public void The_pager_starts_at_the_line_of_what_was_asked()
    {
        const string Body = "<h2>Chatting</h2>\n<p>Talk.</p>\n<h3 id=\"join\">/join CHANNEL</h3>\n<p>Goes there.</p>\n";
        var (text, line) = Pager.TextOf(new("Commands", Body, "join"));
        Assert.Equal("/join CHANNEL", text.Split('\n')[line - 1]);
        Assert.Equal(("Commands", 1), (text.Split('\n')[0], Pager.TextOf(new("Commands", Body, "")).Line));
    }

    [Fact]
    public void Lines_wait_while_another_program_has_the_terminal()
    {
        var output = new List<string>();
        var display = new Display(output.Add, () => (5, 40), () => { }, prompt => output.Add("typing " + prompt));
        display.Measure(5, 40);
        display.Lend();
        try
        {
            output.Clear();
            display.Add(["ann: hi"]);
            display.Prompt("#cats");
            display.IsHeld = false;
            display.Flush();
            Assert.Empty(output);
        }
        finally
        {
            display.TakeBack();
        }

        Assert.Contains(output, o => o.Contains("ann: hi", StringComparison.Ordinal));
        Assert.Contains("typing #cats", output);
        Assert.False(display.IsHeld || display.IsLent || Native.IsLent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3000)]
    [InlineData(100_000)]
    public void Only_the_newest_thousand_held_rows_come_back_with_a_count(int alreadyWaiting)
    {
        var output = new List<string>();
        var display = new Display(output.Add, () => (6, 80), () => { }, _ => { });
        display.Measure(6, 80);
        var rowsToWrite = Enumerable.Range(1, 100_000).Select(i => "row " + i.ToString(CultureInfo.InvariantCulture));
        display.Add(rowsToWrite.Take(alreadyWaiting));
        display.IsHeld = true;
        display.Add(rowsToWrite.Skip(alreadyWaiting));
        display.Flush();
        Assert.Empty(output);
        display.IsHeld = false;
        display.Flush();
        var screen = new SmallTerminal(80, 6);
        screen.Write(Screen.ToBottom + Assert.Single(output));
        var rows = screen.Scrollback.Concat(screen.Rows).Where(line => line.Length > 0).ToList();
        Assert.Equal(1001, rows.Count);
        Assert.Equal("99,000 older lines were left out here. Page up has them", rows[0]);
        Assert.Equal("row 99001", rows[1]);
        Assert.Equal("row 100000", rows[^1]);
    }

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
        screen.Write(Screen.ToBottom + "\n" + Screen.Bar("#cats") + "[#cats] ha");
        screen.Write(Screen.Insert(["one", "two"], 5, below: 2));
        screen.Write("y");
        Assert.Equal(["", "one", "two", "#cats", "[#cats] hay"], screen.Rows);
        screen.Write(Screen.Bar("#cats | unre"));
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
    [InlineData("", "3 settings. theme. other. third.", "theme", "other", "third", "3 settings")]
    [InlineData("", "86 networks listed", "86 networks")]
    [InlineData("", "2 networks listed on Net", "2 networks on Net")]
    [InlineData("86 networks listed", "86 networks listed", "8 networks")]
    [InlineData("3 settings", "3 settings. theme. other. third.", "theme", "other", "third", "2 settings")]
    [InlineData("No networks listed", "No networks listed", "No networks")]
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

    [Theory]
    [InlineData("#cats: You joined", "")]
    [InlineData("#cats: 3 users. Topic: Cats. And dogs", "#cats: 3 users")]
    [InlineData("#dogs: You joined", "#dogs: You joined")]
    [InlineData("#cats: 3 users", "#cats: 3 users")]
    public void What_a_line_says_already_isnt_written_again(string said, string rest) =>
        Assert.Equal(rest, TerminalApp.AfterTitle(said, "#cats", ["You joined #cats", "Topic: Cats. And dogs"]));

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
        Assert.Equal(code.Length == 0 ? "x" : $"\e[0;{code}mx\e[0m", row);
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
}
