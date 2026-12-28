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

using System.Text;
using AppleCat.Core;
using WeCantSpell.Hunspell;

namespace AppleCat.Desktop;

/// <summary>Knows how words are written. GTK has nothing for it, so it uses the dictionaries that are installed. All windows share it.</summary>
internal sealed class Speller(IReadOnlyList<string>? folders = null)
{
    /// <summary>How many different suggestions are worth going through.</summary>
    private const int Most = 7;

    private readonly Dictionary<string, bool> _known = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ignored = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _own = [];
    private (bool IsOn, string Language)? _used;
    private WordList? _words;
    private string? _file;

    /// <summary>The scripts that the dictionary has, by the first bits of their letters.</summary>
    private HashSet<int> _scripts = [];

    /// <summary>Other words are right now.</summary>
    public event Action? Changed;

    /// <summary>Why nothing is checked although it should be, or null.</summary>
    public string? Problem { get; private set; }

    public bool IsReady => _words is not null;

    /// <summary>Goes by the settings. Gives whether that is a change of what is checked.</summary>
    public async Task<bool> UseAsync(Preferences preferences)
    {
        _own = new(preferences.SpellingWords.Select(Plain), StringComparer.OrdinalIgnoreCase);
        var language = preferences.SpellingLanguage.Trim();
        var isFirst = _used is null;
        if (_used == (preferences.ChecksSpelling, language))
        {
            Changed?.Invoke();
            return false;
        }

        _used = (preferences.ChecksSpelling, language);
        Problem = null;
        var isChosen = language.Length > 0;
        var file = preferences.ChecksSpelling ? Spelling.Find(isChosen ? language : Spelling.SystemLanguage, isChosen, folders ?? Spelling.Folders) : null;
        if (file is null)
        {
            Take(null, null);
            Problem = preferences.ChecksSpelling ? Spelling.Missing(isChosen ? language : Spelling.SystemLanguage) : null;
        }
        else if (file != _file)
        {
            var used = _used;
            Take(null, file);
            try
            {
                // A large one takes a second.
                var words = await Task.Run(() => Load(file));
                if (used == _used)
                {
                    Take(words, file);
                }
            }
#pragma warning disable CA1031 // Someone else's file can be wrong in any way, and writing goes on without it.
            catch (Exception e)
#pragma warning restore CA1031
            {
                ErrorLog.Write(e);
                if (used == _used)
                {
                    Problem = $"Spelling can't be checked, as {file} can't be read: {e.Message}";
                }
            }
        }

        Changed?.Invoke();
        return !isFirst;
    }

    public bool IsWrong(string word)
    {
        if (_words is null)
        {
            return false;
        }

        word = Plain(word);
        if (_own.Contains(word) || _ignored.Contains(word))
        {
            return false;
        }

        if (!_known.TryGetValue(word, out var isRight))
        {
            // Who writes Russian among English isn't told that all of it is wrong.
            isRight = word.Any(c => char.IsLetter(c) && !_scripts.Contains(ScriptOf(c))) || _words.Check(word);
            _known[word] = isRight;
        }

        return !isRight;
    }

    public IReadOnlyList<string> Suggest(string word) => _words is null ? [] : [.. _words.Suggest(Plain(word)).Distinct().Take(Most)];

    /// <summary>It is taken for right until AppleCat ends.</summary>
    public void Ignore(string word)
    {
        _ignored.Add(Plain(word));
        Changed?.Invoke();
    }

    /// <summary>Dictionaries have the straight apostrophe.</summary>
    private static string Plain(string word) => word.Trim().Replace('\u2019', '\'').Normalize();

    private static WordList Load(string file)
    {
        // Many are older than UTF-8.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return WordList.CreateFromFiles(file);
    }

    private static int ScriptOf(char letter) => letter < 0x250 ? 0 : letter >> 8;

    private void Take(WordList? words, string? file)
    {
        (_words, _file) = (words, file);
        _known.Clear();
        _scripts = words is null ? [] : [.. words.RootWords.Take(5000).SelectMany(w => w).Where(char.IsLetter).Select(ScriptOf)];
    }
}
