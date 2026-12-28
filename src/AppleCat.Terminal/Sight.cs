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

using System.ComponentModel;
using System.Diagnostics;
using AppleCat.Linux;

namespace AppleCat.Terminal;

/// <summary>
/// Whether the user can see this terminal: that its console is the one in front, and that its window is
/// the one shown in tmux or GNU Screen. A screen reader reads nothing of the others. Terminals of a
/// desktop say by themselves whether they are in front.
/// </summary>
internal sealed class Sight : IDisposable
{
    private static readonly TimeSpan _often = TimeSpan.FromSeconds(2);
    private readonly Seat _seat;
    private readonly int _console;
    private readonly (string Program, string[] Arguments)? _question;
    private readonly bool _isInScreen;
    private readonly CancellationTokenSource _end = new();
    private bool _isAsking;
    private long? _askedAt;
    private Shown _shown = new(true, []);

    public Sight(Seat? seat = null)
    {
        _seat = seat ?? new Seat();
        _console = Seat.NumberOf(Native.NameOfTerminal());
        var pane = Variable("TMUX_PANE");

        // The one that was started last is the one that this runs in, when one runs in the other.
        _question = Variable("TMUX").Length > 0 && pane.Length > 0
            ? ("tmux", ["display-message", "-p", "-t", pane, TmuxFormat, ";", "list-clients", "-t", pane, "-F", "#{client_tty}"])
            : null;
        _isInScreen = _question is null && Variable("STY").Length > 0;
    }

    /// <summary>It is on a console, itself or through tmux, and not in a window of a desktop.</summary>
    public bool IsOnConsole => _console > 0 || _shown.Terminals.Any(t => Seat.NumberOf(t) > 0);

    /// <summary>What is written can be seen. Not whether a window of a desktop is in front, which that says.</summary>
    public bool IsShown => _console > 0 ? IsInFront(_console) : _shown.Is && (_shown.Terminals.Length == 0 || _shown.Terminals.Any(t => IsInFront(Seat.NumberOf(t))));

    /// <summary>Whether the window is an icon.</summary>
    private const string AskScreen = "\e[11t";

    private const string TmuxFormat = "#{window_active_clients} #{window_active} #{session_attached} #{window_zoomed_flag} #{pane_active}";

    /// <summary>Asks again, now and then.</summary>
    public async Task TickAsync()
    {
        if (_isInScreen && (_askedAt is not { } asked || Stopwatch.GetElapsedTime(asked) >= _often))
        {
            // It answers this itself and shows nothing of it. Its command for questions writes the answer
            // on the user's screen as well, and what is new in the window has to wait until that is gone.
            _askedAt = Stopwatch.GetTimestamp();
            Display.Send(AskScreen);
            return;
        }

        if (_question is not { } question || _isAsking || (_askedAt is { } last && Stopwatch.GetElapsedTime(last) < _often))
        {
            return;
        }

        _isAsking = true;
        try
        {
            if (await AskAsync(question.Program, question.Arguments) is { } answer)
            {
                _shown = ReadTmux(answer);
            }
        }
        finally
        {
            (_isAsking, _askedAt) = (false, Stopwatch.GetTimestamp());
        }
    }

    public void Dispose()
    {
        _end.Cancel();
        _end.Dispose();
    }

    /// <summary>What tmux says: how many look at the window, and the terminals they use.</summary>
    internal static Shown ReadTmux(string answer)
    {
        var lines = answer.Split('\n', StringSplitOptions.TrimEntries);

        // Older ones don't know the first, and leave it out.
        if (lines[0].Split(' ') is not [.. var counts, var isZoomed, var isPane] || counts.Length is < 2 or > 3)
        {
            return new(true, []);
        }

        var isSeen = counts.Length == 3 ? counts[0] != "0" : counts[0] == "1" && counts[1] != "0";
        return new(isSeen && (isZoomed != "1" || isPane == "1"), [.. lines[1..].Where(l => l.Length > 0)]);
    }

    /// <summary>Takes what GNU Screen says, if it is that.</summary>
    public void Learn(string answer)
    {
        if (_isInScreen && ReadScreen(answer) is { } isShown)
        {
            _shown = new(isShown, []);
        }
    }

    /// <summary>What GNU Screen says: a window that nobody looks at is an icon to it, and so are all while it is detached.</summary>
    internal static bool? ReadScreen(string answer) => answer switch
    {
        "1t" => true,
        "2t" => false,
        _ => null,
    };

    private static string Variable(string name) => Environment.GetEnvironmentVariable(name) ?? "";

    /// <summary>Any other terminal than a console counts as in front, and so does a console when nothing says which one is.</summary>
    private bool IsInFront(int console)
    {
        var front = console == 0 ? 0 : _seat.Front;
        return front == 0 || front == console;
    }

    private async Task<string?> AskAsync(string program, string[] arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(_end.Token);
            limit.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                var answer = await process.StandardOutput.ReadToEndAsync(limit.Token);
                await process.WaitForExitAsync(limit.Token);
                return process.ExitCode == 0 ? answer : null;
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                return null;
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>It is shown to someone, and on which terminals, as far as that is known.</summary>
    internal sealed record Shown(bool Is, string[] Terminals);
}
