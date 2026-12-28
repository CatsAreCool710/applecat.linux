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

namespace AppleCat.Terminal;

/// <summary>
/// A text that is being written, and which of its letters were pasted. A command that nobody typed is
/// asked about before it runs, wherever its text has been in the meantime.
/// </summary>
internal sealed class WrittenText
{
    private readonly bool[] _pasted;

    public WrittenText(string text, bool isPasted = false)
        : this(text, new bool[text.Length])
    {
        Array.Fill(_pasted, isPasted);
    }

    private WrittenText(string text, bool[] pasted) => (Text, _pasted) = (text, pasted);

    public static WrittenText None { get; } = new("");

    public string Text { get; }

    /// <summary>It was there before AppleCat started, and nobody knows any more how it came to be.</summary>
    public bool IsFromBefore { get; init; }

    /// <summary>How many of its letters were pasted.</summary>
    public int Pasted => _pasted.Count(p => p);

    /// <summary>
    /// The first word, which says what a command does, was pasted, or a part of it. What was pasted after a
    /// command that the user typed is only what it is about.
    /// </summary>
    public bool IsCommandPasted
    {
        get
        {
            var start = Text.Length - Text.AsSpan().TrimStart().Length;
            var end = start;
            while (end < Text.Length && !char.IsWhiteSpace(Text[end]))
            {
                end++;
            }

            return _pasted.AsSpan(start, end - start).Contains(true);
        }
    }

    /// <summary>The same without what is empty around it.</summary>
    public WrittenText Trimmed()
    {
        var start = Text.Length - Text.AsSpan().TrimStart().Length;
        var text = Text.Trim();
        return new(text, _pasted[start..(start + text.Length)]) { IsFromBefore = IsFromBefore };
    }

    /// <summary>The text after something was pasted into it.</summary>
    /// <param name="at">Where. How much it was is seen from how much longer the text is.</param>
    public WrittenText WithPasted(string now, int at)
    {
        var came = now.Length - Text.Length;
        return came < 0 || at < 0 || at > Text.Length ? new(now, isPasted: true)
            : new(now, [.. _pasted[..at], .. Enumerable.Repeat(true, came), .. _pasted[at..]]);
    }

    /// <summary>The text after it was changed in one place. What stayed is as it was, and what is new was typed.</summary>
    /// <param name="recall">Says of what is new whether it was pasted before, by its letters, or null when nothing is known of it.</param>
    public WrittenText Changed(string now, Func<string, bool[]?>? recall = null)
    {
        if (now == Text)
        {
            return this;
        }

        var (start, end) = Kept(now);
        var came = now[start..^end];
        return new(now, [.. _pasted[..start], .. recall?.Invoke(came) ?? new bool[came.Length], .. _pasted[^end..]]) { IsFromBefore = IsFromBefore && start + end > 0 };
    }

    /// <summary>What is new in the text after it was changed in one place.</summary>
    public string NewIn(string now)
    {
        var (start, end) = Kept(now);
        return now[start..^end];
    }

    /// <summary>How much is the same at the start and at the end.</summary>
    private (int Start, int End) Kept(string now)
    {
        var start = Text.AsSpan().CommonPrefixLength(now);
        var end = 0;
        while (end < Text.Length - start && end < now.Length - start && Text[^(end + 1)] == now[^(end + 1)])
        {
            end++;
        }

        return (start, end);
    }

    /// <summary>Which letters of a part of it were pasted, or null when it isn't in here.</summary>
    public bool[]? Of(string part) => part.Length > 0 && Text.IndexOf(part, StringComparison.Ordinal) is >= 0 and var at ? _pasted[at..(at + part.Length)] : null;
}

/// <summary>
/// Follows the line that is typed in, key by key, so that it is known what of it was pasted. Readline only
/// has its text.
/// </summary>
internal sealed class TypedLine
{
    private const int MostTaken = 50;

    /// <summary>What keys took out of the line with something pasted in it, the newest last. Others bring it back: undo, Ctrl+Y and the arrows.</summary>
    private readonly List<WrittenText> _taken = [];

    private IReadOnlyList<string> _sent = [];

    public WrittenText Now { get; private set; } = WrittenText.None;

    /// <summary>What the Up key goes through. All of it ran once, so nothing is asked about it again.</summary>
    public void SetHistory(IReadOnlyList<string> sent) => _sent = sent;

    /// <summary>Something else is there now.</summary>
    public void Put(WrittenText text) => Now = text;

    public void Paste(string now, int at) => Now = Now.WithPasted(now, at);

    /// <summary>AppleCat itself changed the text, such as by completing a word.</summary>
    public void Follow(string now) => Now = Now.Changed(now);

    /// <summary>A key did something.</summary>
    /// <param name="typed">The letter that the key is for, or empty for another one.</param>
    public void Take(string now, string typed)
    {
        var old = Now;
        if (now == old.Text)
        {
            return;
        }

        // A letter that is typed is only that. Another key can bring back what was there before.
        Now = typed.Length > 0 && old.NewIn(now) == typed ? old.Changed(now)
            : _taken.FindLast(t => t.Text == now) is { } whole ? whole
            : _sent.Contains(now) ? new(now)
            : old.Changed(now, came => _taken.FindLast(t => t.Of(came) is not null)?.Of(came));
        if (Now.Pasted < old.Pasted)
        {
            _taken.Add(old);
            if (_taken.Count > MostTaken)
            {
                _taken.RemoveAt(0);
            }
        }
    }
}
