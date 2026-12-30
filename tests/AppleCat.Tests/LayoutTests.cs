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
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>What messages look like, by the settings that a window goes by too.</summary>
public sealed class LayoutTests
{
    [Fact]
    public void A_long_answer_is_laid_out_once_at_the_size_in_use()
    {
        var paint = new Paint(ColorDepth.None, hasLinks: false);
        var layout = new LineLayout(new Preferences(), paint, Rgb.Black);
        var notes = new TerminalApp.Notes();
        notes.First.AddRange(Enumerable.Repeat("a line", 1000));
        var rows = notes.Rows(null, layout, 80);
        for (var i = 0; i < 100; i++)
        {
            Assert.Same(rows, notes.Rows(null, layout, 80));
        }

        var narrow = notes.Rows(null, layout, 40);
        Assert.NotSame(rows, narrow);
        var next = new LineLayout(new Preferences(), paint, Rgb.Black);
        Assert.NotSame(narrow, notes.Rows(null, next, 40));
        notes.First.Add("one more");
        Assert.Equal(1001, notes.Rows(null, next, 40).Count);
    }

    private static void With(Action<Preferences> change, Action<Func<string[]>, Conversation> test, int width = 60) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        var p = app.App.Preferences;
        (p.ShownTime, p.MessageRoles, p.ShowsDays) = (TimePlace.None, RoleStyle.Signs, false);
        change(p);
        app.App.ApplyPreferences();
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Send(":me!m@host JOIN #cats", ":server 353 me = #cats :me @ann bob", ":server 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats")?.People.Count == 3, "the nicks");
        app.App.Current = app.Conversation("#cats");
        await server.Send(
            ":ann!a@host PRIVMSG #cats :Hello \u0002you\u0002 there", ":ann!a@host PRIVMSG #cats :\u0001ACTION purrs\u0001", ":bob!b@host PRIVMSG #cats :see https://example.org/a.");
        await app.Until(() => app.Network.Find("#cats")?.Lines.Count(l => l.IsChat) == 3, "the messages");
        var cats = app.Conversation("#cats");
        var layout = new LineLayout(p, new Paint(ColorDepth.None, hasLinks: false), Rgb.Black);
        test(() => [.. cats.Lines.Where(l => l.IsChat).SelectMany(l => layout.Rows(l, cats.Network.Rules, width)).Select(Bare)], cats);
    });

    private static string Bare(string row) => System.Text.RegularExpressions.Regex.Replace(row, "\e\\[[0-9;]*m", "");

    [Theory]
    [InlineData("a", 1)]
    [InlineData("é", 1)]
    [InlineData("e\u0301", 1)]
    [InlineData("猫", 2)]
    [InlineData("👍🏽", 2)]
    [InlineData("👩‍🚀", 2)]
    [InlineData("❤️", 2)]
    [InlineData("🇫🇮", 2)]
    [InlineData("कि", 2)]
    [InlineData("น้ำ", 2)]
    [InlineData("กี่", 1)]
    public void A_letter_takes_as_many_cells_as_the_terminal_gives_it(string letter, int cells)
    {
        Native.UseUtf8();
        Assert.Equal(cells, System.Globalization.StringInfo.ParseCombiningCharacters(letter) is { Length: 1 } ? Paint.Width(letter) : -1);
    }

    [Fact]
    public void In_one_line() => With(_ => { }, (rows, _) => Assert.Equal(["@ann: Hello you there", "* @ann purrs", " bob: see https://example.org/a."], rows()));

    [Fact]
    public void What_is_in_a_picture_is_in_its_line() => With(_ => { }, (_, cats) =>
    {
        var line = cats.Network.Print(cats, LineKind.Info, Levels.ClientCrap, "Your card", new("", "", PictureText: "Queen of hearts"));
        var layout = new LineLayout(cats.Network.App.Preferences, new Paint(ColorDepth.None, hasLinks: false), Rgb.Black);
        Assert.Equal(["Your card, picture: Queen of hearts"], layout.Rows(line, cats.Network.Rules, 60).Select(Bare));

        // It is said like that, so nothing is left to write.
        Assert.Equal("", TerminalApp.Unwritten("Your card, picture: Queen of hearts", [line.ShownPlainText + LineLayout.Behind(line)]));
    });

    [Fact]
    public void With_other_marks_and_words() => With(
        p => (p.NickMarks, p.MessageRoles) = (NickMarks.Angle, RoleStyle.Words),
        (rows, _) => Assert.Equal(["<op ann> Hello you there", "* op ann purrs", "<bob> see https://example.org/a."], rows()));

    [Fact]
    public void In_columns() => With(
        p => (p.Layout, p.NickColumnWidth) = (MessageLayout.Columns, 64),
        (rows, _) => Assert.Equal(["    @ann Hello you", "         there", "       * ann purrs", "     bob see", "         https://exa", "         mple.org/a."], rows()), width: 20);

    [Fact]
    public void Nicks_above() => With(
        p => p.Layout = MessageLayout.Grouped,
        (rows, _) => Assert.Equal(["@ann", "Hello you there"], rows()[..2]));
}
