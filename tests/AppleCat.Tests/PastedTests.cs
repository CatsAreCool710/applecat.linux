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
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>What of a line in the terminal was pasted, so that no command runs that nobody typed.</summary>
public sealed class PastedTests
{
    private readonly TypedLine _line = new();

    private string Text => _line.Now.Text;

    private bool IsPasted => _line.Now.IsCommandPasted;

    private void Type(string text, int? at = null)
    {
        foreach (var letter in text)
        {
            var place = at++ ?? Text.Length;
            _line.Take(Text.Insert(place, letter.ToString()), letter.ToString());
        }
    }

    private void Paste(string text, int? at = null) => _line.Paste(Text.Insert(at ?? Text.Length, text), at ?? Text.Length);

    /// <summary>A key such as Backspace, Ctrl+U, Ctrl+Y or an arrow.</summary>
    private void Key(string now) => _line.Take(now, "");

    [Fact]
    public void A_pasted_command_stays_one_while_more_is_typed_and_pasted()
    {
        Paste("/echo one");
        Assert.True(IsPasted);
        Paste(" ");
        Type("two");
        Paste("three");
        Key("/echo one twothre");
        Assert.True(IsPasted);
    }

    [Fact]
    public void It_doesnt_matter_where_the_command_was_pasted()
    {
        Type("one");
        Assert.False(IsPasted);
        Paste("/echo ", 0);
        Assert.Equal("/echo one", Text);
        Assert.True(IsPasted);

        _line.Put(WrittenText.None);
        Type("/");
        Paste("echo one");
        Assert.True(IsPasted);

        _line.Put(WrittenText.None);
        Type("/co one");
        Paste("ech", 1);
        Assert.True(IsPasted);
        Key("/echo one");
        Assert.True(IsPasted);

        // Something was in front of it, and is taken away.
        _line.Put(WrittenText.None);
        Paste("see /echo one");
        Assert.True(IsPasted);
        Key("/echo one");
        Assert.True(IsPasted);
    }

    [Theory]
    [InlineData("/msg ann ", "/echo one")]
    [InlineData("/msg", " ann hi")]
    public void What_a_typed_command_is_about_can_be_pasted(string typed, string pasted)
    {
        Type(typed);
        Paste(pasted);
        Assert.False(IsPasted);
    }

    [Fact]
    public void One_that_is_typed_in_its_place_is_typed()
    {
        Paste("/echo one");
        Key("");
        Type("/echo one");
        Assert.False(IsPasted);
        Paste("  \n", 0);
        Assert.False(IsPasted);
    }

    [Fact]
    public void Keys_that_bring_it_back_dont_make_it_typed()
    {
        // Ctrl+U and Ctrl+Y.
        Paste("/echo one");
        Key("");
        Key("/echo one");
        Assert.True(IsPasted);

        // Ctrl+A, Ctrl+K and Ctrl+Y, with something typed in between.
        Key("");
        Type(" two");
        Key("/echo one two");
        Assert.True(IsPasted);

        // Up and Down go to what was sent before, and back to the line.
        _line.SetHistory(["/echo two", "hello"]);
        Key("hello");
        Assert.False(IsPasted);
        Key("/echo two");
        Assert.False(IsPasted);
        Key("/echo one two");
        Assert.True(IsPasted);
        Key("/echo two");
        Assert.False(IsPasted);
    }

    [Fact]
    public void Backspace_and_undo_letter_by_letter_keep_it()
    {
        Paste("/exec one");
        for (var i = Text.Length - 1; i >= 0; i--)
        {
            Key("/exec one"[..i]);
        }

        for (var i = 1; i <= 9; i++)
        {
            Key("/exec one"[..i]);
        }

        Assert.Equal("/exec one", Text);
        Assert.True(IsPasted);
    }

    [Fact]
    public void A_draft_and_an_answer_keep_it_too()
    {
        Paste("  /echo one ");
        var draft = _line.Now;
        _line.Put(WrittenText.None);
        Type("hello");
        Assert.False(IsPasted);
        Assert.True(draft.IsCommandPasted);

        // The link of an upload comes to a draft while another conversation is open.
        Assert.True(draft.Changed(draft.Text + "https://example.org/").IsCommandPasted);
        Assert.Equal("/echo one", draft.Trimmed().Text);
        Assert.True(draft.Trimmed().IsCommandPasted);
        Assert.Equal(9, draft.Trimmed().Pasted);

        // What AppleCat completes counts as typed, and what was pasted before it stays.
        _line.Put(WrittenText.None);
        Paste("/ec");
        _line.Follow("/echo ");
        Assert.True(IsPasted);
        Assert.Equal(3, _line.Now.Pasted);
    }

    [Fact]
    public void What_is_left_from_an_earlier_start_isnt_known()
    {
        var left = new WrittenText("/echo one", isPasted: true) { IsFromBefore = true };
        _line.Put(left);
        Type(" two");
        Assert.True(IsPasted);
        Assert.True(_line.Now.IsFromBefore);
        Key("");
        Type("/echo");
        Assert.False(IsPasted);
        Assert.False(_line.Now.IsFromBefore);
    }
}
