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
using AppleCat.Desktop;
using AppleCat.Linux;

namespace AppleCat.Tests;

/// <summary>The icons in the tray and the dock, and starting with the session.</summary>
public sealed class IconTests
{
    [Fact]
    public void The_menu_of_the_tray_does_what_is_chosen()
    {
        var item = new TrayItem("AppleCat", "icon", null, ["_Open", "E_xit"]);
        var chosen = new List<int>();
        item.Chosen += chosen.Add;
        Assert.Equal("submenu", item.Menu.Entry(0)!["children-display"].GetString());
        Assert.Equal("E_xit", item.Menu.Entry(2)!["label"].GetString());
        Assert.Null(item.Menu.Entry(3));
        Assert.True(item.Menu.Happened(0, "opened"));
        Assert.True(item.Menu.Happened(2, "hovered"));
        Assert.Empty(chosen);
        Assert.True(item.Menu.Happened(2, "clicked"));
        Assert.False(item.Menu.Happened(3, "clicked"));
        Assert.False(item.Menu.Happened(-1, "clicked"));
        Assert.Equal([1], chosen);
    }

    [Fact]
    public void The_tray_icon_has_a_name_or_a_picture()
    {
        var named = new TrayItem("AppleCat", "icon", null, []).Properties();
        Assert.Equal("icon", named["IconName"].GetString());
        Assert.Equal(0, named["IconPixmap"].Count);
        Assert.Equal("AppleCat", named["Title"].GetString());

        var item = new TrayItem("AppleCat", "", new(1, 2, [255, 1, 2, 3, 255, 4, 5, 6]), []);
        var picture = item.Properties()["IconPixmap"].GetItem(0);
        Assert.Equal((1, 2, 8), (picture.GetItem(0).GetInt32(), picture.GetItem(1).GetInt32(), picture.GetItem(2).Count));
        Assert.Equal("Active", item.Properties()["Status"].GetString());
        Assert.True(item.Alert(true));
        Assert.False(item.Alert(true));
        Assert.Equal("NeedsAttention", item.Properties()["Status"].GetString());
        Assert.Null(item.TakeToken());
    }

    [Fact]
    public void The_dock_shows_no_number_when_nothing_waits()
    {
        var none = LauncherIcon.Values(0, false);
        Assert.False(none["count-visible"].GetBool());
        var some = LauncherIcon.Values(3, true);
        Assert.Equal((3L, true, true), (some["count"].GetInt64(), some["count-visible"].GetBool(), some["urgent"].GetBool()));
    }

    [Fact]
    public void Private_messages_and_mentions_wait() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var chat = app.Network.OpenChat("ann");
        Assert.Equal(0, MainWindow.WaitingIn(app.App.Conversations));
        chat.Unread = 2;
        app.Network.Server.Unread = 5;
        Assert.Equal(2, MainWindow.WaitingIn(app.App.Conversations));
        app.Network.Server.Mentions = 1;
        Assert.Equal(3, MainWindow.WaitingIn(app.App.Conversations));
        chat.IsMuted = true;
        Assert.Equal(1, MainWindow.WaitingIn(app.App.Conversations));
    });

    [Fact]
    public void Starting_with_the_session_is_quiet()
    {
        Assert.False(Start.Read([]).IsQuiet);
        var start = Start.Read(["--quiet", "--data", Path.GetTempPath()]);
        Assert.True(start.IsQuiet);
        Assert.Equal(Path.GetFullPath(Path.GetTempPath()), start.Folder);

        var entry = Registration.AutostartEntry("/home/a");
        Assert.Contains(" --quiet --data \"/home/a\"\n", entry, StringComparison.Ordinal);

        // What was written before is taken for ours, and what someone changed isn't.
        Assert.True(Registration.IsLoud(Registration.Entry(" --data \"/home/a\""), "/home/a"));
        Assert.True(Registration.IsLoud(Registration.Entry(""), null));
        Assert.False(Registration.IsLoud(Registration.Entry(""), "/home/a"));
        Assert.False(Registration.IsLoud(entry, "/home/a"));
        Assert.False(Registration.IsLoud(Registration.Entry("") + "Hidden=true\n", null));
    }

    [Fact]
    public void Only_a_desktop_that_can_keeps_notifications_quietly()
    {
        Assert.True(Notifications.KeepsQuietly("gnome-shell"));
        Assert.False(Notifications.KeepsQuietly("Plasma"));
    }
}
