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
using System.Runtime.InteropServices;
using AppleCat.Core;
using AppleCat.Desktop;
using AppleCat.Linux;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>What is on the screen for someone who reads back, in a tmux of the test. Nobody is connected to anything there.</summary>
public sealed class ReadBackTests : IDisposable
{
    private const string Running = "APPLECAT_TEST_READ_BACK";
    private const string Draft = "my draft";
    private const string AltUp = "M-Up";
    private static readonly string _long = string.Join(' ', Enumerable.Range(1, 60).Select(n => $"word{n}"));

    /// <summary>The one that runs in tmux has that of the test.</summary>
    private readonly DirectoryInfo _folder = Environment.GetEnvironmentVariable(Running) is { } folder ? new(folder) : Directory.CreateTempSubdirectory("applecat-back-");

    public void Dispose()
    {
        if (Environment.GetEnvironmentVariable(Running) is null)
        {
            Tmux("kill-server");
            _folder.Delete(recursive: true);
        }
    }

    [LinuxFact]
    public Task A_message_gone_to_is_written_where_a_screen_reader_finds_it() => InTmux("on", async () =>
    {
        // All of it, below everything that was there, and what is being typed stays as it is.
        Keys(AltUp);
        await SeesAsync(s => CountOf(s, "last one") == 2);
        Keys(AltUp);
        var screen = await SeesAsync(s => CountOf(s, "word60") == 2);
        Assert.Equal(2, CountOf(screen, _long));
        Assert.True(screen.LastIndexOf(_long, StringComparison.Ordinal) > screen.LastIndexOf("last one", StringComparison.Ordinal));
        Assert.EndsWith(Draft, screen, StringComparison.Ordinal);
    });

    [LinuxFact]
    public Task Without_a_screen_reader_a_message_gone_to_is_only_marked() => InTmux("off", async () =>
    {
        Keys(AltUp);
        Keys(AltUp);
        Keys(" ok");
        var screen = await SeesAsync(s => s.EndsWith(Draft + " ok", StringComparison.Ordinal));
        Assert.Equal(1, CountOf(screen, _long));
        Assert.Equal(1, CountOf(screen, "last one"));
    });

    [LinuxFact]
    public Task The_beginning_of_the_messages_is_told_on_the_screen() => InTmux("on", async () =>
    {
        for (var at = 0; at < 20 && CountOf(Screen(), "No older messages") == 0; at++)
        {
            Keys("PageUp");
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        var screen = await SeesAsync(s => CountOf(s, "No older messages") == 1);
        Assert.EndsWith(Draft, screen, StringComparison.Ordinal);
        Assert.Contains("line 1 ", screen, StringComparison.Ordinal);
    });

    [LinuxFact]
    public Task Without_a_shell_it_does_not_stop() => InTmux("on", async () =>
    {
        Keys("C-z");
        await SeesAsync(s => CountOf(s, "There is no shell to go back to") == 1);
        Keys("x");
        await SeesAsync(s => s.EndsWith(Draft + "x", StringComparison.Ordinal));
    });

    [LinuxFact]
    public Task A_pager_that_is_killed_leaves_the_terminal_as_it_was() => InTmux("on", async () =>
    {
        Keys("C-u", "/help", "Enter");
        await SeesAsync(s => s == "reading");
        await File.WriteAllTextAsync(Path.Combine(_folder.FullName, "go"), "", TestContext.Current.CancellationToken);
        await SeesAsync(s => CountOf(s, "last one") == 1);
        Assert.Equal("1 0", Tmux("display-message", "-p", "#{cursor_flag} #{keypad_cursor_flag}").Trim());
        Keys("/quit", "Enter");
        var (end, settings) = (Path.Combine(_folder.FullName, "end"), "");
        for (var at = 0; at < 200 && settings.Length == 0; at++)
        {
            await Task.Delay(50, TestContext.Current.CancellationToken);
            settings = File.Exists(end) ? await File.ReadAllTextAsync(end, TestContext.Current.CancellationToken) : "";
        }

        Assert.Contains(" echo ", settings, StringComparison.Ordinal);
        Assert.Contains(" icanon ", settings, StringComparison.Ordinal);
    });

    /// <param name="hasReader">What the user said of themselves.</param>
    private async Task InTmux(string hasReader, Func<Task> check, [System.Runtime.CompilerServices.CallerMemberName] string test = "")
    {
        if (Environment.GetEnvironmentVariable(Running) is { } folder)
        {
            Run(folder);
            return;
        }

        Assert.SkipWhen(Programs.Find("tmux") is null, "tmux isn't installed");
        Assert.SkipUnless(NativeLibrary.TryLoad("libreadline.so.8", out _), "GNU Readline isn't installed");
        var settings = new Settings { IsSetUp = true, Networks = [new NetworkConfig { Name = "Net", Host = "irc.invalid", Nick = "me" }] };
        settings.Preferences.ConnectsAtStart = false;
        Assert.Null(TerminalOptions.ScreenReader.Write(settings.Preferences, hasReader));
        var pager = Path.Combine(_folder.FullName, "pager");
        await File.WriteAllTextAsync(pager, $"#!/bin/sh\nstty -echo -icanon\nprintf '\\033[?1049h\\033[H\\033[?25l\\033[?1hreading'\nwhile ! test -e '{_folder.FullName}/go'; do sleep 0.1; done\nsleep 1\nkill -9 $$\n", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(pager, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Assert.Null(TerminalOptions.Pager.Write(settings.Preferences, pager));
        Assert.Null(TerminalOptions.UsesPager.Write(settings.Preferences, "on"));
        new SettingsStore(_folder.FullName).Save(settings);

        // Where neither a keyring nor systemd can have the key, the program would begin with a question.
        Assert.Null(LinuxSecrets.Open(_folder.FullName, []).Change(PasswordStorage.Folder));
        await File.WriteAllTextAsync(Path.Combine(_folder.FullName, "terminal.json"), """{ "HasTopLineAgain": true, "WasAskedForReader": true }""", TestContext.Current.CancellationToken);
        string[] program = [Environment.ProcessPath!, .. Path.GetFileName(Environment.ProcessPath) == "dotnet" ? [typeof(ReadBackTests).Assembly.Location] : Array.Empty<string>(),
            "-method", $"{typeof(ReadBackTests).FullName}.{test}", "-noColor"];
        Tmux(["new-session", "-d", "-x", "70", "-y", "40", "sh", "-c", "\"$@\"; stty -a >\"$0\"", Path.Combine(_folder.FullName, "end"), .. program]);
        await SeesAsync(s => CountOf(s, "[") > 0 && s.Length > 40);

        // An older tmux can't say what is pasted, and several lines at once would count as that. So each waits for the one before.
        foreach (var text in Enumerable.Range(1, 40).Select(n => $"line {n} of many").Concat([_long, "last one"]))
        {
            Keys("/echo " + text, "Enter");
            await SeesAsync(s => CountOf(s, text) == 1 && !s.Contains("/echo", StringComparison.Ordinal));
        }

        Keys(Draft);
        await SeesAsync(s => CountOf(s, "last one") == 1 && s.EndsWith(Draft, StringComparison.Ordinal));
        await check();
    }

    private static void Run(string folder)
    {
        using var output = new TerminalOutput(1);
        using var loop = new Loop(output: output);
        SynchronizationContext.SetSynchronizationContext(loop);
        using var app = new TerminalApp(loop, folder);
        using var stop = PosixSignalRegistration.Create(PosixSignal.SIGTSTP, context =>
        {
            context.Cancel = true;
            loop.Post(app.Pause);
        });
        Native.Output = output;
        loop.Post(() => app.Begin(new Start(folder, null, false, false), []));
        loop.Run();
    }

    private static int CountOf(string screen, string text) => screen.Split(text).Length - 1;

    /// <summary>All rows as one text, since a long message takes several.</summary>
    private string Screen() => string.Join(' ', Tmux("capture-pane", "-p").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private async Task<string> SeesAsync(Func<string, bool> isRight)
    {
        var since = Stopwatch.StartNew();
        string screen;
        while (!isRight(screen = Screen()))
        {
            Assert.True(since.Elapsed < TimeSpan.FromSeconds(20), Tmux("capture-pane", "-p"));
            await Task.Delay(50, TestContext.Current.CancellationToken);
        }

        return screen;
    }

    private void Keys(params string[] keys) => Tmux(["send-keys", .. keys]);

    private string Tmux(params string[] arguments)
    {
        if (Programs.Find("tmux") is not { } program)
        {
            return "";
        }

        var start = new ProcessStartInfo(program, (string[])["-S", Path.Combine(_folder.FullName, "tmux"), "-f", "/dev/null", .. arguments])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var name in new[] { "DISPLAY", "WAYLAND_DISPLAY", "TMUX", "STY", "SSH_CONNECTION", "SSH_TTY", "INPUTRC" })
        {
            start.Environment.Remove(name);
        }

        foreach (var name in new[] { "HOME", "XDG_RUNTIME_DIR", "XDG_CACHE_HOME", "XDG_CONFIG_HOME", "XDG_DATA_HOME" })
        {
            start.Environment[name] = _folder.FullName;
        }

        start.Environment["LC_ALL"] = "C.UTF-8";
        start.Environment["DBUS_SESSION_BUS_ADDRESS"] = "unix:path=/nonexistent";
        start.Environment["PULSE_SERVER"] = "unix:/nonexistent";
        start.Environment["PIPEWIRE_REMOTE"] = "/nonexistent";
        start.Environment[Running] = _folder.FullName;
        using var process = Process.Start(start)!;
        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return text;
    }
}
