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

namespace AppleCat.Terminal;

/// <summary>
/// Asks the user something in the line where messages are typed. What was being written there comes
/// back afterwards. There is one question at a time, and the others wait.
/// </summary>
internal sealed class Questions(Display display, Action<string> say, Func<string> prompt) : IDisposable
{
    private readonly SemaphoreSlim _turn = new(1);
    private readonly StringBuilder _secret = new();
    private readonly TypedLine _line = new();
    private TaskCompletionSource<WrittenText?>? _answer;
    private bool _isSecret;
    private (WrittenText Text, int Caret) _before = (WrittenText.None, 0);

    public ScriptQueue Scripts { get; } = new();

    /// <summary>Waits for the user to finish a message before something is asked that they didn't ask for.</summary>
    internal sealed class ScriptQueue
    {
        private const int Most = 16;
        private bool _ended;
        private int _waiting;
        private TaskCompletionSource? _changed;

        /// <summary>False when it can't be asked. Many scripts can't make AppleCat's own questions go away.</summary>
        public async Task<bool> WaitAsync(Func<bool> isBusy, Action tell, bool isOwn = false)
        {
            if (_ended || (!isOwn && _waiting >= Most))
            {
                return false;
            }

            _waiting++;
            try
            {
                var told = false;
                while (!_ended && isBusy())
                {
                    var changed = _changed ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
                    if (!told)
                    {
                        told = true;
                        tell();
                    }

                    await changed.Task;
                }

                return !_ended;
            }
            finally
            {
                _waiting--;
            }
        }

        public void Changed()
        {
            _changed?.TrySetResult();
            _changed = null;
        }

        public void End()
        {
            _ended = true;
            Changed();
        }
    }

    public bool IsAsking => _answer is not null;

    public Action<bool>? Asking { get; set; }

    /// <summary>What is typed must not appear anywhere.</summary>
    public bool IsSecret => IsAsking && _isSecret;

    /// <summary>The answer is the path of a file, so Tab can complete it.</summary>
    public bool IsFile { get; private set; }

    /// <summary>What is typed there for the message now, also while a question is open.</summary>
    public WrittenText Message
    {
        get => IsAsking ? _before.Text : _line.Now;
        set
        {
            if (IsAsking)
            {
                _before = (value, value.Text.Length);
            }
            else
            {
                Put(value);
                Readline.Draw();
            }
        }
    }

    /// <summary>Something has come for the message box. Leave the cursor where the user was typing.</summary>
    public void Append(string more)
    {
        var written = Message;
        var text = written.Changed(AppleCat.Forms.Writing.Appended(written.Text, more));
        var at = written.Text.Length == 0 ? text.Text.Length : IsAsking ? _before.Caret : Readline.Caret;
        if (IsAsking)
        {
            _before = (text, at);
        }
        else
        {
            Put(text, at);
            Readline.Draw();
        }
    }

    /// <summary>The text of the message. What is put there counts as typed, and what was there already stays what it was.</summary>
    public string Written
    {
        get => Message.Text;
        set => Message = Message.Changed(value);
    }

    /// <summary>What the Up key goes through.</summary>
    public void SetHistory(IReadOnlyList<string> sent)
    {
        Readline.SetHistory(sent);
        _line.SetHistory(sent);
    }

    /// <summary>Puts a pasted text where the cursor is, in the message or an answer.</summary>
    public void Paste(string text)
    {
        // Several lines of a message stay several, and are sent when the user presses Enter.
        EndSearch();
        var at = Readline.Caret;
        Readline.Insert(IsAsking ? text.ReplaceLineEndings(" ").Trim() : text);
        _line.Paste(Readline.Text, at);
        Readline.Draw();
    }

    /// <summary>To be called after a key did something to the line.</summary>
    public void Took(byte[] key) => _line.Take(Readline.Text, key is [>= 0x20 and not 0x7F, ..] ? Encoding.UTF8.GetString(key) : "");

    /// <summary>Ends a search in what was sent before, and gives whether there was one. What was in the line before it is there again.</summary>
    public bool EndSearch()
    {
        if (!Readline.EndSearch())
        {
            return false;
        }

        Took([]);
        return true;
    }

    /// <summary>To be called after AppleCat itself changed the line.</summary>
    public void Follow()
    {
        _line.Follow(Readline.Text);
        if (!IsAsking && Written.Length == 0)
        {
            Scripts.Changed();
        }
    }

    private void Put(WrittenText text, int? caret = null)
    {
        Readline.Put(text.Text, caret);
        _line.Put(text);
        Follow();
    }

    internal readonly record struct Suggestion(string Question, string Initial, string Usual)
    {
        public static Suggestion For(string question, string usual, bool isFile) =>
            isFile || usual.Length == 0 ? new(question, usual, "") : new($"{question} Press Enter for {usual}", "", usual);

        public WrittenText? Answer(WrittenText? written) =>
            written is { Text.Length: 0 } && Usual.Length > 0 ? new(Usual) : written;
    }

    /// <summary>Gives what was typed, or null when the user didn't want to answer or it was taken back.</summary>
    public async Task<string?> AskAsync(string question, string label = "Answer: ", string usual = "", bool isSecret = false, bool isFile = false, Action? shows = null, CancellationToken cancel = default) =>
        (await AnswerAsync(question, label, usual, isSecret, isFile, shows, cancel))?.Text;

    /// <summary>The same, for an answer that can be a command. Then it matters whether it was pasted.</summary>
    /// <param name="shows">Writes what the question is about, when its turn has come.</param>
    public async Task<WrittenText?> AnswerAsync(string question, string label = "Answer: ", string usual = "", bool isSecret = false, bool isFile = false, Action? shows = null, CancellationToken cancel = default)
    {
        await _turn.WaitAsync(CancellationToken.None);
        if (cancel.IsCancellationRequested)
        {
            _turn.Release();
            return null;
        }

        EndSearch();
        _before = (_line.Now, Readline.Caret);
        try
        {
            Asking?.Invoke(true);
            shows?.Invoke();
            var suggestion = Suggestion.For(question, usual, isFile);
            say(suggestion.Question);
            var answer = _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var _ = cancel.Register(() => answer.TrySetResult(null));
            (_isSecret, IsFile) = (isSecret, isFile);
            _secret.Clear();
            Put(new(suggestion.Initial));
            display.Prompt(label);
            Readline.Draw();
            return suggestion.Answer(await answer.Task);
        }
        finally
        {
            _answer = null;
            _secret.Clear();
            (_isSecret, IsFile) = (false, false);
            Put(_before.Text, _before.Caret);
            display.Prompt(prompt());
            Readline.Draw();
            _turn.Release();
            Asking?.Invoke(false);
        }
    }

    /// <summary>Asks for yes or no. Anything else than yes is no.</summary>
    /// <param name="isRisky">A letter typed by mistake mustn't do it, so it takes the whole word.</param>
    public async Task<bool> AgreesAsync(string question, bool isRisky = false) =>
        await YesNoAsync(question, text => AskAsync(text, "Yes or no: "), isRisky) == true;

    internal static async Task<bool?> YesNoAsync(string question, Func<string, Task<string?>> ask, bool isRisky = false)
    {
        var asked = question + (isRisky ? " Type yes, the whole word, or no." : " Type yes or no.");
        while (true)
        {
            if (await ask(asked) is not { } text)
            {
                return null;
            }

            if (Agrees(text.Trim(), isRisky) is { } answer)
            {
                return answer;
            }

            asked = "Type yes, the whole word, or no.";
        }
    }

    /// <summary>What an answer means, or null when it isn't enough of one.</summary>
    internal static bool? Agrees(string text, bool isRisky) =>
        text.Length == 0 || !"yes".StartsWith(text, StringComparison.OrdinalIgnoreCase) ? false
            : text.Length == 3 || !isRisky ? true : null;

    /// <summary>Enter was pressed.</summary>
    public void Accept() => _answer?.TrySetResult(_isSecret ? new(_secret.ToString()) : _line.Now);

    public void Cancel() => _answer?.TrySetResult(null);

    /// <summary>A key while a password is typed. Nothing of it is shown, not even how long it is.</summary>
    public void TakeSecret(byte[] key)
    {
        switch (key[0])
        {
            case 0x7F or 0x08 when _secret.Length > 0:
                _secret.Length -= _secret.Length > 1 && char.IsLowSurrogate(_secret[^1]) ? 2 : 1;
                break;
            case 0x15:
                _secret.Clear();
                break;
            case (byte)'\r' or (byte)'\n':
                Accept();
                break;
            case 0x1B when key.Length == 1:
                Cancel();
                break;
            case >= 0x20 and not 0x7F:
                _secret.Append(Encoding.UTF8.GetString(key));
                break;
        }
    }

    public void PasteSecret(string text) => _secret.Append(text.TrimEnd('\n'));

    public void Dispose()
    {
        Scripts.End();
        _turn.Dispose();
    }
}
