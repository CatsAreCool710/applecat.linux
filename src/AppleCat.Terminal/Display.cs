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
    private readonly Action<string> _send;
    private readonly Func<(int Rows, int Columns)> _size;
    private readonly Action _clear;
    private readonly Action<string> _redraw;

    public Display() : this(text => Native.Write(1, text), Readline.Size, Readline.Clear, Readline.DrawAgain)
    {
    }

    internal Display(Action<string> send, Func<(int Rows, int Columns)> size, Action clear, Action<string> redraw) =>
        (_send, _size, _clear, _redraw) = (send, size, clear, redraw);

    private const int KeptRows = 1000;
    private readonly Queue<string> _rows = [];
    private long _omitted;
    private bool _resized;
    private bool _promptChanged;
    private bool _wrapAgain;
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
            if (IsLent)
            {
                _isHeldAfter = value;
                return;
            }

            if (_isHeld == value)
            {
                return;
            }

            _isHeld = value;
            if (value)
            {
                KeepNewest();
            }
            else
            {
                if (_resized)
                {
                    _resized = _promptChanged = _isBarOld = false;
                    Refresh();
                }

                Flush();
                if (_isBarOld)
                {
                    _isBarOld = false;
                    var bar = _bar;
                    _bar = _barShown;
                    Bar(bar);
                }

                if (_promptChanged)
                {
                    _promptChanged = false;
                    _redraw(_prompt);
                }
            }
        }
    }

    private string? _barShown;

    /// <summary>Another program has the terminal until <see cref="TakeBack"/>. What comes in between waits.</summary>
    public bool IsLent { get; private set; }

    private bool _isHeldAfter;
    private uint[]? _settings;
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
            _clear();
            IsFull = isFull;
            _send(isFull ? Screen.BeginFull : Screen.EndFull);
            _frame.Reset();
            Settle(hasRoomForBar: isFull);
        }

        if (hasMouse != HasMouse)
        {
            HasMouse = hasMouse;
            _send(hasMouse ? Screen.BeginMouse : Screen.EndMouse);
        }
    }

    /// <summary>Shows these rows above the line that is typed in.</summary>
    public void Draw(IReadOnlyList<string> rows, IEnumerable<(int Top, int Count)> moving)
    {
        if (!_isPaused && !_isHeld && _frame.Draw(rows, moving) is { Length: > 0 } codes)
        {
            _send(codes);
        }
    }

    private string Leaving => (HasMouse ? Screen.EndMouse : "") + (IsFull ? Screen.EndFull : "") + Screen.End;

    /// <summary>Takes over the terminal, below what the shell has there.</summary>
    public void Begin(string prompt)
    {
        _prompt = prompt;
        _send(Abilities.Now.KeepTitle + Screen.Begin);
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
        _clear();
        Readline.End();
        _send(Leaving + Abilities.Now.TitleBack + "\r" + (lastWords is null ? "" : lastWords + "\r\n"));
        _isOurs = false;
    }

    /// <summary>Gives the terminal back in a hurry, when the program ends by a mistake. Otherwise the shell would show nothing of what is typed.</summary>
    public void GiveBack()
    {
        if (_isOurs)
        {
            _isOurs = false;
            Readline.Leave();
            _send(Leaving + Abilities.Now.TitleBack + "\r\n");
        }
    }

    /// <summary>Puts rows above the line that is typed in, at the next <see cref="Flush"/>.</summary>
    public void Add(IEnumerable<string> rows)
    {
        if (!IsFull)
        {
            foreach (var row in rows)
            {
                _rows.Enqueue(row);
                if (_isHeld || !HasRoom || Native.Output?.Waiting >= 0)
                {
                    KeepNewest();
                }
            }
        }
    }

    private void KeepNewest()
    {
        while (_rows.Count > KeptRows)
        {
            _rows.Dequeue();
            _omitted++;
        }
    }

    public void Flush()
    {
        if (_isHeld || !HasRoom || Native.Output?.Waiting >= 0)
        {
            KeepNewest();
        }
        else if (_rows.Count > 0)
        {
            _send(TakeRows());
        }
    }

    internal string TakeRows()
    {
        if (!HasRoom)
        {
            return "";
        }

        if (!_wrapAgain && _omitted == 0)
        {
            var codes = Screen.Insert([.. _rows], _height, _bar is null ? 1 : 2);
            _rows.Clear();
            return codes;
        }

        _wrapAgain = false;
        var rows = new List<string>();
        var plain = new Paint(ColorDepth.None, hasLinks: false);
        void AddLine(string row)
        {
            if (Frame.WidthOf(row) <= Width)
            {
                rows.Add(row);
            }
            else
            {
                rows.AddRange(plain.Rows([new(Frame.Bare(row))], Width));
            }
        }

        if (_omitted > 0)
        {
            var count = _omitted.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            AddLine(_omitted == 1 ? "1 older line was left out here. Page up has it" : $"{count} older lines were left out here. Page up has them");
            _omitted = 0;
        }

        while (_rows.TryDequeue(out var row))
        {
            AddLine(row);
        }

        return Screen.Insert(rows, _height, _bar is null ? 1 : 2);
    }

    /// <summary>What is before the line that is typed in.</summary>
    public void Prompt(string text)
    {
        if (text != _prompt)
        {
            Flush();
            _prompt = text;
            if (_isHeld)
            {
                _promptChanged = true;
            }
            else
            {
                _redraw(text);
            }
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
            _send(Screen.NoBar);
        }
        else if (hadBar)
        {
            _send(Screen.Bar(text));
        }
        else
        {
            _clear();
            Settle(hasRoomForBar: false);
        }
    }

    public static void Title(string text) => Native.Write(1, Screen.Title(text));

    public static void Send(string code) => Native.Write(1, code);

    /// <summary>The window has another size, or another program used the terminal in between.</summary>
    public void Resized()
    {
        Measure();
        if (_isHeld)
        {
            _resized = true;
            return;
        }

        Refresh();
    }

    private void Refresh()
    {
        _clear();
        if (IsFull)
        {
            Empty();
        }
        else if (_bar is not null)
        {
            _send(Screen.NoBar);

            // It was as wide as the terminal was, and is written anew right after this.
            _bar = "";
        }

        Settle(hasRoomForBar: true);
    }

    public void Pause()
    {
        _isPaused = true;
        IsHeld = false;
        Flush();
        _clear();
        if (_bar is not null)
        {
            _send(Screen.NoBar);
        }

        Readline.Leave();
        _send(Leaving);

        // Whoever gets the terminal now writes there at once.
        Native.Output?.Finish();
    }

    public void Resume()
    {
        Readline.ComeBack();
        _send(Screen.Begin + (IsFull ? Screen.BeginFull : "") + (HasMouse ? Screen.BeginMouse : ""));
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

    /// <summary>Gives the terminal to a program that we start, such as a pager.</summary>
    public void Lend()
    {
        var isHeld = _isHeld;
        Pause();
        _settings = Native.KeepSettings();
        (_isHeld, _isHeldAfter, IsLent) = (true, isHeld, true);
        Native.IsLent = true;
    }

    /// <summary>That program is done.</summary>
    /// <param name="wasKilled">It had no time to leave the terminal as it was.</param>
    public void TakeBack(bool wasKilled = false)
    {
        if (IsLent)
        {
            Native.IsLent = IsLent = false;
            if (wasKilled)
            {
                _send(Screen.EndOther);
            }

            // Readline takes those that are there now for the ones of the shell.
            Native.UseSettings(_settings);
            Resume();
            IsHeld = _isHeldAfter;
        }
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
        _send(Screen.Clear);
        _frame.Reset();
    }

    private void Measure()
    {
        var (rows, columns) = _size();
        Measure(rows, columns);
    }

    internal void Measure(int rows, int columns)
    {
        _wrapAgain |= _rows.Count > 0 && columns < Width;
        (_height, _columns) = (rows, columns);
        if (!HasRoom)
        {
            KeepNewest();
        }

        if (!HasRoom || Height < 3)
        {
            _bar = null;
        }
    }

    /// <summary>Goes to the last row, below everything that is there, and writes the line anew.</summary>
    /// <param name="hasRoomForBar">Nothing that should stay is in the row above.</param>
    private void Settle(bool hasRoomForBar)
    {
        _send(Screen.ToBottom);
        if (HasRoom && Height >= 3 && _bar is { } bar)
        {
            _send((hasRoomForBar ? "" : "\n") + Screen.Bar(bar));
        }

        _promptChanged = false;
        _redraw(_prompt);
    }
}
