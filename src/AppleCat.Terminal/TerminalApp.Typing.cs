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
using System.Text;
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
            Watch(LeaveAsync());
            return;
        }

        _input.Add(bytes);
        _loop.WaitsUntil = _input.WaitsUntil;
    }

    private void OnKey(byte[] key, KeyKind kind)
    {
        (_lastKey, _lastKeyAt) = (kind, Stopwatch.GetTimestamp());
        Watch(ComeBackAsync());
        FinishChoice();
        if (_isLeaving)
        {
            return;
        }

        if (TakeMouse(key))
        {
            return;
        }

        if (_questions.IsSecret)
        {
            if (ScrollKeys.GetValueOrDefault(Encoding.UTF8.GetString(key)) is { } scroll)
            {
                // The question can be longer than the screen.
                scroll();
                return;
            }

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
        if (_choice is null)
        {
            _questions.Took(key);
        }

        if (!_questions.IsAsking && Readline.Text != before)
        {
            if (!Readline.IsSearching && (kind == KeyKind.Typing || key is [(byte)' ']))
            {
                FinishEmoji();
            }

            OnChanged();
        }
    }

    private void OnPasted(string text)
    {
        _lastKeyAt = Stopwatch.GetTimestamp();
        FinishChoice();
        if (_questions.IsSecret)
        {
            _questions.PasteSecret(text);
            return;
        }

        _questions.Paste(text);
        OnChanged();
    }

    private void OnChanged()
    {
        if (!_questions.IsAsking)
        {
            var text = Readline.Text;
            if (text.Length == 0)
            {
                _questions.Scripts.Changed();
            }

            TellTyping(text.Length == 0 || IsCommand(text) ? TypingState.Done : TypingState.Active);
        }
    }

    /// <summary>Whom the line has as typing, and where. It was announced, and is there until they stop.</summary>
    private (Conversation Where, string Text)? _typists;

    /// <summary>
    /// Puts who is typing in front of the line, or leaves it to the top line. False when it isn't about that, or belongs between the
    /// messages. While the user writes something, the line stays as it is, and it is only spoken: a screen
    /// reader would read the whole line again.
    /// </summary>
    private bool TakesTyping(string text)
    {
        var place = TerminalOptions.TypingPlace.Read(_app.Preferences);
        if (place == "messages" || text.IndexOf(' ', StringComparison.Ordinal) is not (> 0 and var end)
            || Writes is not { TypingText.Length: > 0 } here || text != here.TypingNotice(text[..end]))
        {
            return false;
        }

        if (place == "top" && HasTop)
        {
            // That line has it by itself.
            Speak(text, interrupts: false);
            return true;
        }

        if (HoldsLine || _questions.IsAsking)
        {
            SpeakRead(text);
        }
        else
        {
            Speak(text, interrupts: false);
        }

        _typists ??= (here, "");
        return true;
    }

    /// <summary>The user is writing, and a screen reader would read all of that again when the line moves.</summary>
    private bool HoldsLine => Readline.Text.Length > 0 && (_readers.IsThere || TerminalOptions.ScreenReader.IsOn(_app.Preferences));

    private string TypingPart()
    {
        if (_typists is { } known && known.Where != Writes)
        {
            _typists = null;
        }
        else if (_typists is { } shown && !HoldsLine)
        {
            var text = shown.Where.TypingText;
            _typists = text.Length == 0 ? null : (shown.Where, text);
        }

        return _typists is { Text.Length: > 0 } now ? $"[{Wording.Shorten(Screen.Plain(now.Text), 40)}...] " : "";
    }

    private void FinishEmoji()
    {
        if (_app.Preferences.WritesEmoji && !Commands.HasSecret(_app, Here, Readline.Text)
            && Emoji.Finish(Readline.Text, Readline.Caret, _app.Preferences.SkinTone) is { } finished)
        {
            Readline.Put(finished.Text, finished.Caret);
            _questions.Follow();
            Readline.Draw();
            SpeakOnly(finished.Emoji.Name);
        }
    }

    private void TellTyping(TypingState state)
    {
        // The library keeps "typing" from going out too often.
        if (_shown is null || Here is not { IsTalk: true } here || (state == _typing && state != TypingState.Active) || (state == TypingState.Paused && _typing == TypingState.Done))
        {
            return;
        }

        _typing = state;
        Watch(here.Network.TypingAsync(here, state));
    }

    private bool IsCommand(string text) => Commands.IsCommand(text, _app.Preferences);

    /// <summary>Lets the Up key go through what was sent from here.</summary>
    private void RefreshHistory() => _questions.SetHistory(Writes is { } here ? _app.SentFrom(here) : []);

    private void Accept()
    {
        // A key of ~/.inputrc can type something and end the line at once.
        _questions.Took([]);
        if (_questions.IsAsking)
        {
            _questions.Accept();
            return;
        }

        var written = _questions.Message;
        if (written.Text.Trim().Length > 0 && _shown is not null)
        {
            _questions.Message = WrittenText.None;
            Watch(SendAsync(written));
        }
    }

    /// <summary>What to do with a long text, answered with a word. Null when it isn't to be sent, such as when a command was typed instead.</summary>
    private async Task<(PasteChoice? Choice, WrittenText? Command)> AskHowAsync(Conversation here, string text, int count)
    {
        static string WordFor(PasteChoice choice) => choice switch
        {
            PasteChoice.Upload => "upload",
            PasteChoice.InOneLine => "line",
            PasteChoice.Site => "paste",
            _ => "send",
        };

        var choices = PasteGuard.Choices(here, text);
        if (choices.Count == 1)
        {
            return (await _questions.AgreesAsync(PasteGuard.Question(here, text, count) + (IsCommand(text) ? ". Run it?" : "?")) ? choices[0].Choice : null, null);
        }

        var asked = $"{PasteGuard.Question(here, text, count)}?\n{string.Join('\n', choices.Select(c => $"{WordFor(c.Choice)}: {c.Text}"))}\nno: Don't send it";
        while ((await _questions.AnswerAsync(asked, "What to do: "))?.Trimmed() is { Text: { Length: > 0 } word } answer && !"no".StartsWith(word, StringComparison.OrdinalIgnoreCase))
        {
            if (IsCommand(word))
            {
                return (null, answer);
            }

            if (choices.Where(c => WordFor(c.Choice).StartsWith(word, StringComparison.OrdinalIgnoreCase)).ToList() is [var one])
            {
                return (one.Choice, null);
            }

            asked = $"Type {string.Join(", ", choices.Select(c => WordFor(c.Choice)))} or no";
        }

        return (null, null);
    }

    /// <summary>
    /// Whether what was sent goes into the line again. A message that couldn't be sent does. A command
    /// doesn't: what was wrong is told, and Up brings it back to be mended.
    /// </summary>
    internal static bool ComesBack(string text, bool isDone, Preferences preferences) => !isDone && !Commands.IsCommand(text, preferences);

    /// <summary>Sends a message, or does a command.</summary>
    private async Task SendAsync(WrittenText written)
    {
        if (Writes is not { } here)
        {
            return;
        }

        // The questions name this place, and it stays the one, whatever else is open by the time they are answered.
        var to = Here;
        var replyTo = here.ReplyingTo;
        var text = written.Text;
        var isPasted = written.IsCommandPasted;
        if (PasteGuard.Asks(here, text) is { } count)
        {
            var (choice, command) = PasteGuard.Usual(here, text) is { } usual ? (usual, null) : await AskHowAsync(here, text, count);
            switch (choice)
            {
                case null:
                    PutBack();
                    await DoAfterAsync(command);
                    return;
                case PasteChoice.InOneLine:
                    text = Uploads.JoinLines(text);
                    written = written.Changed(text);
                    isPasted |= written.IsCommandPasted;
                    break;
                case (PasteChoice.Upload or PasteChoice.Site) and var where:
                    await SendLongAsync(here, text, where, PutBack, RefreshHistory);

                    return;
            }
        }

        // One with a password in it is a command to the core even with a space before it.
        if (isPasted && _app.Preferences.AsksAboutPastedCommands && (IsCommand(text) || Commands.HasSecret(_app, to, text))
            && !await _questions.AgreesAsync($"{(written.IsFromBefore ? "This command was left here when AppleCat last ran" : "You pasted this command")}: {Wording.Shorten(text, 300)}\nRun it?", isRisky: true))
        {
            PutBack();
            return;
        }

        if (Stopped(here, to, _status.Window, Writes, Here, IsCommand(text), PutBack, () =>
            _questions.Message = _questions.Written.Length == 0 ? written : _questions.Message) is { } reason)
        {
            Tell(reason);
            return;
        }

        if (IsFull && _splits.Active.Top is not null && Writes == here)
        {
            GoToEnd();
        }

        if (IsFull && _splits.Active.Top is not null && Writes == here)
        {
            GoToEnd();
        }

        _marksReading = false;
        _typing = TypingState.Done; // The message itself says so.
        _app.WasSent(here, text);
        RefreshHistory();
        var isDone = false;
        try
        {
            isDone = await DoAsync(text, replyTo, to: to);
        }
        finally
        {
            if (ComesBack(text, isDone, _app.Preferences))
            {
                PutBack();
            }
        }

        if (isDone && here.ReplyingTo == replyTo && !IsCommand(text))
        {
            here.ReplyingTo = null;
        }

        bool PutBack() => TerminalApp.PutBack(here, _shown, written, _questions.Written, value => _questions.Message = value, KeepDraft);
    }

    internal static Task SendLongAsync(Conversation here, string text, PasteChoice choice, Func<bool> putBack, Action refresh) =>
        Forms.Writing.SendLongAsync(here, text, choice, () =>
        {
            if (!putBack())
            {
                here.Network.App.KeepUnsent(here, text);
                refresh();
            }
        });

    /// <summary>After answering, the place the question named may have closed or no longer be the one shown.</summary>
    internal static string? Stopped(Conversation here, Conversation to, Conversation status, Conversation? writes, Conversation target,
        bool isCommand, Func<bool> putBack, Action recover)
    {
        var app = here.Network.App;
        if (to != status && !(to.Kind == ConversationKind.Server ? app.Networks.Contains(to.Network) : app.Conversations.Contains(to.Buffer)))
        {
            recover();
            return $"Not sent, because {to.Title} was closed";
        }

        if (isCommand && (writes != here || target != to))
        {
            putBack();
            return $"The command wasn't run, because something else is open now. It is still in {here.Title}";
        }

        return null;
    }

    // Nothing is lost, unless something else is there by now.
    internal static bool PutBack(Conversation here, Conversation? shown, WrittenText written, string now, Action<WrittenText> put, Action<Conversation, WrittenText> keep)
    {
        var buffer = here.Buffer;
        if (shown == buffer && now.Length == 0)
        {
            put(written);
        }
        else if (shown != buffer && !buffer.IsClosed && buffer.Draft.Length == 0)
        {
            keep(buffer, written);
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>What a question for a file is completed as.</summary>
    private const string FileCommand = "/upload ";

    /// <summary>Those that the user wrote with last, while Tab goes through them.</summary>
    private (List<string> Nicks, int At, string Before, string Text)? _people;

    private void Complete(int step)
    {
        if (_shown is null || (_questions.IsAsking ? !_questions.IsFile : !_app.Preferences.TabCompletes) || CompletePeople(step))
        {
            return;
        }

        // Going on with the last one only counts while the cursor is still where that put it.
        var before = _questions.IsAsking ? FileCommand : "";
        var here = (Text: before + Readline.Text, Caret: before.Length + Readline.Caret);
        var known = _completion is { } last && last.Text == here.Text && last.Caret == here.Caret ? last : null;

        if (_noMatchAt == here)
        {
            return;
        }

        // After the only choice comes what follows it, such as the value of a setting.
        var wasFinished = known is not null;
        known = known is null or { HasNext: true } ? Completion.Start(Here, here.Text, here.Caret) : known.Count == 1 ? null : known;
        _completion = known;
        if (known is null)
        {
            if (wasFinished || (here.Caret > 0 && !char.IsWhiteSpace(here.Text[here.Caret - 1])))
            {
                _noMatchAt = here;
                Tell(wasFinished ? "No more matches" : "No match");
            }

            return;
        }

        _noMatchAt = null;
        known.Move(step);
        PutChoice(known.Text[before.Length..], known.Caret - before.Length, known.Chosen);
    }

    /// <summary>
    /// Puts what Tab found in the line. Some screen readers compare the screen with how it was, and say
    /// only the letters that differ: "trolpanel" when /controlpanel comes after /connect. So the word goes
    /// away for a moment first, and is new as a whole. Fenrir reads out what goes away, so on a console a
    /// word that is only finished stays, and the rest of it is read, as in a shell. Cthulhu does that too
    /// when the new word takes longer than 50 milliseconds to come.
    /// </summary>
    private async void PutChoice(string text, int caret, string spoken)
    {
        SpeakWritten(spoken);
        _choice = (text, caret);
        if (!IsLeftOut && !((_sight.IsOnConsole || _readers.IsFenrir) && text.StartsWith(Readline.Text, StringComparison.Ordinal)))
        {
            var end = text.AsSpan(0, caret).TrimEnd().Length;
            Readline.Put(text[..(text.AsSpan(0, end).LastIndexOf(' ') + 1)]);
            Readline.Draw();
            await Task.Delay(TimeSpan.FromMilliseconds(_readers.IsOfDesktop ? 30 : 100));
        }

        FinishChoice();
    }

    private (string Text, int Caret)? _choice;

    /// <summary>Puts the word there now, since something else is about to happen.</summary>
    private void FinishChoice()
    {
        if (_choice is { } choice)
        {
            _choice = null;
            Readline.Put(choice.Text, choice.Caret);
            _questions.Follow();
            Readline.Draw();
        }
    }

    /// <summary>What /buffer has here and nowhere else, together with the rest.</summary>
    private (List<string> All, string Before)? OwnWords(string text)
    {
        var start = text.LastIndexOf(' ') + 1;
        if (start == 0 || Typed.Read(_app, text) is not { Name: "buffer" } typed)
        {
            return null;
        }

        var own = typed.Words.Length == 0 || (typed.Words.Length == 1 && start < text.Length) ? SplitWords
            : typed.Words.Length == 1 || (typed.Words.Length == 2 && start < text.Length) ? typed.First switch { "SPLIT" => ["right"], "UNSPLIT" => ["all"], "NICKS" or "BUFFERS" => ["on", "off", "wider", "narrower"], _ => [] }
            : Array.Empty<string>();
        var fitting = own.Where(w => w.StartsWith(text[start..], StringComparison.OrdinalIgnoreCase)).ToList();
        return fitting.Count == 0 ? null
            : ([.. (Completion.Start(Here, text, text.Length)?.Choices ?? []).Concat(fitting).Distinct()], text[..start]);
    }

    /// <summary>Where nothing is typed yet, or only /msg, Tab goes through the people that the user wrote with last.</summary>
    private bool CompletePeople(int step)
    {
        if (_questions.IsAsking || Readline.Caret != Readline.Text.Length)
        {
            return false;
        }

        var text = Readline.Text;
        if (_people is not { } known || known.Text != text)
        {
            if (OwnWords(text) is { } words)
            {
                PutChoice(words.Before + words.All[0] + " ", words.Before.Length + words.All[0].Length + 1, words.All[0]);

                // After the only one, Tab goes on with what follows it.
                _people = words.All.Count == 1 ? null : (words.All, 0, words.Before, words.Before + words.All[0] + " ");
                return true;
            }

            var command = text.Length == 0 ? "/msg " : text;
            if (!command.EndsWith(' ') || Typed.Read(_app, command) is not { Rest: "", Name: "msg" or "query" or "whois" or "notice" or "ctcp" or "ping" or "ignore" })
            {
                return false;
            }

            if (NetworkHere is not { } network)
            {
                return false;
            }

            var nicks = network.Conversations.Where(c => c.IsPrivate).OrderByDescending(c => c.Lines.LastOrDefault(l => l.IsChat)?.Time ?? DateTimeOffset.MinValue).Select(c => c.Nick).ToList();
            if (nicks.Count == 0)
            {
                return false;
            }

            known = (nicks, step > 0 ? -1 : 0, command, "");
        }

        known.At = (known.At + step + known.Nicks.Count) % known.Nicks.Count;
        known.Text = $"{known.Before}{known.Nicks[known.At]} ";
        _people = known;
        PutChoice(known.Text, known.Text.Length, known.Nicks[known.At]);
        return true;
    }
}
