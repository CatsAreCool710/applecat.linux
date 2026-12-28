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

using System.Text;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>What the terminal sends for keys, and what a key is called.</summary>
public sealed class TypingTests
{
    private static List<string> Read(bool isOver, params string[] parts)
    {
        var all = new List<string>();
        var input = new Input();
        input.Key += (key, kind) => all.Add($"{kind} {Encoding.UTF8.GetString(key).Replace("\e", "^", StringComparison.Ordinal)}");
        input.Pasted += text => all.Add("Pasted " + text);
        input.Focused += isActive => all.Add(isActive ? "In" : "Out");
        input.Answered += text => all.Add("Answer " + text);
        foreach (var part in parts)
        {
            input.Add(Encoding.Latin1.GetBytes(part));
        }

        if (isOver)
        {
            input.Finish();
        }

        return all;
    }

    [Fact]
    public void Letters_and_keys_are_told_apart() =>
        Assert.Equal(["Typing a", "Enter  ", "Enter \r", "Other ^[A", "Other ^[1;3C", "Other ^OP", "Other ^[[A", "Other ^a", "Other \u007f"], Read(false, "a \r\e[A\e[1;3C\eOP\e[[A\ea\u007f"));

    [Fact]
    public void A_key_can_come_in_parts()
    {
        Assert.Equal(["Other ^[1;3A"], Read(false, "\e", "[1;", "3A"));
        Assert.Equal(["Typing é"], Read(false, "\u00c3", "\u00a9"));
    }

    [Fact]
    public void Escape_by_itself_waits_until_nothing_more_comes()
    {
        Assert.Empty(Read(false, "\e"));
        Assert.Equal(["Other ^"], Read(true, "\e"));
    }

    [Fact]
    public void Pasted_text_keeps_its_lines_and_runs_nothing() =>
        Assert.Equal(["Pasted /quit\none\ntwo\e[A", "Typing x"], Read(false, "\e[200~/quit\rone\r\n", "two\e[A\e[20", "1~x"));

    [Fact]
    public void Several_lines_at_once_were_pasted_also_when_the_terminal_doesnt_say_so()
    {
        Assert.Equal(["Pasted one\ntwo\n"], Read(false, "one\rtwo\r"));
        Assert.Equal(["Pasted one\ncaf", "Pasted é", "Pasted  three\n"], Read(false, "one\ncaf\u00c3", "\u00a9", " three\r"));
        Assert.Equal(["Typing o", "Typing k", "Enter \r"], Read(false, "ok\r"));
        Assert.Equal(["Enter \r", "Enter \r"], Read(false, "\r\r"));
        Assert.Equal(["Other \u0015", "Typing a", "Enter \r", "Typing b"], Read(false, "\u0015a\rb"));

        // One that says what is pasted says so each time, and then these were typed on a slow line.
        Assert.Equal(["Pasted x", "Typing a", "Enter \r", "Typing b"], Read(false, "\e[200~x\e[201~", "a\rb"));
    }

    [Fact]
    public void A_letter_is_not_enough_for_what_is_risky()
    {
        Assert.True(Questions.Agrees("y", isRisky: false));
        Assert.Null(Questions.Agrees("Y", isRisky: true));
        Assert.True(Questions.Agrees("Yes", isRisky: true));
        Assert.All(["", "n", "no", "yess", "yes please"], text => Assert.False(Questions.Agrees(text, isRisky: true)));
    }

    [Fact]
    public void The_terminal_answers_and_tells_of_focus() =>
        Assert.Equal(["In", "Out", "Answer 11;rgb:1e1e/2020/ffff", "Answer 11;rgb:0/0/0"], Read(false, "\e[I\e[O\e]11;rgb:1e1e/2020/ffff\e\\\e]11;rgb:0/0/0\a"));

    [Theory]
    [InlineData("alt+a", "Alt+A", "\ea")]
    [InlineData("Alt+Shift+a", "Alt+Shift+A", "\eA")]
    [InlineData("ctrl+t", "Ctrl+T", "\u0014")]
    [InlineData("Alt+Right", "Alt+Right", "\e[1;3C")]
    [InlineData("Ctrl+Shift+PageUp", "Ctrl+Shift+Page up", "\e[5;6~")]
    [InlineData("F1", "F1", "\eOP")]
    [InlineData("F12", "F12", "\e[24~")]
    [InlineData("Shift+Tab", "Shift+Tab", "\e[Z")]
    [InlineData("Alt+1", "Alt+1", "\e1")]
    public void Keys_are_read_as_people_write_them(string text, string name, string sequence)
    {
        var key = TerminalKey.Parse(text);
        Assert.NotNull(key);
        Assert.Equal(name, key.Name);
        Assert.Contains(sequence, key.Sequences);
        Assert.Equal(name, TerminalKey.Parse(key.Name)?.Name);
    }

    [Theory]
    [InlineData("Ctrl+Shift+A")]
    [InlineData("Ctrl+Tab")]
    [InlineData("Ctrl+,")]
    [InlineData("a")]
    [InlineData("Win+A")]
    [InlineData("")]
    public void What_a_terminal_cant_send_is_no_key(string text) => Assert.Null(TerminalKey.Parse(text));

    [Fact]
    public void A_shortcut_can_be_two_keys()
    {
        var key = TerminalKey.ParseAll("Alt+G, W");
        Assert.Equal("Alt+G, W", key?.Name);
        Assert.Contains("\egw", key!.Sequences);
        Assert.Equal(key.Name, TerminalKey.ParseAll(key.Name)?.Name);
        Assert.Equal("F9", TerminalKey.ParseAll("F9")?.Name);
        Assert.Null(TerminalKey.ParseAll("Alt+G, Alt+G, W"));
    }

    [Fact]
    public void Every_key_is_one_key_to_the_input()
    {
        foreach (var name in new[] { "Alt+A", "Alt+Up", "Ctrl+Left", "F1", "F3", "F5", "F12", "Alt+Enter", "Shift+Tab", "Delete", "Alt+Home", "Alt+0" })
        {
            foreach (var sequence in TerminalKey.Parse(name)!.Sequences)
            {
                Assert.Equal(sequence.Length, Input.LengthOf(Encoding.UTF8.GetBytes(sequence)));
            }
        }
    }
}
