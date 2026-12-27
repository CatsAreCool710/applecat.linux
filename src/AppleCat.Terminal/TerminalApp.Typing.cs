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
using AppleCat.Irc.Session;

namespace AppleCat.Terminal;

/// <summary>The line that messages are typed in.</summary>
internal sealed partial class TerminalApp
{
    private Completion? _completion;
    private (string Text, int Caret)? _noMatchAt;
    private TypingState _typing = TypingState.Done;

    private void OnTyped(byte[]? bytes)
    {
        if (bytes is null)
        {
            // The terminal was closed.
            _ = LeaveAsync();
            return;
        }

        _input.Add(bytes);
        if (_input.IsWaiting)
        {
            // Escape by itself, or the beginning of a key. The rest follows at once, if there is any.
            _loop.WaitsUntil = Stopwatch.GetTimestamp() + (Stopwatch.Frequency / 20);
        }
    }

    private void OnKey(byte[] key, KeyKind kind)
    {
        (_lastKey, _lastKeyAt) = (kind, Stopwatch.GetTimestamp());
        if (_isLeaving)
        {
            return;
        }

        if (_questions.IsSecret)
        {
            _questions.TakeSecret(key);
            return;
        }

        // Ctrl+D in an empty line would end the input, as in a shell.
        if (key is [4] && Readline.Text.Length == 0)
        {
            Interrupted();
            return;
        }

        if (key is [0x1B] && _questions.IsAsking)
        {
            _questions.Cancel();
            return;
        }

        var before = Readline.Text;
        Readline.Take(key);
        if (!_questions.IsAsking && Readline.Text != before)
        {
            if (kind == KeyKind.Typing || key is [(byte)' '])
            {
                FinishEmoji();
            }

            OnChanged();
        }
    }

    private void OnPasted(string text)
    {
        _lastKeyAt = Stopwatch.GetTimestamp();
        if (_questions.IsSecret)
        {
            _questions.PasteSecret(text);
            return;
        }

        // Several lines stay several messages, and are sent when the user presses Enter.
        Readline.Insert(_questions.IsAsking ? text.ReplaceLineEndings(" ").Trim() : text);
        Readline.Draw();
        OnChanged();
    }

    private void OnChanged()
    {
        if (!_questions.IsAsking)
        {
            var text = Readline.Text;
            TellTyping(text.Length == 0 || IsCommand(text) ? TypingState.Done : TypingState.Active);
        }
    }

    private void FinishEmoji()
    {
        if (_app.Preferences.WritesEmoji && _shown is { } here && !Commands.HasSecret(_app, here, Readline.Text)
            && Emoji.Finish(Readline.Text, Readline.Caret, _app.Preferences.SkinTone) is { } finished)
        {
            Readline.Put(finished.Text, finished.Caret);
            Readline.Draw();
            SpeakOnly(finished.Emoji.Name);
        }
    }

    private void TellTyping(TypingState state)
    {
        // The library keeps "typing" from going out too often.
        if (_shown is not { } here || (state == _typing && state != TypingState.Active) || (state == TypingState.Paused && _typing == TypingState.Done))
        {
            return;
        }

        _typing = state;
        _ = here.Network.TypingAsync(here, state);
    }

    private static bool IsCommand(string text) => text.StartsWith('/') && !text.StartsWith("//", StringComparison.Ordinal);

    /// <summary>Lets the Up key go through what was sent from here.</summary>
    private void RefreshHistory() => Readline.SetHistory(_shown is { } here ? _app.SentFrom(here) : []);

    private void Accept()
    {
        if (_questions.IsAsking)
        {
            _questions.Accept();
            return;
        }

        var text = Readline.Text;
        if (text.Trim().Length > 0)
        {
            _ = SendAsync(text);
        }
    }

    private async Task SendAsync(string text)
    {
        // Without a network open there is still much to do, such as adding one.
        if ((_shown ?? _app.Networks.FirstOrDefault()?.Server) is not { } here)
        {
            Tell("Add a network first");
            return;
        }

        if (_shown is null && !IsCommand(text))
        {
            Tell("Connect to a network first");
            return;
        }

        var replyTo = here.ReplyingTo;
        Readline.Put("");
        Readline.Draw();
        var lines = text.TrimEnd().Split('\n').Length;
        if (_app.Preferences.PasteAsksFrom is > 0 and var many && lines >= many && !await _questions.AgreesAsync($"Send {lines} lines to {here.Name}?"))
        {
            PutBack();
            return;
        }

        _typing = TypingState.Done; // The message itself says so.
        _app.WasSent(here, text);
        RefreshHistory();
        var isDone = false;
        try
        {
            if (text.Trim().Equals("/history", StringComparison.OrdinalIgnoreCase))
            {
                await WriteEarlierAsync(here);
                isDone = true;
            }
            else
            {
                isDone = await Commands.TypedAsync(_app, here, text, replyTo);
            }
        }
        finally
        {
            if (!isDone)
            {
                PutBack();
            }
        }

        if (isDone && here.ReplyingTo == replyTo && !IsCommand(text))
        {
            here.ReplyingTo = null;
        }

        // What couldn't be done comes back to be mended, unless something else is there by now.
        void PutBack()
        {
            if ((_shown is null || _shown == here) && _questions.Written.Length == 0)
            {
                _questions.Written = text;
            }
            else if (_shown != here && here.Draft.Length == 0)
            {
                here.Draft = text;
            }
        }
    }

    private void Complete(int step)
    {
        if (_questions.IsAsking || !_app.Preferences.TabCompletes || _shown is null)
        {
            return;
        }

        // Going on with the last one only counts while the cursor is still where that put it.
        var here = (Readline.Text, Readline.Caret);
        var known = _completion is { } last && last.Text == here.Text && last.Caret == here.Caret ? last : null;
        known = known is null ? Completion.Start(_shown, here.Text, here.Caret) : known.Count == 1 ? null : known;
        _completion = known;
        if (known is null)
        {
            if (here.Caret > 0 && !char.IsWhiteSpace(here.Text[here.Caret - 1]) && _noMatchAt != here)
            {
                _noMatchAt = here;
                Tell("No match");
            }

            return;
        }

        known.Move(step);
        Readline.Put(known.Text, known.Caret);
        Readline.Draw();
        SpeakOnly(known.Chosen);
    }
}
