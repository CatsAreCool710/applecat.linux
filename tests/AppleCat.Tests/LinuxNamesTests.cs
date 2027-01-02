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

using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Forms;
using AppleCat.Linux;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>The names that only the Linux versions save.</summary>
public sealed class LinuxNamesTests
{
    [Fact]
    public void The_guide_has_the_keys_of_the_menus() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        using var actions = new ChatActions(app.App, new TestWindow(app.App) { Editing = new GuideTests.NoEditing() });
        Assert.Equal("", string.Join('\n', GuideTests.WrongKeys(actions)));
    });

    /// <summary>It depends on where the passwords are, so it isn't among the others.</summary>
    private static readonly NamedSetting<Preferences> _passwords = ChatApp.PasswordStorageOf(LinuxSecrets.Open("/nonexistent", []));

    [LinuxFact]
    public void No_setting_or_choice_goes_away() =>
        SavedNames.Check(SavedNamesTests.List, "/set ", LinuxSettings.All.Union(LinuxSettings.OfTerminal, EqualityComparer<NamedSetting<Preferences>>.Create((a, b) => a!.Name == b!.Name && a.Choices.Length == b.Choices.Length, s => s.Name.GetHashCode(StringComparison.Ordinal))).ToImmutableArray().AddRange(TerminalOptions.All)
            // This one was only here at first, and is the core's now.
            .Add(Options.Program.Single(o => o.Name == "speech_fallback_voice"))
            .Add(_passwords)
            .SelectMany(s => s.Choices.Select(c => $"/set {s.Name} {c}").Prepend("/set " + s.Name))
            .Concat(TerminalOptions.Parts.Append("time").Select(p => $"/set {TerminalOptions.StatusParts.Name} {p}")));

    /// <summary>
    /// The website has every setting. Those that only Linux has, or the terminal version on a Mac, are in a
    /// file beside each guide, which this test writes when APPLECAT_WRITE_SETTINGS is 1.
    /// </summary>
    [LinuxFact]
    public void The_guides_have_the_settings_that_only_Linux_has()
    {
        List<string> old = [];
        foreach (var (name, settings) in new[]
        {
            ("guide/settings.tsv", LinuxSettings.All.Add(_passwords)),
            ("terminal/settings.tsv", LinuxSettings.OfTerminal.AddRange(TerminalOptions.All).Add(_passwords)),
            ("terminal/settings-mac.tsv", LinuxSettings.OfMac().AddRange(TerminalOptions.OfMac()).Add(ChatApp.PasswordStorageOf(LinuxSecrets.OpenOnMac("/nonexistent")))),
        })
        {
            var file = Path.Combine(Path.GetDirectoryName(SavedNamesTests.List)!, "..", "..", "docs", name);
            var text = string.Concat(settings.Select(s => $"{s.Section}\t{s.Name}\t{s.About}\t{string.Join(", ", s.Choices)}\n"));
            Assert.All(text.Split('\n')[..^1], l => Assert.Equal(4, l.Split('\t').Length));
            if (Environment.GetEnvironmentVariable("APPLECAT_WRITE_SETTINGS") == "1")
            {
                File.WriteAllText(file, text);
            }

            if (!File.Exists(file) || File.ReadAllText(file).ReplaceLineEndings("\n") != text)
            {
                old.Add($"docs/{name} is out of date. Run the tests with APPLECAT_WRITE_SETTINGS=1 to write it anew.");
            }
        }

        Assert.Equal("", string.Join('\n', old));
    }

    [Fact]
    public void Nothing_goes_away_from_the_files_of_the_terminal() =>
        SavedNames.Check(SavedNamesTests.List, "terminal.json ", new[] { typeof(TerminalSettings), typeof(SavedSplit) }
            .SelectMany(t => t.GetProperties().Select(p => $"terminal.json {t.Name}.{p.Name}")));

    /// <summary>Without these, saved passwords can't be read any more.</summary>
    [LinuxFact]
    public void The_key_of_the_passwords_is_found_again()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var secrets = LinuxSecrets.Open(folder.FullName, [new Drawer()]);
            using var note = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder.FullName, "secrets.key")));
            IKeyPlace[] places = [new Keyring(), new SystemCredential()];
            SavedNames.Check(SavedNamesTests.List, "secrets.key ", note.RootElement.EnumerateObject().Select(p => "secrets.key " + p.Name)
                .Concat(places.Select(p => p.Name).Concat(new[] { PasswordStorage.Folder, PasswordStorage.Password }.Select(PlaceIn)).Append("none").Select(p => "secrets.key Place " + p)));

            string PlaceIn(PasswordStorage storage)
            {
                Assert.Null(secrets.Change(storage, "cats"));
                using var changed = JsonDocument.Parse(File.ReadAllText(Path.Combine(folder.FullName, "secrets.key")));
                return changed.RootElement.GetProperty("Place").GetString()!;
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_later_terminal_setting_is_saved_after_the_busy_drive_is_free() => OneThread.Run(async () =>
    {
        var folder = Directory.CreateTempSubdirectory();
        using var release = new ManualResetEventSlim();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellation = TestContext.Current.CancellationToken;
        var own = TerminalSettings.Load(folder.FullName);
        var caller = Environment.CurrentManagedThreadId;
        var synchronous = false;
        try
        {
            var first = own.SaveAsync(bytes =>
            {
                synchronous = Environment.CurrentManagedThreadId == caller;
                started.SetResult();
                if (!synchronous && release.Wait(TimeSpan.FromSeconds(5), cancellation))
                {
                    File.WriteAllBytes(Path.Combine(folder.FullName, "terminal.json"), bytes);
                }
            });
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellation);
            own.WasAskedForReader = true;
            var next = own.SaveAsync();
            own.WasAskedForReader = false;
            Assert.False(synchronous);
            Assert.False(first.IsCompleted);
            Assert.False(next.IsCompleted);
            Assert.Same(next, own.Saved);
            release.Set();
            Assert.Null(await next.WaitAsync(TimeSpan.FromSeconds(5), cancellation));
            Assert.True(TerminalSettings.Load(folder.FullName).WasAskedForReader);
        }
        finally
        {
            release.Set();
            await own.Saved.WaitAsync(TimeSpan.FromSeconds(5), cancellation);
            folder.Delete(recursive: true);
        }
    });

    [Theory]
    [InlineData(null)]
    [InlineData("Drive full")]
    public async Task The_old_status_bar_setting_stays_until_the_new_one_is_saved(string? failure)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "terminal.json"), """{ "ShowsStatusBar": false }""");
            var preferences = new Preferences();
            var own = TerminalSettings.Load(folder.FullName);
            var save = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var moving = own.MoveAsync(preferences, () => save.Task);
            Assert.Equal("off", TerminalOptions.StatusBar.Read(preferences));
            Assert.False(moving.IsCompleted);

            // Saving a new split while the shared file is busy mustn't lose the old choice either.
            Assert.Null(await own.SaveAsync());
            var during = TerminalSettings.Load(folder.FullName);
            save.SetResult(failure);
            Assert.Equal(failure, await moving.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
            Assert.False(during.ShowsStatusBar);
            Assert.False(during.HasTopLineAgain);
            var after = TerminalSettings.Load(folder.FullName);
            Assert.Equal(failure is null ? (bool?)null : false, after.ShowsStatusBar);
            Assert.Equal(failure is null, after.HasTopLineAgain);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("true", "on")]
    [InlineData("false", "off")]
    public async Task The_status_bar_stays_as_it_was_before_it_was_a_setting(string saved, string expected)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(folder.FullName, "terminal.json"), $$"""{ "ShowsStatusBar": {{saved}} }""");
            var preferences = new Preferences();
            var own = TerminalSettings.Load(folder.FullName);
            var savedOnce = false;
            Assert.Null(await own.MoveAsync(preferences, () =>
            {
                savedOnce = true;
                return Task.FromResult<string?>(null);
            }));
            Assert.True(savedOnce);
            Assert.Equal(expected, TerminalOptions.StatusBar.Read(preferences));

            // Once is enough. What the user chooses after that stays.
            Assert.Null(await TerminalSettings.Load(folder.FullName).MoveAsync(preferences, () => throw new InvalidOperationException("Saved twice")));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData("on", "on")]
    [InlineData("off", "off")]
    public async Task The_top_line_comes_back_once_where_a_screen_reader_had_turned_it_off(string reader, string expected)
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var preferences = new Preferences();
            Assert.Null(TerminalOptions.ScreenReader.Write(preferences, reader));
            Assert.Null(TerminalOptions.TopicBar.Write(preferences, "off"));
            var own = TerminalSettings.Load(folder.FullName);
            var savedOnce = false;
            Assert.Null(await own.MoveAsync(preferences, () =>
            {
                savedOnce = true;
                return Task.FromResult<string?>(null);
            }));
            Assert.True(savedOnce);
            Assert.Equal(expected, TerminalOptions.TopicBar.Read(preferences));

            Assert.Null(TerminalOptions.TopicBar.Write(preferences, "off"));
            Assert.Null(await TerminalSettings.Load(folder.FullName).MoveAsync(preferences, () => throw new InvalidOperationException("Saved twice")));
            Assert.Equal("off", TerminalOptions.TopicBar.Read(preferences));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private sealed class Drawer : IKeyPlace
    {
        public string Name => "drawer";

        public string? Keep(byte[] key) => "here";

        public bool Lacks(string where) => false;

        public byte[]? Find(string where) => null;
    }
}

/// <summary>Starting the terminal version sets what the terminal can do for the whole program, and other tests go by that. So this runs alone.</summary>
[CollectionDefinition(nameof(TerminalNamesTests), DisableParallelization = true)]
[Collection(nameof(TerminalNamesTests))]
public sealed class TerminalNamesTests
{
    [Fact]
    public void A_key_does_again_what_it_did_before()
    {
        Assert.SkipUnless(NativeLibrary.TryLoad("libreadline.so.8", out _), "GNU Readline isn't installed");
        Readline.Start("");
        try
        {
            var pressed = 0;
            Readline.Put("cats", 1);
            Readline.Bind("\v", () => pressed++);
            Readline.Bind("\v", () => pressed += 10);
            Readline.Take("\v"u8);
            Assert.Equal((10, "cats"), (pressed, Readline.Text));

            Readline.Unbind("\v");
            Readline.Take("\v"u8);
            Assert.Equal((10, "c"), (pressed, Readline.Text));

            // One that did nothing does nothing again.
            Readline.Bind("\e[24~", () => pressed++);
            Assert.True(Readline.IsBound("\e[24~"));
            Readline.Unbind("\e[24~");
            Assert.False(Readline.IsBound("\e[24~"));
        }
        finally
        {
            Readline.Put("");
            Readline.End();
        }
    }

    [Fact]
    public void No_action_of_the_terminal_goes_away()
    {
        var (abilities, charset, hasWideSigns) = (Abilities.Now, Charset.Now, Letters.HasWideSigns);
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            // This test has no main loop to finish moving settings from an earlier version.
            File.WriteAllText(Path.Combine(folder.FullName, "terminal.json"), """{ "HasTopLineAgain": true }""");
            using var app = new TerminalApp(new Loop(), folder.FullName);
            SavedNames.Check(SavedNamesTests.List, "terminal/", ((IClientActions)app).Actions.Select(a => "terminal/" + a.Name));

            // The first question about the nick has nothing in it, and nobody is known by their name on this computer.
            Assert.Equal("", app.NickToOffer);
            Assert.Matches("^guest[1-9][0-9]{3}$", app.UsualNick);
            Assert.True(TerminalApp.CanBeNick(app.UsualNick));
            Assert.Equal("Quit", Assert.Single(((IClientActions)app).Actions, a => a.Name == "exit").About);
        }
        finally
        {
            (Abilities.Now, Charset.Now, Letters.HasWideSigns) = (abilities, charset, hasWideSigns);
            folder.Delete(recursive: true);
        }
    }
}
