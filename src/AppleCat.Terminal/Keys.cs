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
/// A key with what is held down with it, such as Alt+A, in the forms in which terminals send it. They
/// can't send every combination: Ctrl with a letter is the same with and without Shift.
/// </summary>
internal sealed record TerminalKey(string Name, IReadOnlyList<string> Sequences)
{
    // The number that stands for the key, and the letter after it.
    private static readonly (string Name, string Number, char Letter)[] _named =
    [
        ("Up", "1", 'A'), ("Down", "1", 'B'), ("Right", "1", 'C'), ("Left", "1", 'D'), ("Home", "1", 'H'), ("End", "1", 'F'),
        ("Insert", "2", '~'), ("Delete", "3", '~'), ("Page up", "5", '~'), ("Page down", "6", '~'),
        ("F1", "1", 'P'), ("F2", "1", 'Q'), ("F3", "1", 'R'), ("F4", "1", 'S'), ("F5", "15", '~'), ("F6", "17", '~'), ("F7", "18", '~'), ("F8", "19", '~'),
        ("F9", "20", '~'), ("F10", "21", '~'), ("F11", "23", '~'), ("F12", "24", '~'),
    ];

    /// <summary>Those that Readline or the terminal itself needs.</summary>
    private static readonly string[] _reserved = ["Shift+Tab", "Ctrl+C", "Ctrl+Z", "Ctrl+M", "Ctrl+J", "Ctrl+I", "Ctrl+Q", "Ctrl+S", "Ctrl+[", "Up", "Down", "Left", "Right", "Home", "End", "Delete"];

    public bool IsReserved => _reserved.Contains(Name);

    /// <summary>Reads a key, or two that are pressed one after the other, as in Ctrl+K, C.</summary>
    public static TerminalKey? ParseAll(string text)
    {
        if (AppleCat.Core.Shortcuts.Split(text) is not [var first, var second])
        {
            return Parse(text);
        }

        var then = Parse(second) ?? (second.Trim() is [> ' ' and <= '~' and var letter] ? new(char.ToUpperInvariant(letter).ToString(), [char.ToLowerInvariant(letter).ToString()]) : null);
        return then is null || Parse(first) is not { IsReserved: false } begin ? null
            : new($"{begin.Name}, {then.Name}", [.. begin.Sequences.SelectMany(b => then.Sequences.Select(t => b + t))]);
    }

    /// <summary>Reads a key as people write it, or gives null for one that a terminal can't send.</summary>
    public static TerminalKey? Parse(string text)
    {
        var (hasCtrl, hasAlt, hasShift) = (false, false, false);
        text = text.Trim();
        while (text.IndexOf('+', StringComparison.Ordinal) is > 0 and var plus)
        {
            switch (text[..plus].Trim().ToUpperInvariant())
            {
                case "CTRL":
                    hasCtrl = true;
                    break;
                case "ALT":
                    hasAlt = true;
                    break;
                case "SHIFT":
                    hasShift = true;
                    break;
                default:
                    return null;
            }

            text = text[(plus + 1)..].Trim();
        }

        var held = (hasCtrl ? "Ctrl+" : "") + (hasAlt ? "Alt+" : "") + (hasShift ? "Shift+" : "");
        var name = text.Replace("Page", "Page ", StringComparison.OrdinalIgnoreCase).Replace("  ", " ", StringComparison.Ordinal);
        if (Array.Find(_named, n => n.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) is { Name: not null } named)
        {
            var number = 1 + (hasShift ? 1 : 0) + (hasAlt ? 2 : 0) + (hasCtrl ? 4 : 0);
            List<string> all = number > 1 ? [$"\e[{named.Number};{number}{named.Letter}"]
                : named.Letter == '~' ? [$"\e[{named.Number}~"] : [$"\e[{named.Letter}", $"\eO{named.Letter}"];
            if (number == 3)
            {
                all.Add(named.Letter == '~' ? $"\e\e[{named.Number}~" : $"\e\e[{named.Letter}");
            }

            // The first function keys have older forms too, on the Linux console and elsewhere.
            if (number == 1 && named.Name is ['F', >= '1' and <= '5' and var which])
            {
                all.Add($"\e[[{(char)('A' + which - '1')}");
                if (which < '5')
                {
                    all.Add($"\e[{11 + which - '1'}~");
                }
            }

            return new(held + named.Name, all);
        }

        if (text.Equals("Enter", StringComparison.OrdinalIgnoreCase))
        {
            return hasAlt && !hasCtrl && !hasShift ? new("Alt+Enter", ["\e\r", "\e\n"]) : null;
        }

        if (text.Equals("Tab", StringComparison.OrdinalIgnoreCase))
        {
            return hasShift && !hasAlt && !hasCtrl ? new("Shift+Tab", ["\e[Z"]) : null;
        }

        if (text.Length != 1 || text[0] is <= ' ' or > '~' || (!hasCtrl && !hasAlt) || (hasShift && (hasCtrl || !char.IsAsciiLetter(text[0]))))
        {
            return null;
        }

        var letter = hasShift ? char.ToUpperInvariant(text[0]) : char.ToLowerInvariant(text[0]);
        if (hasCtrl)
        {
            if (!char.IsAsciiLetter(letter))
            {
                return null;
            }

            letter = (char)(letter & 0x1F);
        }

        return new(held + text.ToUpperInvariant(), [(hasAlt ? "\e" : "") + letter]);
    }
}
