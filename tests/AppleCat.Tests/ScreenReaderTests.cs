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

    [Theory]
    [InlineData("org.gnome.Orca.Service", false)]
    [InlineData("org.stormux.Cthulhu.Service", true)]
    public void A_screen_reader_can_come_back_with_the_desktop(string name, bool startsLater) => OneThread.Run(async () =>
    {
        using var bus = new PrivateBus(_folder);
        using var desktop = new Orca(bus.Address, _clock);
        using var readers = new ScreenReaders(false, desktop, new Fenrir(_folder, "", _clock), new Seat(Path.Combine(_folder, "active"), "unix:path=/nonexistent"));
        if (startsLater)
        {
            await readers.WatchAsync();
            Assert.False(desktop.IsThere);
        }

        await bus.StartAsync();
        using (var first = new PrivateBus.Service(bus, name))
        {
            await first.StartAsync();
            if (startsLater)
            {
                await readers.TickAsync();
                Assert.False(desktop.IsThere);
                _clock.Advance(TimeSpan.FromMinutes(1));
                await readers.TickAsync();
            }
            else
            {
                await readers.WatchAsync();
            }

            Assert.True(desktop.Say("first"));
            await PrivateBus.WaitAsync(() => first.Heard.TryPeek(out var text) && text == "first");
            bus.Stop();
            await PrivateBus.WaitAsync(() => !desktop.IsThere);
        }

        await bus.StartAsync();
        using var next = new PrivateBus.Service(bus, name);
        await next.StartAsync();
        _clock.Advance(TimeSpan.FromMinutes(1));
        await readers.TickAsync();
        Assert.True(desktop.Say("second"));
        await PrivateBus.WaitAsync(() => next.Heard.TryPeek(out var text) && text == "second");
    });

    private sealed class Voice : SystemVoice.IVoice
    {
        public int Opened;
        public bool IsReady { get; set; }
        public bool IsLost { get; set; }
        public Task? Delay { get; set; }
        public Task? HoldsCancel { get; init; }
        public TaskCompletionSource Canceling { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Closed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ConcurrentQueue<string> Said { get; } = [];
        public ConcurrentQueue<string> Tried { get; } = [];
        public TaskCompletionSource Reading { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public nint Open(string name, int speed, int volume, int pitch)
        {
            Interlocked.Increment(ref Opened);
            return IsReady ? 1 : 0;
        }

        public bool Say(nint connection, string text)
        {
            var delay = Delay;
            Tried.Enqueue(text);
            delay?.GetAwaiter().GetResult();
            if (IsLost)
            {
                IsLost = false;
                return false;
            }

            Said.Enqueue(text);
            return true;
        }

        public IReadOnlyList<string> Names(nint connection)
        {
            var delay = Delay;
            Reading.TrySetResult();
            delay?.GetAwaiter().GetResult();
            return ["Anna"];
        }

        public void Cancel(nint connection)
        {
            Canceling.TrySetResult();
            HoldsCancel?.GetAwaiter().GetResult();
        }

        public void Close(nint connection) => Closed.TrySetResult();
    }

    [Fact]
    public async Task The_fallback_voice_can_start_after_AppleCat()
    {
        var service = new Voice();
        using var voice = new SystemVoice(service, _clock);
        voice.Say("first", false);
        Assert.Empty(await voice.NamesAsync());
        Assert.Equal(1, service.Opened);
        service.IsReady = true;
        _clock.Advance(TimeSpan.FromSeconds(29));
        voice.Say("too soon", false);
        Assert.Empty(await voice.NamesAsync());
        Assert.Equal(1, service.Opened);
        _clock.Advance(TimeSpan.FromSeconds(1));
        voice.Say("now", false);
        Assert.Equal(["Anna"], await voice.NamesAsync());
        Assert.Equal(["now"], service.Said);
    }

    [Fact]
    public async Task A_changed_voice_can_try_again_at_once()
    {
        var service = new Voice();
        using var voice = new SystemVoice(service, _clock);
        Assert.Empty(await voice.NamesAsync());
        service.IsReady = true;
        voice.Use("Anna", 50, 100, 50);
        Assert.Equal(["Anna"], await voice.NamesAsync());
    }

    [Fact]
    public async Task The_voice_repeats_only_the_sentence_the_service_lost()
    {
        var service = new Voice { IsReady = true, IsLost = true };
        using var voice = new SystemVoice(service, _clock);
        voice.Say("first", false);
        voice.Say("second", false);
        Assert.Equal(["Anna"], await voice.NamesAsync());
        Assert.Equal(2, service.Opened);
        Assert.Equal(["first", "first", "second"], service.Tried);
        Assert.Equal(["first", "second"], service.Said);
    }

    [Fact]
    public async Task Interrupting_drops_what_is_still_waiting_for_the_voice()
    {
        var wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new Voice { IsReady = true, Delay = wait.Task };
        using var voice = new SystemVoice(service, _clock);
        try
        {
            var sent = Task.Run(() => voice.Say("in progress", false), TestContext.Current.CancellationToken);
            await PrivateBus.WaitAsync(() => !service.Tried.IsEmpty);
            Assert.True(await sent.WaitAsync(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken));
            voice.Say("waiting", false);
            voice.Say("instead", true);
        }
        finally
        {
            wait.TrySetResult();
        }

        Assert.Equal(["Anna"], await voice.NamesAsync());
        Assert.Equal(["in progress", "instead"], service.Said);
    }

    [Fact]
    public async Task Voice_names_and_later_speech_do_not_wait_for_a_stuck_service()
    {
        var wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new Voice { IsReady = true, Delay = wait.Task };
        using var voice = new SystemVoice(service, _clock);
        var limit = TimeSpan.FromSeconds(2);
        var stop = TestContext.Current.CancellationToken;
        try
        {
            var names = Task.Run(voice.NamesAsync, stop);
            await service.Reading.Task.WaitAsync(limit, stop);
            _clock.Advance(TimeSpan.FromSeconds(3));
            Assert.Empty(await names.WaitAsync(limit, stop));
            _clock.Advance(TimeSpan.FromSeconds(2));
            Assert.False(voice.Say("too soon", false));
            service.Delay = null;
            _clock.Advance(TimeSpan.FromSeconds(30));
            voice.Say("again", false);
            Assert.Equal(["Anna"], await voice.NamesAsync().WaitAsync(limit, stop));
            Assert.Equal(["again"], service.Said);
        }
        finally
        {
            wait.TrySetResult();
        }
    }

    [Fact]
    public async Task A_stuck_voice_does_not_start_an_old_sentence_when_it_wakes_up()
    {
        var wait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var service = new Voice { IsReady = true, HoldsCancel = wait.Task };
        using var voice = new SystemVoice(service, _clock);
        var stop = TestContext.Current.CancellationToken;
        try
        {
            voice.Say("old", true);
            await service.Canceling.Task.WaitAsync(TimeSpan.FromSeconds(2), stop);
            _clock.Advance(TimeSpan.FromSeconds(5));
            _clock.Advance(TimeSpan.FromSeconds(30));
            Assert.Equal(["Anna"], await voice.NamesAsync().WaitAsync(TimeSpan.FromSeconds(2), stop));
        }
        finally
        {
            wait.TrySetResult();
        }

        await service.Closed.Task.WaitAsync(TimeSpan.FromSeconds(2), stop);
        Assert.Empty(service.Tried);
    }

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

    [LinuxFact]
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

    [LinuxFact]
    public async Task Text_goes_on_the_clipboard_of_Fenrir_as_one_command_with_its_lines()
    {
        using var stand = new StandIn(_folder);
        using var fenrir = new Fenrir(_folder, "", _clock);
        Assert.False(await fenrir.CopyAsync("too early"));
        await fenrir.TickAsync();
        foreach (var end in new[] { "\n", "\r\n", "\r", "\f", "\u0085", "\u2028" })
        {
            Assert.True(await fenrir.CopyAsync($"one{end}command say two{end}"));
            Assert.Equal("command clipboard one\ncommand say two\n", stand.Next());
        }

        Assert.True(await fenrir.CopyAsync("one\v\u001Etwo\tthree"));
        Assert.Equal("command clipboard onetwo\tthree\n", stand.Next());
        Assert.False(await fenrir.CopyAsync(new string('x', 9000)));
        stand.Answer = "Command remote control is disabled\n";
        Assert.False(await fenrir.CopyAsync("three"));
    }

    [LinuxFact]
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

    [LinuxFact]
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

    [LinuxFact]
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

    [LinuxFact]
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
        foreach (var (setting, value) in new[] { LinuxSettings.Speech, LinuxSettings.Behind, LinuxSettings.FenrirSocket, LinuxSettings.Sounds }.Zip(["fenrir", "voice", "/run/own.sock", "alsa"]))
        {
            Assert.Null(setting.Write(its, value));
        }

        readers.Use(its);
        player.Use(its);
        Assert.Equal((SpeechThrough.Fenrir, SpeechBehind.Voice, "/run/own.sock", SoundSystem.Alsa), (readers.Through, readers.Behind, readers.FenrirPlace, player.Through));

        // From a file, anything can come.
        its.OfSystem["speech_through"] = "7";
        its.OfSystem["sound_system"] = "gramophone";
        readers.Use(its);
        player.Use(its);
        Assert.Equal((SpeechThrough.Auto, SoundSystem.Auto), (readers.Through, player.Through));
    }

    [LinuxTheory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Choosing_silence_elsewhere_leaves_the_voice_here(bool hasReader, bool enabled)
    {
        using var stand = hasReader ? new StandIn(_folder) : null;
        using var readers = new ScreenReaders(true, new Orca("unix:path=/nonexistent"), new Fenrir(_folder, "", _clock), new Seat(Path.Combine(_folder, "active"), "unix:path=/nonexistent"));
        await readers.TickAsync();
        Assert.Equal(hasReader, readers.IsThere);
        foreach (var place in Enum.GetValues<Linux.Place>())
        {
            readers.LookFrom(place);
            foreach (var behind in Enum.GetValues<SpeechBehind>())
            {
                readers.Behind = behind;
                var here = place == Linux.Place.Here;
                var silent = !here && behind == SpeechBehind.None;
                var voice = !here && behind == SpeechBehind.Voice;
                Assert.Equal(silent, readers.IsSilent);
                Assert.Equal(!silent && (voice || (enabled && !readers.IsThere)), readers.UsesVoice(enabled, isTerminal: true));
                // The desktop asks only if a reader did not take the text.
                Assert.Equal(!silent && (voice || enabled), readers.UsesVoice(enabled, isTerminal: false));
                Assert.Equal(!silent && !voice, readers.Announces);
            }
        }
    }

    [LinuxTheory]
    [InlineData(false, false, false, false, false)]
    [InlineData(false, false, false, true, true)]
    [InlineData(false, false, true, false, true)]
    [InlineData(false, true, false, false, true)]
    [InlineData(true, false, false, true, false)]
    public async Task What_takes_text_needs_no_message_on_the_screen_again(bool hasFenrir, bool isOverSsh, bool hasVoiceOver, bool saidSo, bool again)
    {
        using var stand = hasFenrir ? new StandIn(_folder) : null;
        using var readers = new ScreenReaders(true, new Orca("unix:path=/nonexistent"), new Fenrir(_folder, "", _clock), new Seat(Path.Combine(_folder, "active"), "unix:path=/nonexistent"));
        await readers.TickAsync();
        (readers.IsOverSsh, readers.HasVoiceOver) = (isOverSsh, hasVoiceOver);
        Assert.Equal(again, readers.ReadsOnlyScreen(saidSo));

        // One that gets nothing from AppleCat reads the screen all the same.
        readers.Through = SpeechThrough.None;
        Assert.Equal(again || hasFenrir, readers.ReadsOnlyScreen(saidSo));
    }

    [Theory]
    [InlineData("", null, true)]
    [InlineData(":0", null, false)]
    [InlineData("", "3", false)]
    [InlineData("", "4", true)]
    public async Task A_desktop_can_start_on_a_text_console(string display, string? desktop, bool isText)
    {
        var active = Path.Combine(_folder, "active");
        File.WriteAllText(active, "tty3");
        using var bus = new PrivateBus(_folder);
        await bus.StartAsync();
        using var login = new PrivateBus.Service(bus, "org.freedesktop.login1") { Display = display };
        await login.StartAsync();
        using var seat = new Seat(active, bus.Address, static _ => null, desktop, _clock);
        Task Check() => seat.TickAsync().WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await Check();
        Assert.Equal(isText, seat.IsText);
        if (isText)
        {
            login.Display = ":1";
            _clock.Advance(TimeSpan.FromSeconds(4));
            await Check();
            Assert.True(seat.IsText);
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Check();
            Assert.False(seat.IsText);
        }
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
    internal sealed class StandIn : IDisposable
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

        /// <summary>All of its answer to that question.</summary>
        public string? Readers { get; init; }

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
                    if (text == "ls\n" && Readers is { } readers)
                    {
                        await one.SendAsync(Encoding.UTF8.GetBytes(readers));
                        continue;
                    }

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
