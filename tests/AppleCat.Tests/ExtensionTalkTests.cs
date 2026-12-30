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


using System.Security.Cryptography;
using System.Text;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Core.Tests;
using AppleCat.Terminal;

namespace AppleCat.Tests;

/// <summary>The questions about scripts and plugins in the terminal, with the answers that the test types.</summary>
public sealed class ExtensionTalkTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-talk-").FullName;
    private readonly OpenWindowTests.Site _site = new();
    private readonly List<string> _asked = [];
    private readonly List<string> _told = [];
    private readonly List<string> _written = [];
    private readonly List<string> _typed = [];
    private readonly List<string?> _after = [];
    private readonly Queue<string?> _answers = new();
    private readonly Queue<bool> _agrees = new();

    public void Dispose()
    {
        _site.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private TestApp App() => new(folder: Path.Combine(_folder, "data"), web: _site);

    private ExtensionTalk Talk(TestApp app) => new(app.App, (question, _, _) =>
        {
            _asked.Add(question);
            return Task.FromResult(_answers.Dequeue() is { } answer ? new WrittenText(answer) : null);
        },
        question =>
        {
            _asked.Add(question);
            return Task.FromResult(_agrees.Dequeue());
        },
        _told.Add, _written.Add,
        command =>
        {
            _typed.Add(command);
            return Task.FromResult(true);
        },
        command =>
        {
            _after.Add(command?.Text);
            return Task.CompletedTask;
        });

    private static Task<bool>? Type(ExtensionTalk talk, TestApp app, string text) => talk.Own(Typed.Read(app.App, text)!.Value);

    private static void Put(TestApp app, string name, bool hasData = true)
    {
        var all = app.App.Extensions;
        Directory.CreateDirectory(all.ScriptFolder);
        File.WriteAllText(all.ScriptPath(name), $"// Says {name}.\n");
        if (hasData)
        {
            app.App.Settings.Extensions[name] = new() { Values = { ["loud"] = "on" } };
        }
    }

    [Theory]
    [InlineData("keep", true, 1)]
    [InlineData("DELETE", true, 0)]
    [InlineData("", false, 0)]
    [InlineData(null, false, 0)]
    [InlineData("/names", false, 0)]
    public void Removing_asks_for_a_whole_word(string? answer, bool isGone, int left) => OneThread.Run(async () =>
    {
        await using var app = App();
        Put(app, "greet");
        var talk = Talk(app);

        // The first letter isn't enough.
        _answers.Enqueue("d");
        _answers.Enqueue(answer);
        await Type(talk, app, "/script remove greet")!;
        Assert.StartsWith("When you remove greet, 1 setting stays behind", _asked[0], StringComparison.Ordinal);
        Assert.Equal(2, _asked.Count);
        Assert.Equal(isGone, !app.App.Extensions.Available(isPlugin: false).Contains("greet"));
        Assert.Equal(left, app.App.Extensions.LeftBehind().Left.Count);
        Assert.StartsWith(isGone ? "greet removed" : "Nothing was changed", Assert.Single(_told), StringComparison.Ordinal);
        Assert.Equal(isGone ? [] : [answer], _after);
    });

    [Fact]
    public void The_core_does_what_needs_no_question() => OneThread.Run(async () =>
    {
        await using var app = App();
        Put(app, "greet");
        Put(app, "plain", hasData: false);
        var talk = Talk(app);
        Assert.All(["/script remove greet -yes", "/script remove greet -data -yes", "/script remove plain", "/script remove nobody", "/script cleanup", "/script cleanup -all -yes",
            "/script update", "/script install nobody", "/script list", "/script", "/plugin remove greet"], text => Assert.Null(Type(talk, app, text)));
    });

    [Fact]
    public void Cleaning_up_says_that_passwords_are_not_counted() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(folder: Path.Combine(_folder, "data"), web: _site, secrets: new Locked());
        Put(app, "greet");
        Assert.Null(app.App.Extensions.Remove("greet", isPlugin: false));
        _answers.Enqueue("all");
        _agrees.Enqueue(true);
        await Type(Talk(app), app, "/script cleanup")!;
        const string Uncounted = "Their passwords and keys aren't counted here, because saved passwords can't be read now: the keyring is locked";
        Assert.StartsWith(Uncounted + ". 1 removed script left something behind", _asked[0], StringComparison.Ordinal);
        Assert.Equal("Deleted what greet left behind. No removed script left settings or files behind now. " + Uncounted, Assert.Single(_told));
    });

    private sealed class Locked : ISecretStore
    {
        public IReadOnlyCollection<string> Names => [];

        public string? Problem => "the keyring is locked";

        public string? Find(string name) => null;

        public void Keep(string name, string? value)
        {
        }
    }

    [Fact]
    public void Cleaning_up_lists_what_is_left_and_deletes_by_number() => OneThread.Run(async () =>
    {
        await using var app = App();
        foreach (var name in new[] { "greet", "meow", "purr" })
        {
            Put(app, name);
            Assert.Null(app.App.Extensions.Remove(name, isPlugin: false));
        }

        var talk = Talk(app);
        foreach (var answer in new[] { "4", "1, 3", "all", "all" })
        {
            _answers.Enqueue(answer);
        }

        foreach (var agrees in new[] { true, false, true })
        {
            _agrees.Enqueue(agrees);
        }

        await Type(talk, app, "/script cleanup")!;
        Assert.StartsWith("3. purr, script: 1 setting, removed on ", _written[0], StringComparison.Ordinal);
        Assert.StartsWith("1. greet", _written[2], StringComparison.Ordinal);
        Assert.StartsWith("3 removed scripts left something behind. Type the number", _asked[0], StringComparison.Ordinal);
        Assert.Contains("Delete what 2 scripts and plugins left behind?\ngreet: 1 setting\npurr: 1 setting.\nThis can't be undone", _asked[2], StringComparison.Ordinal);
        Assert.StartsWith("Deleted what 2 scripts and plugins left behind. 1 removed script left something behind", _asked[3], StringComparison.Ordinal);
        Assert.StartsWith("Nothing was changed. 1 removed script", _asked[5], StringComparison.Ordinal);
        Assert.Equal("Deleted what meow left behind. No removed script left anything behind now", Assert.Single(_told));
        Assert.Empty(app.App.Extensions.LeftBehind().Left);
    });

    private async Task<string> PackAsync(string name, string version, string more = "")
    {
        var file = Path.Combine(_folder, name + ".js");
        await File.WriteAllTextAsync(file, $"// Says {name}.\n// @author cats\n// @version {version}\n{more}", TestContext.Current.CancellationToken);
        var package = ExtensionPackage.OfScript(file);
        package.Save(file + ".zip");
        return file + ".zip";
    }

    private async Task OfferAsync(string name, string version, string more = "")
    {
        var path = await PackAsync(name, version, more);
        var package = ExtensionPackage.Open(path);
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        _site.Files[$"scripts/packages/{name}{ExtensionPackage.Ending}"] = bytes;
        _site.Files["scripts/index.json"] = Encoding.UTF8.GetBytes(new CatalogIndex([new(package.Info, [.. package.Uses], bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)))]).Write());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Updating_one_that_was_changed_asks_first(bool agrees) => OneThread.Run(async () =>
    {
        await OfferAsync("greet", "1.0.0");
        await using var app = App();
        var catalog = app.App.Catalog;
        Assert.Null(await catalog.RefreshAsync(TestContext.Current.CancellationToken));
        Assert.Null(await catalog.InstallAsync(catalog.Find("greet", isPlugin: false)!, loads: false, stop: TestContext.Current.CancellationToken));
        await OfferAsync("greet", "2.0.0");
        var talk = Talk(app);

        // Just as it came, so there is nothing to ask.
        Assert.True(await Type(talk, app, "/script update greet")!);
        Assert.Equal(["/script update greet"], _typed);
        Assert.Empty(_asked);

        await File.AppendAllTextAsync(app.App.Extensions.ScriptPath("greet"), "// Mine.\n", TestContext.Current.CancellationToken);
        _agrees.Enqueue(agrees);
        await Type(talk, app, "/script update greet")!;
        Assert.StartsWith("You changed greet since you got it", Assert.Single(_asked), StringComparison.Ordinal);
        Assert.Equal(agrees ? "/script update greet -yes" : "/script update greet", _typed[^1]);
        Assert.Equal(agrees ? [] : ["Nothing was changed"], _told);
    });

    [Fact]
    public void A_library_of_the_site_is_told_before_a_file_takes_its_place() => OneThread.Run(async () =>
    {
        const string Library = "// @kind library\napplecat.provide({});\n";
        await OfferAsync("tally", "1.0.0", Library);
        await using var app = App();
        var catalog = app.App.Catalog;
        Assert.Null(await catalog.RefreshAsync(TestContext.Current.CancellationToken));
        Assert.Null(await catalog.InstallAsync(catalog.Find("tally", isPlugin: false)!, loads: false, stop: TestContext.Current.CancellationToken));
        var talk = Talk(app);
        foreach (var (version, isToldOf) in new[] { ("99.0.0", true), ("99.1.0", false) })
        {
            _agrees.Enqueue(true);
            await talk.InstallAsync(await PackAsync("tally", version, Library));
            Assert.Equal(isToldOf, _asked[^1].Contains("The library tally 1.0.0 that you have didn't come from a file", StringComparison.Ordinal));
            Assert.StartsWith("tally installed", _told[^1], StringComparison.Ordinal);
        }

        Assert.Contains("Uses: nothing that AppleCat can see", _written);
    });

    /// <summary>A site that never gives anything.</summary>
    private sealed class Silent : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return new();
        }
    }

    [Fact]
    public void Escape_stops_an_install_while_a_library_is_on_its_way() => OneThread.Run(async () =>
    {
        using var web = new Silent();
        await using var app = new TestApp(folder: Path.Combine(_folder, "data"), web: web);
        _agrees.Enqueue(true);

        // Someone goes on typing first, which stops nothing.
        _answers.Enqueue("hello");
        _answers.Enqueue(null);
        await Talk(app).InstallAsync(await PackAsync("quiz", "1.0.0", "// @uses tally 1.0.0\n"));
        Assert.Equal(["Getting the library tally from AppleCat's site. To cancel, press Escape.", "Still getting it. To cancel, press Escape."], _asked[1..]);
        Assert.Equal("Canceled. Nothing was installed", Assert.Single(_told));
        Assert.Empty(app.App.Extensions.Available(isPlugin: false));
    });
}
