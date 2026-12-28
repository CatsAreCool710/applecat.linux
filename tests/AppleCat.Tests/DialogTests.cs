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

namespace AppleCat.Tests;

/// <summary>What the windows with fields refuse, tell and keep, made without showing them.</summary>
public sealed class DialogTests
{
    private static IEnumerable<Field> FieldsOf(Pages pages) => pages.All.SelectMany(p => p.Tabs).SelectMany(t => t.Fields);

    private static T Find<T>(Pages pages, string name)
        where T : Field => FieldsOf(pages).OfType<T>().First(f => f.Name.StartsWith(name, StringComparison.Ordinal));

    private static ButtonAction Button(Pages pages, string name) =>
        FieldsOf(pages).OfType<ButtonsField>().SelectMany(b => b.Buttons).First(b => Field.Plain(b.LabelNow?.Invoke() ?? b.Label) == name);

    /// <summary>A button on the page of a field, as others have the same name.</summary>
    private static Task Press(Pages pages, Field near, string name) => pages.All.SelectMany(p => p.Tabs).First(t => t.Fields.Contains(near))
        .Fields.OfType<ButtonsField>().SelectMany(b => b.Buttons).First(b => Field.Plain(b.LabelNow?.Invoke() ?? b.Label) == name).Run();

    [Fact]
    public void A_topic_keeps_its_colors_and_follows_those_that_others_set() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config("#cats")) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await server.Expect("JOIN #cats");
        await server.Send(":me!u@h JOIN #cats", ":s 332 me #cats :\u0002Tea\u0002 at \u00034four", ":s 353 me = #cats :@me", ":s 366 me #cats :End");
        await app.Until(() => app.Network.Find("#cats") is { Topic: "Tea at four" }, "the topic is there");
        var dialogs = new Answers();
        ChannelPages.Open(dialogs, app.Conversation("#cats"));
        var pages = Assert.Single(dialogs.Opened);
        var topic = Find<TextField>(pages, "Topic");
        Assert.Equal("\u0002Tea\u0002 at \u00034four", topic.Value);
        await Button(pages, "Set topic").Run();
        Assert.Contains("The topic is the same as before", dialogs.Said);

        await server.Send(":ann!u@h TOPIC #cats :\u0002Cake\u0002 at four");
        await app.Until(() => topic.Value == "\u0002Cake\u0002 at four", "the field has the new topic");
        topic.Value = "\u0002Cake\u0002 at five";
        await server.Send(":ann!u@h TOPIC #cats :No cake");
        await app.Until(() => app.Conversation("#cats").Topic == "No cake", "the next topic is there");
        Assert.Equal("\u0002Cake\u0002 at five", topic.Value);
        await Button(pages, "Set topic").Run();
        await server.Expect("TOPIC #cats :\u0002Cake\u0002 at five");
        pages.OnClosed();
    });

    [Fact]
    public void A_name_that_is_taken_is_refused() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Settings.Aliases = new() { ["hi"] = "/me waves", ["tea"] = "/me drinks tea" };
        app.App.StartTimer("tea", "/speak Tea", TimeSpan.FromHours(1), 1, app.Network.Server);
        var dialogs = new Answers();
        string? problem = null;
        void Ask(string field, string typed) => dialogs.Next.Enqueue(asked =>
        {
            Find<TextField>(asked, "Command").Value = "/me waves";
            Find<TextField>(asked, field).Value = typed;
            problem = asked.Check()?.Text;
            return problem is null;
        });

        var settings = SettingsPages.Make(new(app.App, []), dialogs);
        var aliases = Find<ListField>(settings, "Aliases");
        Ask("Name", "/HI");
        await Press(settings, aliases, "Add…");
        Assert.StartsWith("There is an alias hi already", problem, StringComparison.Ordinal);
        Ask("Name", "Tea");
        aliases.Selected = 1;
        await aliases.Chosen!();
        Assert.Null(problem);
        Assert.Equal(2, aliases.Rows.Count);

        TimerPages.Open(dialogs, app.App, app.Network.Server);
        var timers = dialogs.Opened[^1];
        Ask("Name", "TEA");
        await Button(timers, "Add…").Run();
        Assert.StartsWith("There is a timer TEA already", problem, StringComparison.Ordinal);
        Assert.Equal("/speak Tea", Assert.Single(app.App.Timers).Text);
        timers.OnClosed();

        app.Network.Config.Channels = [new() { Name = "#cats" }, new() { Name = "#dogs" }];
        dialogs.Next.Enqueue(network =>
        {
            var channels = Find<ListField>(network, "Channels");
            Ask("Channel", "#CATS");
            Press(network, channels, "Add…").Wait();
            Assert.StartsWith("#CATS is in the list already", problem, StringComparison.Ordinal);
            Ask("Channel", "#Cats");
            channels.Selected = 0;
            channels.Chosen!().Wait();
            Assert.Null(problem);
            Assert.Equal(2, channels.Rows.Count);
            return false;
        });
        await NetworkPages.EditAsync(dialogs, app.App, app.Network);
        Assert.Empty(dialogs.Next);
    });

    [Fact]
    public async Task Variables_are_listed_as_they_are_typed()
    {
        var (dialogs, form) = (new Answers(), new Form());
        form.Variables(dialogs, [new Variable("me", "Your nick")], hasPlace: true);
        dialogs.Next.Enqueue(asked =>
        {
            Assert.Equal(["$me: Your nick"], Find<ListField>(asked, "Variables").Rows);
            return true;
        });
        await form.Fields.OfType<ButtonsField>().Single().Buttons[0].Run();
        Assert.Equal(["Type $me where you want it"], dialogs.Said);
    }
}
