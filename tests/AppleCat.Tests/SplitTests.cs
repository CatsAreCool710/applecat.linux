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

using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Terminal;
using Side = AppleCat.Terminal.Side;
using Splits = AppleCat.Terminal.Splits;

namespace AppleCat.Tests;

/// <summary>The layout of the terminal with windows: where the parts go, and what is sent for them.</summary>
public sealed class SplitTests
{
    private static readonly Paint _paint = new(ColorDepth.None, hasLinks: false);

    [Fact]
    public void The_screen_is_shared_and_given_back()
    {
        var splits = new Splits();
        var first = splits.Active;
        var below = splits.Split(isBeside: false);
        var beside = splits.Split(isBeside: true);
        Assert.True(splits.Arrange(new(0, 0, 81, 20)));
        Assert.Equal([new(0, 0, 81, 10), new(0, 10, 40, 10), new(41, 10, 40, 10)], splits.All.Select(p => p.Place));
        Assert.Equal(new Area(40, 10, 1, 10), Assert.Single(splits.Lines));

        Assert.Equal([first, below], [splits.Neighbor(Side.Up)!, splits.Neighbor(Side.Left)!]);
        Assert.Null(splits.Neighbor(Side.Right));
        Assert.Equal([first, below], [splits.Next(1, _ => true), splits.Next(-1, _ => true)]);
        Assert.Equal([below, beside], [splits.Next(1, p => p != first), splits.Next(1, _ => false)]);

        Assert.True(splits.Grow(beside, 3, isWider: true));
        Assert.True(splits.Grow(beside, 2, isWider: false));
        splits.Arrange(new(0, 0, 81, 20));
        Assert.Equal([new(0, 0, 81, 8), new(0, 8, 37, 12), new(38, 8, 43, 12)], splits.All.Select(p => p.Place));
        Assert.False(splits.Grow(first, 5, isWider: true));

        Assert.True(splits.Remove(below));
        splits.Balance();
        splits.Arrange(new(0, 0, 81, 20));
        Assert.Equal([new(0, 0, 81, 10), new(0, 10, 81, 10)], splits.All.Select(p => p.Place));
        Assert.True(splits.Remove(beside));
        Assert.Equal(first, splits.Active);
        Assert.False(splits.Remove(first));
    }

    [Fact]
    public void The_lines_between_the_parts_can_be_dragged()
    {
        var splits = new Splits();
        splits.Split(isBeside: false);
        splits.Split(isBeside: true);
        splits.Arrange(new(0, 0, 81, 20));
        Assert.Null(splits.Grip(5, 5));
        Assert.Null(splits.Grip(5, 19));

        // The title of the one above, and the line between the two below.
        var title = splits.Grip(5, 9)!;
        title(5, 15);
        title(70, 11);
        splits.Grip(40, 15)!(30, 0);
        splits.Arrange(new(0, 0, 81, 20));
        Assert.Equal([new(0, 0, 81, 12), new(0, 12, 30, 8), new(31, 12, 50, 8)], splits.All.Select(p => p.Place));

        // Neither gets too small, however far the mouse goes.
        splits.Grip(30, 15)!(-50, 0);
        splits.Grip(5, 11)!(5, 900);
        splits.Arrange(new(0, 0, 81, 20));
        Assert.Equal([new(0, 0, 81, 17), new(0, 17, 20, 3), new(21, 17, 60, 3)], splits.All.Select(p => p.Place));

        splits.IsZoomed = true;
        splits.Arrange(new(0, 0, 81, 20));
        Assert.Null(splits.Grip(5, 16));
    }

    [Fact]
    public void Three_below_each_other_get_the_same_room()
    {
        var splits = new Splits();
        splits.Split(isBeside: false);
        splits.Split(isBeside: false);
        splits.Balance();
        splits.Arrange(new(0, 0, 80, 21));
        Assert.Equal([7, 7, 7], splits.All.Select(p => p.Place.Height));
    }

    [Fact]
    public void Where_they_dont_fit_only_the_active_one_is_shown()
    {
        var splits = new Splits();
        splits.Split(isBeside: true);
        Assert.False(splits.Arrange(new(0, 0, 30, 10)));
        Assert.Equal([default, new(0, 0, 30, 10)], splits.All.Select(p => p.Place));
        Assert.True(splits.Arrange(new(0, 0, 60, 10)));
        splits.IsZoomed = true;
        Assert.True(splits.Arrange(new(0, 0, 60, 10)));
        Assert.Equal([default, new(0, 0, 60, 10)], splits.All.Select(p => p.Place));
        Assert.Empty(splits.Lines);
    }

    [Fact]
    public void The_splits_are_there_again_the_next_time()
    {
        var splits = new Splits();
        var first = splits.Active;
        splits.Split(isBeside: true);
        splits.Active.IsStuck = true;
        splits.Active = first;
        var again = Splits.Load(splits.Save(p => p == first ? ("net", "#cats") : ("net", "ann")));
        Assert.Equal([("net", "#cats"), ("net", "ann")], again.All.Select(p => p.Awaited!.Value));
        Assert.Equal([false, true], again.All.Select(p => p.IsStuck));
        Assert.Equal(again.All[0], again.Active);
        again.Arrange(new(0, 0, 61, 9));
        Assert.Equal(new Area(31, 0, 30, 9), again.All[1].Place);
        Assert.Single(Splits.Load(null).All);
    }

    [Fact]
    public void Only_what_changed_is_sent()
    {
        var frame = new Frame();
        Assert.Equal("\e7\e[1;1H\e[2Kone\e[2;1H\e[2Ktwo\e8", frame.Draw(["one", "two", ""], []));
        Assert.Equal("", frame.Draw(["one", "two", ""], []));
        Assert.Equal("\e7\e[2;1H\e[2Kzwei\e8", frame.Draw(["one", "zwei", ""], []));
        frame.Reset();
        Assert.Contains("one", frame.Draw(["one", "zwei", ""], []), StringComparison.Ordinal);
    }

    [Fact]
    public void What_moves_up_is_moved_by_the_terminal()
    {
        var frame = new Frame();
        var screen = new SmallTerminal(8, 6);
        screen.Write("\e[6;1H> hallo");
        void Draw(params string[] rows) => screen.Write(frame.Draw(rows, [(1, 3)]));
        Draw("topic", "a", "b", "c", "bar");
        var before = frame.Draw(["topic", "b", "c", "d", "bar"], [(1, 3)]);
        screen.Write(before);
        Assert.DoesNotContain("b", before.Replace("bar", "", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Equal(["topic", "b", "c", "d", "bar", "> hallo"], screen.Rows);
        Draw("topic", "x", "y", "z", "bar 2");
        Assert.Equal(["topic", "x", "y", "z", "bar 2", "> hallo"], screen.Rows);
        screen.Write("!");
        Assert.Equal("> hallo!", screen.Rows[5]);
        Assert.Empty(screen.Scrollback);
    }

    [Theory]
    [InlineData("abc", 3)]
    [InlineData("\e[0;1mabc\e[0m", 3)]
    [InlineData("\e]8;;https://example.org\e\\site\e]8;;\e\\", 4)]
    [InlineData("日本", 4)]
    public void The_codes_take_no_room(string row, int width)
    {
        Native.UseUtf8();
        Assert.Equal(width, Frame.WidthOf(row));
    }

    [Fact]
    public void A_bar_is_as_wide_as_the_screen_and_no_wider()
    {
        Native.UseUtf8();
        Assert.Equal("one two   ", _paint.Row([new("one "), new("two")], 10));
        Assert.Equal("one +", _paint.Row([new("one two")], 5));
        Assert.Equal("日+ ", _paint.Row([new("日本")], 4 - 1) + " ");
        Assert.Equal("\e[0;7mab  \e[0m", _paint.Row([new("ab", new(IsReversed: true))], 4));
        Assert.Equal("ab", _paint.Row([new("ab")], 4, fills: false));
        Assert.Equal("ab  |c", Frame.Beside([("ab", 4), ("|", 1), ("c", 9)]));
        Assert.Equal("\e[7mab  \e[0m", Frame.Marked("\e[0;1mab\e[0m", 4));
    }

    [Fact]
    public void With_a_screen_reader_nothing_is_around_the_messages()
    {
        var preferences = new Preferences();
        Assert.Null(TerminalOptions.NickList.Write(preferences, "on"));
        Assert.Null(TerminalOptions.BufferList.Write(preferences, "on"));
        Assert.Null(TerminalOptions.ScreenReader.Write(preferences, "on"));
        Assert.False(TerminalOptions.BufferList.IsOn(preferences));
        Assert.False(TerminalOptions.StatusBar.IsOn(preferences));
        Assert.True(TerminalOptions.TopicBar.IsOn(preferences));
        Assert.False(TerminalOptions.NickList.IsOn(preferences));
        Assert.Null(TerminalOptions.StatusBar.Write(preferences, "on"));
        Assert.True(TerminalOptions.StatusBar.IsOn(preferences));
        Assert.True(TerminalOptions.ScreenReader.IsOn(preferences));
        Assert.Null(TerminalOptions.TopicBar.Write(preferences, "off"));
        Assert.Null(TerminalOptions.ScreenReader.Write(preferences, "off"));
        Assert.True(TerminalOptions.StatusBar.IsOn(preferences));
        Assert.False(TerminalOptions.TopicBar.IsOn(preferences));
        Assert.False(TerminalOptions.NickList.IsOn(preferences));
    }

    [Fact]
    public void Only_known_parts_are_in_the_status_bar()
    {
        var preferences = new Preferences();
        Assert.Equal(TerminalOptions.Parts, TerminalOptions.PartsOf(preferences));
        Assert.Null(TerminalOptions.StatusParts.Write(preferences, "time, nick, cake, NICK"));
        Assert.Equal(["time", "nick"], TerminalOptions.PartsOf(preferences));
        Assert.Equal(18, TerminalOptions.NickListWidth.WidthOf(preferences));
        Assert.Null(TerminalOptions.NickListWidth.Write(preferences, "900"));
        Assert.Equal((60, 18), (TerminalOptions.NickListWidth.WidthOf(preferences), TerminalOptions.BufferListWidth.WidthOf(preferences)));
    }

    [Fact]
    public void The_top_line_has_the_topic_and_what_else_was_chosen()
    {
        var preferences = new Preferences();
        Assert.Equal(["topic"], TerminalOptions.TopPartsOf(preferences));
        Assert.Null(TerminalOptions.TypingPlace.Write(preferences, "top"));
        Assert.Equal(["typing", "topic"], TerminalOptions.TopPartsOf(preferences));
        Assert.Null(TerminalOptions.TopicParts.Write(preferences, "window, Topic, typing, cake"));
        Assert.Equal(["window", "topic", "typing"], TerminalOptions.TopPartsOf(preferences));
        Assert.DoesNotContain("topic", TerminalOptions.PartsOf(preferences));
    }

    [Fact]
    public void One_window_with_its_bars_is_there_at_first_and_all_else_is_a_choice()
    {
        var preferences = new Preferences();
        Assert.Equal([TerminalOptions.Layout, TerminalOptions.StatusBar, TerminalOptions.TopicBar], TerminalOptions.All.Where(o => o.IsOn(preferences)));
        Assert.Null(TerminalOptions.Layout.Write(preferences, "plain"));
        Assert.False(TerminalOptions.Layout.IsOn(preferences));
    }
}
