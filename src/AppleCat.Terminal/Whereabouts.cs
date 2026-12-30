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
using System.Diagnostics;
using AppleCat.Linux;

namespace AppleCat.Terminal;

/// <summary>What is believed about whether the terminal is in front.</summary>
internal enum DetectFront
{
    /// <summary>What the terminal says, and otherwise what the desktop says.</summary>
    Auto,
    Terminal,
    Desktop,

    /// <summary>It is in front whenever AppleCat is the window that tmux or GNU Screen shows.</summary>
    Off,
}

/// <summary>
/// Finds out where the user is: in AppleCat, elsewhere in the same terminal, elsewhere on the desktop or on
/// a console. It counts where tmux or GNU Screen is attached now, and not where AppleCat was started.
/// </summary>
/// <remarks>
/// A terminal says when it gets and loses the keyboard. GNU Screen doesn't pass that on by itself. It can be
/// asked around it, but not be told to stop once another window is shown, and then letters that nobody typed
/// would arrive there. So in GNU Screen only the desktop is asked.
/// </remarks>
internal sealed class Whereabouts(Sight sight, Seat seat) : IDisposable
{
    private readonly ActiveProgram _active = new();
    private readonly Dictionary<string, (XWindows? Server, long At)> _displays = [];
    private string[] _names = [];
    private Terminal[] _terminals = [];
    private bool _isAsking;
    private bool _isEnded;
    private bool _isDesktopWrong;
    private bool? _word;

    /// <summary>What was known when a key was typed here all the same, so it was wrong.</summary>
    private Known? _disproved;

    /// <summary>A terminal, and what the desktop last said about its window. Null when it said nothing.</summary>
    internal sealed record Terminal(OuterTerminal It, WindowMatch? Match);

    /// <summary>All that tells where the user is.</summary>
    private sealed record Known(bool IsAttached, bool IsCurrent, string Matches, bool? Word, int Front, bool? IsText);

    public DetectFront How { get; set; }

    public Place Place => _disproved is { } wrong && wrong == Now ? Place.Here
        : Find(sight.IsAttached, sight.IsCurrent, _terminals, _isDesktopWrong ? DetectFront.Terminal : How, _word, seat.Front, seat.IsText);

    private Known Now => new(sight.IsAttached, sight.IsCurrent, string.Join(' ', _terminals.Select(t => $"{t.It.Name} {t.Match}")), _word, seat.Front, seat.IsText);

    /// <summary>The terminal that the user looks at, or the first when that isn't known.</summary>
    public OuterTerminal? Nearest => (_terminals.FirstOrDefault(t => t.Match is WindowMatch.Window or WindowMatch.Program) ?? _terminals.FirstOrDefault(t => !t.It.IsRemote) ?? _terminals.FirstOrDefault())?.It;

    /// <summary>Where that is and how it is known, for the user to read.</summary>
    public string Source => Place switch
    {
        Place.Here => "in AppleCat",
        Place.Window => "in another window of GNU Screen or tmux",
        Place.Desktop => "in another window of the desktop",
        Place.Console => "on a console with text",
        _ => "somewhere else, as GNU Screen or tmux is detached",
    } + (Place is Place.Detached or Place.Window ? "" : Place == Place.Console ? ", as the system says" : How == DetectFront.Off ? ", with detect_front off"
        : _terminals.Any(t => t.It.Console > 0) ? ", as the system says"
        : _word is not null && How != DetectFront.Desktop ? ", as the terminal says"
        : _terminals.Any(t => t.Match is not null) && How != DetectFront.Terminal && !_isDesktopWrong ? ", as the desktop says"
        : ". Nothing tells whether the terminal is in front, so it counts as in front");

    /// <summary>The terminal said that it got or lost the keyboard.</summary>
    public void Told(bool hasFocus) => _word = hasFocus;

    public Task WatchAsync() => _active.WatchAsync();

    /// <summary>Asks again. Call this every second or so.</summary>
    public async Task TickAsync()
    {
        _ = _active.TickAsync();
        if (_isAsking || How == DetectFront.Off)
        {
            return;
        }

        _isAsking = true;
        try
        {
            string[] names = sight.Terminals is { Length: > 0 } all ? all : sight.IsAttached ? [Native.NameOfTerminal()] : [];
            if (!names.SequenceEqual(_names))
            {
                // What was said was about another one.
                (_names, _word, _isDesktopWrong) = (names, null, false);
                _terminals = await Task.Run(() => names.Select(n => new Terminal(OuterTerminal.Find(n), null)).ToArray());
            }

            var before = _terminals;
            _terminals = await Task.Run(() => before.Select(t => t with { Match = Ask(t.It) }).ToArray());

            // It knows this terminal after all.
            _isDesktopWrong &= !_terminals.Any(t => t.Match is WindowMatch.Window or WindowMatch.Program);
            Forget();
        }
        finally
        {
            _isAsking = false;
            if (_isEnded)
            {
                Close();
            }
        }
    }

    /// <summary>
    /// A key was typed here, so the user is here. When the desktop still says otherwise, it can't be believed
    /// about this terminal. Anything else that says so was wrong too, until it says something new.
    /// </summary>
    public async Task TypedAsync()
    {
        // A terminal without the keyboard gets no keys, so it had it back and that got lost.
        _word = _word is null ? null : true;
        if (Place == Place.Here || _isAsking)
        {
            return;
        }

        await TickAsync();
        _isDesktopWrong |= Place == Place.Desktop;
        _disproved = Place == Place.Here ? null : Now;
    }

    /// <summary>Something new was said, and that counts.</summary>
    private void Forget() => _disproved = _disproved is { } wrong && wrong == Now ? wrong : null;

    public void Dispose()
    {
        _isEnded = true;
        _active.Dispose();
        if (!_isAsking)
        {
            Close();
        }
    }

    internal static Place Find(bool isAttached, bool isCurrent, IReadOnlyList<Terminal> terminals, DetectFront how, bool? word, int front, bool? isText)
    {
        if (!isAttached)
        {
            return Place.Detached;
        }

        // Of one on another computer only its own word is known. It counts when there is none on this one.
        if (terminals.Any(t => !t.It.IsRemote))
        {
            terminals = [.. terminals.Where(t => !t.It.IsRemote)];
        }
        else
        {
            isText = null;
        }

        if (terminals.Count == 0 || terminals.Any(IsInFront))
        {
            return isCurrent ? Place.Here : Place.Window;
        }

        return isText ?? terminals.All(t => t.It.Console > 0) ? Place.Console : Place.Desktop;

        bool IsInFront(Terminal terminal)
        {
            if (terminal.It.Console > 0)
            {
                return front == 0 || front == terminal.It.Console;
            }

            var told = terminal.Match is { } match ? match != WindowMatch.None : (bool?)null;
            return isText != true && (how switch
            {
                DetectFront.Off => null,
                DetectFront.Terminal => word,
                DetectFront.Desktop => told,

                // The terminal knows it better, such as which of its tabs is shown, but not which one of several it is.
                _ => terminals.Count == 1 ? word ?? told : told ?? word,
            } ?? true);
        }
    }

    private WindowMatch? Ask(OuterTerminal terminal)
    {
        if (terminal.Console > 0 || terminal.IsRemote)
        {
            return null;
        }

        var known = _active.Process is { } process ? terminal.Programs.Contains(process) ? WindowMatch.Program : WindowMatch.None : (WindowMatch?)null;
        if (terminal.Display.Length == 0 || known == WindowMatch.Program)
        {
            return known;
        }

        // One that didn't answer is asked again now and then.
        if (!_displays.TryGetValue(terminal.Display, out var display) || display.Server is { IsOpen: false } || (display.Server is null && Stopwatch.GetElapsedTime(display.At) > TimeSpan.FromSeconds(10)))
        {
            display.Server?.Dispose();
            _displays[terminal.Display] = display = (XWindows.Open(terminal.Display, terminal.Authority), Stopwatch.GetTimestamp());
        }

        var match = display.Server?.Match(terminal.Window, terminal.Programs);

        // Under Wayland, the X server only knows of the programs that use it, and this may not be one.
        return terminal.IsWayland && match != WindowMatch.Window ? known : match ?? known;
    }

    private void Close()
    {
        foreach (var display in _displays.Values)
        {
            display.Server?.Dispose();
        }

        _displays.Clear();
    }
}
