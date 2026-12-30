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
using AppleCat.Forms;

namespace AppleCat.Desktop;

/// <summary>
/// Underlines what is spelled wrong in the message box, and has suggestions in its menu. The underline is
/// a wave, and GTK tells screen readers of it as an error.
/// </summary>
/// <param name="where">The conversation that is written in. Those who are there have their names right.</param>
internal sealed class SpellingMarks(ChatApp app, Speller speller, Func<Conversation?> where, Action<string> tell) : IDisposable
{
    /// <summary>A text this long was pasted, and checking it would hold up the window.</summary>
    private const int Longest = 20_000;

    private readonly Gtk.TextTag _wrong = Gtk.TextTag.New("misspelled");
    private Gtk.TextView _view = null!;
    private Gtk.TextBuffer _buffer = null!;
    private List<(int Start, int Length)> _marked = [];

    private Func<MenuEntry> _send = null!;

    /// <summary>Starts with this text field.</summary>
    public void Mark(Gtk.TextView view, Func<MenuEntry> send)
    {
        _send = send;
        (_view, _buffer) = (view, view.GetBuffer());
        _wrong.Underline = Pango.Underline.Error;
        _buffer.GetTagTable().Add(_wrong);
        speller.Changed += LookAgain;

        // The menu is made before GTK shows it.
        view.OnKey(keys =>
        {
            if (keys.ToString() is "Menu" or "Shift+F10")
            {
                _buffer.GetIterAtMark(out var caret, _buffer.GetInsert());
                Offer(caret.GetOffset());
            }

            return false;
        });
        var click = Gtk.GestureClick.New();
        click.SetButton(3);
        click.SetPropagationPhase(Gtk.PropagationPhase.Capture);
        click.OnPressed += (_, e) =>
        {
            view.WindowToBufferCoords(Gtk.TextWindowType.Widget, (int)e.X, (int)e.Y, out var x, out var y);
            Offer(view.GetIterAtLocation(out var at, x, y) ? at.GetOffset() : -1);
        };
        view.AddController(click);
    }

    public void Dispose() => speller.Changed -= LookAgain;

    /// <summary>Marks what is wrong in the text as it is now.</summary>
    /// <param name="typing">Where the user is typing. The word that ends there isn't finished.</param>
    public void Look(string text, int? typing)
    {
        var wrong = Wrong(text, typing);
        _buffer.GetBounds(out var start, out var end);
        if (_marked.Count > 0)
        {
            _buffer.RemoveTag(_wrong, start, end);
        }

        foreach (var (from, length) in wrong)
        {
            _buffer.GetIterAtOffset(out var first, from);
            _buffer.GetIterAtOffset(out var last, from + length);
            _buffer.ApplyTag(_wrong, first, last);
        }

        _marked = wrong;
    }

    /// <summary>What is wrong, counted as GTK does, in whole characters.</summary>
    private List<(int Start, int Length)> Wrong(string text, int? typing)
    {
        List<(int Start, int Length)> wrong = [];
        if (!speller.IsReady || text.Length > Longest)
        {
            return wrong;
        }

        var isCommand = Commands.IsCommand(text, app.Preferences);
        if (isCommand && !text[1..].StartsWith("me ", StringComparison.OrdinalIgnoreCase))
        {
            return wrong;
        }

        var (at, letters) = (0, 0);
        foreach (var (start, length) in Spelling.WordsIn(text))
        {
            var word = text.Substring(start, length);
            if ((isCommand && start == 1) || start + length == typing || IsName(word) || !speller.IsWrong(word))
            {
                continue;
            }

            at += WriteBox.ToRunes(text[letters..start], start - letters);
            wrong.Add((at, WriteBox.ToRunes(word, length)));
            letters = start;
        }

        return wrong;
    }

    /// <summary>Someone who is there, also as in "ann's".</summary>
    private bool IsName(string word)
    {
        if (where() is not { } conversation)
        {
            return false;
        }

        var name = word.Length > 2 && word[^2] is '\'' or '\u2019' ? word[..^2] : word;
        return new[] { word, name }.Any(n => n.Equals(conversation.Network.Nick, StringComparison.OrdinalIgnoreCase) || n.Equals(conversation.Name, StringComparison.OrdinalIgnoreCase)
            || conversation.People.Any(p => p.Nick.Equals(n, StringComparison.OrdinalIgnoreCase)));
    }

    private void LookAgain()
    {
        _buffer.GetBounds(out var start, out var end);
        Look(_buffer.GetText(start, end, true), null);
    }

    /// <summary>Has the menu help with the word at a place, if that is wrong.</summary>
    private void Offer(int at)
    {
        List<MenuEntry> entries = [];
        if (_marked.Find(m => at >= m.Start && at <= m.Start + m.Length) is { Length: > 0 } place)
        {
            _buffer.GetIterAtOffset(out var start, place.Start);
            _buffer.GetIterAtOffset(out var end, place.Start + place.Length);
            var word = _buffer.GetText(start, end, true);
            entries.AddRange(speller.Suggest(word).Select(s => new MenuEntry(s, () => Replace(place, word, s))));
            entries.Add(MenuEntry.Line);
            entries.Add(new($"_Ignore {word}", () =>
            {
                speller.Ignore(word);
                app.Announcer.Answer($"{word} is ignored until AppleCat closes");
            }));
            entries.Add(new($"A_dd {word} to the dictionary", () =>
            {
                app.Preferences.SpellingWords.Add(word);
                app.ApplyPreferences();
                app.Announcer.Answer($"{word} added to the dictionary");
            }));
        }
        else if (speller.Problem is { } problem)
        {
            entries.Add(new("Why isn't _spelling checked?", () => tell(problem)));
        }

        if (entries.Count > 0)
        {
            entries.Add(MenuEntry.Line);
        }

        entries.Add(_send());
        Menus.Extend(_view, entries);
    }

    private void Replace((int Start, int Length) place, string word, string with)
    {
        _buffer.GetIterAtOffset(out var start, place.Start);
        _buffer.GetIterAtOffset(out var end, place.Start + place.Length);
        if (_buffer.GetText(start, end, true) != word)
        {
            // The text changed while the menu was open.
            return;
        }

        _buffer.BeginUserAction();
        _buffer.Delete(start, end);
        _buffer.GetIterAtOffset(out var at, place.Start);
        _buffer.Insert(at, with, -1);
        _buffer.EndUserAction();
    }
}
