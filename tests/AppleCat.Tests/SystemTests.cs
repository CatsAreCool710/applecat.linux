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
using System.Security.Cryptography;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Desktop;
using AppleCat.Forms;
using AppleCat.Linux;
using Microsoft.Win32.SafeHandles;

namespace AppleCat.Tests;

/// <summary>Files, passwords and the programs around AppleCat.</summary>
public sealed class SystemTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void What_it_was_started_with_is_read()
    {
        Assert.Equal(new Start("/tmp/cats", null), Start.Read(["--data", "/tmp/cats"]));
        Assert.Equal("irc://irc.example.org/cats", Start.Read(["irc://irc.example.org/cats", "--data", "/tmp/cats"]).Link);

        Assert.Equal(new Start("/tmp/cats", null, TakesOver: true), Start.Read(["--take-over", "--data", "/tmp/cats"]));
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
            Assert.EndsWith("/applecat", usual, StringComparison.Ordinal);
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
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(data));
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
        Assert.Empty(Directory.GetFiles(nowhere));
    }

    [Fact]
    public void Only_web_links_are_opened()
    {
        Assert.NotNull(Programs.Browse("file:///etc/passwd"));
        Assert.NotNull(Programs.Browse("--help"));
    }

    /// <summary>What goes to the programs in this terminal, such as Ctrl+C, isn't for those that were only started from here.</summary>
    [Fact]
    public async Task Other_programs_are_apart_from_this_one()
    {
        var file = Path.Combine(_folder, "session");
        using (var nothing = File.OpenNullHandle())
        {
            SafeFileHandle.CreateAnonymousPipe(out var input, out var output);
            await using var pipe = new FileStream(output, FileAccess.Write);
            using (input)
            {
                using var process = System.Diagnostics.Process.Start(Programs.Apart("sh", ["-c", "{ cut -d' ' -f1,6 /proc/$$/stat; cat; } >\"$0.new\"; echo lost; mv \"$0.new\" \"$0\"", file], input, nothing));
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

    [Fact]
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
    public void ALSA_plays_a_sound_as_loud_as_asked()
    {
        Assert.SkipUnless(System.Runtime.InteropServices.NativeLibrary.TryLoad("libasound.so.2", out _) && File.Exists("/usr/share/alsa/alsa.conf"), "ALSA isn't here");
        short[] Played(float strength)
        {
            var into = Path.Combine(_folder, "played.raw");
            File.Delete(into);
            Assert.Null(Alsa.Play(SoundPlayer.FileOf(SoundEvent.Message), strength, $"file:'{into}',raw", TestContext.Current.CancellationToken));
            return System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(File.ReadAllBytes(into)).ToArray();
        }

        var (loud, soft) = (Played(1), Played(0.25f));
        using var wave = new NAudio.Wave.WaveFileReader(SoundPlayer.FileOf(SoundEvent.Message));
        Assert.True(loud.Length >= wave.SampleCount * wave.WaveFormat.Channels, $"{loud.Length} of {wave.SampleCount}");
        Assert.InRange(soft.Max(s => (double)Math.Abs((int)s)) / loud.Max(s => (double)Math.Abs((int)s)), 0.24, 0.26);
    }

    [Fact]
    public void What_ALSA_cant_play_is_told()
    {
        Assert.SkipUnless(System.Runtime.InteropServices.NativeLibrary.TryLoad("libasound.so.2", out _), "ALSA isn't here");
        Assert.NotNull(Alsa.Play(SoundPlayer.FileOf(SoundEvent.Message), 1, "no_such_device", TestContext.Current.CancellationToken));
        var file = Path.Combine(_folder, "text.wav");
        File.WriteAllText(file, "not a sound");
        Assert.NotNull(Alsa.Play(file, 1, "null", TestContext.Current.CancellationToken));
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

        public byte[] Key { get; private set; } = [];

        public string Name => name;

        public string? Keep(byte[] key)
        {
            Key = [.. key];
            return IsBroken ? null : Convert.ToHexString(SHA256.HashData(key))[..8];
        }

        public byte[]? Find(string where) => IsBroken || where != Convert.ToHexString(SHA256.HashData(Key))[..8] ? null : Key;
    }
}
