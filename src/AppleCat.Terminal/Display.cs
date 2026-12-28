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
/// What is on the terminal: rows above, and the line that is typed in below them. Between the two is
/// a status bar, if the user wants one.
/// </summary>
internal sealed class Display
{
    private readonly List<string> _rows = [];
    private int _height;
    private string _prompt = "";
    private string? _bar;
    private bool _isPaused;
    private bool _isOurs;

    public int Width { get; private set; }

    public int Height => _height;

    /// <summary>Takes over the terminal, below what the shell has there.</summary>
    public void Begin(string prompt)
    {
        _prompt = prompt;
        Native.Write(1, Abilities.Now.KeepTitle + Screen.Begin);
        _isOurs = true;
        Readline.Start(prompt);
        Measure();
        Settle(hasRoomForBar: false);
    }

    /// <summary>Gives the terminal back, with everything that was written still in it.</summary>
    public void End(string? lastWords = null)
    {
        Flush();
        Bar(null);
        Readline.Clear();
        Readline.End();
        Native.Write(1, Screen.End + Abilities.Now.TitleBack + "\r" + (lastWords is null ? "" : lastWords + "\r\n"));
        _isOurs = false;
    }

    /// <summary>Gives the terminal back in a hurry, when the program ends by a mistake. Otherwise the shell would show nothing of what is typed.</summary>
    public void GiveBack()
    {
        if (_isOurs)
        {
            _isOurs = false;
            Readline.Leave();
            Native.Write(1, Screen.End + Abilities.Now.TitleBack + "\r\n");
        }
    }

    /// <summary>Puts rows above the line that is typed in, at the next <see cref="Flush"/>.</summary>
    public void Add(IEnumerable<string> rows) => _rows.AddRange(rows);

    public void Flush()
    {
        if (_rows.Count > 0)
        {
            Native.Write(1, Screen.Insert(_rows, _height, _bar is null ? 1 : 2));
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

    /// <summary>What the status bar says, or null for none.</summary>
    public void Bar(string? text)
    {
        if (text == _bar)
        {
            return;
        }

        Flush();
        var hadBar = _bar is not null;
        _bar = text;
        if (text is null)
        {
            Native.Write(1, Screen.NoBar);
        }
        else if (hadBar)
        {
            Native.Write(1, Screen.Bar(text, Width));
        }
        else
        {
            Readline.Clear();
            Settle(hasRoomForBar: false);
        }
    }

    public static void Title(string text) => Native.Write(1, Screen.Title(text));

    public static void Send(string code) => Native.Write(1, code);

    /// <summary>The window has another size, or another program used the terminal in between.</summary>
    public void Resized()
    {
        Readline.Clear();
        if (_bar is not null)
        {
            Native.Write(1, Screen.NoBar);
        }

        Measure();
        Settle(hasRoomForBar: true);
    }

    public void Pause()
    {
        _isPaused = true;
        Flush();
        Readline.Clear();
        if (_bar is not null)
        {
            Native.Write(1, Screen.NoBar);
        }

        Readline.Leave();
        Native.Write(1, Screen.End);
    }

    public void Resume()
    {
        Readline.ComeBack();
        Native.Write(1, Screen.Begin);
        if (!_isPaused)
        {
            // Something else stopped us, and what was there still is.
            Resized();
            return;
        }

        _isPaused = false;
        Measure();
        Settle(hasRoomForBar: false);
    }

    /// <summary>Empties the screen. What went up before stays in the scrollback.</summary>
    public void Wipe()
    {
        Flush();
        Native.Write(1, Screen.Clear);
        Settle(hasRoomForBar: true);
    }

    private void Measure() => (_height, Width) = Readline.Size();

    /// <summary>Goes to the last row, below everything that is there, and writes the line anew.</summary>
    /// <param name="hasRoomForBar">Nothing that should stay is in the row above.</param>
    private void Settle(bool hasRoomForBar)
    {
        Native.Write(1, Screen.ToBottom);
        if (_bar is { } bar)
        {
            Native.Write(1, (hasRoomForBar ? "" : "\n") + Screen.Bar(bar, Width));
        }

        Readline.DrawAgain(_prompt);
    }
}
