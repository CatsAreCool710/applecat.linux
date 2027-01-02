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

using System.Text.RegularExpressions;
using AppleCat.Linux;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>They change the current folder and PATH, which the whole program has.</summary>
[CollectionDefinition(nameof(SystemProgramsTests), DisableParallelization = true)]
public sealed class RunsPrograms;

/// <summary>AppleCat uses the programs of the system, wherever it was started.</summary>
[Collection(nameof(SystemProgramsTests))]
public sealed partial class SystemProgramsTests : IDisposable
{
    private static readonly string[] _names = ["tmux", "xdg-open", "wl-copy", "systemd-creds"];

    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-programs-").FullName;
    private readonly string _before = Environment.CurrentDirectory;
    private readonly Dictionary<string, string?> _variables = new[] { "PATH", "WAYLAND_DISPLAY", "DISPLAY", "TMUX", "TMUX_PANE", "STY" }.ToDictionary(n => n, Environment.GetEnvironmentVariable);

    public SystemProgramsTests()
    {
        foreach (var place in new[] { "here", "here/bin", "system" })
        {
            var folder = Directory.CreateDirectory(Path.Combine(_folder, place)).FullName;
            foreach (var name in _names)
            {
                // Each notes where it was run from. As tmux it answers that nobody looks at the window.
                var program = Path.Combine(folder, name);
                File.WriteAllText(program, $"#!/bin/sh\n{(name is "wl-copy" or "systemd-creds" ? "/bin/cat >/dev/null" : ":")}\necho '{place}' >>'{Ran(name)}'\necho '0 0 0 0 0'\n");
                File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        Environment.CurrentDirectory = Path.Combine(_folder, "here");
        foreach (var name in _variables.Keys)
        {
            Environment.SetEnvironmentVariable(name, name switch { "WAYLAND_DISPLAY" => "wayland-9", "TMUX" => "/nonexistent,1,0", "TMUX_PANE" => "%1", _ => null });
        }
    }

    public void Dispose()
    {
        Environment.CurrentDirectory = _before;
        foreach (var (name, value) in _variables)
        {
            Environment.SetEnvironmentVariable(name, value);
        }

        Directory.Delete(_folder, recursive: true);
    }

    private string Ran(string name) => Path.Combine(_folder, name + ".ran");

    /// <summary>Uses all of them, and gives which ones ran and from where.</summary>
    private async Task<string[]> UseAsync(string path)
    {
        Environment.SetEnvironmentVariable("PATH", path);
        const string Link = "https://example.org/";
        var answer = await SystemPrograms.BrowseAsync(Link);
        Assert.Equal(answer, SystemPrograms.Open(Link));
        Assert.True(answer is null or "It couldn't be opened, because xdg-open isn't installed", answer);
        Assert.Equal(answer is null, await SystemPrograms.CopyAsync("cats"));
        new SystemCredential().Find("cats");
        using var sight = new Sight();
        await sight.TickAsync();
        Assert.Equal(answer is not null, sight.IsCurrent);
        for (var i = 0; answer is null && i < 500 && !(File.Exists(Ran("xdg-open")) && File.ReadAllLines(Ran("xdg-open")).Length == 2); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        return [.. _names.Where(n => File.Exists(Ran(n))).SelectMany(n => File.ReadAllLines(Ran(n)).Distinct().Select(l => $"{n} {l}"))];
    }

    [LinuxFact]
    public async Task Those_of_the_system_are_used() =>
        Assert.Equal(_names.Select(n => n + " system"), await UseAsync($".:bin::{Path.Combine(_folder, "system")}"));

    [LinuxTheory]
    [InlineData("/nonexistent")]
    [InlineData("/nonexistent:.::bin:./bin:")]
    public async Task One_that_only_lies_in_the_current_folder_is_not_installed(string path) => Assert.Empty(await UseAsync(path));

    /// <summary>This looks at the text of the program: whatever is started was found by its whole path first, or has it in the text, as what every Mac has.</summary>
    [Fact]
    public void Nothing_is_started_by_its_name_alone()
    {
        var at = AppContext.BaseDirectory;
        while (at is not null && !Directory.Exists(Path.Combine(at, "applecat.core", "src")))
        {
            at = Path.GetDirectoryName(at);
        }

        Assert.SkipWhen(at is null, "The tests run without the files they were made from");
        var starts = 0;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(at!, "src"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("/obj/", StringComparison.Ordinal) && !f.Contains("/bin/", StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(file);
            foreach (var start in Started().Matches(text).Select(m => m.Groups[1].Value))
            {
                starts++;
                Assert.True(start.StartsWith("\"/usr/bin/", StringComparison.Ordinal) || text.Contains($"const string {start} = \"/usr/bin/", StringComparison.Ordinal) || Regex.IsMatch(text, $@"\bPrograms\.Find\([^)]*\) is not {{ }} {Regex.Escape(start)}\)"), $"{Path.GetFileName(file)} starts {start}, which Programs.Find didn't give");
            }

            Assert.False(Others().IsMatch(text), $"{Path.GetFileName(file)} starts a program in another way");
        }

        Assert.Equal(10, starts);
    }

    /// <summary>What comes first in what a program is started with.</summary>
    [GeneratedRegex(@"(?:new ProcessStartInfo|(?<=Process\.Start\()(?:SystemPrograms\.)?Apart|Process\.Start)\((?!(?:SystemPrograms\.)?Apart\(|new ProcessStartInfo\()([^,)]*)")]
    private static partial Regex Started();

    [GeneratedRegex(@"new ProcessStartInfo\s*[{]|\bUseShellExecute\b|\.StartInfo\b|ProcessStartInfo \w+ = new")]
    private static partial Regex Others();
}
