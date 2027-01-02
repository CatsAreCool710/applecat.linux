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

using System.Diagnostics;
using System.Globalization;
using System.Net.Sockets;
using System.Security.Cryptography;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Desktop;
using AppleCat.Forms;
using AppleCat.Linux;
using Microsoft.Win32.SafeHandles;
using Tmds.DBus.Protocol;

namespace AppleCat.Tests;

/// <summary>Files, passwords and the programs around AppleCat.</summary>
public sealed class SystemTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_last_messages_reach_the_disk_when_the_terminal_stops() => OneThread.Run(async () =>
    {
        var path = Path.Combine(_folder, "history.db");
        await using var app = new TestApp(history: new HistoryStore(path));
        var history = app.App.History;
        var when = app.App.Clock.GetUtcNow();
        var network = app.Network.Config.Id;
        history.Add(network, "#cats", new StoredLine(when, LineKind.Message, "ann", "last one"));
        Terminal.TerminalApp.Rescue(app.App);

        // The writer has shut down, even if another thread still tries to add a line.
        history.Add(network, "#cats", new StoredLine(when.AddSeconds(1), LineKind.Message, "ann", "too late"));
        await history.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await using var reopened = new HistoryStore(path);
        var lines = await reopened.LatestAsync(network, "#cats", 3)
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal("last one", Assert.Single(lines).Text);
    });

    [Theory]
    [InlineData("", "de_DE.UTF-8", "en_US", "17:05")]
    [InlineData(null, null, "de_DE@euro", "17:05")]
    [InlineData("C", "en_US", "en_US", "17:05")]
    [InlineData(null, "POSIX", "en_US", "17:05")]
    [InlineData("en_US.UTF-8", "de_DE", "de_DE", "en-US")]
    [InlineData(null, "bad!locale", "de_DE", "en-US")]
    [InlineData(null, null, null, "en-US")]
    public void Times_follow_the_locale_for_times_only(string? all, string? time, string? language, string expected)
    {
        var present = CultureInfo.GetCultureInfo("en-US");
        var culture = Start.TimeCulture(present, name => name switch
        {
            "LC_ALL" => all,
            "LC_TIME" => time,
            "LANG" => language,
            _ => null,
        });
        var when = new TimeOnly(17, 5);
        Assert.Equal(expected == "en-US" ? when.ToString("t", present) : expected, when.ToString("t", culture));
        Assert.Equal(present.Name, culture.Name);
        Assert.Equal(present.NumberFormat.NumberDecimalSeparator, culture.NumberFormat.NumberDecimalSeparator);
        Assert.Equal(present.DateTimeFormat.Calendar.GetType(), culture.DateTimeFormat.Calendar.GetType());
    }

    [Fact]
    public void The_calendar_stays_when_the_time_format_changes()
    {
        var present = CultureInfo.GetCultureInfo("en-US");
        var culture = Start.TimeCulture(present, name => name == "LC_TIME" ? "th_TH.UTF-8" : null);
        Assert.Equal("2026", new DateOnly(2026, 6, 1).ToString("yyyy", culture));
        Assert.Equal(CultureInfo.GetCultureInfo("th-TH").DateTimeFormat.ShortTimePattern, culture.DateTimeFormat.ShortTimePattern);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Only_the_controls_ask_for_English(bool installed)
    {
        List<(int Category, string Name)> calls = [];
        AppleCat.Desktop.Program.LanguageOfControls((category, name) =>
        {
            calls.Add((category, name));
            return installed || name != "en_US.UTF-8";
        });
        Assert.Equal(installed ? [(6, ""), (5, "en_US.UTF-8")] : new[] { (6, ""), (5, "en_US.UTF-8"), (5, "C.UTF-8") }, calls);
    }

    [Fact]
    public void A_restart_uses_the_updated_program()
    {
        var old = Path.Combine(_folder, "applecat");
        File.WriteAllText(old, "first");
        File.Move(old, old + ".old");
        File.WriteAllText(old, "second");
        Assert.Equal(old, Restart.ProgramPath(old));
        Assert.Equal(old, Restart.ProgramPath(old + " (deleted)"));
        Assert.Equal("/proc/self/exe", Restart.ProgramPath(null));
        Assert.Equal("/proc/self/exe", Restart.ProgramPath(Path.Combine(_folder, "missing")));
    }

    [Theory]
    [InlineData("--data")]
    [InlineData("--data=")]
    [InlineData("--data= ")]
    [InlineData("--data", "")]
    [InlineData("--data", "--take-over")]
    [InlineData("--dta", "/tmp/cats")]
    [InlineData("--data=dogs", "--data", "cats")]
    public void A_wrong_option_does_not_open_the_usual_folder(params string[] args)
    {
        var wrong = Assert.Throws<FormatException>(() => Start.Read(args));
        Assert.Contains(args[0].Split('=')[0], wrong.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_folder_can_follow_an_equals_sign()
    {
        var wanted = Path.Combine(_folder, "one two");
        Assert.Equal(wanted, Start.Read(["--data=" + wanted]).Folder);
        Assert.False(Directory.Exists(wanted));
    }

    [Fact]
    public void Help_and_version_are_options_only_before_a_link()
    {
        const string Link = "irc://irc.example.org/cats";
        Assert.True(Start.Read(["--help"]).Options.AsksForHelp);
        Assert.True(Start.Read(["-h"]).Options.AsksForHelp);
        Assert.True(Start.Read(["--version"]).Options.AsksForVersion);
        Assert.True(Start.Read([Link, "--help", "--version", "--dta"]) is { Link: Link, Options: { AsksForHelp: false, AsksForVersion: false } });
        Assert.Contains("--data=FOLDER", Terminal.Program.Usage, StringComparison.Ordinal);
    }

    [Fact]
    public void The_folder_for_downloads_uses_an_absolute_configuration_path()
    {
        var config = Directory.CreateDirectory(Path.Combine(_folder, ".config")).FullName;
        var chosen = Directory.CreateDirectory(Path.Combine(_folder, "chosen")).FullName;
        File.WriteAllText(Path.Combine(config, "user-dirs.dirs"), "XDG_DOWNLOAD_DIR=\"$HOME/Here\"");
        File.WriteAllText(Path.Combine(chosen, "user-dirs.dirs"), "XDG_DOWNLOAD_DIR=\"$HOME/There\"");
        Assert.Equal(Path.Combine(_folder, "There"), SystemPrograms.Downloads(_folder, chosen));
        Assert.Equal(Path.Combine(_folder, "Here"), SystemPrograms.Downloads(_folder, Path.GetRelativePath(Environment.CurrentDirectory, chosen)));
    }

    private sealed class ClockWithTwoTimes : TimeProvider
    {
        public TimeSpan Passed { get; set; }

        public TimeSpan Correction { get; set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Passed.Ticks;

        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + Passed + Correction;
    }

    [Fact]
    public void Setting_the_clock_back_does_not_hold_up_a_connection_check() => OneThread.Run(async () =>
    {
        using var server = new ScriptedServer();
        var clock = new ClockWithTwoTimes();
        await using var test = new TestApp(server.Config(), clock: clock) { Server = server };
        _ = test.Network.ConnectAsync();
        await server.Accept();
        await test.Until(() => test.Network.ConnectedFor is not null, "connected");
        using var watch = new ConnectionWatch(test.App);
        clock.Passed = TimeSpan.FromMinutes(1);
        watch.Tick();
        clock.Correction = TimeSpan.FromHours(-1);
        clock.Passed += TimeSpan.FromSeconds(3);
        watch.Tick();
        await server.Expect("PING ").WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);
    });

    [Theory]
    [InlineData("org.kde.plasmashell")]
    [InlineData("org.gnome.Shell")]
    [InlineData("com.canonical.Unity")]
    public void A_new_dock_gets_the_same_number_again(string name) => OneThread.Run(async () =>
    {
        using var bus = new PrivateBus(_folder);
        await bus.StartAsync();
        using var listener = new DBusConnection(bus.Address);
        await listener.ConnectAsync();
        var counts = new System.Collections.Concurrent.ConcurrentQueue<long>();
        await listener.AddMatchAsync(new MatchRule { Type = MessageType.Signal, Interface = LauncherIcon.Interface, Member = "Update" },
            static (m, _) =>
            {
                var reader = m.GetBodyReader();
                reader.ReadString();
                return reader.ReadDictionaryOfStringToVariantValue()["count"].GetInt64();
            }, new Action<Notification<long>>(n =>
            {
                if (n.HasValue)
                {
                    counts.Enqueue(n.Value);
                }
            }), false, ObserverFlags.None, null);
        using var icon = new LauncherIcon(bus.Address);
        await icon.ShowAsync(7, true);
        await PrivateBus.WaitAsync(() => !counts.IsEmpty);
        await icon.ShowAsync(7, true);
        await icon.ShowAsync(9, true);
        await PrivateBus.WaitAsync(() => counts.Contains(9));
        Assert.Equal([7L, 9L], counts);
        using var dock = new PrivateBus.Service(bus, name);
        await dock.StartAsync();
        await PrivateBus.WaitAsync(() => counts.Count >= 3);
        Assert.Equal([7L, 9L, 9L], counts);
    });

    [Fact]
    public void What_it_was_started_with_is_read()
    {
        Assert.True(Start.Read(["--data", "/tmp/cats"]) is { Folder: "/tmp/cats", Link: null, Wish: null });
        Assert.Equal("irc://irc.example.org/cats", Start.Read(["irc://irc.example.org/cats", "--data", "/tmp/cats"]).Link);

        Assert.True(Start.Read(["--take-over", "--data", "/tmp/cats"]) is { Folder: "/tmp/cats", TakesOver: true });
        Assert.Equal("Stormux", StartOptions.FromText(Start.Read(["--connect", "Stormux"]).Wish!)?.Connect);
        Assert.False(Start.Read(["irc://irc.example.org/cats", "--take-over"]).TakesOver);

        // A link comes from anywhere, so what follows it is no option.
        Assert.NotEqual("/tmp/cats", Start.Read(["irc://irc.example.org/cats", "--data", "/tmp/cats"]).Folder);
        Assert.Null(Start.Read(["https://example.org/"]).Link);

        // File managers give a file as an address.
        var package = Path.Combine(_folder, "my cats.applecat");
        File.WriteAllText(package, "");
        Assert.Equal(package, Start.Read([package]).Link);
        Assert.Equal(package, Start.Read([new Uri(package).AbsoluteUri]).Link);
        Assert.Null(Start.Read(["file:///nowhere/dogs.applecat"]).Link);
    }

    [Fact]
    public void A_folder_named_Data_beside_the_program_is_not_used()
    {
        var beside = Path.Combine(AppContext.BaseDirectory, "Data");
        var usual = Start.Read([]).Folder;
        Assert.False(Directory.Exists(beside));
        Directory.CreateDirectory(beside);
        try
        {
            Assert.Equal(usual, Start.Read([]).Folder);
            Assert.EndsWith(OperatingSystem.IsMacOS() ? "/applecat-cli" : "/applecat", usual, StringComparison.Ordinal);
            Assert.Null(Start.Unusual(usual));
            Assert.Equal(beside, Start.Unusual(beside));

            // Whoever has one can still name it.
            Assert.Equal(beside, Start.Read(["--data", beside]).Folder);
        }
        finally
        {
            Directory.Delete(beside);
        }
    }

    [Fact]
    public void Only_the_user_can_look_into_the_data()
    {
        var data = Path.Combine(_folder, "data");
        Start.Make(data);
        const UnixFileMode Closed = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Assert.Equal(Closed, File.GetUnixFileMode(data));

        // One that was there before is closed too, and one that the user named stays as it is.
        const UnixFileMode Open = Closed | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        File.SetUnixFileMode(data, Open);
        Start.Make(data);
        Assert.Equal(Open, File.GetUnixFileMode(data));
        Start.Make(data, isUsual: true);
        Assert.Equal(Closed, File.GetUnixFileMode(data));
    }

    [Fact]
    public void Whether_there_may_be_passwords_from_before_is_known()
    {
        var none = LinuxSecrets.Open(_folder, []);
        Assert.NotNull(none.Problem);
        Assert.False(none.MayHave("otr/key"));
        none.Keep("otr/key", "a");
        Assert.True(none.MayHave("otr/key"));
        Assert.False(none.IsKept("otr/key"));

        var place = new Place("one");
        LinuxSecrets.Open(_folder, [place]).Keep("net/account", "open sesame");
        var locked = LinuxSecrets.Open(_folder, [new Place("one") { IsBroken = true }]);
        Assert.True(locked.MayHave("otr/key"));
        Assert.False(locked.IsKept("net/account"));
        var open = LinuxSecrets.Open(_folder, [place]);
        Assert.Equal((true, true, false), (open.MayHave("net/account"), open.IsKept("net/account"), open.MayHave("otr/key")));
    }

    [Fact]
    public void Passwords_are_kept_encrypted_with_a_key_from_elsewhere()
    {
        var place = new Place("one");
        var secrets = LinuxSecrets.Open(_folder, [new Place("broken") { IsBroken = true }, place]);
        Assert.Null(secrets.Problem);
        secrets.Keep("net/account", "open sesame");
        Assert.Equal("open sesame", secrets.Find("net/account"));
        foreach (var file in Directory.GetFiles(_folder, "*", SearchOption.AllDirectories))
        {
            var bytes = File.ReadAllBytes(file);
            Assert.True(bytes.AsSpan().IndexOf("open sesame"u8) < 0, file);
            Assert.True(bytes.AsSpan().IndexOf(place.Key) < 0, file);
        }

        Assert.Equal("open sesame", LinuxSecrets.Open(_folder, [place]).Find("net/account"));

        // A key for Off-the-Record has any byte in it, each as a character.
        var key = string.Concat(Enumerable.Range(0, 256).Select(i => (char)i));
        secrets.Keep("otr/key", key);
        Assert.Equal(key, LinuxSecrets.Open(_folder, [place]).Find("otr/key"));
    }

    [Fact]
    public void Without_the_key_passwords_are_only_remembered_and_the_user_is_told()
    {
        LinuxSecrets.Open(_folder, [new Place("one")]).Keep("net/account", "open sesame");
        var without = LinuxSecrets.Open(_folder, [new Place("one") { IsBroken = true }]);
        Assert.NotNull(without.Problem);
        Assert.Null(without.Find("net/account"));
        without.Keep("net/account", "another");
        Assert.Equal("another", without.Find("net/account"));

        var nowhere = Directory.CreateDirectory(Path.Combine(_folder, "other")).FullName;
        Assert.NotNull(LinuxSecrets.Open(nowhere, []).Problem);
        Assert.True(LinuxSecrets.Open(nowhere, []).NeedsChoice);
        Assert.Empty(Directory.GetFiles(nowhere));
    }

    /// <summary>That is only said when it is sure, and the file with the passwords stays in either case.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Data_from_another_computer_is_recognized(bool isAnother)
    {
        LinuxSecrets.Open(_folder, [new Place("one")]).Keep("net/account", "open sesame");
        var before = Directory.GetFiles(_folder, "secrets*").Order().Select(File.ReadAllText).ToList();
        Assert.Equal(2, before.Count);
        var there = LinuxSecrets.Open(_folder, [new Place("one") { IsBroken = !isAnother, IsAnother = isAnother }]);
        Assert.Contains(isAnother ? "another one" : "locked or isn't running", there.Problem, StringComparison.Ordinal);
        there.Keep("net/account", "another");
        Assert.Equal(before, Directory.GetFiles(_folder, "secrets*").Order().Select(File.ReadAllText));
    }

    [Fact]
    public void A_keyring_that_does_not_answer_says_nothing_about_the_key()
    {
        Assert.False(KeyringLook.Lacks("key", "cats", null));
        Assert.False(KeyringLook.Lacks("key", "cats", "unix:path=" + Path.Combine(_folder, "bus")));
    }

    [Fact]
    public async Task Only_web_links_are_opened()
    {
        foreach (var other in new[] { "file:///etc/passwd", "--help" })
        {
            Assert.Equal("That link can't be opened", await SystemPrograms.BrowseAsync(other, "true"));
        }
    }

    [Fact]
    public async Task What_comes_of_a_link_is_told()
    {
        const string Link = "https://example.org/a;touch%20b?c=$(d)&e";
        Assert.Null(await SystemPrograms.BrowseAsync(Link, "true"));
        Assert.Equal("No browser opened it", await SystemPrograms.BrowseAsync(Link, "false"));
        Assert.Equal("No program opened it", await SystemPrograms.BrowseAsync("gemini://example.org/", "false"));
        Assert.Contains("isn't installed", await SystemPrograms.BrowseAsync(Link, "no-such-program"), StringComparison.Ordinal);

        // It gets the whole link as one word. A browser that stays open isn't waited for.
        var (program, got) = (Path.Combine(_folder, "browser"), Path.Combine(_folder, "got"));
        await File.WriteAllTextAsync(program, $"#!/bin/sh\nprintf '%s|' \"$@\" >'{got}'\nsleep 2\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Assert.Null(await SystemPrograms.BrowseAsync(Link, program, TimeSpan.FromSeconds(0.5)));
        Assert.Equal(Link + "|", await File.ReadAllTextAsync(got, TestContext.Current.CancellationToken));
    }

    [LinuxTheory]
    [InlineData("DISPLAY=:0", true)]
    [InlineData("WAYLAND_DISPLAY=wayland-0", true)]
    [InlineData("SSH_CONNECTION=1", false)]
    [InlineData("BROWSER=/usr/bin/lynx", false)]
    [InlineData("BROWSER=w3m:/opt/open-there", true)]
    public void A_browser_needs_a_desktop_or_no_terminal(string set, bool hasPlace) =>
        Assert.Equal(hasPlace, SystemPrograms.HasPlaceForBrowser(n => set.Split('=') is [var name, var value] && name == n ? value : null));

    [LinuxTheory]
    [InlineData("DISPLAY=:0", false)]
    [InlineData("WAYLAND_DISPLAY=wayland-0", false)]
    [InlineData("DISPLAY=localhost:10.0 SSH_CONNECTION=1", true)]
    [InlineData("BROWSER=w3m:/opt/open-there", true)]
    public void Over_SSH_the_desktop_where_AppleCat_was_started_is_out_of_reach(string set, bool hasPlace)
    {
        var all = set.Split(' ').Select(s => s.Split('=')).ToDictionary(s => s[0], s => s[1]);
        Assert.Equal(hasPlace, SystemPrograms.HasPlaceForBrowser(all.GetValueOrDefault, isOverSsh: true));
        Assert.True(SystemPrograms.HasPlaceForBrowser(all.GetValueOrDefault, isOverSsh: false));
    }

    [Fact]
    public void Only_a_shell_above_can_wake_what_stopped()
    {
        // 1 started everything, 10 is a shell in a terminal of its own, 20 a script from it, and 30 AppleCat.
        var all = new Dictionary<int, ShellAbove.Links> { [1] = new(0, 1, 1), [10] = new(1, 10, 10), [20] = new(10, 20, 10), [30] = new(20, 20, 10) };
        bool IsThere() => ShellAbove.IsThere(30, p => all.TryGetValue(p, out var links) ? links : null);
        Assert.True(IsThere());

        // ssh -t host applecat-cli: the script leads the session itself.
        all[20] = new(1, 20, 20);
        all[30] = new(20, 20, 20);
        Assert.False(IsThere());
        all.Remove(30);
        Assert.False(IsThere());
    }

    [Theory]
    [InlineData("exec sleep 60", false, true)]
    [InlineData("trap 'exit 0' TERM; sleep 60 & wait", false, false)]
    [InlineData("trap '' TERM; exec sleep 60", false, true)]
    [InlineData("exit 1", true, false)]
    public async Task A_pager_gets_time_to_put_the_terminal_back(string script, bool isOver, bool killed)
    {
        using var pager = Process.Start("/bin/sh", ["-c", script]);
        await Task.Delay(300, TestContext.Current.CancellationToken);
        Assert.Equal(isOver, pager.HasExited);
        Assert.Equal(killed, AppleCat.Terminal.TerminalApp.IsKilled(pager, TimeSpan.FromSeconds(1)));
        Assert.True(pager.HasExited);
    }

    [Theory]
    [InlineData("new", true, false)]
    [InlineData("old", true, true)]
    [InlineData("neither", false, true)]
    [InlineData("outside", false, true)]
    public async Task Copying_in_tmux_gives_the_text_to_tmux_first(string kind, bool copied, bool sent)
    {
        var token = TestContext.Current.CancellationToken;
        var program = Path.Combine(_folder, "tmux");
        var arguments = Path.Combine(_folder, "arguments");
        var got = Path.Combine(_folder, "got");
        var script = $"#!/bin/sh\nprintf '%s|' \"$@\" >>'{arguments}'\ncat >'{got}'\n"
            + (kind == "new" ? "exit 0" : kind == "old" ? "test \"$4\" != -w" : "exit 1");
        await File.WriteAllTextAsync(program, script, token);
        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string? Variable(string name) => name switch
        {
            "TMUX" when kind != "outside" => "/tmp/a socket,42,0",
            "TERM" => kind == "outside" ? "xterm" : "tmux-256color",
            _ => null,
        };
        var can = AppleCat.Terminal.Abilities.Of(Variable, null);
        const string Text = "two lines\nwith é";
        List<string> codes = [];
        var answer = await AppleCat.Terminal.TerminalApp.CopyToTerminalAsync(Text, can, codes.Add, Variable, program);
        Assert.Equal(copied, answer?.Contains("Copied to tmux", StringComparison.Ordinal));
        Assert.Equal(sent ? [can.Copy(Text)] : Array.Empty<string>(), codes);
        if (kind == "outside")
        {
            Assert.False(File.Exists(got));
            return;
        }
        const string First = "-S|/tmp/a socket|load-buffer|-w|-|";
        Assert.Equal(kind == "new" ? First : First + "-S|/tmp/a socket|load-buffer|-|", await File.ReadAllTextAsync(arguments, token));
        Assert.Equal(Text, await File.ReadAllTextAsync(got, token));
    }

    [Fact]
    public async Task Text_is_only_copied_when_the_program_took_it()
    {
        var got = Path.Combine(_folder, "got");
        var text = new string('x', 200_000) + "é";
        Assert.True(await SystemPrograms.CopyAsync(text, "sh", ["-c", $"cat >'{got}'"]));
        Assert.Equal(text, await File.ReadAllTextAsync(got, TestContext.Current.CancellationToken));
        Assert.False(await SystemPrograms.CopyAsync("cats", "sh", ["-c", "cat >/dev/null; exit 1"]));
        Assert.False(await SystemPrograms.CopyAsync("cats", "no-such-program", []));

        // One that never reads doesn't hold anything up.
        Assert.False(await SystemPrograms.CopyAsync(text, "sleep", ["30"], TimeSpan.FromSeconds(0.3)));
    }

    [Fact]
    public void A_link_is_chosen_by_its_number()
    {
        string[] links = ["https://a.example.org", "https://b.example.org"];
        Assert.Equal(links[1], AppleCat.Terminal.TerminalApp.LinkAt(links, "2"));
        Assert.All(["0", "3", "-1", "cats"], n => Assert.Null(AppleCat.Terminal.TerminalApp.LinkAt(links, n)));
    }

    /// <summary>What goes to the programs in this terminal, such as Ctrl+C, isn't for those that were only started from here.</summary>
    [LinuxFact]
    public async Task Other_programs_are_apart_from_this_one()
    {
        var file = Path.Combine(_folder, "session");
        using (var nothing = File.OpenNullHandle())
        {
            SafeFileHandle.CreateAnonymousPipe(out var input, out var output);
            await using var pipe = new FileStream(output, FileAccess.Write);
            using (input)
            {
                using var process = System.Diagnostics.Process.Start(SystemPrograms.Apart(Programs.Find("sh")!, ["-c", "{ cut -d' ' -f1,6 /proc/$$/stat; cat; } >\"$0.new\"; echo lost; mv \"$0.new\" \"$0\"", file], input, nothing));
            }

            await pipe.WriteAsync("cats"u8.ToArray(), TestContext.Current.CancellationToken);
        }

        for (var i = 0; i < 500 && !File.Exists(file); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        var lines = await File.ReadAllLinesAsync(file, TestContext.Current.CancellationToken);
        Assert.Equal("cats", lines[1]);
        Assert.Equal(lines[0].Split(' ')[0], lines[0].Split(' ')[1]);
    }

    private static Alert Reaction(TestApp test, string nick = "ann")
    {
        var where = test.Network.OpenChat(nick);
        test.App.Current = test.Network.Server;
        return new(AlertKind.Reaction, where, new ChatLine(test.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = LineKind.Message, Text = "cats", Sender = nick }, IsSeen: false);
    }

    [Fact]
    public void The_desktop_knows_what_each_notification_is_about() => OneThread.Run(async () =>
    {
        await using var test = new TestApp();
        using var bus = new PrivateBus(_folder);
        await bus.StartAsync();
        using var desktop = new PrivateBus.Service(bus, "org.freedesktop.Notifications");
        await desktop.StartAsync();
        using var notices = new Notifications(bus.Address);
        var alert = Reaction(test);
        await notices.ShowAsync(alert with { Kind = AlertKind.PrivateMessage }, false);

        async Task Show(AlertKind kind, bool failed)
        {
            var line = new ChatLine(test.App.Wording) { Time = DateTimeOffset.UtcNow, Kind = failed ? LineKind.Error : LineKind.Info, Text = "news" };
            await notices.ShowAsync(new(kind, test.Network.Server, line, IsSeen: false), false);
        }

        await Show(AlertKind.Connection, false);
        await Show(AlertKind.Connection, true);
        await Show(AlertKind.Error, true);
        await Show(AlertKind.File, false);
        await Show(AlertKind.File, true);
        await Show(AlertKind.Script, false);
        await notices.TellAsync("AppleCat", "Still running");
        await Show(AlertKind.Mention, false);
        await Show(AlertKind.Message, false);
        await Show(AlertKind.Test, false);
        await Show(AlertKind.Reaction, false);
        await Show(AlertKind.Login, false);
        await Show(AlertKind.Friend, false);
        await Show(AlertKind.Kick, false);
        Assert.Equal(["im.received", "network.connected", "network.disconnected", "network.error", "transfer.complete", "transfer.error", null, null,
            "im.received", "im.received", "im.received", null, null, null, null], desktop.Categories);
    });

    [Fact]
    public void A_new_desktop_does_not_know_the_old_notification_numbers() => OneThread.Run(async () =>
    {
        await using var test = new TestApp();
        using var bus = new PrivateBus(_folder);
        await bus.StartAsync();
        using var notices = new Notifications(bus.Address);
        var alert = Reaction(test);
        using (var first = new PrivateBus.Service(bus, "org.freedesktop.Notifications", "First"))
        {
            await first.StartAsync();
            await notices.ShowAsync(alert, false);
            Assert.Equal("First", notices.Program);
            Assert.Equal(0u, Assert.Single(first.Replaced));
        }

        using var next = new PrivateBus.Service(bus, "org.freedesktop.Notifications", "Next");
        await next.StartAsync();
        await PrivateBus.WaitAsync(() => notices.Program is null);
        await notices.ShowAsync(alert, false);
        Assert.Equal("Next", notices.Program);
        Assert.Equal(0u, Assert.Single(next.Replaced));
    });

    [Fact]
    public void A_dismissed_notification_is_no_longer_replaced() => OneThread.Run(async () =>
    {
        await using var test = new TestApp();
        using var bus = new PrivateBus(_folder);
        await bus.StartAsync();
        using var desktop = new PrivateBus.Service(bus, "org.freedesktop.Notifications");
        await desktop.StartAsync();
        using var notices = new Notifications(bus.Address);
        var alert = Reaction(test);
        var other = Reaction(test, "bob");
        await notices.ShowAsync(alert, false);
        await notices.ShowAsync(other, false);
        var chosen = new TaskCompletionSource<Alert>(TaskCreationOptions.RunContinuationsAsynchronously);
        notices.Chosen += (a, _, _) => chosen.TrySetResult(a);
        desktop.Dismiss();

        // This signal on the same bus comes after the dismissal.
        desktop.Choose(2);
        Assert.Equal(other, await chosen.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        await notices.ShowAsync(alert, false);
        Assert.Equal([0u, 0u, 0u], desktop.Replaced);
    });

    [Fact]
    public void Closing_a_chat_takes_its_notification_away() => OneThread.Run(async () =>
    {
        await using var test = new TestApp();
        using var bus = new PrivateBus(_folder);
        await bus.StartAsync();
        using var desktop = new PrivateBus.Service(bus, "org.freedesktop.Notifications");
        await desktop.StartAsync();
        using var notices = new Notifications(bus.Address);
        var alert = Reaction(test);
        await notices.ShowAsync(alert, false);
        Assert.Equal(0u, Assert.Single(desktop.Replaced));
        Assert.False(alert.IsOver);
        await test.Network.CloseAsync(alert.Conversation);
        Assert.True(alert.IsOver);
        notices.Clean(isActive: false);
        await PrivateBus.WaitAsync(() => !desktop.Closed.IsEmpty);
        Assert.Equal(1u, Assert.Single(desktop.Closed));
    });

    [Fact]
    public void One_notification_without_an_answer_does_not_hold_up_the_rest() => OneThread.Run(async () =>
    {
        await using var test = new TestApp();
        using var bus = new PrivateBus(_folder);
        await bus.StartAsync();
        using var desktop = new PrivateBus.Service(bus, "org.freedesktop.Notifications");
        await desktop.StartAsync();
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        using var notices = new Notifications(bus.Address, clock);
        await notices.LookAsync();
        var alert = Reaction(test);
        var wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        desktop.Delay = wait.Task;
        try
        {
            var first = notices.ShowAsync(alert, false);
            await PrivateBus.WaitAsync(() => !desktop.Replaced.IsEmpty);
            Assert.False(first.IsCompleted);
            desktop.Delay = null;
            var next = notices.ShowAsync(alert, false);
            clock.Advance(TimeSpan.FromSeconds(5));
            await Task.WhenAll(first, next).WaitAsync(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
            Assert.Equal([0u, 0u], desktop.Replaced);
        }
        finally
        {
            wait.TrySetResult();
        }
    });

    [LinuxFact]
    public void Notifications_are_looked_for_again() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        var where = app.Network.Server;
        var alert = new Alert(AlertKind.Mention, where, new ChatLine(app.App.Wording) { Time = DateTimeOffset.UtcNow, Level = Levels.Public, Kind = LineKind.Message, Text = "cats", Sender = "ann" }, IsSeen: false);
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var path = Path.Combine(_folder, "bus");
        using var notifications = new Notifications("unix:path=" + path, clock);
        await notifications.ShowAsync(alert, hasSeveralNetworks: false);

        using var bus = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        bus.Bind(new UnixDomainSocketEndPoint(path));
        bus.Listen();
        await notifications.ShowAsync(alert, hasSeveralNetworks: false);
        Assert.False(bus.Poll(0, SelectMode.SelectRead));

        clock.Advance(TimeSpan.FromMinutes(1));
        var shown = notifications.ShowAsync(alert, hasSeveralNetworks: false);
        (await bus.AcceptAsync(TestContext.Current.CancellationToken)).Dispose();
        await shown;
    });

    [Fact]
    public void A_link_is_not_in_the_way_of_measuring()
    {
        var markup = Markup.Of([new("see <this>", new(Link: "https://example.org/?a>b\"")), new(" & that", new(IsBold: true))]);
        Assert.Contains("<a href", markup, StringComparison.Ordinal);
        Assert.Equal("see &lt;this&gt;<span weight=\"bold\"> &amp; that</span>", Markup.WithoutLinks(markup));
    }

    [Fact]
    public async Task A_program_that_cannot_be_started_leaves_the_link_choice_unknown()
    {
        var file = Path.Combine(_folder, "xdg-mime");
        File.WriteAllText(file, "Not executable");
        Assert.Null(await Registration.AskAsync(file, "query", "default", "x-scheme-handler/irc"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Asking_about_devices_and_links_does_not_wait_for_a_busy_program(bool devices)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var program = Path.Combine(_folder, devices ? "pactl" : "xdg-mime");
        File.WriteAllText(program, "#!/bin/sh\nexec /bin/sleep 10\n");
        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        var started = System.Diagnostics.Stopwatch.StartNew();
        Task ask = devices ? SoundPlayer.AskAsync(program) : Registration.AskAsync(program, "query", "default", "x-scheme-handler/irc");
        var delay = started.Elapsed;
        await ask.WaitAsync(TimeSpan.FromSeconds(7), TestContext.Current.CancellationToken);
        Assert.True(delay < TimeSpan.FromMilliseconds(200), delay.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_headset_can_be_connected_after_the_first_sound(bool empty)
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        var plays = new System.Collections.Concurrent.ConcurrentQueue<string>();
        var reads = 0;
        using var player = new SoundPlayer
        {
            Through = SoundSystem.PulseAudio,
            Device = "Headset",
            Clock = clock,
            List = _ => ++reads > 1 ? [("Headset", "usb")] : empty ? [] : [("Desk", "default")],
            PlayOn = (_, at, _) =>
            {
                plays.Enqueue(at);
                return null;
            },
        };
        var file = Path.Combine(_folder, "sound");
        File.WriteAllText(file, "");
        player.Play(file, 50);
        await player.FinishAsync();
        Assert.Equal("Headset is not connected", player.TakeMissingDevice());
        Assert.Null(player.TakeMissingDevice());
        clock.Advance(TimeSpan.FromSeconds(4));
        player.Play(file, 50);
        await player.FinishAsync();
        Assert.Equal(1, reads);
        Assert.Null(player.TakeMissingDevice());
        clock.Advance(TimeSpan.FromSeconds(1));
        player.Play(file, 50);
        await player.FinishAsync();
        Assert.Equal(["", "", "usb"], plays);
        Assert.Null(player.TakeMissingDevice());
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task Switching_between_PulseAudio_and_PipeWire_keeps_the_same_headset()
    {
        var plays = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var player = new SoundPlayer
        {
            Through = SoundSystem.PulseAudio,
            Device = "Headset",
            Clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(),
            List = _ => [("Headset", "usb")],
            PlayOn = (_, at, _) =>
            {
                plays.Enqueue(at);
                return null;
            },
        };
        var file = Path.Combine(_folder, "sound");
        File.WriteAllText(file, "");
        player.Play(file, 50);
        await player.FinishAsync();
        player.Through = SoundSystem.PipeWire;
        player.Play(file, 50);
        await player.FinishAsync();
        Assert.Equal(["usb", "usb"], plays);
        Assert.Null(player.TakeMissingDevice());
    }

    [Fact]
    public async Task AppleCats_sound_plays_when_the_users_file_cannot()
    {
        var own = Path.Combine(_folder, "broken.wav");
        File.WriteAllText(own, "no sound");
        var plays = new System.Collections.Concurrent.ConcurrentQueue<string>();
        using var player = new SoundPlayer
        {
            Through = SoundSystem.Alsa,
            PlayOn = (file, _, _) =>
            {
                plays.Enqueue(file);
                return file == own ? "it can't be read" : null;
            },
        };
        player.Play(SoundEvent.Mention, new Dictionary<SoundEvent, string> { [SoundEvent.Mention] = own }, 50);
        await player.FinishAsync();
        Assert.Equal([own, SoundPlayer.FileOf(SoundEvent.Mention)], plays);
    }

    [Fact]
    public async Task A_mention_ends_the_oldest_of_too_many_sounds()
    {
        var song = Path.Combine(_folder, "song");
        File.WriteAllText(song, "");
        List<(string File, bool IsEnded)> plays = [];
        using var player = new SoundPlayer
        {
            Through = SoundSystem.Alsa,
            PlayOn = (file, _, stop) =>
            {
                int at;
                lock (plays)
                {
                    at = plays.Count;
                    plays.Add((file, false));
                }

                stop.WaitHandle.WaitOne();
                lock (plays)
                {
                    plays[at] = (file, true);
                }

                return null;
            },
        };

        async Task Until(Func<bool> isSo)
        {
            for (var tries = 0; tries < 500; tries++)
            {
                lock (plays)
                {
                    if (isSo())
                    {
                        return;
                    }
                }

                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            Assert.Fail($"{plays.Count} sounds");
        }

        // As many as sound_flood_together can be.
        for (var count = 1; count <= 20; count++)
        {
            player.Play(song, 50);
            await Until(() => plays.Count == count);
        }

        player.Play(SoundEvent.Message, new Dictionary<SoundEvent, string>(), 50);
        player.Play(SoundEvent.Mention, new Dictionary<SoundEvent, string>(), 50);
        await Until(() => plays.Count == 21 && plays[0].IsEnded);
        Assert.Equal(SoundPlayer.FileOf(SoundEvent.Mention), plays[20].File);
        Assert.Single(plays, p => p.IsEnded);
    }

    [Fact]
    public void A_sound_is_played_as_loud_as_asked()
    {
        Assert.SkipUnless(Sox.Problem is null && File.Exists("/usr/share/alsa/alsa.conf"), "libsox or ALSA isn't here");
        short[] Played(double strength, bool isStopped = false)
        {
            var into = Path.Combine(_folder, "played.raw");
            File.Delete(into);
            Assert.Null(Sox.Play(SoundPlayer.FileOf(SoundEvent.Mention), strength, "alsa", $"file:'{into}',raw", new(isStopped)));
            return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(into)).ToArray();
        }

        // What the file has after its header is one channel of 16 bits.
        var samples = (new FileInfo(SoundPlayer.FileOf(SoundEvent.Mention)).Length - 44) / 2;
        var (loud, soft) = (Played(1), Played(0.25));
        Assert.True(loud.Length >= samples, $"{loud.Length} of {samples}");
        Assert.InRange(soft.Max(s => (double)Math.Abs((int)s)) / loud.Max(s => (double)Math.Abs((int)s)), 0.24, 0.26);
        Assert.True(Played(1, isStopped: true).Length < samples);
    }

    [Theory]
    [InlineData("wav")]
    [InlineData("mp3")]
    [InlineData("flac")]
    [InlineData("ogg")]
    [InlineData("opus")]
    public void Every_kind_of_sound_that_can_be_added_is_played(string kind)
    {
        Assert.SkipUnless(Sox.Problem is null && File.Exists("/usr/share/alsa/alsa.conf"), "libsox or ALSA isn't here");
        Assert.Contains(kind, OwnSounds.Kinds);
        var (file, into) = (Path.Combine(AppContext.BaseDirectory, "SoundFiles", "beep." + kind), Path.Combine(_folder, kind + ".raw"));
        Assert.Null(Sox.WhyNot(file));
        Assert.Null(Sox.Play(file, 1, "alsa", $"file:'{into}',raw", TestContext.Current.CancellationToken));
        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(into)).ToArray();

        // A tone of 660 a second, for 0.4 seconds. Some kinds have a little silence around it.
        Assert.InRange(samples.Zip(samples.Skip(1)).Count(p => p.First < -300 && p.Second >= -300), 250, 290);
    }

    [Theory]
    [InlineData("Unable to load. libebur128.so.1: cannot open shared object file: No such file or directory", "libebur128.so.1")]
    [InlineData("/usr/lib/libsox_ng.so.3: cannot open shared object file\nlibsox_ng.so.3.so: cannot open shared object file", null)]
    public void What_libsox_needs_is_named(string said, string? expected) => Assert.Equal(expected, Sox.MissingIn(said, "libsox_ng.so.3"));

    [Fact]
    public void What_cant_be_played_is_told()
    {
        Assert.SkipUnless(Sox.Problem is null, "libsox isn't here");
        Alsa.BeQuiet();
        var driver = OperatingSystem.IsMacOS() ? "coreaudio" : "alsa";
        if (!OperatingSystem.IsMacOS())
        {
            Assert.Contains("no_such_device", Sox.Play(SoundPlayer.FileOf(SoundEvent.Message), 1, "alsa", "no_such_device", TestContext.Current.CancellationToken), StringComparison.Ordinal);
        }

        Assert.NotNull(Sox.Play(SoundPlayer.FileOf(SoundEvent.Message), 1, "no_such_driver", "", TestContext.Current.CancellationToken));
        var file = Path.Combine(_folder, "text.wav");
        File.WriteAllText(file, "not a sound");
        Assert.NotNull(Sox.Play(file, 1, driver, "null", TestContext.Current.CancellationToken));
        Assert.NotNull(Sox.WhyNot(file));
        var other = Path.Combine(_folder, "sound.nothing");
        File.WriteAllText(other, "not a sound");
        Assert.Equal(!OperatingSystem.IsMacOS(), Sox.WhyNot(other)!.Contains("libsox-fmt-all", StringComparison.Ordinal));
    }

    [Fact]
    public void The_message_bus_is_found_at_its_usual_place_when_nothing_says_where_it_is()
    {
        Assert.Null(SessionBus.Find(null, _folder, "/nonexistent"));
        File.WriteAllText(Path.Combine(_folder, "bus"), "");
        Assert.Equal("unix:path=" + Path.Combine(_folder, "bus"), SessionBus.Find("", _folder, "/nonexistent"));
        Assert.Equal("unix:path=" + Path.Combine(_folder, "bus"), SessionBus.Find(null, "", _folder));
        Assert.Equal("unix:path=/told", SessionBus.Find("unix:path=/told", _folder, _folder));
    }

    [Fact]
    public async Task Without_a_desktop_nothing_breaks()
    {
        using var orca = new Orca("unix:path=/nonexistent");
        await orca.WatchAsync();
        Assert.False(orca.IsThere);
        Assert.False(orca.Say("hello"));
    }

    [Fact]
    public async Task Without_a_desktop_that_tells_only_AppleCat_counts_for_being_idle()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        using var idle = new IdleTime("unix:path=/nonexistent", usesX: false, clock);
        await idle.TickAsync();
        clock.Advance(TimeSpan.FromMinutes(3));
        await idle.TickAsync();
        Assert.Equal(TimeSpan.FromMinutes(3), idle.Now);
        idle.Used();
        Assert.Equal(TimeSpan.Zero, idle.Now);
    }

    private sealed class Place(string name) : IKeyPlace
    {
        public bool IsBroken { get; init; }

        /// <summary>It works, and was never given the key.</summary>
        public bool IsAnother { get; init; }

        public byte[] Key { get; private set; } = [];

        public string Name => name;

        public string? Keep(byte[] key)
        {
            Key = [.. key];
            return IsBroken ? null : Convert.ToHexString(SHA256.HashData(key))[..8];
        }

        public bool Lacks(string where) => IsAnother;

        public byte[]? Find(string where) => IsBroken || IsAnother || where != Convert.ToHexString(SHA256.HashData(Key))[..8] ? null : Key;
    }
}
