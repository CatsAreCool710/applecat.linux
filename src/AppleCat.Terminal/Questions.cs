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
    private TaskCompletionSource<string?>? _answer;
    private bool _isSecret;
    private (string Text, int Caret) _before;

    public bool IsAsking => _answer is not null;

    /// <summary>What is typed must not appear anywhere.</summary>
    public bool IsSecret => IsAsking && _isSecret;

    /// <summary>The answer is the path of a file, so Tab can complete it.</summary>
    public bool IsFile { get; private set; }

    /// <summary>What is typed there for the message now, also while a question is open.</summary>
    public string Written
    {
        get => IsAsking ? _before.Text : Readline.Text;
        set
        {
            if (IsAsking)
            {
                _before = (value, value.Length);
            }
            else
            {
                Readline.Put(value);
                Readline.Draw();
            }
        }
    }

    /// <summary>Gives what was typed, or null when the user didn't want to answer or it was taken back.</summary>
    public async Task<string?> AskAsync(string question, string label = "Answer: ", string usual = "", bool isSecret = false, bool isFile = false, CancellationToken cancel = default)
    {
        await _turn.WaitAsync(CancellationToken.None);
        if (cancel.IsCancellationRequested)
        {
            _turn.Release();
            return null;
        }

        _before = (Readline.Text, Readline.Caret);
        try
        {
            say(question);
            var answer = _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var _ = cancel.Register(() => answer.TrySetResult(null));
            (_isSecret, IsFile) = (isSecret, isFile);
            _secret.Clear();
            Readline.Put(usual);
            display.Prompt(label);
            Readline.Draw();
            return await answer.Task;
        }
        finally
        {
            _answer = null;
            _secret.Clear();
            (_isSecret, IsFile) = (false, false);
            Readline.Put(_before.Text, _before.Caret);
            display.Prompt(prompt());
            Readline.Draw();
            _turn.Release();
        }
    }

    /// <summary>Asks for yes or no. Anything else than yes is no.</summary>
    /// <param name="isRisky">A letter typed by mistake mustn't do it, so it takes the whole word.</param>
    public async Task<bool> AgreesAsync(string question, bool isRisky = false)
    {
        var asked = question + (isRisky ? " Type yes, the whole word, or no." : " Type yes or no.");
        while (true)
        {
            var text = (await AskAsync(asked, "Yes or no: "))?.Trim() ?? "";
            if (Agrees(text, isRisky) is { } answer)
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
    public void Accept() => _answer?.TrySetResult(_isSecret ? _secret.ToString() : Readline.Text);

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

    public void Dispose() => _turn.Dispose();
}
