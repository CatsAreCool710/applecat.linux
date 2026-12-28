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
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Irc.Session;

namespace AppleCat.Tests;

/// <summary>Windows that go on working while they are open: lists that load, are searched and change.</summary>
public sealed class OpenWindowTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-windows-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>A window that stays until the test closes it, with the keyboard where the test says.</summary>
    private sealed class Held : Answers, IDialogs
    {
        private readonly TaskCompletionSource<bool> _answer = new();

        public Pages Pages { get; private set; } = null!;

        public Field? Focus { get; set; }

        Task<bool> IDialogs.ShowAsync(Func<IDialogs, Pages> make)
        {
            Pages = make(this);
            Pages.FindFocus = () => Focus;
            return _answer.Task;
        }

        public void End(bool isAgreed)
        {
            Pages.OnClosed();
            _answer.TrySetResult(isAgreed);
        }

        public T Find<T>(string name)
            where T : Field => All.OfType<T>().First(f => f.Name.StartsWith(name, StringComparison.Ordinal));

        public IEnumerable<Field> All => new[] { Pages.Above, Pages.Below }.OfType<Form>().Concat(Pages.All.SelectMany(p => p.Tabs)).SelectMany(t => t.Fields);

        public Task Press(string name) => All.OfType<ButtonsField>().SelectMany(b => b.Buttons).First(b => Field.Plain(b.LabelNow?.Invoke() ?? b.Label) == name).Run();

        public string Notes => string.Join('|', All.OfType<NoteField>().Select(n => n.Text));
    }

    [Fact]
    public void Only_the_newest_search_counts_and_the_keyboard_stays_with_the_user() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        foreach (var (at, text) in new[] { "red cat", "blue cat", "red dog" }.Index())
        {
            app.App.History.Add(app.Network.Config.Id, "bob", new StoredLine(DateTimeOffset.UnixEpoch.AddDays(at), LineKind.Message, "bob", text));
        }

        var held = new Held();
        var done = MorePages.SearchAsync(held, app.App, app.Network.OpenChat("bob"), "");
        var (text1, list) = (held.Find<TextField>("Search for"), held.Find<ListField>("Messages"));
        List<bool> focused = [];
        list.Filled += focused.Add;
        held.Focus = text1;
        text1.Value = "cat";
        var first = text1.Entered!();
        text1.Value = "dog";
        await Task.WhenAll(first, text1.Entered!());
        Assert.Contains("red dog", Assert.Single(list.Rows), StringComparison.Ordinal);
        Assert.Equal(["1 message found"], held.Said);
        Assert.EndsWith("1 message found", held.Notes, StringComparison.Ordinal);
        Assert.Equal([true], focused);

        // Whoever goes on to something else meanwhile stays there.
        text1.Value = "cat";
        var second = text1.Entered!();
        held.Focus = held.Find<ChoiceField>("In");
        await second;
        Assert.Equal(2, list.Rows.Count);
        Assert.Equal([true, false], focused);
        text1.Value = "fish";
        await text1.Entered!();
        Assert.EndsWith("Nothing found", held.Notes, StringComparison.Ordinal);
        held.End(false);
        Assert.Null(await done);
    });

    [Fact]
    public void All_the_channels_are_listed_and_counted() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "it is connected");
        var held = new Held();
        var done = MorePages.ListChannelsAsync(held, app.Network, "");
        Assert.Contains("Loading channels", held.Notes, StringComparison.Ordinal);
        await server.Expect("LIST");
        await server.Send([.. Enumerable.Range(1, 1200).Select(i => $":s 322 me #c{i} {i} :Topic {i}"), ":s 323 me :End"]);
        var list = held.Find<ListField>("Channels");
        await app.Until(() => list.Rows.Count > 0, "they are listed");
        Assert.Equal((1200, "1,200 channels", "1,200 channels"), (list.Rows.Count, held.Notes, held.Said[^1]));

        // The count comes once typing pauses.
        var text = held.Find<TextField>("Text");
        Assert.Same(list, text.Finds);
        var said = held.Said.Count;
        text.Value = "#c12";
        text.Value = "#c120";
        Assert.Equal(said, held.Said.Count);
        await app.Until(() => held.Said.Count > said, "the count is said");
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(held.Notes, Assert.Single(held.Said.Skip(said)));
        Assert.Equal(2, list.Rows.Count);

        // Nothing is said after the window has closed.
        text.Value = "";
        held.End(false);
        await done;
        await Task.Delay(800, TestContext.Current.CancellationToken);
        Assert.Equal(said + 1, held.Said.Count);
    });

    [Fact]
    public void Timers_that_have_ended_go_away() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.StartTimer("tea", "/speak Tea", TimeSpan.FromHours(1), 1, app.Network.Server);
        app.App.StartTimer("cake", "/speak Cake", TimeSpan.FromHours(1), 1, app.Network.Server);
        var dialogs = new Answers();
        TimerPages.Open(dialogs, app.App, app.Network.Server);
        var pages = Assert.Single(dialogs.Opened);
        var list = pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields).OfType<ListField>().Single();
        list.Selected = 1;
        app.App.Timers.RemoveAt(0);
        await app.Until(() => list.Rows.Count == 1, "the first has gone");
        Assert.StartsWith("cake", Assert.Single(list.Rows), StringComparison.Ordinal);
        Assert.Equal(0, list.Selected);
        pages.OnClosed();
    });

    [Fact]
    public void Answers_of_a_bouncer_leave_a_reader_alone() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var config = server.Config();
        config.Bouncer = BouncerKind.Znc;
        await using var app = new TestApp(config) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "it is connected");
        var dialogs = new Answers();
        BouncerPages.Open(dialogs, app.Network);
        var pages = Assert.Single(dialogs.Opened);
        var list = pages.Below!.Fields.OfType<ListField>().Single();
        Field? focus = null;
        pages.FindFocus = () => focus;
        async Task Hear(string text)
        {
            await server.Send($":*status!znc@znc.in PRIVMSG me :{text}");
            await app.Until(() => list.Rows.Count > 0 && list.Rows[^1] == text, $"{text} is there");
        }

        await Hear("one");
        await Hear("two");
        Assert.Equal(1, list.Selected);
        focus = list;
        await Hear("three");
        Assert.Equal(1, list.Selected);

        // Once the first ones go, the same one stays selected.
        await server.Send([.. Enumerable.Range(4, 498).Select(i => $":*status!znc@znc.in PRIVMSG me :line {i}")]);
        await app.Until(() => list.Rows[^1] == "line 501", "all are there");
        Assert.Equal((500, "two"), (list.Rows.Count, list.Rows[list.Selected]));
        pages.OnClosed();
    });

    [Fact]
    public void Several_rows_of_a_list_are_used_together()
    {
        List<string> used = [];
        var content = new ListContent("Files")
        {
            TakesSeveral = true,
            HasFilter = true,
            Empty = "No files here",
            Buttons = [new("_Get", rows => used.Add(string.Join(' ', rows.Select(r => r.Key))))],
        };
        var pages = ScriptPages.Of(content);
        var fields = pages.All.Single().Tabs.Single().Fields;
        var (list, get) = (fields.OfType<ListField>().Single(), fields.OfType<ButtonsField>().Single().Buttons[0]);
        Assert.True(list.TakesSeveral);
        Assert.Equal("No files here", list.Empty);
        content.Set([new("a", "one"), new("b", "two"), new("c", "three")]);
        Assert.Equal("", list.Empty);
        list.Select(2, [0, 2]);
        get.Run();

        // The same rows stay selected wherever they go to.
        content.Set([new("z", "zero"), new("a", "one"), new("c", "three")]);
        Assert.Equal([1, 2], list.AllSelected);
        get.Run();
        content.Set([new("z", "zero"), new("a", "one")]);
        Assert.Equal([1], list.AllSelected);
        get.Run();
        Assert.Equal(["a c", "a c", "a"], used);
        list.Selected = 0;
        Assert.Equal([0], list.AllSelected);
        fields.OfType<TextField>().Single().Value = "nine";
        Assert.Equal("Nothing found", list.Empty);
        pages.OnClosed();
    }
}
