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

namespace AppleCat.Desktop;

/// <summary>Finds what is to be checked in a message that is being written, and the dictionaries for it.</summary>
internal static partial class Spelling
{
    /// <summary>Where the packages of the distributions put dictionaries.</summary>
    private static readonly string[] Usual = ["/usr/share/hunspell", "/usr/share/myspell", "/usr/share/myspell/dicts", "/usr/local/share/hunspell"];

    private static readonly string[] Locales = ["LC_ALL", "LC_MESSAGES", "LANG"];

    /// <summary>The folders to look in, with those first that the user has set for all programs that use such dictionaries.</summary>
    public static IReadOnlyList<string> Folders =>
        [.. (Environment.GetEnvironmentVariable("DICPATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries),
            .. FoldersIn(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Environment.GetEnvironmentVariable("XDG_DATA_HOME"), Environment.GetEnvironmentVariable("XDG_DATA_DIRS"))];

    internal static IReadOnlyList<string> FoldersIn(string home, string? dataHome, string? dataDirs)
    {
        var user = Path.IsPathFullyQualified(dataHome ?? "") ? dataHome! : Path.Combine(home, ".local", "share");
        var shared = (string.IsNullOrEmpty(dataDirs) ? "/usr/local/share:/usr/share" : dataDirs).Split(':');
        return [.. shared.Prepend(user).Where(Path.IsPathFullyQualified)
            .SelectMany(dir => new[] { Path.Combine(dir, "hunspell"), Path.Combine(dir, "myspell") })
            .Concat(Usual).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>The language of the system, such as "en-US".</summary>
    public static string SystemLanguage => LanguageOf(Locales.Select(Environment.GetEnvironmentVariable).FirstOrDefault(v => v is { Length: > 0 }));

    /// <summary>What a locale such as "de_DE.UTF-8" has for a language. One without any is English.</summary>
    internal static string LanguageOf(string? locale)
    {
        var name = (locale ?? "").Split('.', '@')[0].Replace('_', '-');
        return name is "" or "C" or "POSIX" ? "en-US" : name;
    }

    /// <summary>
    /// The dictionary for a language, or null. With only a language, any country will do. With a country it
    /// has to be that one, since spelling differs, unless nobody chose it.
    /// </summary>
    /// <param name="isChosen">The user asked for this language, and not only the system has it.</param>
    public static string? Find(string language, bool isChosen, IReadOnlyList<string> folders)
    {
        var wanted = language.Trim().Replace('-', '_');
        var only = wanted.Split('_')[0];
        if (only.Length == 0)
        {
            return null;
        }

        var all = folders.Where(Directory.Exists).SelectMany(f => Directory.EnumerateFiles(f, "*.dic")).Where(f => File.Exists(Path.ChangeExtension(f, ".aff"))).ToList();
        string? Named(string name) => all.Find(f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase));
        if (Named(wanted) is { } exact)
        {
            return exact;
        }

        // Most languages have a country with the same letters, and English is found most often as that of the US.
        return isChosen && wanted != only ? null
            : Named(only) ?? Named($"{only}_{only}") ?? Named(only + "_US")
            ?? all.Where(f => Path.GetFileName(f).StartsWith(only + "_", StringComparison.OrdinalIgnoreCase)).Order(StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>What to do when there is none. The distributions name the packages in both ways.</summary>
    public static string Missing(string language)
    {
        var name = language.Replace('_', '-').ToLowerInvariant();
        var only = name.Split('-')[0];
        return $"Spelling can't be checked, as there is no dictionary for {language}. It is usually in a package named hunspell-{only}{(name == only ? "" : $" or hunspell-{name}")}, which puts it in /usr/share/hunspell";
    }

    /// <summary>The words that can be spelled wrong. Links, channels, names of files and the like aren't words.</summary>
    public static List<(int Start, int Length)> WordsIn(string text)
    {
        List<(int Start, int Length)> words = [];
        var at = 0;
        foreach (var gap in Gaps().EnumerateMatches(text))
        {
            Add(at, gap.Index);
            at = gap.Index + gap.Length;
        }

        Add(at, text.Length);
        return words;

        void Add(int start, int end)
        {
            if (end - start < 2 || NoWords().IsMatch(text.AsSpan(start, end - start)))
            {
                return;
            }

            foreach (var word in Words().EnumerateMatches(text.AsSpan(start, end - start)))
            {
                if (word.Length > 1 && !Inner().IsMatch(text.AsSpan(start + word.Index, word.Length)))
                {
                    words.Add((start + word.Index, word.Length));
                }
            }
        }
    }

    /// <summary>What is between words, which includes the codes for colors and styles.</summary>
    [GeneratedRegex(@"\x03(\d{1,2}(,\d{1,2})?)?|\x04([0-9a-fA-F]{6}(,[0-9a-fA-F]{6})?)?|[\x00-\x1f\s]")]
    private static partial Regex Gaps();

    /// <summary>A sign at the start, or something inside, that words don't have.</summary>
    [GeneratedRegex(@"^[(""'\[]*([#&@/~]|www\.|:\w+:)|[\d@_`\\=]|://|[\p{L}\p{M}]\.[\p{L}\p{M}]", RegexOptions.IgnoreCase)]
    private static partial Regex NoWords();

    [GeneratedRegex(@"[\p{L}\p{M}]+(['\u2019][\p{L}\p{M}]+)*")]
    private static partial Regex Words();

    /// <summary>A capital after a small letter, as many names have.</summary>
    [GeneratedRegex(@"\p{Ll}\p{Lu}")]
    private static partial Regex Inner();
}
