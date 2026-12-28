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
using System.Net.Sockets;
using System.Text;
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
    public void Fenrir_gets_one_command_for_each_connection()
    {
        using var stand = new StandIn(Path.Combine(_folder, "socket"));
        using var fenrir = new Fenrir([stand.Path], _clock);
        Assert.True(fenrir.IsThere);
        Assert.True(fenrir.Say("ann: hello\nand é", interrupts: false));
        Assert.Equal("command say ann: hello. and é\n", stand.Next());
    }

    [Fact]
    public void What_comes_while_Fenrir_speaks_waits_and_is_put_together()
    {
        using var stand = new StandIn(Path.Combine(_folder, "socket"));
        using var fenrir = new Fenrir([stand.Path], _clock);
        fenrir.Say("one", interrupts: false);
        fenrir.Say("two", interrupts: false);
        fenrir.Say("three!", interrupts: false);
        fenrir.Say("four", interrupts: false);
        Assert.Equal("command say one\n", stand.Next());
        Assert.Null(stand.Next(isWaiting: false));
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("command say two. three! four\n", stand.Next());

        // An answer to what the user does is heard at once.
        fenrir.Say("five", interrupts: false);
        fenrir.Say("now", interrupts: true);
        Assert.Equal("command interrupt\n", stand.Next());
        Assert.Equal("command say now\n", stand.Next());
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Null(stand.Next(isWaiting: false));
        fenrir.Say("six", interrupts: false);
        fenrir.Say("seven", interrupts: false);
        fenrir.Silence();
        _clock.Advance(TimeSpan.FromSeconds(10));
        Assert.Equal("command say six\n", stand.Next());
        Assert.Equal("command interrupt\n", stand.Next());
        Assert.Null(stand.Next(isWaiting: false));
    }

    [Fact]
    public void Nothing_is_lost_of_a_long_text()
    {
        var text = string.Join(' ', Enumerable.Range(0, 3000).Select(n => $"wörd{n}"));
        var parts = Fenrir.Parts(text).ToList();
        Assert.True(parts.Count > 1);
        Assert.All(parts, p => Assert.True(Encoding.UTF8.GetByteCount(p) <= 4000));
        Assert.Equal(text, string.Join(' ', parts));
        Assert.Equal(new string('x', 9000), string.Concat(Fenrir.Parts(new string('x', 9000))));
        Assert.Empty(Fenrir.Parts(" \n\e "));
    }

    [Fact]
    public void A_socket_that_was_left_behind_takes_nothing()
    {
        var path = Path.Combine(_folder, "socket");
        File.WriteAllText(path, "");
        using var fenrir = new Fenrir([Path.Combine(_folder, "none"), path], _clock);
        Assert.False(fenrir.Say("hello", interrupts: false));
        fenrir.Place = Path.Combine(_folder, "own");
        Assert.False(fenrir.IsThere);
        using var stand = new StandIn(fenrir.Place);
        Assert.True(fenrir.Say("hello", interrupts: false));
        Assert.Equal("command say hello\n", stand.Next());
    }

    [Fact]
    public void The_user_chooses_what_speaks()
    {
        using var stand = new StandIn(Path.Combine(_folder, "socket"));
        using var readers = new ScreenReaders(true, new Orca("unix:path=/nonexistent"), new Fenrir([stand.Path], _clock), new Seat(Path.Combine(_folder, "active"), "unix:path=/nonexistent"));
        Assert.True(readers.IsThere);
        Assert.False(readers.IsOfDesktop);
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
    [InlineData("2 (bash)", "2", true, true)]
    [InlineData("2 (bash)", "12", true, false)]
    [InlineData("2 (bash)", "2", false, false)]
    [InlineData("", "2", true, true)]
    public void What_GNU_Screen_says_is_read(string answer, string window, bool isAttached, bool isShown) =>
        Assert.Equal(isShown, Sight.ReadScreen(answer, window, isAttached).Is);

    /// <summary>Takes what is sent to a socket, as Fenrir does.</summary>
    private sealed class StandIn : IDisposable
    {
        private readonly Socket _socket = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        private readonly BlockingCollection<string> _got = [];

        public StandIn(string path)
        {
            Path = path;
            _socket.Bind(new UnixDomainSocketEndPoint(path));
            _socket.Listen();
            _ = ListenAsync();
        }

        public string Path { get; }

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
                    _got.Add(Encoding.UTF8.GetString(buffer, 0, await one.ReceiveAsync(buffer)));
                }
            }
            catch (Exception e) when (e is SocketException or ObjectDisposedException)
            {
                // It has ended.
            }
        }
    }
}
