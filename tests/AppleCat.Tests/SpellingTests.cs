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

using AppleCat.Core;
using AppleCat.Core.Tests;
using AppleCat.Desktop;

namespace AppleCat.Tests;

public sealed class SpellingTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("applecat-tests-").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("hello, wrold!", "hello wrold")]
    [InlineData("don't say \u201cit\u2019s\u201d a", "don't say it\u2019s")]
    [InlineData("see https://exmple.org/pag or www.exmple.org, exmple.org and me@exmple.org", "see or and")]
    [InlineData("#chanel (#other) @nick &local :smile: ~/fil /usr/bin fil_name 3rd x=y `cod`", "")]
    [InlineData("AppleCat has well-known and/or", "has well known and or")]
    [InlineData("\u00034,12red\u0003 \u0002bold\u0002 \u0004ff0000hex", "red bold hex")]
    [InlineData("\U0001F600 caf\u00e9 nai\u0308ve", "caf\u00e9 nai\u0308ve")]
    [InlineData("", "")]
    public void Only_words_are_checked(string text, string expected) =>
        Assert.Equal(expected, string.Join(' ', Spelling.WordsIn(text).Select(w => text.Substring(w.Start, w.Length))));

    [Theory]
    [InlineData("de_DE.UTF-8", "de-DE")]
    [InlineData("sr_RS@latin", "sr-RS")]
    [InlineData("C.UTF-8", "en-US")]
    [InlineData(null, "en-US")]
    public void The_language_of_the_system_is_that_of_its_locale(string? locale, string expected) => Assert.Equal(expected, Spelling.LanguageOf(locale));

    [Fact]
    public void Right_words_need_no_comparison_with_anyone_in_the_channel() => OneThread.Run(async () =>
    {
        await using var app = new TestApp(new NetworkConfig { Name = "Net", Host = "server.test", Nick = "me", ConnectAtStart = false });
        var cats = app.Network.Open("#cats", ConversationKind.Channel);
        for (var i = 0; i < 5000; i++)
        {
            cats.People.Add(new(new(new($"nick{i}"), ""), cats));
        }

        Write("en_US", "hello");
        var speller = new Speller([_folder]);
        var preferences = new Preferences { SpellingLanguage = "en-US" };
        await speller.UseAsync(preferences);
        Assert.True(speller.IsReady);
        var reads = 0;
        Conversation Here()
        {
            reads++;
            return cats;
        }

        var text = string.Join(' ', Enumerable.Repeat("hello", 1000));
        Assert.Empty(SpellingMarks.Wrong(text, null, preferences, speller, Here));
        Assert.Equal(0, reads);
        Assert.Equal([(0, 5), (6, 5)], SpellingMarks.Wrong("wrold wrold", null, preferences, speller, Here));
        Assert.Equal(1, reads);
    });

    [Fact]
    public void Dictionaries_in_the_user_and_system_data_folders_come_first()
    {
        var user = Path.Combine(_folder, "user");
        var store = Path.Combine(_folder, "store");
        var other = Path.Combine(_folder, "other");
        var paths = Spelling.FoldersIn(_folder, user, $"{store}:relative:{other}");
        Assert.Equal(
            [Path.Combine(user, "hunspell"), Path.Combine(user, "myspell"), Path.Combine(store, "hunspell"),
                Path.Combine(store, "myspell"), Path.Combine(other, "hunspell"), Path.Combine(other, "myspell")],
            paths.Take(6));
        Assert.Contains("/usr/share/myspell/dicts", paths);
        Assert.DoesNotContain("relative/hunspell", paths);
        foreach (var folder in new[] { paths[0], paths[3] })
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "yo_BE.aff"), "");
            File.WriteAllText(Path.Combine(folder, "yo_BE.dic"), "0");
        }

        Assert.Equal(Path.Combine(paths[0], "yo_BE.dic"), Spelling.Find("yo-BE", true, paths.Take(6).ToList()));
        Assert.Equal(Path.Combine(paths[3], "yo_BE.dic"), Spelling.Find("yo-BE", true, paths.Skip(2).Take(4).ToList()));
        Assert.Equal(Path.Combine(_folder, ".local/share/hunspell"), Spelling.FoldersIn(_folder, "relative", null)[0]);
    }

    [Fact]
    public void A_dictionary_is_found_by_its_language()
    {
        foreach (var name in new[] { "de_AT", "de_DE", "en_GB", "en_US", "es_MX", "eo" })
        {
            Write(name, "word");
        }

        File.WriteAllText(Path.Combine(_folder, "fr_FR.dic"), "0");
        string? Find(string language, bool isChosen = true) => Path.GetFileNameWithoutExtension(Spelling.Find(language, isChosen, ["/no/such/folder", _folder]));
        Assert.Equal("en_GB", Find("en-GB"));
        Assert.Equal("en_GB", Find("EN_gb"));
        Assert.Equal("en_US", Find("en"));
        Assert.Equal("de_DE", Find("de"));
        Assert.Equal("es_MX", Find("es"));
        Assert.Equal("eo", Find("eo"));

        // Someone who asks for the English of Canada doesn't get another one without knowing.
        Assert.Null(Find("en-CA"));
        Assert.Equal("en_US", Find("en-DK", isChosen: false));

        // The other half of it is missing.
        Assert.Null(Find("fr-FR"));
        Assert.Null(Find(""));
        Assert.Contains("named hunspell-en or hunspell-en-ca,", Spelling.Missing("en-CA"), StringComparison.Ordinal);
        Assert.Contains("named hunspell-eo,", Spelling.Missing("eo"), StringComparison.Ordinal);
    }

    [Fact]
    public void Words_are_right_when_the_dictionary_or_the_user_says_so() => OneThread.Run(async () =>
    {
        Write("en_US", "hello", "world", "it's");
        var speller = new Speller([_folder]);
        var p = new Preferences { SpellingLanguage = "en-US", SpellingWords = ["wrold"] };
        Assert.False(speller.IsWrong("helo"));
        Assert.False(await speller.UseAsync(p));
        Assert.True(speller.IsReady);
        Assert.Null(speller.Problem);
        Assert.False(speller.IsWrong("Hello"));
        Assert.False(speller.IsWrong("it\u2019s"));
        Assert.False(speller.IsWrong("Wrold"));
        Assert.True(speller.IsWrong("helo"));
        Assert.Contains("hello", speller.Suggest("helo"));

        // Another script isn't what this dictionary is for.
        Assert.False(speller.IsWrong("привет"));

        var changes = 0;
        speller.Changed += () => changes++;
        speller.Ignore("helo");
        Assert.False(speller.IsWrong("Helo"));
        p.SpellingWords = [];
        Assert.False(await speller.UseAsync(p));
        Assert.True(speller.IsWrong("wrold"));
        Assert.Equal(2, changes);

        p.SpellingLanguage = "de-DE";
        Assert.True(await speller.UseAsync(p));
        Assert.Contains("no dictionary for de-DE", speller.Problem, StringComparison.Ordinal);
        Assert.False(speller.IsWrong("helo"));

        p.ChecksSpelling = false;
        Assert.True(await speller.UseAsync(p));
        Assert.Null(speller.Problem);
    });

    [Fact]
    public void The_page_says_why_spelling_isnt_checked() => OneThread.Run(async () =>
    {
        await using var app = new TestApp();
        Assert.Contains("No dictionary here", Texts("No dictionary here"));
        Assert.DoesNotContain("No dictionary here", Texts(null));

        string Texts(string? problem)
        {
            var pages = Forms.SettingsPages.Make(new Forms.SettingsHost(app.App, []) { HasSpelling = true, SpellingProblem = problem }, new Answers());
            var tab = pages.All.SelectMany(p => p.Tabs).Single(t => t.Title == "Spelling");
            return string.Join('\n', tab.Fields.Select(f => f.Label));
        }
    });

    private void Write(string name, params string[] words)
    {
        File.WriteAllText(Path.Combine(_folder, name + ".aff"), "SET UTF-8\nTRY esianrtolcdugmphbyfvkwz\n");
        File.WriteAllLines(Path.Combine(_folder, name + ".dic"), [words.Length.ToString(System.Globalization.CultureInfo.InvariantCulture), .. words]);
    }
}
