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

using System.Net.Sockets;
using System.Text;
using AppleCat.Linux;

namespace AppleCat.Tests;

/// <summary>Two programs with one data folder, with a real lock and a real socket.</summary>
public sealed class SwitchTests : IDisposable
{
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(10);
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private string Socket => SingleInstance.SocketsFor(_folder)[0];

    public void Dispose()
    {
        File.Delete(Socket);
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public async Task When_the_first_socket_cannot_open_the_next_one_takes_calls()
    {
        var busy = Directory.CreateDirectory(Path.Combine(_folder, "busy")).FullName;
        using var first = SingleInstance.Take(_folder, [busy, Socket])!;
        _ = first.ListenAsync(AppKind.Desktop, new Called(first));
        var other = await Task.Run(() => SingleInstance.Start(_folder, out var found, Short) is null ? found : null, Cancel);
        Assert.Equal(AppKind.Desktop, other?.Kind);
        Assert.True(Directory.Exists(busy));
    }

    [Fact]
    public async Task A_long_folder_has_a_short_place_for_its_socket()
    {
        var longName = Directory.CreateDirectory(Path.Combine(_folder, new string('ë', 100))).FullName;

        // The folder for temporary files on a Mac is too long a place for a socket by itself.
        var cache = OperatingSystem.IsMacOS() ? "/tmp/applecat-" + Guid.NewGuid().ToString("N")[..8] : Path.Combine(_folder, "cache");
        using var gone = new Gone(cache);
        var paths = SingleInstance.SocketsFor(longName, cache);

        // There is one more for the path as it was given, where that leads through a link, as all temporary folders do on a Mac.
        var shortName = paths.First(p => p.StartsWith(cache + "/", StringComparison.Ordinal));
        var alias = Directory.CreateSymbolicLink(Path.Combine(_folder, "short"), longName).FullName;
        Assert.Contains(shortName, SingleInstance.SocketsFor(alias, cache));
        Assert.True(Encoding.UTF8.GetByteCount(shortName) <= 100);
        using var first = SingleInstance.Take(longName, [Path.Combine(longName, "socket"), shortName], cache)!;
        _ = first.ListenAsync(AppKind.Desktop, new Called(first));
        using var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await client.ConnectAsync(new UnixDomainSocketEndPoint(shortName), Cancel).AsTask().WaitAsync(Long, Cancel);
    }

    [Fact]
    public void On_a_Mac_the_app_is_found_by_its_socket()
    {
        // Where the app listens, which makes this of the same name. The cache is first unless the way to it is too long.
        const string Cache = "/tmp/cache";
        var paths = SingleInstance.SocketsFor(_folder, Cache, isMac: true);
        Assert.Equal(Path.Combine(Cache, Path.GetFileName(paths[0])), paths[0]);
        Assert.Contains(Path.Combine(Path.GetTempPath(), Path.GetFileName(paths[0])), paths);
    }

    /// <summary>Deletes a folder that was made outside of the one for the tests.</summary>
    private sealed class Gone(string folder) : IDisposable
    {
        public void Dispose()
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [Fact]
    public async Task A_second_start_explains_why_nobody_can_answer_without_waiting()
    {
        var busy = Directory.CreateDirectory(Path.Combine(_folder, "busy")).FullName;
        using var first = SingleInstance.Take(_folder, [busy])!;
        await first.ListenAsync(AppKind.Desktop, new Called(first)).WaitAsync(Long, Cancel);
        var waited = false;
        var error = Assert.Throws<IOException>(() => SingleInstance.Start(_folder, out _, Short, () => waited = true));
        Assert.Contains("socket", error.Message, StringComparison.Ordinal);
        Assert.False(waited);
        first.Dispose();
        using var again = SingleInstance.Start(_folder, out _, Short);
        Assert.NotNull(again);
    }

    [Fact]
    public async Task A_second_start_finds_the_first_and_hands_over()
    {
        using var first = SingleInstance.Start(_folder, out _)!;
        var called = new Called(first);
        _ = first.ListenAsync(AppKind.Terminal, called);
        var other = await FindAsync();
        Assert.Equal(AppKind.Terminal, other.Kind);
        Assert.False(other.IsOlder);
        Assert.Equal("AppleCat is running in a terminal", other.Text);

        // Only finding it has done nothing.
        Assert.Empty(called.All);
        Assert.True(await Task.Run(() => other.Open("irc://irc.example.org/cats"), Cancel));
        await called.WaitAsync("irc://irc.example.org/cats");
        Assert.True(await Task.Run(() => other.Open("", "token"), Cancel));
        await called.WaitAsync(" with token");
        Assert.Equal(["irc://irc.example.org/cats", " with token"], called.All);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Socket));
    }

    [Theory]
    [InlineData(AppKind.Desktop, AppKind.Terminal)]
    [InlineData(AppKind.Terminal, AppKind.Desktop)]
    [InlineData(AppKind.Terminal, AppKind.Terminal)]
    public async Task One_goes_on_in_place_of_the_other(AppKind before, AppKind after)
    {
        using var first = SingleInstance.Start(_folder, out _)!;
        var called = new Called(first) { Closes = TimeSpan.FromMilliseconds(300) };
        _ = first.ListenAsync(before, called);
        var other = await FindAsync();
        using var next = await Task.Run(() => other.TakeOver(after, Long), Cancel);
        Assert.Equal(["net"], next.Networks);
        await called.WaitAsync("close for " + after);
        Assert.Single(called.All);

        // The next one is found from now on, and what the first does when it ends doesn't disturb it.
        first.Dispose();
        _ = next.ListenAsync(after, new Called(next));
        Assert.Equal(after, (await FindAsync()).Kind);
    }

    [Fact]
    public async Task One_that_is_closing_is_waited_for()
    {
        using var first = SingleInstance.Start(_folder, out _)!;
        var called = new Called(first) { IsLeaving = true };
        _ = first.ListenAsync(AppKind.Desktop, called);
        var next = Task.Run(() => SingleInstance.Start(_folder, out _, Long), Cancel);
        await Task.Delay(500, Cancel);
        Assert.False(next.IsCompleted);
        first.Dispose();
        using var started = await next;
        Assert.NotNull(started);
        Assert.Empty(called.All);
    }

    [Fact]
    public void One_that_doesnt_answer_isnt_started_beside()
    {
        using var first = SingleInstance.Start(_folder, out _);
        var waits = 0;
        Assert.Contains("doesn't answer", Assert.Throws<IOException>(() => SingleInstance.Start(_folder, out _, Short, () => waits++)).Message, StringComparison.Ordinal);
        Assert.Equal(1, waits);
        first!.Dispose();
        using var next = SingleInstance.Start(_folder, out _, Short);
        Assert.NotNull(next);
    }

    [Fact]
    public async Task One_that_stops_answering_or_doesnt_end_stays()
    {
        using var first = SingleInstance.Start(_folder, out _)!;
        var called = new Called(first);
        _ = first.ListenAsync(AppKind.Desktop, called);
        var other = await FindAsync();

        // It says yes, but it doesn't end.
        var problem = await Assert.ThrowsAsync<IOException>(() => Task.Run(() => other.TakeOver(AppKind.Terminal, Short), Cancel));
        Assert.Contains("still there", problem.Message, StringComparison.Ordinal);

        // It is asked once only.
        await called.WaitAsync("close for Terminal");
        Assert.Single(called.All);
        first.StopListening();
        problem = await Assert.ThrowsAsync<IOException>(() => Task.Run(() => other.TakeOver(AppKind.Terminal, Short), Cancel));
        Assert.Contains("doesn't answer", problem.Message, StringComparison.Ordinal);
        Assert.Null(SingleInstance.Take(_folder));
    }

    [Fact]
    public async Task Whoever_gave_up_changes_nothing_later()
    {
        using var first = SingleInstance.Start(_folder, out _)!;
        var called = new Called(first);
        _ = first.ListenAsync(AppKind.Desktop, called);
        var id = await IdAsync();

        // As while the program was suspended: the calls are there, but nobody waits for their answers.
        using (Connect())
        {
            foreach (var call in new[] { new Call(Calls.Close, Id: id, Program: "terminal"), new Call(Calls.Open, Text: "irc://irc.example.org/cats") })
            {
                using var gone = Connect();
                gone.Send(Calls.Frame(call, Calls.Json.Default.Call));
            }
        }

        // This one gets its answer, but doesn't say once more that it goes on.
        await SendAsync(Calls.Frame(new(Calls.Close, Id: id, Program: "terminal"), Calls.Json.Default.Call));
        Assert.NotNull(await FindAsync());
        Assert.Empty(called.All);
    }

    [Fact]
    public async Task Only_the_one_that_was_asked_about_closes()
    {
        var first = SingleInstance.Start(_folder, out _)!;
        _ = first.ListenAsync(AppKind.Terminal, new Called(first));
        var other = await FindAsync();
        first.Dispose();
        using var second = SingleInstance.Start(_folder, out _)!;
        var called = new Called(second);
        _ = second.ListenAsync(AppKind.Terminal, called);
        var problem = await Assert.ThrowsAsync<IOException>(() => Task.Run(() => other.TakeOver(AppKind.Desktop, Long), Cancel));
        Assert.Contains("in the meantime", problem.Message, StringComparison.Ordinal);
        Assert.Empty(called.All);
    }

    [Fact]
    public async Task What_isnt_understood_changes_nothing()
    {
        using var first = SingleInstance.Start(_folder, out _)!;
        var called = new Called(first);
        _ = first.ListenAsync(AppKind.Desktop, called);
        foreach (var broken in new byte[][]
        {
            [],
            [255],
            [255, 255, 255, 255],
            [254, 255, 255, 255, 1, 0, 0, 0, 1],
            [255, 255, 255, 255, 255, 255, 255, 255],
            [255, 255, 255, 255, 255, 255, 255, 127, 1],
            [255, 255, 255, 255, 4, 0, 0, 0, .. "nono"u8],
            [255, 255, 255, 255, 4, 0, 0, 0, .. "null"u8],
            Calls.Frame(new(null), Calls.Json.Default.Call),
            Calls.Frame(new("dance", Text: "irc://irc.example.org/cats"), Calls.Json.Default.Call),
            Calls.Frame(new(Calls.Open), Calls.Json.Default.Call),
            Calls.Frame(new(Calls.Close, Program: "terminal"), Calls.Json.Default.Call),
            Calls.Frame(new(Calls.Close, Id: "another", Program: "terminal"), Calls.Json.Default.Call),
        })
        {
            await SendAsync(broken);
        }

        Assert.Equal(AppKind.Desktop, (await FindAsync()).Kind);
        Assert.Empty(called.All);
    }

    [Fact]
    public async Task An_older_one_only_gets_texts()
    {
        // What every build did before there was more to ask.
        using var first = SingleInstance.Start(_folder, out _)!;
        var texts = new List<string>();
        using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(Socket));
        listener.Listen(4);
        var older = Task.Run(async () =>
        {
            for (var i = 0; i < 2; i++)
            {
                using var other = await listener.AcceptAsync(Cancel);
                using var stream = new NetworkStream(other);
                var head = new byte[4];
                await stream.ReadExactlyAsync(head, Cancel);
                var text = new byte[Math.Clamp(BitConverter.ToInt32(head), 0, 65536)];
                await stream.ReadExactlyAsync(text, Cancel);
                texts.Add(Encoding.UTF8.GetString(text));
                await stream.WriteAsync(new byte[] { 1 }, Cancel);
            }
        }, Cancel);
        var other = await FindAsync();
        Assert.True(other.IsOlder);
        Assert.True(await Task.Run(() => other.Open("irc://irc.example.org/cats"), Cancel));
        await older;
        Assert.Equal(["", "irc://irc.example.org/cats"], texts);
        Assert.Contains("older", Assert.Throws<IOException>(() => other.TakeOver(AppKind.Desktop)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_older_one_can_hand_over()
    {
        using var first = SingleInstance.Start(_folder, out _)!;
        var called = new Called(first);
        _ = first.ListenAsync(AppKind.Desktop, called);
        var text = Encoding.UTF8.GetBytes("irc://irc.example.org/cats");
        Assert.Equal([1], await SendAsync([.. BitConverter.GetBytes(text.Length), .. text]));
        await called.WaitAsync("irc://irc.example.org/cats");
    }

    [Fact]
    public async Task Do_not_disturb_can_be_switched_from_outside()
    {
        using var first = SingleInstance.Start(_folder, out _)!;
        var called = new Called(first);
        _ = first.ListenAsync(AppKind.Terminal, called);
        var other = await FindAsync();
        Assert.True(await Task.Run(other.SwitchQuiet, Cancel));
        await called.WaitAsync("quiet");
        Assert.Equal(["quiet"], called.All);
    }

    [Fact]
    public async Task A_folder_can_be_reached_through_a_link()
    {
        using var first = SingleInstance.Start(_folder, out _)!;
        _ = first.ListenAsync(AppKind.Desktop, new Called(first));
        await FindAsync();
        var place = Directory.CreateTempSubdirectory("applecat-test-");
        try
        {
            // The folder itself, and one above it. The end of a path makes no difference either.
            var link = Directory.CreateSymbolicLink(Path.Combine(place.FullName, "link"), _folder).FullName;
            var above = Path.Combine(Directory.CreateSymbolicLink(Path.Combine(place.FullName, "above"), Path.GetDirectoryName(_folder)!).FullName, Path.GetFileName(_folder));
            foreach (var path in new[] { link, above, _folder + "/" })
            {
                var other = await Task.Run(() => (SingleInstance.Start(path, out var found, Long), found), Cancel);
                Assert.Null(other.Item1);
                Assert.Equal(AppKind.Desktop, other.found!.Kind);
                // Without a folder for the session, it is in the data folder, so the way there differs.
                Assert.Equal(Path.GetFileName(Socket), Path.GetFileName(SingleInstance.SocketsFor(path)[0]));
            }

            // An older version made the name from the path as it was given, so that is looked for as well.
            var older = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(link)), 0, 8);
            Assert.Contains(SingleInstance.SocketsFor(link), s => s.EndsWith("applecat-" + older, StringComparison.Ordinal));
        }
        finally
        {
            place.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task After_a_crash_it_just_starts()
    {
        // The lock is free, and the socket is still there without anyone behind it.
        using (var crashed = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified))
        {
            crashed.Bind(new UnixDomainSocketEndPoint(Socket));
            crashed.Listen(1);

            // .NET would clean up after itself, which a crash doesn't.
            File.Move(Socket, Socket + ".kept");
        }

        File.Move(Socket + ".kept", Socket);

        File.WriteAllText(Path.Combine(_folder, "lock"), "");
        Assert.True(File.Exists(Socket));
        using var next = SingleInstance.Start(_folder, out var other, Short)!;
        Assert.NotNull(next);
        Assert.Null(other);
        _ = next.ListenAsync(AppKind.Terminal, new Called(next));
        Assert.Equal(AppKind.Terminal, (await FindAsync()).Kind);
    }

    private async Task<RunningCopy> FindAsync()
    {
        var (own, other) = await Task.Run(() => (SingleInstance.Start(_folder, out var other, Long), other), Cancel);
        Assert.Null(own);
        return other!;
    }

    private async Task<string> IdAsync()
    {
        var answer = await SendAsync(Calls.Frame(new(Calls.Who), Calls.Json.Default.Call));
        return System.Text.Json.JsonSerializer.Deserialize(answer.AsSpan(8), Calls.Json.Default.Answer)!.Id!;
    }

    private Socket Connect()
    {
        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified) { ReceiveTimeout = 5000 };
        socket.Connect(new UnixDomainSocketEndPoint(Socket));
        return socket;
    }

    /// <summary>Sends something, and gives all that comes back until the other side has enough.</summary>
    private async Task<byte[]> SendAsync(byte[] bytes)
    {
        using var socket = Connect();
        using var stream = new NetworkStream(socket);
        await stream.WriteAsync(bytes, Cancel);
        socket.Shutdown(SocketShutdown.Send);
        using var all = new MemoryStream();
        try
        {
            await stream.CopyToAsync(all, Cancel);
        }
        catch (IOException)
        {
            // It closed without reading everything.
        }

        return all.ToArray();
    }

    /// <summary>The program behind the first one, which notes what it is asked.</summary>
    private sealed class Called(SingleInstance instance) : ICalled
    {
        private readonly Lock _lock = new();
        private readonly List<string> _all = [];

        public bool IsLeaving { get; set; }

        public IReadOnlyList<string> Networks => ["net"];

        /// <summary>How long it takes to close, for one that does.</summary>
        public TimeSpan? Closes { get; init; }

        public IReadOnlyList<string> All
        {
            get
            {
                lock (_lock)
                {
                    return [.. _all];
                }
            }
        }

        void ICalled.Called(string text, string? token) => Add(token is null ? text : $"{text} with {token}");

        public void SwitchQuiet() => Add("quiet");

        public void GoOnIn(AppKind program)
        {
            Add("close for " + program);
            if (Closes is { } time)
            {
                IsLeaving = true;
                _ = Task.Delay(time, Cancel).ContinueWith(_ => instance.Dispose(), TaskScheduler.Default);
            }
        }

        public async Task WaitAsync(string text)
        {
            for (var i = 0; i < 100 && !All.Contains(text); i++)
            {
                await Task.Delay(50, Cancel);
            }

            Assert.Contains(text, All);
        }

        private void Add(string text)
        {
            lock (_lock)
            {
                _all.Add(text);
            }
        }
    }
}
