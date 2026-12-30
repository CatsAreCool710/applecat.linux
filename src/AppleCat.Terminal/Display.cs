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
/// a status bar, if the user wants one. With windows, all rows but that line are drawn as a whole.
/// </summary>
internal sealed class Display
{
    private readonly List<string> _rows = [];
    private readonly Frame _frame = new();
    private int _height;
    private string _prompt = "";
    private string? _bar;
    private bool _isPaused;
    private bool _isOurs;

    private bool _isHeld;
    private bool _isBarOld;

    /// <summary>
    /// Nothing changes on the screen for now, as the user is elsewhere and a screen reader in the terminal would
    /// read it there. All of it comes when this ends.
    /// </summary>
    public bool IsHeld
    {
        get => _isHeld;
        set
        {
            if (_isHeld == value)
            {
                return;
            }

            _isHeld = value;
            if (!value)
            {
                Flush();
                if (_isBarOld)
                {
                    _isBarOld = false;
                    var bar = _bar;
                    _bar = _barShown;
                    Bar(bar);
                }
            }
        }
    }

    private string? _barShown;

    private int _columns;

    /// <summary>Width for laying out messages, even when they have to wait for more room.</summary>
    public int Width => Math.Max(10, _columns);

    public bool HasRoom => _columns >= 10 && Height >= 2;

    public int Height => _height;

    /// <summary>The whole screen is ours, and what the shell had there comes back afterwards.</summary>
    public bool IsFull { get; private set; }

    /// <summary>The terminal says where it is clicked.</summary>
    public bool HasMouse { get; private set; }

    /// <summary>Goes from one layout to the other.</summary>
    public void Use(bool isFull, bool hasMouse)
    {
        hasMouse &= isFull;
        if (isFull != IsFull)
        {
            Bar(null);
            Flush();
            Readline.Clear();
            IsFull = isFull;
            Native.Write(1, isFull ? Screen.BeginFull : Screen.EndFull);
            _frame.Reset();
            Settle(hasRoomForBar: isFull);
        }

        if (hasMouse != HasMouse)
        {
            HasMouse = hasMouse;
            Native.Write(1, hasMouse ? Screen.BeginMouse : Screen.EndMouse);
        }
    }

    /// <summary>Shows these rows above the line that is typed in.</summary>
    public void Draw(IReadOnlyList<string> rows, IEnumerable<(int Top, int Count)> moving)
    {
        if (!_isPaused && !_isHeld && _frame.Draw(rows, moving) is { Length: > 0 } codes)
        {
            Native.Write(1, codes);
        }
    }

    private string Leaving => (HasMouse ? Screen.EndMouse : "") + (IsFull ? Screen.EndFull : "") + Screen.End;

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
        IsHeld = false;
        Flush();
        Bar(null);
        Readline.Clear();
        Readline.End();
        Native.Write(1, Leaving + Abilities.Now.TitleBack + "\r" + (lastWords is null ? "" : lastWords + "\r\n"));
        _isOurs = false;
    }

    /// <summary>Gives the terminal back in a hurry, when the program ends by a mistake. Otherwise the shell would show nothing of what is typed.</summary>
    public void GiveBack()
    {
        if (_isOurs)
        {
            _isOurs = false;
            Readline.Leave();
            Native.Write(1, Leaving + Abilities.Now.TitleBack + "\r\n");
        }
    }

    /// <summary>Puts rows above the line that is typed in, at the next <see cref="Flush"/>.</summary>
    public void Add(IEnumerable<string> rows)
    {
        if (!IsFull)
        {
            _rows.AddRange(rows);
            if (!HasRoom && _rows.Count > 1000)
            {
                _rows.RemoveRange(0, _rows.Count - 1000);
            }
        }
    }

    public void Flush()
    {
        if (HasRoom && _rows.Count > 0 && !_isHeld)
        {
            Native.Write(1, TakeRows());
        }
    }

    internal string TakeRows()
    {
        if (!HasRoom)
        {
            return "";
        }

        var codes = Screen.Insert(_rows, _height, _bar is null ? 1 : 2);
        _rows.Clear();
        return codes;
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

    /// <summary>The row of the status bar, or null for none.</summary>
    public void Bar(string? text)
    {
        if (!HasRoom || Height < 3)
        {
            text = null;
        }

        if (text == _bar)
        {
            return;
        }

        if (_isHeld)
        {
            _barShown = _isBarOld ? _barShown : _bar;
            (_bar, _isBarOld) = (text, true);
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
            Native.Write(1, Screen.Bar(text));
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
        IsHeld = false;
        Readline.Clear();
        if (IsFull)
        {
            Empty();
        }
        else if (_bar is not null)
        {
            Native.Write(1, Screen.NoBar);

            // It was as wide as the terminal was, and is written anew right after this.
            _bar = "";
        }

        Measure();
        Settle(hasRoomForBar: true);
    }

    public void Pause()
    {
        _isPaused = true;
        IsHeld = false;
        Flush();
        Readline.Clear();
        if (_bar is not null)
        {
            Native.Write(1, Screen.NoBar);
        }

        Readline.Leave();
        Native.Write(1, Leaving);
    }

    public void Resume()
    {
        Readline.ComeBack();
        Native.Write(1, Screen.Begin + (IsFull ? Screen.BeginFull : "") + (HasMouse ? Screen.BeginMouse : ""));
        if (!_isPaused)
        {
            // Something else stopped us, and what was there still is.
            Resized();
            return;
        }

        _isPaused = false;
        _frame.Reset();
        Measure();
        Settle(hasRoomForBar: IsFull);
    }

    /// <summary>Empties the screen. What went up before stays in the scrollback.</summary>
    public void Wipe()
    {
        Flush();
        Empty();
        Settle(hasRoomForBar: true);
    }

    private void Empty()
    {
        Native.Write(1, Screen.Clear);
        _frame.Reset();
    }

    private void Measure()
    {
        var (rows, columns) = Readline.Size();
        Measure(rows, columns);
    }

    internal void Measure(int rows, int columns)
    {
        (_height, _columns) = (rows, columns);
        if (!HasRoom || Height < 3)
        {
            _bar = null;
        }
    }

    /// <summary>Goes to the last row, below everything that is there, and writes the line anew.</summary>
    /// <param name="hasRoomForBar">Nothing that should stay is in the row above.</param>
    private void Settle(bool hasRoomForBar)
    {
        Native.Write(1, Screen.ToBottom);
        if (HasRoom && Height >= 3 && _bar is { } bar)
        {
            Native.Write(1, (hasRoomForBar ? "" : "\n") + Screen.Bar(bar));
        }

        Readline.DrawAgain(_prompt);
    }
}
