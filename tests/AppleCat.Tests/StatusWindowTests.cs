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
[CollectionDefinition(nameof(StatusWindowTests), DisableParallelization = true)]
[Collection(nameof(StatusWindowTests))]
public sealed class StatusWindowTests
{
    private sealed class KeysForTest(ChatApp app) : IClientActions
    {
        private static List<TerminalApp.Doing> Usual =>
        [
            new("guide", "Guide", "F1", () => true),
            new("close", "Close", "Ctrl+W", () => true),
            new("next_conversation", "Next buffer", "Alt+Right", () => true) { Also = "Ctrl+N" },
        ];

        public TerminalApp.KeyBindings Bindings { get; } = new(app, Usual);

        public IReadOnlyList<ClientAction> Actions => [.. Usual.Select(Bindings.AsClient)];

        public string Input { get; set; } = "";

        public string? Bind(string action, string? keys) => Bindings.Bind(action, keys);

        public string? BindCommand(string keys, string? command) => Bindings.BindCommand(keys, command);

        public string? KeyOf(string text) => TerminalApp.KeyBindings.KeyOf(text);

        public ClientAction? ActionWith(string keys) => Bindings.ActionWith(keys);

        public ClientAction? ResetKeys(string keys) => Bindings.ResetKeys(keys);
    }

    [Fact]
    public void A_terminal_shortcut_does_not_type_an_alias() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var here = t.Network.Server;
        t.App.Settings.Aliases["markread"] = "/echo typed";
        Assert.True(await TerminalApp.ShortcutAsync(here, new("markread", "all"), _ => null));
        Assert.DoesNotContain(here.Lines, l => l.PlainText.Contains("typed", StringComparison.Ordinal));
        Assert.True(await Commands.TypedAsync(t.App, here, "/markread all"));
        Assert.Contains(here.Lines, l => l.PlainText.Contains("typed", StringComparison.Ordinal));
    });

    [Fact]
    public void The_list_says_when_its_description_changes()
    {
        List<string> said = [];
        var list = new ListContent("Files");
        var stop = TerminalApp.WatchAbout(list, said.Add);
        list.Explain("Two of four");
        list.Set([new("a", "A"), new("b", "B")]);
        list.Explain("All four");
        stop();
        list.Explain("Five");
        Assert.Equal(["Files\nTwo of four", "Files\nAll four"], said);
    }

    [Fact]
    public void The_terminal_takes_only_free_keys_once() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var p = t.App.Preferences;
        p.CommandKeys["F1"] = "/echo desktop";
        p.CommandKeys["Ctrl+N"] = "/echo already used";
        p.CommandKeys["F8"] = "/echo either";
        p.CommandKeys["Shift+Tab"] = "/echo never";
        p.CommandKeys["F1, C"] = "/echo guide";
        var keys = new KeysForTest(t.App);
        var first = keys.Bindings.Commands();
        Assert.Equal("F8", Assert.Single(first).Key);
        Assert.Equal("/echo either", first["F8"]);
        Assert.Equal("guide", keys.ActionWith("F1")?.Name);
        Assert.Null(keys.BindCommand("F8", "/echo terminal"));
        p.CommandKeys["F10"] = "/echo later";
        Assert.Equal("/echo desktop", p.CommandKeys["F1"]);
        Assert.Equal("/echo either", p.CommandKeys["F8"]);
        Assert.Equal("/echo terminal", Assert.Single(keys.Bindings.Commands()).Value);
        Assert.NotNull(keys.BindCommand("Shift+Tab", "/echo never"));
    });

    [Theory]
    [InlineData("F8")]
    [InlineData("F8, C")]
    public void A_terminal_action_can_take_the_first_key_of_an_old_command(string name) => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        t.App.Preferences.CommandKeys[name] = "/echo old";
        var keys = new KeysForTest(t.App);
        Assert.Equal("/echo old", keys.Bindings.Commands()[name]);
        Assert.Null(keys.Bind("close", "F8"));
        Assert.Equal("close", keys.ActionWith("F8")?.Name);
        Assert.Empty(keys.Bindings.Commands());
        Assert.Equal("/echo old", t.App.Preferences.CommandKeys[name]);
    });

    [Fact]
    public void The_terminal_resets_a_changed_key_and_leaves_the_desktop_alone() => OneThread.Run(async () =>
    {
        await using var t = new TestApp();
        var keys = new KeysForTest(t.App);
        (t.App.Kind, t.App.Client) = (ClientKind.Cli, keys);
        var p = t.App.Preferences;
        p.Keys["guide"] = "F9";
        p.CommandKeys["F1"] = "/echo desktop";
        _ = keys.Bindings.Commands();
        async Task Bind(string text) => Assert.True(await Commands.TypedAsync(t.App, t.Network.Server, "/bind " + text));
        await Bind("close F9");
        await Bind("-reset F9");
        Assert.Null(keys.ActionWith("F9"));
        Assert.Equal("close", keys.ActionWith("Ctrl+W")?.Name);
        await Bind("guide F8");
        await Bind("F1 /echo terminal");
        await Bind("-reset -all -yes");
        Assert.Equal("F9", p.Keys["guide"]);
        Assert.Equal("/echo desktop", p.CommandKeys["F1"]);
        Assert.Equal("/echo terminal", keys.Bindings.Commands()["F1"]);
        Assert.Null(keys.ActionWith("F8"));
        Assert.Null(keys.ActionWith("F1"));
    });

    [Fact]
    public void A_background_problem_is_told_and_in_the_log() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-test-");
        var before = ErrorLog.Path;
        try
        {
            var path = ErrorLog.Path = Path.Combine(folder.FullName, "errors.log");
            var answers = new List<string>();
            static async Task SearchAsync()
            {
                await Task.Yield();
                throw new IOException("The search stopped");
            }

            await TerminalApp.WatchAsync(SearchAsync(), e => TerminalApp.Report(e, answers.Add))
                .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.Equal("Something went wrong: The search stopped", Assert.Single(answers));
            Assert.Contains("The search stopped", File.ReadAllText(path), StringComparison.Ordinal);
        }
        finally
        {
            ErrorLog.Path = before;
            folder.Delete(true);
        }
    });

    [Theory]
    [InlineData(null, null)]
    [InlineData("no", false)]
    [InlineData(" yes ", true)]
    public async Task Escape_cancels_a_backup_at_its_first_question(string? typed, bool? expected)
    {
        var questions = 0;
        var started = new List<bool>();
        var said = new List<string>();
        await TerminalApp.AskForHistoryAsync(question =>
        {
            Assert.Contains("Put the history in it too?", question, StringComparison.Ordinal);
            Assert.Equal(1, ++questions);
            return Task.FromResult(typed);
        }, said.Add, history =>
        {
            started.Add(history);
            return Task.CompletedTask;
        }).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(1, questions);
        if (expected is { } includes)
        {
            Assert.Equal(includes, Assert.Single(started));
            Assert.Empty(said);
        }
        else
        {
            Assert.Empty(started);
            Assert.Equal("No backup made", Assert.Single(said));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_terminal_names_a_file_left_out_of_the_backup(bool busy) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var folder = Directory.CreateDirectory(Path.Combine(app.App.DataFolder, "plugins"));
        var path = Path.Combine(app.App.DataFolder, "saved.zip");
        var file = Path.Combine(folder.FullName, "data.txt");
        File.WriteAllText(file, "data");
        using var writing = busy ? new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.None) : null;
        var missing = busy ? ". AppleCat couldn't read plugins/data.txt and left it out" : "";
        var answer = await TerminalApp.SaveBackupAsync(app.App, path, false, "").WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        Assert.Equal($"Backup saved in {path}, without saved passwords{missing}", answer);
    });

    [Fact]
    public void The_terminal_tells_that_a_certificate_was_left_out_of_the_backup() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var folder = Directory.CreateDirectory(Path.Combine(app.App.DataFolder, "certificates"));
        File.WriteAllText(Path.Combine(folder.FullName, "me.pem"), "-----BEGIN PRIVATE KEY-----\n");
        var path = Path.Combine(app.App.DataFolder, "saved.zip");
        Task<string> Save(string password) => TerminalApp.SaveBackupAsync(app.App, path, false, password).WaitAsync(TimeSpan.FromSeconds(15), TestContext.Current.CancellationToken);
        Assert.Equal($"Backup saved in {path}, without saved passwords{Backup.LeftOut(1)}", await Save(""));
        Assert.DoesNotContain("certificate", await Save("cats"), StringComparison.Ordinal);
    });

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
    [InlineData("no", "ann")]
    [InlineData("yes", "zoë")]
    [InlineData(null, null)]
    public async Task The_terminal_confirms_a_nick_that_might_not_work(string? answer, string? expected)
    {
        var questions = new List<string>();
        var changed = new List<string>();
        var nick = await TerminalApp.AskNickAsync("me", (question, _, _) =>
        {
            questions.Add(question);
            return Task.FromResult(questions.Count switch
            {
                1 => "zoë",
                2 => answer,
                3 => "ann",
                _ => throw new InvalidOperationException(),
            });
        }, value =>
        {
            changed.Add(value);
            return true;
        }).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Contains(questions, q => q.Contains("Most networks refuse zoë as a nick", StringComparison.Ordinal));
        Assert.Equal(expected, nick);
        if (expected is null)
        {
            Assert.Empty(changed);
        }
        else
        {
            Assert.Equal(expected, Assert.Single(changed));
        }
    }

    [Fact]
    public void A_nick_cannot_contain_a_control_character() => Assert.False(TerminalApp.CanBeNick("a\u0007b"));

    [Theory]
    [InlineData("ann", "", "ann")]
    [InlineData("ann", "mia", "mia")]
    [InlineData("off", "on", "on")]
    [InlineData("ann", "/join #cats", "/join #cats")]
    public void A_suggestion_is_not_part_of_what_I_type(string usual, string typed, string expected)
    {
        var line = Questions.Suggestion.For("Which?", usual, isFile: false);
        var answer = line.Answer(new(line.Initial + typed));
        Assert.NotNull(answer);
        Assert.Equal(expected, answer.Text);
        Assert.Equal(typed.StartsWith('/'), Commands.IsCommand(answer.Text, new Preferences()));
        Assert.Equal("", line.Initial);
        Assert.Contains("Press Enter for " + usual, line.Question, StringComparison.Ordinal);
        Assert.Null(line.Answer(null));
        var pasted = new WrittenText("/join #cats", isPasted: true);
        Assert.Same(pasted, line.Answer(pasted));
    }

    [Fact]
    public void A_path_can_still_be_changed_in_the_line()
    {
        var line = Questions.Suggestion.For("Where?", "cats.txt", isFile: true);
        Assert.Equal("cats.txt", line.Initial);
        Assert.Equal("", line.Answer(WrittenText.None)?.Text);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Setup_says_when_it_turns_off_the_lists_at_the_sides(bool buffers, bool nicks)
    {
        var preferences = new Preferences();
        Assert.Null(TerminalOptions.BufferList.Write(preferences, buffers ? "on" : "off"));
        Assert.Null(TerminalOptions.NickList.Write(preferences, nicks ? "on" : "off"));
        var before = TerminalApp.UseReader(preferences, false);
        Assert.Equal(buffers, TerminalOptions.BufferList.IsOn(preferences));
        Assert.Equal(nicks, TerminalOptions.NickList.IsOn(preferences));
        Assert.DoesNotContain("lists", before, StringComparison.Ordinal);
        var answer = TerminalApp.UseReader(preferences, true);
        Assert.False(TerminalOptions.BufferList.IsOn(preferences));
        Assert.False(TerminalOptions.NickList.IsOn(preferences));
        Assert.False(TerminalOptions.StatusBar.IsOn(preferences));
        Assert.Equal(buffers || nicks, answer.Contains("lists at the sides", StringComparison.Ordinal));
        Assert.Contains("lists at the sides", TerminalApp.ReaderQuestion, StringComparison.Ordinal);
    }

    [Fact]
    public void Setup_says_how_to_connect_instead_of_listing_every_network() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory("applecat-setup-");
        try
        {
            var settings = await new SettingsStore(folder.FullName).LoadAsync();
            await using var t = new TestApp(settings: settings);
            t.App.UseNick("ann");
            var answer = TerminalApp.NetworksAfterSetup(t.App);
            Assert.InRange(answer.Split('\n').Length, 1, 3);
            Assert.Contains($"{CommonNetworks.Count} networks", answer, StringComparison.Ordinal);
            Assert.Contains("Libera.Chat", answer, StringComparison.Ordinal);
            Assert.Contains("/connect NAME", answer, StringComparison.Ordinal);
            Assert.Contains("/network list", answer, StringComparison.Ordinal);
            t.App.AddNetwork(new NetworkConfig { Name = "Mine", Host = "irc.example.org", Nick = "ann" });
            t.App.Networks.Single(n => n.Title == "OFTC").Config.Nick = "bob";
            answer = TerminalApp.NetworksAfterSetup(t.App);
            Assert.Contains("Mine", answer, StringComparison.Ordinal);
            Assert.Contains("OFTC", answer, StringComparison.Ordinal);
            Assert.DoesNotContain("Libera.Chat", answer, StringComparison.Ordinal);
            Assert.Contains("/connect", answer, StringComparison.Ordinal);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    });

    [Theory]
    [InlineData("2", 1)]
    [InlineData("0", null)]
    [InlineData("3", null)]
    [InlineData(null, null)]
    public async Task The_terminal_numbers_networks_for_an_irc_link(string? answer, int? expected)
    {
        string? asked = null;
        var selected = await TerminalApp.PickNetworkAsync("Open #cats?", ["One", "Net_two"], question =>
        {
            asked = question;
            return Task.FromResult(answer);
        }).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.Equal(expected, selected);
        Assert.Contains("1. One\n2. Net_two", asked, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("irc.example.org 6697", true)]
    [InlineData("localhost", true)]
    [InlineData("-notls example", true)]
    [InlineData("::1", true)]
    [InlineData("nowhere", false)]
    public void An_address_can_be_told_from_a_name(string text, bool isServer) => Assert.Equal(isServer, TerminalApp.LooksLikeServer(text));
}
