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
using AppleCat.Linux;
using AppleCat.Terminal;
using StandIn = AppleCat.Tests.ScreenReaderTests.StandIn;

namespace AppleCat.Tests;

/// <summary>
/// A screen reader reads the terminal in front by itself. AppleCat must not take that terminal for one that
/// isn't in front, or every line is heard twice.
/// </summary>
public sealed class HeardOnceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-tests-").FullName;
    private bool? _isText;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public Task A_key_corrects_a_terminal_that_said_it_lost_the_keyboard() => With(async (where, _) =>
    {
        where.Told(false);
        Assert.Equal(Place.Desktop, where.Place);

        // That it has the keyboard again got lost.
        await where.TypedAsync();
        Assert.Equal(Place.Here, where.Place);
        await where.TickAsync();
        Assert.Equal(Place.Here, where.Place);

        where.Told(false);
        Assert.Equal(Place.Desktop, where.Place);
    });

    [Fact]
    public Task A_key_corrects_a_desktop_that_is_taken_for_a_console_with_text() => With(async (where, seat) =>
    {
        _isText = true;
        await seat.TickAsync();
        Assert.Equal(Place.Console, where.Place);
        await where.TypedAsync();
        Assert.Equal(Place.Here, where.Place);
        await where.TickAsync();
        Assert.Equal(Place.Here, where.Place);

        // Something new counts again, such as that the user went to another console.
        File.WriteAllText(Path.Combine(_folder, "active"), "tty4\n");
        await where.TickAsync();
        Assert.Equal(Place.Console, where.Place);
    });

    [Fact]
    public Task What_a_console_shows_is_asked_again() => With(async (where, seat) =>
    {
        _isText = true;
        await seat.TickAsync();
        Assert.Equal(Place.Console, where.Place);

        // A desktop was started there. It is the same console still.
        _isText = false;
        await seat.TickAsync();
        Assert.Equal(Place.Here, where.Place);
    });

    [Fact]
    public void Cthulhu_is_not_taken_for_Orca_whose_name_it_has_too()
    {
        Assert.Equal(SpeechThrough.Cthulhu, Orca.Of(new HashSet<string> { "org.gnome.Orca.Service", "org.stormux.Cthulhu1.Service" }));
        Assert.Equal(SpeechThrough.Orca, Orca.Of(new HashSet<string> { "org.gnome.Orca1.Service" }));
        Assert.Equal(SpeechThrough.None, Orca.Of(new HashSet<string>()));
    }

    [Fact]
    public void In_its_own_terminal_Fenrir_is_heard_whatever_runs_on_the_desktop()
    {
        Assert.True(ScreenReaders.IsFenrirHeard(isOnText: false, isHere: true, Place.Here));
        Assert.True(ScreenReaders.IsFenrirHeard(isOnText: false, isHere: true, Place.Window));
        Assert.True(ScreenReaders.IsFenrirHeard(isOnText: true, isHere: false, Place.Console));
        Assert.False(ScreenReaders.IsFenrirHeard(isOnText: false, isHere: true, Place.Desktop));
        Assert.False(ScreenReaders.IsFenrirHeard(isOnText: false, isHere: false, Place.Here));
    }

    [LinuxFact]
    public Task In_front_the_Fenrir_of_the_terminal_gets_a_message_and_not_that_of_the_console() => With(async (_, seat) =>
    {
        _isText = true;
        await seat.TickAsync();
        string here = Path.Combine(_folder, "fenrirscreenreader-31.sock"), console = Path.Combine(_folder, "fenrirscreenreader-32.sock");
        var list = $"pid=31 ppid=1 screen=ptyDriver keyboard=x main_socket=no x11_window_id=77 sockets={here}\npid=32 ppid=1 screen=vcsaDriver keyboard=x main_socket=no x11_window_id=none sockets={console}\n";
        using var ofTerminal = new StandIn(_folder, "fenrirscreenreader-31.sock") { Readers = list };
        using var ofConsole = new StandIn(_folder, "fenrirscreenreader-32.sock") { Readers = list };
        using var readers = new ScreenReaders(false, new Orca("unix:path=/nonexistent"), new Fenrir(_folder, "77"), seat);
        await readers.TickAsync();

        readers.LookFrom(Place.Here, 77);
        Assert.False(readers.IsOnText);
        Assert.True(readers.Notify("hello"));
        Assert.Contains("hello", await Task.Run(() => ofTerminal.Next()), StringComparison.Ordinal);

        readers.LookFrom(Place.Console, 77);
        Assert.True(readers.IsOnText);
        Assert.True(readers.Notify("over there"));
        Assert.Contains("over there", await Task.Run(() => ofConsole.Next()), StringComparison.Ordinal);
    });

    private Task With(Func<Whereabouts, Seat, Task> test)
    {
        OneThread.Run(async () =>
        {
            var active = Path.Combine(_folder, "active");
            File.WriteAllText(active, "tty3\n");
            using var seat = new Seat(active, "unix:path=/nonexistent", _ => _isText);
            using var sight = new Sight(seat);
            using var where = new Whereabouts(sight, seat);
            await where.TickAsync();
            Assert.Equal(Place.Here, where.Place);
            await test(where, seat);
        });
        return Task.CompletedTask;
    }
}
