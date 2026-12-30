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

/// <summary>The window that is there before any network, and what is typed in it.</summary>
public sealed class StatusWindowTests
{
    [Fact]
    public void A_numbered_link_keeps_its_network_until_the_answer() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "connected");
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "127.0.0.1", Nick = "me" });
        var chat = app.Network.OpenChat("ann");
        app.App.Current = chat;
        var line = new ChatLine(app.App.Wording) { Time = DateTimeOffset.UtcNow, Sender = "ann", Kind = LineKind.Message, Text = "try #dogs or #cats" };
        chat.Lines.Add(line);
        var asked = 0;
        Task<string?> Answer(string question)
        {
            asked++;
            app.App.Current = other.Server;
            return Task.FromResult<string?>(asked == 1 ? "3" : "2");
        }

        var link = await TerminalApp.ChooseLinkAsync(line, ["#dogs", "#cats"], "Which link opens?", () => app.App.Current!, Answer);
        Assert.Equal(2, asked);
        Assert.NotNull(link);
        var (network, target) = link.Value;
        Assert.Same(app.Network, network);
        await app.App.JoinAsync(network, target);
        Assert.Contains("JOIN #cats", await server.Rest(app));
    });

    [Fact]
    public void The_prompt_keeps_the_network_when_a_channel_name_is_long() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "irc.example.org", Nick = "me" });
        const string Name = "#a-channel-with-a-very-long-name";
        var first = app.Network.Open(Name, ConversationKind.Channel);
        var second = other.Open(Name, ConversationKind.Channel);
        var own = app.App.AddWindow("pets", Levels.None)!;
        app.App.Hold(own, first);
        app.App.Hold(own, second);
        Assert.NotEqual(TerminalApp.PromptFor(first), TerminalApp.PromptFor(second));
        Assert.Contains("Other", TerminalApp.PromptFor(second), StringComparison.Ordinal);
        Assert.Equal("[#dogs] ", TerminalApp.PromptFor(other.Open("#dogs", ConversationKind.Channel)));
    });

    /// <summary>
    /// The commands that work without a network. When the core has a new one, it goes in here or among
    /// those that need a network, or it would do something odd in the status buffer.
    /// </summary>
    private static readonly string[] _everywhere =
    [
        "aaway", "again", "alerts", "alias", "allchan", "allserv", "backup", "beep", "bind", "bookmarks", "buffer", "cat", "channel", "clear", "colors", "colortheme", "connect", "copy", "debug", "debugreport", "dehilight", "dnd", "echo", "eval", "exec",
        "filter", "find", "foreach", "format", "ftts", "goto", "gsearch", "help", "hilight", "history", "hush", "ignore", "import", "input", "last", "layout", "lastlog", "log", "markread",
        "mentions", "missed", "network", "nick", "notifications", "own_sounds", "personsound", "plugin", "portable_copy", "rawlog", "save", "say", "schedule", "script", "scrollback", "search", "server", "set", "soundprofile", "sounds",
        "soundtheme", "spam", "speak", "speech", "speechfilter", "speechignore", "speechunignore", "spell", "timer", "title", "toggle", "unalias", "unfold", "unignore",
        "unread", "update", "url", "urls", "variables", "version", "view",
    ];

    [Fact]
    public void It_is_always_the_first_window_and_never_saved() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var status = new StatusWindow(app.App);
        Assert.DoesNotContain(app.App.Settings.Networks, n => n.Name == StatusWindow.Name);
        Assert.Equal([app.Network], app.App.Networks);
        app.Network.IsShown = true;
        var (ann, bob, joe) = (app.Network.OpenChat("ann"), app.Network.OpenChat("bob"), app.Network.OpenChat("joe"));
        Assert.Equal([status.Window, ann, bob, joe], status.Numbered);
        app.App.SetNumber(ann, 6);
        Assert.Equal([status.Window, bob, joe, null, null, ann], status.Numbered);
        Assert.True(status.Move(ann, 2));
        Assert.Equal([status.Window, ann, bob, joe], status.Numbered);
        Assert.True(status.Move(ann, 3));
        Assert.Equal([status.Window, bob, ann, joe], status.Numbered);
        Assert.False(status.Move(ann, 3));

        // A layout has the numbers of the core, which are the same when each window keeps its own.
        status.KeepNumbers();
        app.App.Layouts.Save("evening");
        status.Move(ann, 4);
        Assert.True(app.App.Layouts.Use("evening"));
        Assert.Equal([status.Window, bob, ann, joe], status.Numbered);
        app.App.Layouts.FreeNumbers();
        app.App.SetNumber(ann, 1);
        Assert.Equal([status.Window, ann, bob, joe], status.Numbered);
        Assert.Equal(joe, status.Neighbor(status.Window, -1));
        Assert.Equal(status.Window, status.Neighbor(joe, 1));
        Assert.Equal(status.Window, status.ViewOf(app.Network.Server));
        Assert.Equal(bob, status.ViewOf(bob));
    });

    [Fact]
    public void What_was_chosen_for_status_windows_on_the_desktop_changes_nothing_in_the_terminal() => OneThread.Run(async () =>
    {
        // Both use the same settings, and there it was closed and is one for all networks.
        var settings = new Settings { Networks = [new NetworkConfig { Name = "Net", Host = "irc.example.org", Nick = "me", HidesStatus = true }], Windows = [new WindowConfig { IsStatus = true, IsClosed = true }] };
        settings.Preferences.UsesStatusWindow = true;
        await using var app = new TestApp(settings: settings, hasOwnStatus: true);
        app.Network.IsShown = true;
        var status = new StatusWindow(app.App);
        Assert.True(app.Network.Server.IsListed);
        Assert.Null(app.App.StatusWindow);
        Assert.Equal([status.Window], status.Numbered);
        app.Network.Print(app.Network.Server, LineKind.Info, Levels.Crap, "one");
        Assert.Equal("one", status.Window.Lines[^1].Text);
        Assert.True(settings.Networks[0].HidesStatus && settings.Windows[0].IsClosed);
    });

    [Fact]
    public void Commands_take_the_numbers_that_the_terminal_shows() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(hasOwnStatus: true);
        app.Network.IsShown = true;
        var status = new StatusWindow(app.App);
        var (ann, bob, joe) = (app.Network.OpenChat("ann"), app.Network.OpenChat("bob"), app.Network.OpenChat("joe"));
        bob.IsProtected = true;
        app.App.Current = joe;

        // Number 1 is the status buffer, which stays.
        Assert.True(await Commands.TypedAsync(app.App, joe, "/buffer close 1 3"));
        Assert.Equal([status.Window, bob, joe], status.Numbered);
        Assert.False(await Commands.TypedAsync(app.App, joe, "/buffer item move 1"));
        Assert.True(await Commands.TypedAsync(app.App, joe, "/buffer item move 2"));
        Assert.Same(bob.Buffer, joe.Buffer);
        Assert.Equal([status.Window, bob.Buffer], status.Numbered);
    });

    [Fact]
    public void What_every_server_says_is_in_it() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var status = new StatusWindow(app.App);
        app.Network.IsShown = true;
        app.Network.Print(app.Network.Server, LineKind.Info, Levels.Crap, "one");
        var first = status.Window.Lines[^1];
        Assert.Equal("one", first.Text);
        Assert.Equal(app.Network, status.NetworkOf(first));
        Assert.Equal("", status.OriginOf(first));

        // Which network it is only matters when there are several.
        var other = app.App.AddNetwork(new NetworkConfig { Name = "Other", Host = "irc.example.org", Nick = "me" });
        other.IsShown = true;
        other.Print(other.Server, LineKind.Info, Levels.Crap, "two");
        Assert.Equal("Other", status.OriginOf(status.Window.Lines[^1]));
        Assert.Equal("Net", status.OriginOf(first));
        Assert.Single(status.Window.Lines, l => l.Kind == LineKind.Day);

        await Commands.TypedAsync(app.App, app.Network.Server, "/clear");
        Assert.Empty(status.Window.Lines);
    });

    [Theory]
    [InlineData("/con", "/connect ")]
    [InlineData("/connect n", "/connect Net ")]
    [InlineData("/network conn", "/network connect ")]
    [InlineData("/set show_status", "/set show_statusbar ")]
    [InlineData("/set show_statusbar of", "/set show_statusbar off ")]
    [InlineData("/help jo", "/help join ")]
    public void Tab_works_before_there_is_a_connection(string typed, string expected) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var status = new StatusWindow(app.App);
        var found = Completion.Start(status.Window, typed, typed.Length);
        Assert.NotNull(found);
        found.Move(1);
        Assert.Equal(expected, found.Text);
    });

    [Fact]
    public void Every_command_is_known_to_need_a_network_or_not()
    {
        Assert.All(Commands.All, c => Assert.True(new Typed(c.Name, "").NeedsNetwork != _everywhere.Contains(c.Name), c.Name));
        Assert.True(new Typed("network", "set tls off").NeedsNetwork);
        Assert.False(new Typed("network", "set -network Net tls off").NeedsNetwork);
        Assert.True(new Typed("network", "move up").NeedsNetwork);
        Assert.False(new Typed("network", "move up Net").NeedsNetwork);
        Assert.False(new Typed("network", "add Net irc.example.org").NeedsNetwork);
    }

    [Fact]
    public void Short_names_are_read_as_the_command_they_stand_for() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Settings.Aliases["w"] = "/window $*";
        app.App.Settings.Aliases["nick"] = "/echo mine $*";
        Assert.Equal(new Typed("buffer", "3"), Typed.Read(app.App, "/w 3"));
        Assert.Equal(new Typed("quit", "good night"), Typed.Read(app.App, "/quit  good night "));

        // A number is a buffer, unless that is turned off or there is more to it.
        Assert.Equal(new Typed("buffer", "12"), Typed.Read(app.App, "/12"));
        Assert.Equal(new Typed("12", "x"), Typed.Read(app.App, "/12 x"));
        app.App.Preferences.HasNumberCommands = false;
        Assert.Equal(new Typed("12", ""), Typed.Read(app.App, "/12"));

        // A ^ hushes it, and other signs can stand for the slash.
        Assert.Equal(new Typed("quit", "") { IsHushed = true }, Typed.Read(app.App, "/^quit"));
        Assert.Null(Typed.Read(app.App, ".quit"));
        app.App.Preferences.CommandMarks = "/.";
        Assert.Equal(new Typed("quit", ""), Typed.Read(app.App, ".quit"));
        Assert.Null(Typed.Read(app.App, "... quit"));

        // What the user made goes first, and a message is no command.
        Assert.Null(Typed.Read(app.App, "/nick ann"));
        Assert.Null(Typed.Read(app.App, "//quit"));
        Assert.Null(Typed.Read(app.App, "quit"));
    });

    [Theory]
    [InlineData("irc.example.org 6697", true)]
    [InlineData("localhost", true)]
    [InlineData("-notls example", true)]
    [InlineData("::1", true)]
    [InlineData("nowhere", false)]
    public void An_address_can_be_told_from_a_name(string text, bool isServer) => Assert.Equal(isServer, TerminalApp.LooksLikeServer(text));
}
