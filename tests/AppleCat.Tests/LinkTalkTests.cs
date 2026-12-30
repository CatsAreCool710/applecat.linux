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

using AppleCat.Core.Tests;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>What is asked and told before the terminal version hands a link to another program.</summary>
public sealed class LinkTalkTests
{
    private readonly List<string> _asked = [];
    private readonly List<string> _told = [];
    private readonly List<string> _opened = [];
    private readonly Queue<bool> _agrees = [];

    /// <summary>Nothing is really opened.</summary>
    private LinkTalk Talk(TestApp app, bool hasPlace = true) => new(app.App, question =>
    {
        _asked.Add(question);
        return Task.FromResult(_agrees.Count > 0 && _agrees.Dequeue());
    }, _told.Add, link =>
    {
        _opened.Add("here " + link);
        return Task.CompletedTask;
    })
    {
        HasPlace = () => hasPlace,
        OpenOutside = link =>
        {
            _opened.Add(link);
            return Task.FromResult(link.Contains("cats", StringComparison.Ordinal) ? null : "No program opened it");
        },
    };

    [Fact]
    public void A_link_for_an_unusual_program_opens_after_a_yes() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Preferences.GuardsLinks = false;
        var talk = Talk(app);
        await talk.OpenAsync("gemini://cats.test/a");
        Assert.Empty(_opened);
        Assert.Empty(_told);
        _agrees.Enqueue(true);
        await talk.OpenAsync("gemini://cats.test/a");
        Assert.Equal(["gemini://cats.test/a"], _opened);
        Assert.Equal(["Opening gemini://cats.test/a"], _told);
        Assert.All(_asked, q => Assert.Equal("This gemini link goes to cats.test and opens in another program. Open it?", q));
        Assert.Equal(2, _asked.Count);
    });

    [Fact]
    public void Each_link_goes_where_it_belongs() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var talk = Talk(app);
        foreach (var link in new[] { "https://cats.test/", "ircs://irc.cats.test/a", "mailto:ann@cats.test?attach=/etc/passwd", "ircs:cats", "file:///cats", "https://dogs.test/" })
        {
            await talk.OpenAsync(link);
        }

        Assert.Empty(_asked);
        Assert.Equal(["https://cats.test/", "here ircs://irc.cats.test/a", "mailto:ann@cats.test", "https://dogs.test/"], _opened);
        Assert.Equal(
            ["Opening https://cats.test/", "Opening mailto:ann@cats.test", "That link can't be opened, because it names no server", "That link can't be opened",
                "Opening https://dogs.test/", "No program opened it: https://dogs.test/"], _told);

        // Without a desktop, only a chat server is within reach.
        _opened.Clear();
        talk = Talk(app, hasPlace: false);
        await talk.OpenAsync("https://cats.test/");
        await talk.OpenAsync("ircs://irc.cats.test/a");
        Assert.Equal(["here ircs://irc.cats.test/a"], _opened);
    });

    [Fact]
    public void A_link_that_may_be_fake_is_asked_about_in_one_piece() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        await Talk(app).OpenAsync("https://example.org@example.net/");
        Assert.DoesNotContain("\n\n", Assert.Single(_asked), StringComparison.Ordinal);
        Assert.Empty(_opened);
    });
}
