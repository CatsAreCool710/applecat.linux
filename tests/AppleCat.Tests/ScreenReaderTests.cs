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

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Linux;
using AppleCat.Terminal;
using Microsoft.Extensions.Time.Testing;

namespace AppleCat.Tests;

/// <summary>What is spoken through a screen reader, and when the terminal is out of sight.</summary>
public sealed class ScreenReaderTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;
    private readonly FakeTimeProvider _clock = new();

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void The_fallback_voice_is_off_until_it_is_turned_on()
    {
        var p = new Preferences();
        Assert.Null(TerminalOptions.ScreenReader.Write(p, "on"));
        var voice = Options.Program.Single(o => o.Name is "speech_fallback_voice");
        Assert.Equal("off", voice.Read(p));
        Assert.Null(voice.Write(p, "on"));
        Assert.True(p.UsesWindowsVoice);
        Assert.Equal("speech_fallback_voice is on or off", voice.Write(p, "maybe"));
    }

    [Fact]
    public async Task Fenrir_gets_one_command_for_each_connection()
    {
        using var stand = new StandIn(_folder);
        using var fenrir = new Fenrir(_folder, "", _clock);
        Assert.False(fenrir.Say("too early", interrupts: false));
        await fenrir.TickAsync();
        Assert.True(fenrir.Say("ann: hello\nand é", interrupts: false));
        Assert.True(fenrir.Say("bob: hi!", interrupts: false));
        Assert.Equal("command say ann: hello. and é\n", stand.Next());
        Assert.Equal("command say bob: hi!\n", stand.Next());

        // An answer to what the user does is heard at once.
        fenrir.Say("now", interrupts: true);
        Assert.Equal("command interrupt\n", stand.Next());
        Assert.Equal("command say now\n", stand.Next());
        fenrir.Silence();
        Assert.Equal("command interrupt\n", stand.Next());
        Assert.Null(stand.Next(isWaiting: false));
    }

    [Fact]
    public async Task Fenrir_remembers_what_is_meant_for_the_user()
    {
        using var stand = new StandIn(_folder);
        using var readers = new ScreenReaders(fenrir: new Fenrir(_folder, "", _clock)) { Through = SpeechThrough.Fenrir };
        await readers.TickAsync();
        static ChatLine Line(Levels level, bool isMention = false, bool isOwn = false, bool isEncrypted = false) =>
            new(new Wording(static () => new Preferences())) { Time = DateTimeOffset.UnixEpoch, Kind = LineKind.Message, Level = level, Sender = "ann", Text = "hello", IsMention = isMention, IsOwn = isOwn, IsEncrypted = isEncrypted };
        void Expect(string verb, ChatLine? line, bool interrupts = false)
        {
            Assert.True(readers.Say("hello", interrupts, line));
            if (interrupts)
            {
                Assert.Equal("command interrupt\n", stand.Next());
            }

            Assert.Equal($"command {verb} hello\n", stand.Next());
        }

        var chat = Line(Levels.Msgs);
        Expect("notify", chat);
        Expect("notify", Line(Levels.Public, isMention: true));
        Expect("say", Line(Levels.Public));
        Expect("say", Line(Levels.Msgs, isOwn: true));
        Expect("say", Line(Levels.Msgs, isEncrypted: true));
        Expect("say", null);

        // One that is only read again isn't new.
        Expect("say", chat, interrupts: true);

        // What Fenrir reads by itself is only kept when the user wants to hear it twice.
        readers.Keep("hello", chat);
        Assert.Null(stand.Next(isWaiting: false));
        readers.Notifies = FenrirNotifications.Always;
        readers.Keep("hello", chat);
        Assert.Equal("command notify hello\n", stand.Next());

        // One that was told it already isn't kept a second time, and the next one is.
        Expect("notify", chat);
        readers.Keep("hello", chat);
        Assert.Null(stand.Next(isWaiting: false));
        readers.Keep("hello", Line(Levels.Msgs));
        Assert.Equal("command notify hello\n", stand.Next());
        readers.Through = SpeechThrough.None;
        readers.Keep("hello", Line(Levels.Msgs));
        Assert.Null(stand.Next(isWaiting: false));
        readers.Through = SpeechThrough.Fenrir;
        readers.Notifies = FenrirNotifications.Off;
        readers.Keep("hello", Line(Levels.Msgs));
        Expect("say", chat);
    }

    /// <summary>With speech in the background off, nothing got there, not even with always.</summary>
    [Fact]
    public void Fenrir_remembers_what_is_not_spoken() => OneThread.Run(async () =>
    {
        using var stand = new StandIn(_folder);
        using var readers = new ScreenReaders(fenrir: new Fenrir(_folder, "", _clock)) { Through = SpeechThrough.Fenrir, Notifies = FenrirNotifications.Always };
        await readers.TickAsync();
        using var server = new ScriptedServer();
        await using var app = new TestApp(server.Config()) { Server = server };
        _ = app.Network.ConnectAsync();
        await server.Accept();
        await app.Until(() => app.Network.IsConnected, "it is connected");
        app.App.Alerted += readers.Keep;
        app.App.Preferences.SpeaksInBackground = false;
        app.App.IsActive = false;
        await server.Send(":ann!a@host PRIVMSG me :are you there?");
        Assert.Equal("command notify ann: are you there?\n", await Task.Run(() => stand.Next()));
    });

    [Fact]
    public async Task Text_goes_on_the_clipboard_of_Fenrir_with_its_lines()
    {
        using var stand = new StandIn(_folder);
        using var fenrir = new Fenrir(_folder, "", _clock);
        Assert.False(await fenrir.CopyAsync("too early"));
        await fenrir.TickAsync();
        Assert.True(await fenrir.CopyAsync("one\ntwo"));
        Assert.Equal("command clipboard one\ntwo\n", stand.Next());
        Assert.False(await fenrir.CopyAsync(new string('x', 9000)));
        stand.Answer = "Command remote control is disabled\n";
        Assert.False(await fenrir.CopyAsync("three"));
    }

    [Fact]
    public async Task In_GNU_Screen_Fenrir_finds_the_reader_itself()
    {
        using var main = new StandIn(_folder, "fenrirscreenreader-daemon.sock") { Lists = Path.Combine(_folder, "fenrirscreenreader-12.sock") };
        using var its = new StandIn(_folder);
        using var fenrir = new Fenrir(_folder, "", _clock, isInScreen: true);
        await fenrir.TickAsync();
        fenrir.Say("one", interrupts: false);
        Assert.Equal("command say one\n", main.Next());
        Assert.Null(its.Next(isWaiting: false));

        // It is attached nowhere.
        main.Answer = "Remote routing failed: no reader\n";
        fenrir.Say("two", interrupts: false);
        Assert.Equal("command say two\n", its.Next());
        Assert.True(fenrir.IsThere);
    }

    [Fact]
    public async Task Fenrir_can_refuse_for_a_while()
    {
        using var stand = new StandIn(_folder);
        using var fenrir = new Fenrir(_folder, "", _clock);
        await fenrir.TickAsync();
        stand.Answer = "Remote control is not permitted for this session\n";
        fenrir.Say("one", interrupts: false);
        Assert.NotNull(stand.Next());
        Assert.True(SpinWait.SpinUntil(() => !fenrir.IsThere, 5000));
        Assert.False(fenrir.Say("two", interrupts: false));
        stand.Answer = "";
        _clock.Advance(TimeSpan.FromSeconds(11));
        Assert.True(fenrir.Say("three", interrupts: false));
        Assert.Equal("command say three\n", stand.Next());
    }

    [Theory]
    [InlineData("", "/tmp/fenrirscreenreader-12.sock")]
    [InlineData("77", "/tmp/fenrirscreenreader-34.sock")]
    [InlineData("78", "/tmp/fenrirscreenreader-12.sock")]
    public void The_reader_of_this_window_or_of_the_console_is_chosen(string window, string socket) => Assert.Equal(socket, Fenrir.Choose(
        "pid=34 ppid=1 screen=ptyDriver keyboard=x11Driver main_socket=no x11_window_id=77 sockets=/tmp/fenrirscreenreader-34.sock\n"
        + "pid=12 ppid=1 screen=vcsaDriver keyboard=evdevDriver main_socket=yes x11_window_id= sockets=/tmp/fenrirscreenreader-daemon.sock, /tmp/fenrirscreenreader-12.sock", window));

    [Fact]
    public void Other_answers_choose_nothing()
    {
        Assert.Null(Fenrir.Choose("", ""));
        Assert.Null(Fenrir.Choose("Unknown command", ""));
        Assert.Null(Fenrir.Choose("pid=34 ppid=1 screen=ptyDriver keyboard=x main_socket=no x11_window_id=77 sockets=/tmp/fenrirscreenreader-34.sock", "78"));
    }

    [Fact]
    public void Nothing_is_lost_of_a_long_text()
    {
        var text = string.Join(' ', Enumerable.Range(0, 3000).Select(n => $"wörd{n}"));
        var parts = Fenrir.Parts(text).ToList();
        Assert.True(parts.Count > 1);
        Assert.All(parts, p => Assert.True(Encoding.UTF8.GetByteCount(p) <= 8000));
        Assert.Equal(text, string.Join(' ', parts));
        Assert.Equal(new string('x', 9000), string.Concat(Fenrir.Parts(new string('x', 9000))));
        Assert.Empty(Fenrir.Parts(" \n\e "));
    }

    [Fact]
    public async Task A_socket_that_was_left_behind_takes_nothing()
    {
        File.WriteAllText(Path.Combine(_folder, "fenrirscreenreader-daemon.sock"), "");
        using var fenrir = new Fenrir(_folder, "", _clock);
        await fenrir.TickAsync();
        Assert.False(fenrir.IsThere);

        fenrir.Place = Path.Combine(_folder, "own.sock");
        using (var stand = new StandIn(_folder, "own.sock"))
        {
            await fenrir.TickAsync();
            Assert.True(fenrir.Say("hello", interrupts: false));
            Assert.Equal("command say hello\n", stand.Next());
        }

        // It ended.
        fenrir.Say("anyone", interrupts: false);
        Assert.True(SpinWait.SpinUntil(() => !fenrir.IsThere, 5000));
    }

    [Fact]
    public async Task The_user_chooses_what_speaks()
    {
        using var stand = new StandIn(_folder);
        using var readers = new ScreenReaders(true, new Orca("unix:path=/nonexistent"), new Fenrir(_folder, "", _clock), new Seat(Path.Combine(_folder, "active"), "unix:path=/nonexistent"));
        await readers.TickAsync();
        Assert.True(readers.IsThere);
        Assert.False(readers.IsOfDesktop);
        Assert.False(readers.IsOrca);
        Assert.True(readers.Say("one", interrupts: false));
        Assert.Equal("command say one\n", stand.Next());
        foreach (var other in new[] { SpeechThrough.None, SpeechThrough.Orca, SpeechThrough.Cthulhu })
        {
            readers.Through = other;
            Assert.False(readers.IsThere);
            Assert.False(readers.Say("two", interrupts: true));
        }

        readers.Through = SpeechThrough.Fenrir;
        Assert.True(readers.Say("three", interrupts: true));
    }

    [Fact]
    public void The_settings_of_Linux_are_used()
    {
        var its = new Preferences();
        using var readers = new ScreenReaders();
        using var player = new SoundPlayer();
        foreach (var (setting, value) in LinuxSettings.All.Zip(["fenrir", "/run/own.sock", "always", "alsa"]))
        {
            Assert.Null(setting.Write(its, value));
        }

        readers.Use(its);
        player.Use(its);
        Assert.Equal((SpeechThrough.Fenrir, "/run/own.sock", FenrirNotifications.Always, SoundSystem.Alsa), (readers.Through, readers.FenrirPlace, readers.Notifies, player.Through));

        // From a file, anything can come.
        its.OfSystem["speech_through"] = "7";
        its.OfSystem["sound_system"] = "gramophone";
        readers.Use(its);
        player.Use(its);
        Assert.Equal((SpeechThrough.Auto, SoundSystem.Auto), (readers.Through, player.Through));
    }

    [Fact]
    public void The_console_in_front_is_known()
    {
        var active = Path.Combine(_folder, "active");
        using var seat = new Seat(active, "unix:path=/nonexistent");
        Assert.Equal(0, seat.Front);
        File.WriteAllText(active, "tty3\n");
        Assert.Equal(3, seat.Front);
        Assert.Equal(12, Seat.NumberOf("/dev/tty12"));
        Assert.Equal(0, Seat.NumberOf("/dev/pts/3"));
        Assert.Equal(0, Seat.NumberOf("/dev/ttyS0"));
        Assert.Equal(0, Seat.NumberOf(null));
    }

    [Theory]
    [InlineData("1 1 1 0 1\n/dev/tty2\n", true, "/dev/tty2")]
    [InlineData("0 0 1 0 1\n/dev/tty2\n", false, "/dev/tty2")]
    [InlineData("0 1 0 0 1\n", false, "")]
    [InlineData("1 1 1 1 0\n/dev/pts/1\n", false, "/dev/pts/1")]
    [InlineData(" 1 1 0 1\n/dev/pts/1\n", true, "/dev/pts/1")]
    [InlineData(" 1 0 0 1\n", false, "")]
    [InlineData("something else\n", true, "")]
    public void What_tmux_says_is_read(string answer, bool isShown, string terminals)
    {
        var shown = Sight.ReadTmux(answer);
        Assert.Equal(isShown, shown.Is);
        Assert.Equal(terminals, string.Join(' ', shown.Terminals));
    }

    [Theory]
    [InlineData("1t", true)]
    [InlineData("2t", false)]
    [InlineData("11;rgb:0000/0000/0000", null)]
    public void What_GNU_Screen_says_is_read(string answer, bool? isShown)
    {
        Assert.Equal(isShown, Sight.ReadScreen(answer));

        // It is no key, wherever it comes.
        var input = new Input();
        var (answers, keys) = (new List<string>(), 0);
        input.Answered += answers.Add;
        input.Key += (_, _) => keys++;
        input.Add("a\e[2tb"u8);
        Assert.Equal((2, "2t"), (keys, Assert.Single(answers)));
    }

    /// <summary>Takes and answers what is sent to a socket, as Fenrir does.</summary>
    private sealed class StandIn : IDisposable
    {
        private readonly Socket _socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        private readonly BlockingCollection<string> _got = [];
        private readonly string _path;

        public StandIn(string folder, string name = "fenrirscreenreader-12.sock")
        {
            _path = Path.Combine(folder, name);
            _socket.Bind(new UnixDomainSocketEndPoint(_path));
            _socket.Listen();
            _ = ListenAsync();
        }

        public volatile string Answer = "";

        /// <summary>The socket that it names when it is asked who is there.</summary>
        public string? Lists { get; init; }

        public string? Next(bool isWaiting = true) => _got.TryTake(out var text, isWaiting ? 5000 : 100) ? text : null;

        public void Dispose() => _socket.Dispose();

        private async Task ListenAsync()
        {
            try
            {
                while (true)
                {
                    using var one = await _socket.AcceptAsync();
                    var buffer = new byte[8129];
                    var text = Encoding.UTF8.GetString(buffer, 0, await one.ReceiveAsync(buffer));
                    if (text == "ls\n")
                    {
                        await one.SendAsync(Encoding.UTF8.GetBytes($"pid=12 ppid=1 screen=vcsaDriver keyboard=evdevDriver main_socket=no x11_window_id= sockets={Lists ?? _path}\n"));
                        continue;
                    }

                    if (Answer.Length > 0)
                    {
                        await one.SendAsync(Encoding.UTF8.GetBytes(Answer));
                    }

                    _got.Add(text);
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                // It has ended.
            }
        }
    }
}
