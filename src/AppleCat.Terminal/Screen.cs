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
    /// <param name="below">How many rows at the end stay there: the line itself, and the status bar when there is one.</param>
    public static string Insert(IReadOnlyList<string> rows, int height, int below = 1)
    {
        if (!Abilities.Now.InsertsRows)
        {
            return Abilities.InsertByScrolling(rows, height, below);
        }

        var all = new StringBuilder();

        // What stays has to be on the screen, so only so many fit at once.
        foreach (var part in rows.Chunk(Math.Max(1, height - below)))
        {
            all.Append("\e7");
            all.Append('\n', part.Length);
            all.Append(CultureInfo.InvariantCulture, $"\e[{part.Length + below - 1}A\r\e[{part.Length}L");
            all.AppendJoin("\r\n", part);
            all.Append("\e8");
        }

        return all.ToString();
    }

    /// <summary>Goes to the last row, which has nothing in it yet.</summary>
    public const string ToBottom = "\e[999;1H";

    /// <summary>Turns on reports of pasting and of the terminal coming to the front.</summary>
    public static string Begin => Abilities.Now.Begin;

    public static string End => Abilities.Now.End;

    /// <summary>Takes a screen of its own, so that what the shell had there comes back afterwards. A terminal without one is only emptied.</summary>
    public const string BeginFull = "\e[?1049h\e[2J";

    public const string EndFull = "\e[r\e[2J\e[?1049l";

    /// <summary>Ends what a pager turns on: a screen of its own, other codes for the arrows, no cursor, and a look. Does nothing where that isn't on.</summary>
    public const string EndOther = "\e[r\e[?1049l\e[?1l\e>\e[?25h\e[m";

    /// <summary>Reports clicks and the wheel, in the form that has no end at column 223.</summary>
    public const string BeginMouse = "\e[?1002h\e[?1006h";

    public const string EndMouse = "\e[?1006l\e[?1002l";

    /// <summary>Asks for the color of the background. Terminals that don't know this say nothing.</summary>
    public static string AskBackground => Abilities.Now.AskColors;

    /// <summary>Asks whether the window is an icon.</summary>
    public const string AskIfShown = "\e[11t";

    public const string Clear = "\e[2J";

    /// <summary>Writes the status bar in the row above the line that is typed in.</summary>
    /// <param name="row">All of it, no wider than the terminal.</param>
    public static string Bar(string row) => $"\e7\e[1A\r\e[2K{row}\e8";

    /// <summary>Takes the status bar away. Its row stays empty until something is written over it.</summary>
    public const string NoBar = "\e7\e[1A\r\e[2K\e8";

    public static string Title(string text) => Abilities.Now.Title(Plain(text));

    /// <summary>Puts text on the clipboard, also from another computer over SSH, where the terminal allows it.</summary>
    public static string Copy(string text) => Abilities.Now.Copy(text);

    /// <summary>
    /// Text without anything that a terminal would take as a command. Everything that others write goes
    /// through here.
    /// </summary>
    public static string Plain(string text) => Letters.Plain(text);
}
