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

namespace AppleCat.Terminal;

/// <summary>Reading the guide, one part after the other.</summary>
internal sealed partial class TerminalApp
{
    /// <param name="words">A chapter to begin with, or words to look for. Nothing for the list of chapters.</param>
    private async Task ReadGuideAsync(string words)
    {
        await _loop.YieldAsync();
        WrittenText? written;
        while (true)
        {
            GuideChapter? chapter = null;
            if (words.Length > 0)
            {
                (chapter, written) = Guide.Named(words) is { } named ? (named, null) : await FindInGuideAsync(words);
            }
            else
            {
                Write($"AppleCat's guide for the terminal\n{Choices(Guide.Chapters.Select(c => c.Title))}");
                written = (await _questions.AnswerAsync("Type the number of a chapter, words to look for, or press Enter to close the guide.", "Guide: "))?.Trimmed();
                if (written is not { Text.Length: > 0 })
                {
                    return;
                }
            }

            if (chapter is not null)
            {
                written = await ReadChapterAsync(chapter);
            }

            if (written is null)
            {
                return;
            }

            if (IsCommand(written.Text))
            {
                await DoAfterAsync(written);
                return;
            }

            words = written.Text;
        }
    }

    /// <summary>Gives what was typed that isn't about this chapter, which is nothing for the list of chapters, and null to leave the guide.</summary>
    private async Task<WrittenText?> ReadChapterAsync(GuideChapter chapter)
    {
        var parts = Guide.PartsOf(chapter);
        Write(string.Join('\n', new[] { chapter.Title, Guide.BeginningOf(chapter), Choices(parts.Select(p => p.Title)) }.Where(t => t.Length > 0)));
        while (true)
        {
            var written = (await _questions.AnswerAsync("Type the number of a part, all, words to look for, or press Enter for the list of chapters.", "Part: "))?.Trimmed();
            if (written is not { Text: { Length: > 0 } answer })
            {
                return written;
            }

            if (answer.Equals("all", StringComparison.OrdinalIgnoreCase))
            {
                await ShowTextAsync(chapter.Text);
            }
            else if (Guide.Numbered(answer, parts.Count) is { } at)
            {
                await ShowTextAsync(Guide.TextOf(chapter, parts[at]));
            }
            else if (int.TryParse(answer, out _))
            {
                Tell($"There is no part {answer}");
            }
            else
            {
                return written;
            }
        }
    }

    /// <summary>Lists the parts with some words. Gives the same as a chapter does.</summary>
    private async Task<(GuideChapter? Chapter, WrittenText? Written)> FindInGuideAsync(string words)
    {
        var found = GuidePages.Find(Guide.Chapters, words).Take(Guide.Most).ToList();
        if (found.Count == 0)
        {
            Tell($"Nothing about {Wording.Shorten(words, 40)} in the guide");
        }
        else
        {
            Write(Choices(found.Select(f => Guide.TitleOf(f.Chapter, f.Place))));
        }

        var question = $"Type {(found.Count > 0 ? "the number of a part, " : "")}words to look for, or press Enter for the list of chapters.";
        while (true)
        {
            var written = (await _questions.AnswerAsync(question, "Part: "))?.Trimmed();
            if (written is { } answer && Guide.Numbered(answer.Text, found.Count) is { } at)
            {
                await ShowTextAsync(Guide.TextOf(found[at].Chapter, found[at].Place));
                continue;
            }

            return (null, written);
        }
    }
}
