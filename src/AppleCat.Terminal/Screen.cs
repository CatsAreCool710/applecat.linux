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
using System.Text;

namespace AppleCat.Terminal;

/// <summary>
/// Puts new rows above the line that is typed in, which stays in the last row of the terminal.
/// </summary>
/// <remarks>
/// That line is moved and never written again, so that a screen reader doesn't read what was typed
/// there each time a message comes. The rows above go up into the terminal's own scrollback, as with any
/// other program, and are there to read after AppleCat has ended.
/// </remarks>
internal static class Screen
{
    /// <summary>What to send so that the rows appear. The cursor ends up where it was.</summary>
    /// <param name="height">How many rows the terminal has.</param>
    public static string Insert(IReadOnlyList<string> rows, int height)
    {
        var all = new StringBuilder();

        // The line itself has to stay on the screen, so only so many fit at once.
        foreach (var part in rows.Chunk(Math.Max(1, height - 1)))
        {
            all.Append("\e7");
            all.Append('\n', part.Length);
            all.Append(CultureInfo.InvariantCulture, $"\e[{part.Length}A\r\e[{part.Length}L");
            all.AppendJoin("\r\n", part);
            all.Append("\e8");
        }

        return all.ToString();
    }

    /// <summary>Goes to the last row, which has nothing in it yet.</summary>
    public const string ToBottom = "\e[999;1H";

    /// <summary>Turns on reports of pasting and of the terminal coming to the front.</summary>
    public const string Begin = "\e[?2004h\e[?1004h";

    public const string End = "\e[?1004l\e[?2004l";

    /// <summary>Asks for the color of the background. Terminals that don't know this say nothing.</summary>
    public const string AskBackground = "\e]11;?\e\\";

    public const string Clear = "\e[2J";

    public static string Title(string text) => $"\e]2;{Plain(text)}\a";

    /// <summary>Puts text on the clipboard, also from another computer over SSH, where the terminal allows it.</summary>
    public static string Copy(string text) => $"\e]52;c;{Convert.ToBase64String(Encoding.UTF8.GetBytes(text))}\a";

    /// <summary>
    /// Text without anything that a terminal would take as a command. Everything that others write goes
    /// through here.
    /// </summary>
    public static string Plain(string text) => text.AsSpan().IndexOfAnyInRange('\0', '\x1F') < 0 && text.AsSpan().IndexOfAnyInRange('\x7F', '\x9F') < 0
        ? text : string.Concat(text.Select(c => c is '\t' or '\n' or '\r' ? ' ' : char.IsControl(c) ? '\uFFFD' : c));
}
