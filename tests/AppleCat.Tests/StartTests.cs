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
using AppleCat.Core;
using AppleCat.Linux;

namespace AppleCat.Tests;

/// <summary>How AppleCat is started: with options, and by the script that picks one of the two programs.</summary>
public sealed class StartTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-tests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void A_folder_for_one_time_is_made_late_and_deleted()
    {
        var start = Start.Read(["--temp"]);
        Assert.Empty(start.Folder);
        var ready = start.Prepare();
        Assert.True(TemporaryData.IsOne(ready.Folder));
        Assert.Equal(PasswordStorage.Folder, LinuxSecrets.Open(ready.Folder).Storage);
        ready.Finish();
        Assert.False(Directory.Exists(ready.Folder));

        // Any other folder stays.
        var own = Start.Read(["--data", Path.Combine(_folder, "own")]).Prepare();
        own.Finish();
        Assert.True(Directory.Exists(own.Folder));
    }

    [Fact]
    public void Quitting_what_does_not_run_makes_nothing()
    {
        var folder = Path.Combine(_folder, "none");
        Assert.Equal("AppleCat isn't running", Start.Read(["--data", folder, "--quit"]).Quit());
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task Quitting_closes_the_one_that_runs()
    {
        using var running = SingleInstance.Start(_folder, out _)!;
        var called = new Closing(running);
        var listening = running.ListenAsync(AppKind.Terminal, called);
        var start = Start.Read(["--data", _folder, "--quit"]);
        Assert.Equal("AppleCat is closed", await Task.Run(start.Quit, TestContext.Current.CancellationToken));
        Assert.Equal(AppKind.None, called.Next);
        await listening;
    }

    private sealed class Closing(SingleInstance own) : ICalled
    {
        public AppKind? Next { get; private set; }

        public bool IsLeaving => false;

        public IReadOnlyList<string> Networks => [];

        public void Called(string text, string? token)
        {
        }

        public void GoOnIn(AppKind program)
        {
            Next = program;
            own.StopListening();
            own.Dispose();
        }

        public void SwitchQuiet()
        {
        }
    }

    [Fact]
    public void A_desktop_that_is_gone_is_none()
    {
        Assert.False(DesktopThere.IsThere(_ => null));
        Assert.False(DesktopThere.IsThere(name => name switch { "DISPLAY" => ":77", "WAYLAND_DISPLAY" => Path.Combine(_folder, "wayland-7"), _ => null }));
    }

    [Fact]
    public void The_options_fit_in_a_terminal() =>
        Assert.All(Terminal.Program.Usage.Split('\n'), line => Assert.True(line.TrimEnd('\r').Length <= 80, line));

    [Theory]
    [InlineData(true, true, "window: --connect My Net")]
    [InlineData(true, false, "window: --connect My Net")]
    [InlineData(false, true, "terminal: --connect My Net")]
    [InlineData(false, false, "")]
    public void The_script_starts_what_is_there(bool hasWindow, bool hasTerminal, string wanted)
    {
        void Write(string file, string text)
        {
            var path = Path.Combine(_folder, "usr", file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text.Replace("\r", "", StringComparison.Ordinal));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        Write("bin/applecat", File.ReadAllText(PackageTests.FileIn("packaging/applecat.sh")));
        if (hasWindow)
        {
            Write("lib/applecat/applecat", "#!/bin/sh\necho \"window: $*\"\n");
        }

        if (hasTerminal)
        {
            Write("bin/applecat-cli", "#!/bin/sh\necho \"terminal: $*\"\n");
        }

        // Through a link too, as someone may have made in a folder of their own.
        var link = Path.Combine(_folder, "chat");
        File.CreateSymbolicLink(link, Path.Combine(_folder, "usr/bin/applecat"));
        using var run = Process.Start(new ProcessStartInfo(link, ["--connect", "My Net"]) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var (said, problem) = (run.StandardOutput.ReadToEnd().Trim(), run.StandardError.ReadToEnd());
        run.WaitForExit();
        Assert.Equal(wanted, said);
        Assert.Equal(wanted.Length == 0, problem.Contains("applecat-cli for the terminal", StringComparison.Ordinal));
        Assert.Equal("applecat", Registration.ProgramOf(Path.Combine(_folder, "usr/lib/applecat/applecat"), Path.Combine(_folder, "usr/bin/applecat")));
    }
}
