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

/// <summary>What is on the terminal: rows above, and the line that is typed in below them.</summary>
internal sealed class Display
{
    private readonly List<string> _rows = [];
    private int _height;
    private string _prompt = "";

    public int Width { get; private set; }

    public int Height => _height;

    /// <summary>Takes over the terminal, below what the shell has there.</summary>
    public void Begin(string prompt)
    {
        _prompt = prompt;
        Native.Write(1, "\e[22;0t" + Screen.Begin);
        Readline.Start(prompt);
        Measure();
        Settle();
    }

    /// <summary>Gives the terminal back, with everything that was written still in it.</summary>
    public void End(string? lastWords = null)
    {
        Flush();
        Readline.Clear();
        Readline.End();
        Native.Write(1, Screen.End + "\e[23;0t\r" + (lastWords is null ? "" : lastWords + "\r\n"));
    }

    /// <summary>Puts rows above the line that is typed in, at the next <see cref="Flush"/>.</summary>
    public void Add(IEnumerable<string> rows) => _rows.AddRange(rows);

    public void Flush()
    {
        if (_rows.Count > 0)
        {
            Native.Write(1, Screen.Insert(_rows, _height));
            _rows.Clear();
        }
    }

    /// <summary>What is before the line that is typed in.</summary>
    public void Prompt(string text)
    {
        if (text != _prompt)
        {
            Flush();
            _prompt = text;
            Readline.DrawAgain(text);
        }
    }

    public static void Title(string text) => Native.Write(1, Screen.Title(text));

    public static void Send(string code) => Native.Write(1, code);

    /// <summary>The window has another size, or another program used the terminal in between.</summary>
    public void Resized()
    {
        Readline.Clear();
        Measure();
        Settle();
    }

    public void Pause()
    {
        Flush();
        Readline.Clear();
        Readline.Leave();
        Native.Write(1, Screen.End);
    }

    public void Resume()
    {
        Readline.ComeBack();
        Native.Write(1, Screen.Begin);
        Resized();
    }

    /// <summary>Empties the screen. What went up before stays in the scrollback.</summary>
    public void Wipe()
    {
        Flush();
        Native.Write(1, Screen.Clear);
        Settle();
    }

    private void Measure() => (_height, Width) = Readline.Size();

    /// <summary>Goes to the last row, below everything that is there, and writes the line anew.</summary>
    private void Settle()
    {
        Native.Write(1, Screen.ToBottom);
        Readline.DrawAgain(_prompt);
    }
}
