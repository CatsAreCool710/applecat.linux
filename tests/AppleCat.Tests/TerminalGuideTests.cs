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
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>The guide of the terminal version, against what is there.</summary>
public sealed partial class TerminalGuideTests
{
    /// <summary>Two are of a plugin, as examples.</summary>
    private static readonly string[] _others = ["roomtemp"];

    [Fact]
    public void The_usage_names_the_guide_setup_and_plain_layout()
    {
        Assert.Contains("/guide", Terminal.Program.Usage, StringComparison.Ordinal);
        Assert.Contains("/setup", Terminal.Program.Usage, StringComparison.Ordinal);
        Assert.Contains("/set terminal_layout plain", Terminal.Program.Usage, StringComparison.Ordinal);
    }

    [Fact]
    public void The_guide_names_the_accessibility_settings() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Client = new Client();
        var both = Guide.Named("look")!.Text + Guide.Named("screen-readers")!.Text;
        var names = Options.Offered(app.App).Where(o => o.Section == "accessibility").Select(o => o.Name);
        Assert.All(names.Union(["high_contrast", "nick_shapes", "theme"]), name => Assert.Contains(name, both, StringComparison.Ordinal));
        Assert.Contains("/set -section accessibility", both, StringComparison.Ordinal);
        Assert.Contains("/set theme light", both, StringComparison.Ordinal);
        Assert.Contains("/set theme dark", both, StringComparison.Ordinal);
    });

    [Fact]
    public void Pages_on_the_website_have_their_terminal_addresses()
    {
        var text = string.Join('\n', Guide.Chapters.Select(c => c.Text));
        foreach (var page in new[] { "scripting", "games", "plugins" })
            Assert.Contains($"({Catalog.Site}{(OperatingSystem.IsMacOS() ? "mac-" : "")}terminal/{page}/)", text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sections_named_in_the_guide_exist() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Client = new Client();
        app.App.SystemSettings = TerminalOptions.All;
        var sections = SettingSections.In(app.App);
        // In the rendered text, a word after the example /set -section alone looks like a section name.
        var assembly = typeof(Guide).Assembly;
        var chapters = assembly.GetManifestResourceNames().Where(n => n.StartsWith("Guide/", StringComparison.Ordinal)).ToArray();
        Assert.Equal(Guide.Chapters.Count, chapters.Length);
        foreach (var chapter in chapters)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(chapter)!);
            var text = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
            foreach (Match m in Section().Matches(text))
                Assert.Contains(m.Groups[1].Value, sections);
        }
    });

    [GeneratedRegex(@"/set -section ([a-z_]+)")]
    private static partial Regex Section();

    [Fact]
    public void The_examples_turn_muting_off_and_restore_the_usual_sounds()
    {
        Assert.Contains("/chanset muted off", Guide.Named("buffers")!.Text, StringComparison.Ordinal);
        Assert.Contains("/soundtheme default", Guide.Named("sound-themes")!.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_help_channel_has_its_address_in_the_text()
    {
        var chapter = Assert.Single(Guide.Chapters, c => c.Name == "troubleshooting");
        Assert.Contains("#applecat on irc.stormux.org (ircs://irc.stormux.org:6697/applecat)", chapter.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Links_go_to_chapters_and_to_the_web()
    {
        Assert.InRange(Guide.Chapters.Count, 10, 30);
        Assert.Distinct(Guide.Chapters.Select(c => c.Title));
        Assert.Equal("", string.Join('\n', Guide.Chapters.SelectMany(c => c.Links.Where(l => !l.Target.StartsWith("https://", StringComparison.Ordinal)
            && Guide.Chapters.All(o => o.Name != l.Target)).Select(l => $"{c.Name}: {l.Target}"))));
    }

    /// <summary>A name that goes away or changes has to go from the guide too.</summary>
    [Fact]
    public void What_it_names_is_there() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        app.App.Client = new Client();
        HashSet<string> settings = [.. Options.Offered(app.App).Select(o => o.Name), .. File.ReadLines(SavedNamesTests.List).Where(n => n.StartsWith("/set ", StringComparison.Ordinal)).Select(n => n[5..])];
        HashSet<string> commands = [.. Commands.Offered(app.App).SelectMany(c => c.Aliases.Prepend(c.Name)), .. app.App.Settings.Aliases.Select(a => a.Key), .. _others,
            .. File.ReadLines(SavedNamesTests.List).Where(n => n.StartsWith("terminal/", StringComparison.Ordinal)).Select(n => n[9..])];
        HashSet<string> words = [.. Options.Offered(app.App).SelectMany(o => o.Choices), .. Sounds.All.Select(i => i.File)];
        List<string> wrong = [];
        foreach (var name in typeof(Guide).Assembly.GetManifestResourceNames().Where(n => n.StartsWith("Guide/", StringComparison.Ordinal)))
        {
            using var reader = new StreamReader(typeof(Guide).Assembly.GetManifestResourceStream(name)!);
            var text = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
            Assert.StartsWith("# ", text, StringComparison.Ordinal);
            Assert.Single(text.Split('\n'), l => l.StartsWith("# ", StringComparison.Ordinal));
            wrong.AddRange(Typed().Matches(text).Select(m => m.Groups[1].Value).Where(n => !commands.Contains(n)).Select(n => $"{name}: /{n}"));
            wrong.AddRange(Sets().Matches(text).Select(m => m.Groups[1].Value).Where(n => n != "NAME" && !settings.Contains(n) && !settings.Any(s => n is [.., '_'] or "color" or "speech" && s.StartsWith(n, StringComparison.Ordinal)))
                .Select(n => $"{name}: /set {n}"));
            wrong.AddRange(OfNetworks().Matches(text).Select(m => m.Groups[1].Value).Where(n => Options.Find(Options.Network, n).IsEmpty).Select(n => $"{name}: /network set {n}"));
            wrong.AddRange(OfBuffers().Matches(text).Select(m => m.Groups[1].Value).Where(n => Options.Here.All(o => o.Name != n)).Select(n => $"{name}: /chanset {n}"));

            // What is told by its name alone is a setting, a choice of one, or a sound.
            wrong.AddRange(Alone().Matches(text).Select(m => m.Groups[1].Value).Where(n => n.Contains('_', StringComparison.Ordinal) && !settings.Contains(n) && !words.Contains(n) && !settings.Any(s => s.StartsWith(n, StringComparison.Ordinal)))
                .Select(n => $"{name}: {n}"));
        }

        if (wrong.Count > 0)
        {
            Assert.Fail(string.Join("; ", wrong.Distinct()));
        }
    });

    [Fact]
    public void A_chapter_is_found_and_read_by_its_parts()
    {
        var networks = Guide.Named("networks")!;
        Assert.Same(networks, Guide.Named("Networks"));
        Assert.Same(networks, Guide.Named($"{Guide.Chapters.ToList().IndexOf(networks) + 1}"));
        Assert.Same(Guide.Named("encryption-files"), Guide.Named("Encryption and files"));
        Assert.Null(Guide.Named("0"));
        Assert.Null(Guide.Named("certificates"));
        Assert.Contains("(https://github.com/CatsAreCool710/applecat.linux/issues)", Guide.Named("troubleshooting")!.Text, StringComparison.Ordinal);

        // Together, they are all of it.
        Assert.All(Guide.Chapters, c =>
        {
            var parts = Guide.PartsOf(c);
            Assert.NotEmpty(parts);
            Assert.All(parts, p => Assert.StartsWith(p.Title, Guide.TextOf(c, p), StringComparison.Ordinal));
            Assert.Equal(c.Text.Trim(), string.Join("\n\n", parts.Select(p => Guide.TextOf(c, p)).Prepend(Guide.BeginningOf(c)).Where(t => t.Length > 0)));
        });
    }

    /// <summary>A command in a line of its own, or in the text.</summary>
    [GeneratedRegex(@"(?:`|^ {4,}(?:\[[^\]]*\] )?)/([a-z_][a-z0-9_]*)", RegexOptions.Multiline)]
    private static partial Regex Typed();

    [GeneratedRegex(@"/set (?!NAME)(?:-(?!section)[a-z]+ )?([a-z_][a-z0-9_]*(?:\.[a-z_]+)?)")]
    private static partial Regex Sets();

    [GeneratedRegex(@"/network set (?:-network Example )?([a-z_][a-z0-9_]*)")]
    private static partial Regex OfNetworks();

    [GeneratedRegex(@"/chanset (?:-[a-z]+ )?([a-z_][a-z0-9_]*)")]
    private static partial Regex OfBuffers();

    [GeneratedRegex("`([a-z_][a-z0-9_]*)`")]
    private static partial Regex Alone();

    /// <summary>A program that has no windows.</summary>
    private sealed class Client : IClientActions
    {
        public IReadOnlyList<ClientAction> Actions => [];

        public string Input { get; set; } = "";

        public bool Can(ClientAbility ability) => false;

        public string? Bind(string action, string? keys) => null;
    }
}
