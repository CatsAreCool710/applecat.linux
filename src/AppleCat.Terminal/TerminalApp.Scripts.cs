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
using System.Globalization;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Forms;

namespace AppleCat.Terminal;

/// <summary>
/// What scripts and plugins show in windows elsewhere: lists, texts with buttons, and questions. Here
/// they are written out, and what can be chosen has a number.
/// </summary>
internal sealed partial class TerminalApp
{
    private const int MostRows = 50;

    /// <summary>All is text here. What a script has in a menu is a command, and a picture is told by its text.</summary>
    bool IClientActions.Can(ClientAbility ability) => false;

    async Task<string?> IClientActions.PickFolderAsync(string title)
    {
        await _loop.YieldAsync();
        return await AskFileAsync(title + " Type the path of a folder.");
    }

    bool IClientActions.ShowPage(string title, string markdown)
    {
        Tell($"{title}\n{MorePages.TextOf(markdown)}");
        return true;
    }

    bool IClientActions.ShowList(ListContent list)
    {
        if (!list.IsOpen)
        {
            Watch(ShowListAsync(list));
        }

        return true;
    }

    bool IClientActions.OpensHelp => OpensHelp;

    bool IClientActions.ShowHelp(HelpPlace place) => ShowHelp(place);

    bool IClientActions.ShowScreen(ScreenContent screen)
    {
        if (!screen.IsOpen)
        {
            Watch(ShowScreenAsync(screen));
        }

        return true;
    }

    async Task<IReadOnlyList<string>?> IClientActions.AskAsync(Question question)
    {
        await _loop.YieldAsync();
        if (!await _questions.Scripts.WaitAsync(() => _questions.IsAsking || _questions.Written.Length > 0,
            () => Tell($"{question.Title} needs an answer. It is asked when your line is empty.", isAnswer: false)))
        {
            return null;
        }

        if (question.Fields.Count == 0)
        {
            return await _questions.AgreesAsync(ScriptPages.WordsOf(question), isRisky: true) ? [] : null;
        }

        Tell(question.Text.Length > 0 ? $"{question.Title}\n{question.Text}" : question.Title);
        List<string> answers = [];
        foreach (var field in question.Fields)
        {
            var label = Field.Plain(field.Label);
            var choices = field.Kind switch
            {
                ExtensionSettingKind.Switch => ["on", "off"],
                ExtensionSettingKind.Choice => field.Choices.ToArray(),
                _ => Array.Empty<string>(),
            };
            var isSecret = field.Kind == ExtensionSettingKind.Secret;
            var asked = label + (isSecret ? ". It isn't shown." : choices.Length > 0 ? $" ({string.Join(", ", choices)})" : "");
            if (field.Kind == ExtensionSettingKind.Choice && field.ChoiceLabels.Length == choices.Length && !field.ChoiceLabels.SequenceEqual(choices))
            {
                // The word to type may not say it all.
                asked = $"{label}:\n{string.Join('\n', choices.Zip(field.ChoiceLabels, static (c, name) => $"{c}: {name}"))}";
            }

            var value = field.Usual;
            while (true)
            {
                if (await _questions.AskAsync(asked, isSecret ? "Password: " : "Answer: ", isSecret ? "" : value, isSecret) is not { } answer)
                {
                    Tell("Canceled");
                    return null;
                }

                // A space can be a part of a password.
                value = isSecret ? answer : answer.Trim();
                if (field.Kind == ExtensionSettingKind.Switch)
                {
                    value = value.ToUpperInvariant() switch { "Y" or "YES" => "on", "N" or "NO" => "off", _ => value };
                }

                if (Question.WhyNot(field, value) is not { } problem)
                {
                    break;
                }

                Tell(Field.Plain(problem));
            }

            answers.Add(value);
        }

        return answers;
    }

    internal static Action WatchAbout(ListContent list, Action<string> tell)
    {
        var last = "";
        void Changed()
        {
            if (last != list.About)
            {
                last = list.About;
                if (last.Length > 0)
                {
                    tell($"{list.Title}\n{last}");
                }
            }
        }

        Changed();
        list.Changed += Changed;
        return () => list.Changed -= Changed;
    }

    private async Task ShowListAsync(ListContent list)
    {
        list.Opened();
        using var closing = new CancellationTokenSource();
        list.Closing += closing.Cancel;
        var (words, command) = ("", (WrittenText?)null);
        Action? stop = null;
        try
        {
            await _loop.YieldAsync();
            Action? about = () => stop = WatchAbout(list, text => Tell(text));
            while (!closing.IsCancellationRequested)
            {
                var rows = list.Matching(words);
                var whole = list.Buttons.Where(b => !b.NeedsRow).ToList();
                var count = list.Rows.Count == 0 ? list.Empty : rows.Count == 0 ? "Nothing found"
                    : Wording.Count(rows.Count, "row", "rows") + (rows.Count > MostRows ? $", the first {MostRows} listed" : "");
                var help = (rows.Count > 0 && list.Buttons.Any(b => b.NeedsRow) ? "the number of one, " : "") + (list.Rows.Count > 0 ? "words to look for, " : "")
                    + string.Concat(whole.Select(b => Name(b.Title) + ", "));
                var written = (await AskWithRowsAsync(Math.Min(rows.Count, MostRows), i => rows[i].Text, row => Write(row), shows => _questions.AnswerAsync(
                    $"{list.Title}: {count}. {(help.Length > 0 ? $"Type {help}or press Enter to close the list" : "Press Enter to close the list")}.", "List: ", shows: shows, cancel: closing.Token), about))?.Trimmed();
                about = null;
                if (written is not { Text: { Length: > 0 } answer } || IsCommand(answer))
                {
                    command = written;
                    break;
                }

                if (whole.Find(b => Name(b.Title).Equals(answer, StringComparison.OrdinalIgnoreCase)) is { } button)
                {
                    list.Use(button, []);
                }
                else if (Numbered(answer, Math.Min(rows.Count, MostRows)) is { } row)
                {
                    await UseRowAsync(list, rows[row]);
                }
                else
                {
                    words = answer;
                    continue;
                }

                // What it does can change the rows, or close the list.
                words = "";
                await _loop.YieldAsync();
            }
        }
        finally
        {
            stop?.Invoke();
            list.Closing -= closing.Cancel;
            list.WasClosed();
        }

        await DoAfterAsync(command);
    }

    private async Task UseRowAsync(ListContent list, ListEntry row)
    {
        var buttons = list.Buttons.Where(b => b.NeedsRow && ListContent.CanUse(b, row)).ToList();
        if (buttons.Count == 0)
        {
            Tell($"Nothing can be done with {row.Text}");
            return;
        }

        var chosen = 0;
        if (buttons.Count > 1)
        {
            var answer = await _questions.AskAsync($"{row.Text}\n{Choices(buttons.Select(b => b.Title))}\nType the number of what to do, or press Enter to go back.", "Do: ");
            if (Numbered(answer, buttons.Count) is not { } at)
            {
                return;
            }

            chosen = at;
        }

        list.Use(buttons[chosen], [row]);
    }

    private async Task ShowScreenAsync(ScreenContent screen)
    {
        using var closing = new CancellationTokenSource();
        var (before, isWaiting, command) = (new List<ScreenPart>(), false, (WrittenText?)null);
        screen.Closing += closing.Cancel;
        screen.Changed += OnChanged;
        screen.Opened();
        try
        {
            await _loop.YieldAsync();
            while (!closing.IsCancellationRequested)
            {
                WriteChanges(isAnswer: true);
                var all = Buttons();
                var written = (await _questions.AnswerAsync(
                    $"{screen.Title}\n{Choices(all.Select(b => b.Title))}{(all.Count > 0 ? "\n" : "")}Type {(all.Count > 0 ? "the number of a button, " : "")}? to see all of it, or press Enter to close it.",
                    "Choose: ", cancel: closing.Token))?.Trimmed();
                if (written is not { Text: { Length: > 0 } answer } || IsCommand(answer))
                {
                    command = written;
                    break;
                }

                if (Numbered(answer, all.Count) is not { } at)
                {
                    before = [];
                }
                else if (Buttons().Find(b => b.Title == all[at].Title) is { } button)
                {
                    screen.Use(button);
                    await _loop.YieldAsync();
                }
                else
                {
                    // While the question was open, the buttons became others.
                    Tell($"{Name(all[at].Title)} isn't there any more");
                }
            }
        }
        finally
        {
            screen.Closing -= closing.Cancel;
            screen.Changed -= OnChanged;
            screen.WasClosed();
        }

        await DoAfterAsync(command);

        List<ScreenButton> Buttons() => [.. screen.Parts.SelectMany(p => p.Buttons).Where(b => b.IsEnabled)];

        // What changes by itself, or a while after a button. What changes together comes together.
        async void OnChanged()
        {
            if (!isWaiting)
            {
                isWaiting = true;
                await Task.Delay(TimeSpan.FromSeconds(1));
                isWaiting = false;
                if (screen.IsOpen)
                {
                    WriteChanges(isAnswer: false);
                }
            }
        }

        // One that was just said is on the screen already.
        void WriteChanges(bool isAnswer)
        {
            foreach (var part in screen.Parts.Where(p => p.Whole.Length > 0 && before.Find(b => b.Key == p.Key)?.Whole != p.Whole && !(p.IsLive && p.Text == _said)))
            {
                Write(part.Whole, isAnswer);
            }

            before = [.. screen.Parts];
        }
    }

    /// <summary>A command closes what was open, and then does what it always does. What was being written stays.</summary>
    private async Task DoAfterAsync(WrittenText? command)
    {
        if (command is { Text.Length: > 0 })
        {
            await _loop.YieldAsync();
            await SendAsync(command);
        }
    }

    /// <summary>What was said last, however it came to be.</summary>
    private string _said = "";

    private static string Name(string title) => Field.Plain(title).TrimEnd('…');

    private static string Choices(IEnumerable<string> titles) => string.Join('\n', titles.Select((t, i) => $"{i + 1}. {Name(t)}"));

    /// <summary>The place that a number stands for, or null.</summary>
    internal static int? Numbered(string? answer, int count) =>
        int.TryParse(answer, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number >= 1 && number <= count ? number - 1 : null;
}
