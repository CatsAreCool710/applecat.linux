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
using AppleCat.Irc.Session;
using AppleCat.Terminal;
using Microsoft.Extensions.Time.Testing;

namespace AppleCat.Tests;

/// <summary>What the terminal waits for from servers, which answer when and in what order they like.</summary>
public sealed class WaitingTests
{
    [Fact]
    public void A_script_waits_for_the_rest_of_a_message() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "connected");
        var chat = app.Network.OpenChat("ann");
        var pending = new Questions.ScriptQueue();
        var line = "hello everyone, I am ";
        var notices = 0;
        var ask = pending.WaitAsync(() => line.Length > 0, () => notices++);
        Assert.False(ask.IsCompleted);
        line += "back again";
        pending.Changed();
        Assert.False(ask.IsCompleted);
        Assert.True(await Commands.TypedAsync(app.App, chat, line));
        await server.Expect("PRIVMSG ann :hello everyone, I am back again");
        line = "";
        pending.Changed();
        Assert.True(await ask.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Equal(1, notices);
        Assert.True(pending.WaitAsync(() => false, () => notices++).IsCompletedSuccessfully);
        Assert.Equal(1, notices);
    });

    [Fact]
    public async Task Leaving_cancels_script_questions_waiting_for_an_empty_line()
    {
        var pending = new Questions.ScriptQueue();
        var tasks = Enumerable.Range(0, 20).Select(_ => pending.WaitAsync(() => true, () => { })).ToList();
        Assert.Equal(16, tasks.Count(t => !t.IsCompleted));

        // One of AppleCat itself, such as about a certificate, always has room.
        tasks.Add(pending.WaitAsync(() => true, () => { }, isOwn: true));
        Assert.False(tasks[^1].IsCompleted);
        pending.End();
        Assert.All(await Task.WhenAll(tasks).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken), result => Assert.False(result));
        Assert.False(await pending.WaitAsync(() => false, () => { }));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_rows_come_only_with_the_question_that_uses_them(bool hasTitle)
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var shown = new List<string>();
        async Task<WrittenText?> AskAsync(Action? shows)
        {
            await first.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            shows?.Invoke();
            shown.Add("Which?");
            return new("1");
        }

        var waiting = TerminalApp.AskWithRowsAsync(2, i => i == 0 ? "new" : "old", shown.Add, AskAsync, hasTitle ? () => shown.Add("My list") : null);
        try
        {
            Assert.Empty(shown);
        }
        finally
        {
            first.SetResult();
        }

        Assert.Equal("1", (await waiting.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken))?.Text);
        Assert.Equal(hasTitle ? ["My list", "2. old", "1. new", "Which?"] : new[] { "2. old", "1. new", "Which?" }, shown);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_pasted_command_does_not_run_elsewhere_after_the_question(bool close) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var t = new TestApp(server.Config()) { Server = server };
        _ = t.Network.ConnectAsync();
        await server.Accept();
        await t.Until(() => t.Network.IsConnected, "connected");
        var status = new StatusWindow(t.App);
        var one = t.Network.OpenChat("ann");
        var two = t.Network.OpenChat("bob");
        t.App.Current = one;
        var written = new WrittenText("/msg ann hello", isPasted: true);
        var message = WrittenText.None;
        var agree = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task<string?> SendAsync()
        {
            Assert.True(await agree.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            var now = t.App.Current!;
            var stopped = TerminalApp.Stopped(one, one, status.Window, now, now, Commands.IsCommand(written.Text, t.App.Preferences),
                () => TerminalApp.PutBack(one, now, written, message.Text, value => message = value, (buffer, value) => buffer.Draft = value.Text),
                () => message = written);
            if (stopped is null)
            {
                await Commands.TypedAsync(t.App, now, written.Text);
            }

            return stopped;
        }

        var sending = SendAsync();
        t.App.Current = two;
        if (close)
        {
            await t.Network.CloseAsync(one);
        }

        agree.SetResult(true);
        var reason = await sending.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.DoesNotContain(await server.Rest(t), line => line.Contains("PRIVMSG", StringComparison.Ordinal));
        Assert.Contains(close ? "was closed" : "something else is open", reason, StringComparison.Ordinal);
        Assert.Equal(written.Text, close ? message.Text : one.Draft);
        Assert.Empty(two.Draft);
    });

    private static async Task<ChatNetwork> ConnectAsync(TestApp app, ScriptedServer server, bool isBouncer = false)
    {
        var config = server.Config();
        (config.Name, config.ConnectAtStart) = ("Net" + app.App.Networks.Count, false);
        var network = app.App.AddNetwork(config);
        var accepted = server.Accept(isBouncer ? "soju.im/bouncer-networks" : "");
        _ = network.ConnectAsync();
        await accepted;
        await app.Until(() => network.IsConnected && network.ServerSoftware is not null && app.Sounds.Contains(SoundEvent.Connected), "connected");
        app.Sounds.Clear();
        return network;
    }

    [Theory]
    [InlineData("page_up", "Page up", true)]
    [InlineData("page_down", "Page down", true)]
    [InlineData("to_end", "Ctrl+End", true)]
    [InlineData("page_up", "Ctrl+U", false)]
    [InlineData("next", "Page up", false)]
    public void A_long_question_about_a_password_can_be_scrolled(string id, string key, bool scrolls)
    {
        var sequences = TerminalKey.Parse(key)!.Sequences;
        Assert.NotEmpty(sequences);
        Assert.All(sequences, s => Assert.Equal(scrolls, TerminalApp.ScrollsWhileSecret(id, s)));
    }

    [Theory]
    [InlineData("/nosuchcommandatall", false)]
    [InlineData("/lastlog -nosuchoption", false)]
    [InlineData("/whois bob", false)]
    [InlineData("hello", true)]
    public void Only_a_message_that_failed_comes_back_into_the_line(string text, bool comesBack) => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var isDone = await Commands.TypedAsync(app.App, app.Network.OpenChat("ann"), text);
        Assert.False(isDone);
        Assert.Equal(comesBack, TerminalApp.ComesBack(text, isDone, app.App.Preferences));
        Assert.False(TerminalApp.ComesBack(text, isDone: true, app.App.Preferences));
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Lists_of_channels_can_come_in_any_order(bool isInOrder) => OneThread.Run(async () =>
    {
        using var one = new ScriptedServer();
        using var two = new ScriptedServer();
        await using var app = new TestApp();
        var (first, second) = (await ConnectAsync(app, one), await ConnectAsync(app, two));
        var lists = new ChannelLists(app.App);
        var (a, b) = (lists.AskAsync(first, "cats"), lists.AskAsync(second, "dogs"));
        await one.Expect("LIST");
        await two.Expect("LIST");
        var order = isInOrder ? new[] { (one, a), (two, b) } : [(two, b), (one, a)];
        await order[0].Item1.Send(":s 322 me #x 3 :X", ":s 323 me :End");
        Assert.Equal(ChannelListState.Here, (await order[0].Item2).State);
        Assert.False(order[1].Item2.IsCompleted);
        await order[1].Item1.Send(":s 322 me #x 3 :X", ":s 323 me :End");
        Assert.Equal((ChannelListState.Here, "cats"), await a);
        Assert.Equal((ChannelListState.Here, "dogs"), await b);
        Assert.Single(first.Channels);
        one.Hang();
        two.Hang();
    });

    [Fact]
    public void A_list_ends_with_its_connection_and_no_other() => OneThread.Run(async () =>
    {
        using var one = new ScriptedServer();
        using var two = new ScriptedServer();
        await using var app = new TestApp();
        var lists = new ChannelLists(app.App);
        Assert.Equal(ChannelListState.NotConnected, (await lists.AskAsync(app.Network, "")).State);
        var (first, second) = (await ConnectAsync(app, one), await ConnectAsync(app, two));
        var (a, b) = (lists.AskAsync(first, ""), lists.AskAsync(second, ""));
        await one.Expect("LIST");
        await two.Expect("LIST");

        // Asked again, it is still one list, with the words that were said last.
        Assert.Equal(ChannelListState.AskedBefore, (await lists.AskAsync(second, "cats")).State);
        one.Hang();
        Assert.Equal(ChannelListState.Lost, (await a).State);
        Assert.False(b.IsCompleted);
        await two.Send(":s 323 me :End");
        Assert.Equal((ChannelListState.Here, "cats"), await b);
        two.Hang();
    });

    [Fact]
    public void The_reason_for_being_away_while_detached_includes_the_song() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp { Server = server };
        _ = await ConnectAsync(app, server);
        app.App.AddVariable("song", "What is playing", () => "cats");
        app.App.Preferences.AutoAwayMessage = "$song";
        var away = new DetachedAway(app.App);
        away.Tick(isAttached: false, isWanted: true);
        Assert.Equal("AWAY cats", await server.Expect("AWAY"));
        server.Hang();
    });

    [Fact]
    public void Whoever_attaches_again_is_back_even_before_the_server_said_away() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(settings: new Settings()) { Server = server };
        var network = await ConnectAsync(app, server);
        var away = new DetachedAway(app.App);
        away.Tick(isAttached: true, isWanted: true);
        away.Tick(isAttached: false, isWanted: true);
        Assert.StartsWith("AWAY ", await server.Expect("AWAY"), StringComparison.Ordinal);
        Assert.False(network.IsAway);
        away.Tick(isAttached: true, isWanted: true);
        Assert.Equal("AWAY", await server.Expect("AWAY"));
        await server.Send(":s 306 me :You are away");
        await app.Until(() => network.IsAway, "away");
        away.Tick(isAttached: true, isWanted: true);
        await server.Send(":s 305 me :You are back");
        await app.Until(() => !network.IsAway, "back");
        away.Tick(isAttached: true, isWanted: true);

        // Away by the user's own wish isn't taken back.
        Assert.True(await network.GoAwayAsync("Lunch"));
        await server.Expect("AWAY");
        await server.Send(":s 306 me :You are away");
        await app.Until(() => network.IsAway, "away again");
        away.Tick(isAttached: true, isWanted: true);
        away.Tick(isAttached: false, isWanted: true);
        away.Tick(isAttached: true, isWanted: true);
        Assert.Equal(3, (await server.Rest(app)).Count(l => l.StartsWith("AWAY", StringComparison.Ordinal)));
    });

    [Fact]
    public void Someone_who_was_seen_away_comes_back_once() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(settings: new Settings()) { Server = server };
        var network = await ConnectAsync(app, server);
        var away = new DetachedAway(app.App);
        away.Tick(isAttached: false, isWanted: true);
        await server.Expect("AWAY");
        await server.Send(":s 306 me :You are away");
        await app.Until(() => network.IsAway, "away");
        away.Tick(isAttached: false, isWanted: true);
        away.Tick(isAttached: true, isWanted: true);
        away.Tick(isAttached: true, isWanted: true);
        Assert.Equal("AWAY", await server.Expect("AWAY"));
        await server.Send(":s 305 me :You are back", "PING :x");
        await server.Expect("PONG");
        away.Tick(isAttached: true, isWanted: true);
        Assert.Equal(2, (await server.Rest(app)).Count(l => l.StartsWith("AWAY", StringComparison.Ordinal)));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_bouncer_that_showed_itself_is_left_alone(bool isAllowed) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(settings: new Settings()) { Server = server };
        app.App.Preferences.AutoAwayOnBouncers = isAllowed;
        var network = await ConnectAsync(app, server, isBouncer: true);
        Assert.Equal(BouncerKind.None, network.Config.Bouncer);
        Assert.Equal(BouncerKind.Soju, network.FoundBouncer);
        var away = new DetachedAway(app.App);
        away.Tick(isAttached: false, isWanted: true);
        Assert.Equal(isAllowed, (await server.Rest(app)).Any(l => l.StartsWith("AWAY", StringComparison.Ordinal)));
    });

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void A_network_that_connects_while_detached_is_told_too(bool isBouncer, bool isTurnedOnLater) => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var clock = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var app = new TestApp(clock: clock, settings: new Settings()) { Server = server };
        var away = new DetachedAway(app.App);
        away.Tick(isAttached: true, isWanted: true);
        away.Tick(isAttached: false, isWanted: !isTurnedOnLater);
        var network = await ConnectAsync(app, server, isBouncer);
        away.Tick(isAttached: false, isWanted: true);

        // Not before a bouncer had the time to show itself.
        clock.Advance(TimeSpan.FromSeconds(2));
        away.Tick(isAttached: false, isWanted: true);
        Assert.DoesNotContain(await server.Rest(app), l => l.StartsWith("AWAY", StringComparison.Ordinal));
        clock.Advance(TimeSpan.FromSeconds(4));
        away.Tick(isAttached: false, isWanted: true);
        if (!isBouncer)
        {
            Assert.StartsWith("AWAY ", await server.Expect("AWAY"), StringComparison.Ordinal);
            await server.Send(":s 306 me :You are away");
            await app.Until(() => network.IsAway, "away");
        }

        // Whoever comes back from elsewhere meanwhile isn't sent away again.
        await server.Send(":s 305 me :You are back");
        await app.Until(() => !network.IsAway, "back");
        clock.Advance(TimeSpan.FromSeconds(10));
        away.Tick(isAttached: false, isWanted: true);
        Assert.Equal(isBouncer ? 0 : 1, (await server.Rest(app)).Count(l => l.StartsWith("AWAY", StringComparison.Ordinal)));
    });
}
