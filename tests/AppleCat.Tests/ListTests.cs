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
using AppleCat.Desktop;

namespace AppleCat.Tests;

/// <summary>What the lists of the window work out before they show it.</summary>
public sealed class ListTests
{
    [Fact]
    public void Who_changes_places_stays_selected()
    {
        var lost = new LostRows<string>();
        lost.Add(["bob"], 1, "bob", hadFocus: true);
        Assert.Empty(lost.Back(["ann"]));
        Assert.Equal(("bob", true), (lost.Lead, lost.HadFocus));
        Assert.Equal(["bob"], lost.Back(["cat", "bob"]));
        Assert.False(lost.IsAny);
        Assert.Equal(-1, lost.End(5));
    }

    [Theory]
    [InlineData(5, 3)]
    [InlineData(3, 2)]
    [InlineData(0, -1)]
    public void What_is_there_now_takes_the_place_of_what_is_gone(int count, int expected)
    {
        // Of several, the one that the keyboard was at counts.
        var lost = new LostRows<string>();
        lost.Add(["ann"], 0, null, hadFocus: false);
        lost.Add(["bob"], 3, "bob", hadFocus: true);
        Assert.Equal(expected, lost.End(count));
        Assert.False(lost.IsAny);
        Assert.Null(lost.Lead);
    }

    [Fact]
    public void Rows_are_found_by_their_first_letters()
    {
        string[] names = ["ann", "#apple", "bob", "Élan", "abba"];
        var letters = new FirstLetters();
        Assert.Equal(1, letters.Find("a", names, 0, 10_000));
        Assert.Equal(4, letters.Find("a", names, 1, 10_100));
        Assert.Equal(0, letters.Find("a", names, 4, 10_200));

        // After a pause it is a new name.
        Assert.Equal(4, letters.Find("a", names, 1, 20_000));
        Assert.Equal(4, letters.Find("b", names, 4, 20_100));
        Assert.Equal(4, letters.Find("b", names, 4, 20_200));
        Assert.Equal(-1, letters.Find("x", names, 4, 20_300));
        Assert.Equal(3, letters.Find("e", names, 4, 30_000));
        Assert.Equal(1, letters.Find("#", names, 4, 40_000));
        Assert.Equal(0, letters.Find("a", names, -1, 50_000));
        Assert.Equal(-1, letters.Find("a", [], -1, 60_000));
    }

    [Fact]
    public void Rows_are_counted_without_what_divides_them_and_below_what_they_belong_to()
    {
        Assert.Equal([(0, 0), (1, 2), (0, 0), (2, 2)], Numbers.Of([0, 1, 0, 1]));
        Assert.Equal([(1, 3), (1, 2), (2, 2), (2, 3), (3, 3), (1, 1)], Numbers.Of([1, 2, 2, 1, 1, 2]));
    }

    [Fact]
    public void Conversations_of_a_network_can_be_put_away() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var tree = new ConversationTree();
        var server = app.Network.Server;
        Assert.Equal(new(1, null), tree.PlaceOf(server));
        var chat = app.Network.OpenChat("ann");
        app.Network.OpenChat("bob");
        Assert.Equal(new(1, true), tree.PlaceOf(server));
        Assert.Equal(new(2, null), tree.PlaceOf(chat));
        Assert.Equal(3, tree.Rows(app.App.Conversations).Count);
        Assert.Same(chat, tree.RowOf(chat));
        Assert.False(tree.IsOld());

        tree.Open(app.Network, false);
        Assert.Equal([server], tree.Rows(app.App.Conversations));
        Assert.Equal(false, tree.PlaceOf(server).IsOpen);
        Assert.Same(server, tree.RowOf(chat));
        Assert.Equal(server.Spoken, tree.Spoken(server));
        Assert.True(tree.IsOld());

        tree.Open(app.Network, true);
        Assert.Equal(3, tree.Rows(app.App.Conversations).Count);
    });
}
