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
using AppleCat.Linux;

namespace AppleCat.Tests;

/// <summary>Finding out where the user is, from the processes of a terminal.</summary>
public sealed class PlaceTests : IDisposable
{
    private readonly string _processes = Directory.CreateTempSubdirectory("applecat-test-").FullName;

    public void Dispose() => Directory.Delete(_processes, recursive: true);

    [Fact]
    public void The_terminals_of_GNU_Screen_are_found()
    {
        var open = Directory.CreateDirectory(Path.Combine(_processes, "40", "fd")).FullName;
        File.CreateSymbolicLink(Path.Combine(open, "0"), "/dev/null");
        File.CreateSymbolicLink(Path.Combine(open, "4"), "/dev/ptmx");
        Assert.Equal([], OuterTerminal.OfScreen("40.pts-1.cats", _processes)!);
        File.CreateSymbolicLink(Path.Combine(open, "6"), "/dev/pts/10");
        File.CreateSymbolicLink(Path.Combine(open, "7"), "/dev/tty3");
        File.CreateSymbolicLink(Path.Combine(open, "8"), "/dev/pts/10");
        Assert.Equal(["/dev/pts/10", "/dev/tty3"], OuterTerminal.OfScreen("40.pts-1.cats", _processes)!);
        Assert.Null(OuterTerminal.OfScreen("41.gone", _processes));
        Assert.Null(OuterTerminal.OfScreen("cats", _processes));
    }

    [LinuxTheory]
    [InlineData(0, 0x8800)]
    [InlineData(255, 0x88ff)]
    [InlineData(256, 0x108800)]
    [InlineData(259, 0x108803)]
    [InlineData(1000, 0x3088e8)]
    public void A_terminal_can_have_a_number_above_255(int number, int device)
    {
        Add(12, "bash", 1, device, "WINDOWID=77");
        Assert.Equal(77u, OuterTerminal.Find($"/dev/pts/{number}", _processes).Window);
    }

    [LinuxFact]
    public void What_runs_in_a_terminal_knows_its_window()
    {
        Add(1, "systemd", 0, 0);
        Add(5, "awesome (wm)", 1, 0);
        Add(20, "xterm", 5, 0, "DISPLAY=:0");
        Add(21, "fenrir", 20, OuterTerminal.DeviceOf("/dev/pts/3"), "WINDOWID=77", "DISPLAY=:0");
        Add(22, "bash", 21, OuterTerminal.DeviceOf("/dev/pts/300"), "DISPLAY=:1");
        Add(23, "screen", 22, OuterTerminal.DeviceOf("/dev/pts/300"), "WINDOWID=77", "DISPLAY=:0", "XAUTHORITY=/home/cait/.Xauthority");
        var it = OuterTerminal.Find("/dev/pts/300", _processes);
        Assert.Equal((0, ":0", "/home/cait/.Xauthority", 77u, false), (it.Console, it.Display, it.Authority, it.Window, it.IsRemote));
        Assert.Equal([5, 20, 21, 22, 23], it.Programs.Order());

        Add(30, "sshd-session", 1, 0);
        Add(31, "bash", 30, OuterTerminal.DeviceOf("/dev/pts/4"), "SSH_CONNECTION=192.0.2.1 5 192.0.2.2 22");
        Assert.True(OuterTerminal.Find("/dev/pts/4", _processes) is { IsRemote: true, IsOverSsh: true });

        // The window of WSL is one of Windows, and yet on the same computer.
        Add(32, "bash", 1, OuterTerminal.DeviceOf("/dev/pts/5"), "WSL_DISTRO_NAME=cats");
        Assert.True(OuterTerminal.Find("/dev/pts/5", _processes) is { IsRemote: true, IsOverSsh: false });

        Add(41, "bash", 1, OuterTerminal.DeviceOf("/dev/tty3"));
        Assert.Equal(3, OuterTerminal.Find("/dev/tty3", _processes).Console);

        // Nothing is known of one that has gone.
        var none = OuterTerminal.Find("/dev/pts/9", _processes);
        Assert.Equal((0u, "", 0), (none.Window, none.Display, none.Programs.Count));
    }

    private void Add(int number, string name, int parent, int terminal, params string[] variables)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_processes, $"{number}")).FullName;
        File.WriteAllText(Path.Combine(folder, "stat"), $"{number} ({name}) S {parent} 9 9 {terminal} 9 0");
        File.WriteAllText(Path.Combine(folder, "environ"), string.Join('\0', variables) + "\0");
    }
}
