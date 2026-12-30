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
public sealed class TrayTests
{
    [Fact]
    public void The_menu_of_an_icon_does_what_is_chosen()
    {
        var menu = new IconMenu();
        var chosen = new List<string>();
        menu.Chosen += e => chosen.Add(e.Title);
        IconEntry open = new("open", "_Open"), line = new("line", ""), quiet = new("quiet", "Quiet", IsOn: true), exit = MainWindow.QuitInTray(() => { });
        Assert.Equal("exit", exit.Key);
        Assert.True(menu.Show([open, line, quiet, exit]));
        Assert.False(menu.Show([open, line, quiet, exit]));
        Assert.Equal("submenu", menu.Entry(0)!["children-display"].GetString());
        var ids = menu.Ids;
        Assert.Equal(4, ids.Distinct().Count());
        Assert.Equal("separator", menu.Entry(ids[1])!["type"].GetString());
        Assert.Equal(("checkmark", 1), (menu.Entry(ids[2])!["toggle-type"].GetString(), menu.Entry(ids[2])!["toggle-state"].GetInt32()));
        Assert.Equal("_Quit", menu.Entry(ids[3])!["label"].GetString());
        Assert.False(menu.Entry(ids[3])!.ContainsKey("toggle-type"));
        Assert.Null(menu.Entry(99));
        Assert.True(menu.Happened(0, "opened"));
        Assert.True(menu.Happened(ids[3], "hovered"));
        Assert.Empty(chosen);
        Assert.True(menu.Happened(ids[3], "clicked"));
        Assert.False(menu.Happened(99, "clicked"));
        Assert.False(menu.Happened(-1, "clicked"));
        Assert.Equal(["_Quit"], chosen);
    }

    [Fact]
    public void A_click_never_does_what_took_the_place_of_another_entry()
    {
        var menu = new IconMenu();
        var chosen = new List<string>();
        menu.Chosen += e => chosen.Add(e.Title);
        menu.Show([new("cats", "#cats"), new("dogs", "#dogs")]);
        var (cats, dogs) = (menu.Ids[0], menu.Ids[1]);

        // One is closed, and the other has something new, while the menu is open.
        Assert.True(menu.Show([new("dogs", "#dogs, 1 unread"), new("ann", "ann")]));
        Assert.False(menu.Happened(cats, "clicked"));
        Assert.True(menu.Happened(dogs, "clicked"));
        Assert.Equal(["#dogs, 1 unread"], chosen);
        menu.Show([new("cats", "#cats")]);
        Assert.DoesNotContain(menu.Ids[0], new[] { cats, dogs });
    }

    [Fact]
    public void The_tray_icon_has_a_name_or_a_picture()
    {
        var named = new TrayItem("AppleCat", "icon", null).Properties();
        Assert.Equal("icon", named["IconName"].GetString());
        Assert.Equal(0, named["IconPixmap"].Count);
        Assert.Equal("AppleCat", named["Title"].GetString());

        var item = new TrayItem("AppleCat", "", new(1, 2, [255, 1, 2, 3, 255, 4, 5, 6]));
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
    public void Starting_with_the_session_is_quiet()
    {
        Assert.False(Start.Read([]).IsQuiet);
        var start = Start.Read(["--quiet", "--data", Path.GetTempPath()]);
        Assert.True(start.IsQuiet);
        Assert.False(start.SwitchesQuiet);
        Assert.True(Start.Read(["--do-not-disturb"]).SwitchesQuiet);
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
