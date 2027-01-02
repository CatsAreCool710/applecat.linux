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
    public void A_long_answer_begins_at_the_beginning_and_has_room_for_a_hint() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var pane = new Pane { Shown = t.Network.OpenChat("ann"), Rows = 22 };
        var frame = new Frame();
        var screen = new SmallTerminal(80, 24);
        List<string> Rows(int _) => [.. Enumerable.Range(1, 60).Select(n => $"Row {n}")];
        void Draw() => screen.Write(frame.Draw([.. TerminalApp.LinesOf(pane, 22, Rows), ""], []));
        TerminalApp.AfterNote(pane, isAnswer: true, 0, 60);
        Draw();
        Assert.Equal("Row 1", screen.Rows[0]);
        Assert.Equal("39 more rows, Page down goes on", screen.Rows[21]);
        Assert.True(TerminalApp.Scroll(pane, 21, Rows));
        Draw();
        Assert.Equal("Row 22", screen.Rows[0]);
        Assert.Equal("18 more rows, Page down goes on", screen.Rows[21]);
        Assert.True(TerminalApp.Scroll(pane, 21, Rows));
        Draw();
        Assert.Equal("Row 60", screen.Rows[21]);
        Assert.Null(pane.Top);
    });

    [Fact]
    public void A_short_buffer_ends_at_the_bottom_or_begins_at_the_top() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var pane = new Pane { Shown = t.Network.OpenChat("ann"), Rows = 5 };
        var written = 2;
        List<string> Rows(int _) => [.. Enumerable.Range(1, written).Select(n => $"Row {n}")];
        Assert.Equal(["", "", "", "Row 1", "Row 2"], TerminalApp.LinesOf(pane, 5, Rows));
        Assert.Equal(["Row 1", "Row 2", "", "", ""], TerminalApp.LinesOf(pane, 5, Rows, fromTop: true));
        written = 3;
        Assert.Equal(["Row 1", "Row 2", "Row 3", "", ""], TerminalApp.LinesOf(pane, 5, Rows, fromTop: true));

        // Once it is full, both are the same.
        written = 7;
        Assert.Equal(["Row 3", "Row 4", "Row 5", "Row 6", "Row 7"], TerminalApp.LinesOf(pane, 5, Rows));
        Assert.Equal(TerminalApp.LinesOf(pane, 5, Rows), TerminalApp.LinesOf(pane, 5, Rows, fromTop: true));

        var its = t.App.Preferences;
        Assert.Equal("bottom", TerminalOptions.ShortBuffers.Read(its));
        Assert.Null(TerminalOptions.ShortBuffers.Write(its, "top"));
        Assert.Equal("top", TerminalOptions.ShortBuffers.Read(its));
    });

    [Fact]
    public void News_preserves_the_place_and_only_an_answer_goes_to_the_end()
    {
        var pane = new Pane { Top = (null, 7) };
        TerminalApp.AfterNote(pane, isAnswer: false, 40, 1);
        Assert.Equal(7, pane.Top?.Row);
        TerminalApp.AfterNote(pane, isAnswer: true, 41, 1);
        Assert.Null(pane.Top);
    }

    [Fact]
    public void The_hint_keeps_its_place_and_counts_without_interrupting_each_message() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var pane = new Pane { Shown = t.Network.OpenChat("ann"), Top = (null, 7), Rows = 22 };
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var frame = new Frame();
        var screen = new SmallTerminal(80, 24);
        List<string> Rows(int _) => [.. Enumerable.Range(1, 60).Select(n => $"Row {n}")];
        string Draw()
        {
            screen.Write(frame.Draw([.. TerminalApp.LinesOf(pane, 22, Rows), ""], []));
            Assert.Equal("Row 8", screen.Rows[0]);
            return screen.Rows[21];
        }

        pane.Arrived(clock);
        Assert.Equal("1 new message below, Ctrl+End goes there", Draw());
        pane.Arrived(clock);
        Assert.Equal("1 new message below, Ctrl+End goes there", Draw());
        clock.Advance(TimeSpan.FromSeconds(10));
        pane.Arrived(clock);
        Assert.Equal("3 new messages below, Ctrl+End goes there", Draw());
        pane.Arrived(clock, "ann: me, have you seen the cats?");
        Assert.Contains("ann: me, have you seen the cats?", Draw(), StringComparison.Ordinal);
    });

    [Fact]
    public void Reading_back_holds_the_first_line_even_in_another_pane() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var splits = new Splits();
        TerminalApp.FollowPosition(t.App, new StatusWindow(t.App), () => splits, () => true, () => null);
        var chat = t.App.Current = t.Network.OpenChat("ann");
        t.App.IsActive = true;
        var first = splits.Active;
        first.Shown = chat;
        t.App.Preferences.ScrollbackLines = 50;
        void Say(int n) => t.Network.Handle(new AppleCat.Irc.Session.MessageEvent
        {
            Sender = new("ann", "u", "host.test"),
            Text = "hi " + n,
            Kind = AppleCat.Irc.Session.MessageKind.Message,
            Conversation = "ann"
        });
        for (var n = 0; n < 50; n++)
        {
            Say(n);
        }

        var top = chat.Lines[0];
        first.Top = (top, 0);
        var seen = t.App.Sees(chat);
        Say(50);
        var unread = chat.Unread;
        var next = splits.Split(isBeside: false);
        splits.Active = next;
        for (var n = 51; n < 60; n++)
        {
            Say(n);
        }

        Assert.Same(top, chat.Lines[0]);
        Assert.False(seen);
        Assert.Equal(1, unread);
        splits.Active = first;
        first.Top = null;
        t.App.LookedAgain();
        Assert.Equal(0, chat.Unread);
        Say(60);
        Assert.DoesNotContain(top, chat.Lines);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_switch_marks_only_the_buffer_whose_end_will_show(bool alreadyShown) => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var splits = new Splits();
        var old = splits.Active;
        var chat = t.Network.OpenChat("ann");
        old.Shown = t.App.Current = t.Network.Server;
        t.App.IsActive = true;
        if (alreadyShown)
        {
            var other = splits.Split(isBeside: false);
            other.Shown = chat;
            other.Top = (null, 0);
            splits.Active = old;
        }
        else
        {
            old.Top = (null, 0);
        }

        TerminalApp.FollowPosition(t.App, new StatusWindow(t.App), () => splits, () => true, () => null);
        t.Network.Handle(new AppleCat.Irc.Session.MessageEvent
        {
            Sender = new("ann", "u", "host.test"),
            Text = "hi",
            Kind = AppleCat.Irc.Session.MessageKind.Message,
            Conversation = "ann"
        });
        Assert.Equal(1, chat.Unread);
        // The core checks what is in sight before giving the window the change of buffer.
        t.App.Current = chat;
        Assert.Equal(alreadyShown ? 1 : 0, chat.Unread);
    });

    [Fact]
    public void A_problem_that_was_not_spoken_leaves_the_place_alone() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        t.App.Preferences.Speaks = false;
        var pane = new Pane { Shown = t.Network.OpenChat("ann"), Top = (null, 4) };
        var waiting = new List<string>();
        t.App.Announcer.Answered += waiting.Add;
        t.App.TellProblem("The text log can't be written");
        Assert.Single(waiting);
        TerminalApp.WriteUnsaid(waiting, text => text, (_, answer) => TerminalApp.AfterNote(pane, answer, 10, 1));
        Assert.Equal(4, pane.Top?.Row);
        Assert.Empty(waiting);
    });

    [Fact]
    public void A_notice_after_a_long_answer_does_not_cut_off_its_start() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var pane = new Pane { Shown = t.Network.OpenChat("ann"), Rows = 22 };
        var notes = new TerminalApp.Notes();
        var layout = new LineLayout(t.App.Preferences, _paint, Rgb.Black);
        List<string> Rows(int _) => notes.Rows(null, layout, t.Network.Rules, 80);
        int Height() => Rows(0).Count;
        notes.Add(pane, TerminalApp.LinesFor(string.Join('\n', Enumerable.Range(1, 1000).Select(n => $"Row {n}")), t.App.Wording, DateTimeOffset.Now), true, Height);
        Assert.Contains("Row 1", TerminalApp.LinesOf(pane, 22, Rows)[0], StringComparison.Ordinal);
        notes.Add(pane, TerminalApp.LinesFor("A message for you", t.App.Wording, DateTimeOffset.Now), false, Height);
        Assert.Contains("Row 1", TerminalApp.LinesOf(pane, 22, Rows)[0], StringComparison.Ordinal);
        Assert.Equal(1001, Height());
    });

    [Fact]
    public void A_message_written_again_is_whole_and_goes_away_with_the_buffer() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var chat = t.Network.OpenChat("ann");
        var pane = new Pane { Shown = chat, Rows = 22 };
        var notes = new TerminalApp.Notes();
        var layout = new LineLayout(t.App.Preferences, _paint, Rgb.Black);
        var long1 = t.Network.NewLine(LineKind.Message, Levels.None, string.Join(' ', Enumerable.Range(1, 100).Select(n => $"word{n}")), DateTimeOffset.Now);
        List<string> Rows(int _) => notes.Rows(null, layout, t.Network.Rules, 80);
        int Height() => Rows(0).Count;
        notes.Add(pane, TerminalApp.LinesFor("An answer", t.App.Wording, DateTimeOffset.Now), true, Height);
        notes.AddAgain(pane, long1, Height);
        Assert.Contains("word100", Rows(0)[^1], StringComparison.Ordinal);
        Assert.Null(pane.Top);
        notes.ForgetAgain();
        Assert.Equal(1, Height());

        // One that the whole screen can't hold begins at the top, as every long answer.
        (pane.Rows, pane.Pending) = (3, null);
        notes.AddAgain(pane, long1, Height);
        Assert.Contains("word1 ", TerminalApp.LinesOf(pane, 3, Rows)[0], StringComparison.Ordinal);
    });

    [Fact]
    public void Older_lines_that_come_in_under_the_date_leave_no_one_behind_at_the_top() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var now = DateTimeOffset.Now;
        ChatLine Line(LineKind kind, string text) => t.Network.NewLine(kind, Levels.None, text, now);
        var (date, first, second) = (Line(LineKind.Day, "Today"), Line(LineKind.Message, "First"), Line(LineKind.Message, "Second"));
        List<ChatLine> lines = [date, first, second];
        for (var i = 1; i <= 3; i++)
        {
            // They come one by one, each below the one before.
            lines.Insert(i, Line(LineKind.Message, "Older " + i));
            var under = i == 1;
            Assert.Equal(under ? first : date, TerminalApp.StayingBelow(lines, date, i, 1));
            Assert.Equal(under ? first : null, TerminalApp.StayingBelow(lines, null, i, 1));
            Assert.Equal(first, TerminalApp.StayingBelow(lines, first, i, 1));
        }

        // Of a day before, everything comes above the date, which is a good place then.
        lines.Insert(0, Line(LineKind.Message, "Yesterday"));
        Assert.Equal(date, TerminalApp.StayingBelow(lines, date, 0, 1));

        // Something new at the end moves nobody.
        lines = [date, first];
        Assert.Equal(date, TerminalApp.StayingBelow(lines, date, 1, 1));
        Assert.Null(TerminalApp.StayingBelow(lines, null, 1, 1));
    });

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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_part_leaves_room_for_both_parts_on_the_other_side(bool beside)
    {
        var screen = new Area(0, 0, 100, 21);
        var splits = new Splits();
        var first = splits.Active;
        splits.Split(beside);
        splits.Split(beside);
        splits.Active = first;
        void Show()
        {
            Assert.True(splits.Arrange(screen));
            Assert.All(splits.All, pane =>
            {
                Assert.True(pane.Place.Width >= Splits.LeastWidth);
                Assert.True(pane.Place.Height >= Splits.LeastHeight);
            });
        }

        Show();
        for (var i = 0; i < 10 && splits.Grow(first, 3, beside); i++)
        {
            Show();
        }

        Assert.False(splits.Grow(first, 1, beside));
        Assert.True(splits.Grow(first, -1, beside));
        Show();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Dragging_to_the_edge_leaves_room_for_both_other_parts(bool beside)
    {
        var splits = new Splits();
        splits.Split(beside);
        splits.Split(beside);
        var area = new Area(0, 0, 100, 21);
        Assert.True(splits.Arrange(area));
        var first = splits.All[0].Place;
        var move = beside ? splits.Grip(first.Width, 0) : splits.Grip(0, first.Height - 1);
        Assert.NotNull(move);
        move(200, 200);
        Assert.True(splits.Arrange(area));
        Assert.Equal(beside ? [58, 20, 20] : new[] { 15, 3, 3 }, splits.All.Select(p => beside ? p.Place.Width : p.Place.Height));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Even_the_largest_step_makes_the_buffer_wider(bool onRight)
    {
        var splits = new Splits();
        var pane = splits.Active;
        splits.Split(isBeside: true);
        if (onRight)
        {
            pane = splits.Active;
        }

        var area = new Area(0, 0, 81, 21);
        Assert.True(splits.Arrange(area));
        Assert.True(splits.Grow(pane, int.MaxValue, true));
        Assert.True(splits.Arrange(area));
        Assert.Equal(60, pane.Place.Width);
        Assert.True(splits.Grow(pane, -int.MaxValue, true));
        Assert.True(splits.Arrange(area));
        Assert.Equal(20, pane.Place.Width);
    }

    [Fact]
    public void Even_the_largest_step_makes_the_nick_list_wider() =>
        Assert.Equal(TerminalOptions.MostWidth, TerminalApp.ListWidth(18, "WIDER", int.MaxValue, 78));

    [Theory]
    [InlineData(12)]
    [InlineData(1)]
    public void Wider_never_shrinks_a_list_that_does_not_fit(int most) =>
        Assert.Equal(18, TerminalApp.ListWidth(18, "WIDER", int.MaxValue, most));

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
    public void A_click_opens_only_the_row_where_it_began()
    {
        var name = "ann";
        var opened = new List<string>();
        TerminalApp.MouseRow? Row(int x, int y) =>
            x < 10 ? new(y == 1 ? name : "ben", () => opened.Add(y == 1 ? name : "ben")) : null;
        var mouse = new TerminalApp.SplitMouse((_, _) => null, Row, () => { });
        mouse.Take(0, 1, 1, false);
        Assert.Empty(opened);
        mouse.Take(0, 1, 2, true);
        Assert.Empty(opened);
        mouse.Take(0, 1, 1, false);
        name = "cat";
        mouse.Take(0, 1, 1, true);
        Assert.Empty(opened);
        mouse.Take(0, 1, 1, false);
        mouse.Cancel();
        mouse.Take(0, 1, 1, true);
        Assert.Empty(opened);
        mouse.Take(0, 1, 1, false);
        mouse.Take(0, 5, 1, true);
        Assert.Equal(["cat"], opened);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_wheel_on_a_line_moves_it_one_cell(bool beside)
    {
        var splits = new Splits();
        splits.Split(beside);
        var area = new Area(0, 0, 81, 20);
        Assert.True(splits.Arrange(area));
        var kept = 0;
        var mouse = new TerminalApp.SplitMouse(splits.Grip, (_, _) => null, () => kept++);
        Assert.True(mouse.Take(65, 40, 9, false));
        Assert.True(splits.Arrange(area));
        Assert.Equal(beside ? 41 : 11, beside ? splits.All[0].Place.Width : splits.All[0].Place.Height);
        Assert.True(mouse.Take(64, beside ? 41 : 40, beside ? 9 : 10, false));
        Assert.True(splits.Arrange(area));
        Assert.Equal(beside ? 40 : 10, beside ? splits.All[0].Place.Width : splits.All[0].Place.Height);
        Assert.False(mouse.Take(65, 3, 3, false));
        Assert.Equal(2, kept);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_line_can_be_dragged_or_moved_with_two_clicks(bool drag)
    {
        var splits = new Splits();
        splits.Split(isBeside: true);
        var area = new Area(0, 0, 81, 20);
        Assert.True(splits.Arrange(area));
        var opened = 0;
        var kept = 0;
        var mouse = new TerminalApp.SplitMouse(splits.Grip, (_, _) => new("ann", () => opened++), () => kept++);
        mouse.Take(0, 40, 1, false);
        if (drag)
        {
            mouse.Take(32, 50, 1, false);
        }
        else
        {
            mouse.Take(0, 40, 1, true);
            mouse.Take(0, 50, 1, false);
        }

        mouse.Take(0, 50, 1, true);
        Assert.True(splits.Arrange(area));
        Assert.Equal(50, splits.All[0].Place.Width);
        Assert.Equal(0, opened);
        Assert.Equal(1, kept);
    }

    [Fact]
    public void A_divider_disappears_while_the_mouse_is_holding_it()
    {
        var splits = new Splits();
        var other = splits.Split(isBeside: true);
        var area = new Area(0, 0, 81, 20);
        Assert.True(splits.Arrange(area));
        var move = splits.Grip(40, 1);
        Assert.NotNull(move);
        Assert.True(splits.Remove(other));
        move(55, 1);
        Assert.True(splits.Arrange(area));
        Assert.Equal(area, Assert.Single(splits.All).Place);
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

    [Theory]
    [InlineData("{\"Name\":null,\"Network\":\"net\"}")]
    [InlineData("{\"Name\":\"ann\",\"Network\":null}")]
    [InlineData("{\"Name\":\"ann\"}")]
    public void A_damaged_name_does_not_stop_the_terminal(string part)
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "terminal.json"), "{\"Splits\":" + part + "}");
            var settings = TerminalSettings.Load(folder.FullName);
            Assert.NotNull(settings.Splits);
            Assert.Null(Splits.Load(settings.Splits).Active.Awaited);
        }
        finally
        {
            folder.Delete(true);
        }
    }

    [Fact]
    public async Task Terminal_settings_replace_the_previous_file_once_they_are_complete()
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            var settings = TerminalSettings.Load(folder.FullName);
            settings.Splits = new() { Name = StatusWindow.Name };
            Assert.Null(await settings.SaveAsync());
            var path = Path.Combine(folder.FullName, "terminal.json");
            var first = File.ReadAllText(path);
            using var before = new StreamReader(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            settings.WasAskedForReader = true;
            Assert.Null(await settings.SaveAsync());
            var loaded = TerminalSettings.Load(folder.FullName);
            Assert.Equal(("", StatusWindow.Name), Splits.Load(loaded.Splits).Active.Awaited);
            Assert.True(loaded.WasAskedForReader);
            Assert.Equal(first, before.ReadToEnd());
            Assert.Single(Directory.GetFiles(folder.FullName));
        }
        finally
        {
            folder.Delete(true);
        }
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
