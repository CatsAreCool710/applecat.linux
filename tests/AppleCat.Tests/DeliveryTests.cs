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
using AppleCat.Linux;
using AppleCat.Terminal;
using Microsoft.Extensions.Time.Testing;
using Place = AppleCat.Linux.Place;
using StandIn = AppleCat.Tests.ScreenReaderTests.StandIn;

namespace AppleCat.Tests;

/// <summary>What tells the user of a message that is for them, wherever they are.</summary>
public sealed class DeliveryTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;
    private readonly FakeTimeProvider _clock = new();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    /// <summary>One line for each place: where, whether Fenrir is in the terminal, and where a message goes by itself.</summary>
    [LinuxTheory]
    [InlineData(Place.Here, true, NotifyWays.Fenrir)]
    [InlineData(Place.Here, false, NotifyWays.None)]
    [InlineData(Place.Window, true, NotifyWays.Fenrir)]
    [InlineData(Place.Window, false, NotifyWays.Desktop)]
    [InlineData(Place.Desktop, true, NotifyWays.Desktop)]
    [InlineData(Place.Desktop, false, NotifyWays.Desktop)]
    [InlineData(Place.Console, false, NotifyWays.Fenrir)]
    [InlineData(Place.Detached, false, NotifyWays.Desktop)]
    public Task Each_place_has_what_suits_it(Place place, bool isHere, NotifyWays way) => With(isHere, (delivery, _) =>
    {
        delivery.Place = place;
        Assert.Equal(way, delivery.Now);

        // What the user chose counts more, but in front the screen has it already.
        delivery.Chosen = new Dictionary<Place, NotifyWays?> { [place] = NotifyWays.Desktop | NotifyWays.Bell };
        Assert.Equal(place == Place.Here ? NotifyWays.None : NotifyWays.Desktop | NotifyWays.Bell, delivery.Now);
        delivery.Chosen = new Dictionary<Place, NotifyWays?> { [place] = NotifyWays.Fenrir };
        Assert.Equal(NotifyWays.Fenrir, delivery.Now);
        delivery.Fenrir = NotifyWhen.Off;
        Assert.Equal(NotifyWays.None, delivery.Now);
        delivery.Chosen = new Dictionary<Place, NotifyWays?>();
        Assert.Equal(place == Place.Here ? NotifyWays.None : NotifyWays.Desktop, delivery.Now);
    });

    [Fact]
    public Task A_mention_below_the_screen_can_be_a_notification() => With(isHere: false, async (delivery, _) =>
    {
        await using var t = new TestApp();
        var where = t.App.Current = t.Network.OpenChat("ann");
        t.App.IsActive = true;
        var splits = new AppleCat.Terminal.Splits();
        TerminalApp.FollowPosition(t.App, new StatusWindow(t.App), () => splits, () => true, () => null);
        splits.Active.Shown = where;
        splits.Active.Top = (null, 2);
        delivery.Place = Place.Here;
        delivery.Chosen = new Dictionary<Place, NotifyWays?> { [Place.Here] = NotifyWays.Terminal };
        var alert = new Alert(AlertKind.Mention, where, Line(Levels.Public, isMention: true), false);
        NotifyWays Take() => delivery.Take(alert, Outside.IsOpen(t.App, alert), true, false).Ways;
        Assert.Equal(NotifyWays.Terminal, Take());
        splits.Active.Top = null;
        Assert.Equal(NotifyWays.None, Take());
    });

    [LinuxFact]
    public Task A_message_is_heard_once() => With(isHere: true, async (delivery, stand) =>
    {
        await using var app = new TestApp();
        var where = app.Network.Server;
        List<string> said = [];
        delivery.Place = Place.Window;
        var line = Line(Levels.Msgs);
        Assert.True(delivery.Hold("ann: hello", false, line, isTold => said.Add($"one {isTold}")));
        Assert.Empty(said);
        Assert.Equal(NotifyWays.None, delivery.Take(new(AlertKind.PrivateMessage, where, line, false), false, false, false).Ways);
        Assert.Equal(["one True"], said);
        Assert.Equal("command notify ann: hello\n", await Task.Run(() => stand.Next()));

        // Without anyone who reads notifications, it is spoken too.
        delivery.Place = Place.Desktop;
        line = Line(Levels.Msgs);
        delivery.Hold("two", false, line, isTold => said.Add($"two {isTold}"));
        Assert.Equal((NotifyWays.Desktop, false), delivery.Take(new(AlertKind.PrivateMessage, where, line, false), false, false, false));
        Assert.Equal("two False", said[^1]);

        // Nothing notifies of this one, such as in a buffer without notifications.
        line = Line(Levels.Public);
        Assert.True(delivery.Hold("three", false, line, isTold => said.Add($"three {isTold}")));
        await Task.Yield();
        await Task.Delay(20);
        Assert.Equal("three False", said[^1]);

        // The order stays.
        delivery.Hold("four", false, Line(Levels.Public), isTold => said.Add("four"));
        Assert.False(delivery.Hold("five", true, null, _ => { }));
        Assert.Equal("four", said[^1]);

        // Nobody else gets the text of an encrypted one.
        delivery.Place = Place.Window;
        line = Line(Levels.Msgs, isEncrypted: true);
        delivery.Hold("secret", false, line, isTold => said.Add($"six {isTold}"));
        delivery.Take(new(AlertKind.PrivateMessage, where, line, false), false, false, false);
        Assert.Equal("six False", said[^1]);
        Assert.Null(await Task.Run(() => stand.Next(isWaiting: false)));

        // Neither does the list get one in the open buffer, or that a connection was lost.
        delivery.Fenrir = NotifyWhen.Always;
        delivery.Place = Place.Here;
        delivery.Take(new(AlertKind.PrivateMessage, where, Line(Levels.Msgs), false), true, false, false);
        delivery.Place = Place.Window;
        delivery.Take(new(AlertKind.Connection, where, Line(Levels.Msgs), false), false, false, false);
        Assert.Null(await Task.Run(() => stand.Next(isWaiting: false)));

        // Always is wherever the user is.
        delivery.Place = Place.Desktop;
        Assert.Equal(NotifyWays.Desktop, delivery.Take(new(AlertKind.Mention, where, Line(Levels.Public, isMention: true), false), false, false, false).Ways);
        Assert.StartsWith("command notify ", await Task.Run(() => stand.Next()), StringComparison.Ordinal);
        Assert.EndsWith("went to Fenrir and the notifications of the desktop, but nothing here shows notifications of the desktop", delivery.Last, StringComparison.Ordinal);

        // A test comes once, and in front too.
        (delivery.Fenrir, delivery.Place) = (NotifyWhen.Background, Place.Here);
        Assert.Equal(NotifyWays.None, delivery.Take(new(AlertKind.Test, where, Line(Levels.ClientNotice), false), false, false, false).Ways);
        Assert.StartsWith("command notify ", await Task.Run(() => stand.Next()), StringComparison.Ordinal);
        delivery.Fenrir = NotifyWhen.Off;
        Assert.Equal(NotifyWays.Desktop, delivery.Take(new(AlertKind.Test, where, Line(Levels.ClientNotice), false), false, false, false).Ways);
        delivery.Desktop = NotifyWhen.Off;
        Assert.Equal(NotifyWays.None, delivery.Take(new(AlertKind.Test, where, Line(Levels.ClientNotice), false), false, false, false).Ways);
        Assert.True(delivery.HadNoWay);
        (delivery.Fenrir, delivery.Desktop) = (NotifyWhen.Background, NotifyWhen.Background);

        // It is also spoken when the user wants both.
        (delivery.Place, delivery.SpeaksToo) = (Place.Window, true);
        line = Line(Levels.Msgs);
        delivery.Hold("seven", false, line, isTold => said.Add($"seven {isTold}"));
        delivery.Take(new(AlertKind.PrivateMessage, where, line, false), false, false, false);
        Assert.Equal("seven False", said[^1]);
    });

    /// <summary>One Fenrir on the console and one in a terminal, and the user hears one of them.</summary>
    [LinuxFact]
    public async Task The_right_Fenrir_is_told()
    {
        var (console, terminal) = (Path.Combine(_folder, "fenrirscreenreader-12.sock"), Path.Combine(_folder, "fenrirscreenreader-34.sock"));
        var all = $"pid=12 ppid=1 screen=vcsaDriver keyboard=evdevDriver main_socket=yes x11_window_id= sockets={Path.Combine(_folder, "fenrirscreenreader-daemon.sock")}, {console}\n"
            + $"pid=34 ppid=1 screen=ptyDriver keyboard=x11Driver main_socket=no x11_window_id=77 sockets={terminal}\n";
        using var first = new StandIn(_folder, "fenrirscreenreader-12.sock") { Readers = all };
        using var second = new StandIn(_folder, "fenrirscreenreader-34.sock") { Readers = all };
        using var fenrir = new Fenrir(_folder, "", _clock);
        await fenrir.TickAsync();
        fenrir.Find(0, new HashSet<int> { 34, 2 });
        fenrir.Aim(isOnText: false);
        Assert.True(fenrir.IsHere);
        fenrir.Say("one", interrupts: false, keeps: true);
        Assert.Equal("command notify one\n", second.Next());
        fenrir.Find(77, new HashSet<int>());
        fenrir.Aim(isOnText: true);
        Assert.True(fenrir.IsHere);
        fenrir.Say("two", interrupts: false);
        Assert.Equal("command say two\n", first.Next());
        fenrir.Find(78, new HashSet<int> { 5 });
        fenrir.Aim(isOnText: false);
        Assert.False(fenrir.IsHere);
        Assert.Null(second.Next(isWaiting: false));
    }

    [LinuxTheory]
    [InlineData(null)]
    [InlineData(Place.Console)]
    [InlineData(Place.Desktop)]
    public void What_only_the_terminal_can_do_is_left_for_it(Place? place)
    {
        using var readers = new ScreenReaders(fenrir: new Fenrir(_folder, "", _clock));
        var delivery = new Delivery(readers);
        var desktop = LinuxSettings.Ways.Single(w => w.Place == place).Setting;
        var terminal = LinuxSettings.TerminalWays.Single(w => w.Place == place).Setting;
        foreach (var mask in Enumerable.Range(0, 16).Select(i => (NotifyWays)i))
        {
            var p = new Preferences();
            var saved = mask == NotifyWays.None ? "none" : mask.ToString().Replace(", ", ",", StringComparison.Ordinal).ToLowerInvariant();
            Assert.Null(terminal.Write(p, saved));
            var here = mask & (NotifyWays.Desktop | NotifyWays.Fenrir);
            NotifyWays? expected = here == NotifyWays.None && mask != NotifyWays.None ? null : here;
            delivery.Use(p, isTerminal: false);
            Assert.Equal(expected, delivery.Chosen[place ?? Place.Here]);
            if (place is null)
            {
                Assert.Equal(expected, delivery.Chosen[Place.Desktop]);
                Assert.Equal(expected, delivery.Chosen[Place.Console]);
            }

            Assert.Equal(expected?.ToString().Replace(", ", ",", StringComparison.Ordinal).ToLowerInvariant() ?? "auto", desktop.Read(p));
            Assert.Equal(saved, terminal.Read(p));
            delivery.Use(p, isTerminal: true);
            Assert.Equal(mask, delivery.Chosen[place ?? Place.Here]);
        }
    }

    [LinuxFact]
    public void The_ways_are_chosen()
    {
        var p = new Preferences();
        using var readers = new ScreenReaders(fenrir: new Fenrir(_folder, "", _clock));
        var delivery = new Delivery(readers);
        delivery.Use(p);
        Assert.All(delivery.Chosen.Values, w => Assert.Null(w));
        NamedSetting<Preferences> Find(string name) => LinuxSettings.OfTerminal.Single(s => s.Name == name);
        var (everywhere, console) = (Find("notify_through"), Find("notify_through_console"));
        Assert.Equal(("auto", "same"), (everywhere.Read(p), console.Read(p)));
        Assert.Null(everywhere.Write(p, "bell, Fenrir"));
        Assert.Equal("fenrir,bell", everywhere.Read(p));
        Assert.Null(console.Write(p, "none"));
        delivery.Use(p);
        Assert.Equal((NotifyWays.Fenrir | NotifyWays.Bell, NotifyWays.None), (delivery.Chosen[Place.Window], delivery.Chosen[Place.Console]));
        Assert.Null(console.Write(p, "auto"));
        delivery.Use(p);
        Assert.Null(delivery.Chosen[Place.Console]);
        Assert.Null(console.Write(p, ""));
        Assert.Equal("same", console.Read(p));
        Assert.Equal("notify_through is auto, none, or one or more of fenrir, desktop, terminal and bell with commas between them", everywhere.Write(p, "auto,bell"));
        Assert.NotNull(everywhere.Write(p, "same"));

        // The desktop version has no terminal, and leaves out what the other one saved.
        var its = LinuxSettings.All.Single(s => s.Name == "notify_through");
        Assert.NotNull(its.Write(p, "bell"));
        Assert.Null(its.Write(p, "desktop,fenrir"));
        Assert.Contains(its.Read(p), its.Choices);
        Assert.DoesNotContain(LinuxSettings.All, s => s.Name is "notify_through_window" or "notify_through_detached");
    }

    [Fact]
    public void Where_the_user_is_comes_from_what_is_known()
    {
        static Whereabouts.Terminal At(WindowMatch? match, int console = 0) =>
            new(new(console > 0 ? $"/dev/tty{console}" : "/dev/pts/3", console, "", "", 0, new HashSet<int>(), false, false), match);
        static Place Find(Whereabouts.Terminal[] terminals, bool? word = null, bool isAttached = true, bool isCurrent = true, int front = 0, bool? isText = null, DetectFront how = DetectFront.Auto) =>
            Whereabouts.Find(isAttached, isCurrent, terminals, how, word, front, isText);

        Assert.Equal(Place.Detached, Find([], isAttached: false));
        Assert.Equal(Place.Here, Find([]));
        Assert.Equal(Place.Here, Find([At(null)]));
        Assert.Equal(Place.Window, Find([At(WindowMatch.Window)], isCurrent: false));
        Assert.Equal(Place.Desktop, Find([At(WindowMatch.None)]));
        Assert.Equal(Place.Desktop, Find([At(WindowMatch.None)], isCurrent: false));

        // With one terminal its word counts, and with several only the desktop knows which one is meant.
        Assert.Equal(Place.Desktop, Find([At(WindowMatch.Window)], word: false));
        Assert.Equal(Place.Here, Find([At(WindowMatch.None)], word: true));
        Assert.Equal(Place.Here, Find([At(WindowMatch.None), At(WindowMatch.Window)], word: false));
        Assert.Equal(Place.Desktop, Find([At(WindowMatch.None), At(WindowMatch.None)], word: true));

        // Consoles.
        Assert.Equal(Place.Here, Find([At(null, console: 3)], front: 3, isText: true));
        Assert.Equal(Place.Console, Find([At(null, console: 3)], front: 4, isText: true));
        Assert.Equal(Place.Desktop, Find([At(null, console: 3)], front: 7, isText: false));
        Assert.Equal(Place.Console, Find([At(WindowMatch.Window)], word: true, front: 3, isText: true));
        Assert.Equal(Place.Here, Find([At(WindowMatch.None), At(null, console: 3)], front: 3, isText: true));

        // On another computer, only the terminal itself knows.
        var remote = At(null) with { It = At(null).It with { IsRemote = true } };
        Assert.Equal(Place.Here, Find([remote], front: 1, isText: true));
        Assert.Equal(Place.Desktop, Find([remote], word: false, front: 1, isText: true));
        Assert.Equal(Place.Desktop, Find([remote, At(WindowMatch.None)]));

        // What the user chose to believe.
        Assert.Equal(Place.Here, Find([At(WindowMatch.None)], word: false, how: DetectFront.Off));
        Assert.Equal(Place.Here, Find([At(WindowMatch.None)], how: DetectFront.Terminal));
        Assert.Equal(Place.Desktop, Find([At(WindowMatch.None)], word: true, how: DetectFront.Desktop));
    }

    [Fact]
    public void A_terminal_gets_a_notification_as_it_knows_it()
    {
        static string Notify(Multiplexer inside, string term) => Abilities.Notify("ann;\e", "hi; \nyou", inside, v => v == "TERM" ? term : null);
        Assert.Equal("\e]9;AppleCat: ann;: hi; you\a", Notify(Multiplexer.None, "xterm-kitty"));
        Assert.Equal("\e]777;notify;ann,;hi; you\a", Notify(Multiplexer.None, "foot"));
        Assert.Equal("\ePtmux;\e\e]9;AppleCat: ann;: hi; you\a\e\\", Notify(Multiplexer.Tmux, "tmux-256color"));
        Assert.Equal("\eP\e]9;AppleCat: ann;: hi; you\a\e\\", Notify(Multiplexer.Screen, "screen"));

        // Whatever someone is called, it doesn't begin with a number.
        Assert.All(["7;name", "4;1;50", "\e7;name"], nick => Assert.StartsWith("\e]9;AppleCat: ", Abilities.Notify(nick, "7;hi", Multiplexer.None, _ => null), StringComparison.Ordinal));
    }

    private static ChatLine Line(Levels level, bool isMention = false, bool isEncrypted = false) =>
        new(new Wording(static () => new Preferences())) { Time = DateTimeOffset.UnixEpoch, Kind = LineKind.Message, Level = level, Sender = "ann", Text = "hello", IsMention = isMention, IsEncrypted = isEncrypted };

    private Task With(bool isHere, Action<Delivery, StandIn> test) => With(isHere, (d, s) =>
    {
        test(d, s);
        return Task.CompletedTask;
    });

    /// <summary>With a Fenrir that runs in the terminal, or else on the console.</summary>
    private Task With(bool isHere, Func<Delivery, StandIn, Task> test)
    {
        OneThread.Run(async () =>
        {
            var socket = Path.Combine(_folder, "fenrirscreenreader-12.sock");
            using var stand = new StandIn(_folder) { Readers = $"pid=12 ppid=1 screen={(isHere ? "ptyDriver" : "vcsaDriver")} keyboard=x main_socket=no x11_window_id={(isHere ? "77" : "")} sockets={socket}\n" };
            using var seat = new Seat(Path.Combine(_folder, "active"), "unix:path=/nonexistent");
            using var readers = new ScreenReaders(false, new Orca("unix:path=/nonexistent"), new Fenrir(_folder, isHere ? "77" : "", _clock), seat);
            await readers.TickAsync();
            readers.LookFrom(Place.Desktop, isHere ? 77u : 0);
            await test(new Delivery(readers), stand);
        });
        return Task.CompletedTask;
    }
}
