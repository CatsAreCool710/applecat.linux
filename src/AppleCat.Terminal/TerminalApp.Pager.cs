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
using AppleCat.Core;
using AppleCat.Forms;

namespace AppleCat.Terminal;

/// <summary>The help in a pager, for those who want that instead of an answer in the message list.</summary>
internal sealed partial class TerminalApp
{
    private static readonly TimeSpan _tooShortToRead = TimeSpan.FromMilliseconds(500);
    private Process? _pager;

    private bool OpensHelp => TerminalOptions.UsesPager.Read(_app.Preferences) != "off";

    /// <summary>False when there is no pager or it isn't wanted for a text this short, and /help answers as always.</summary>
    private bool ShowHelp(HelpText help) => ShowHelp(help.Title, [.. help.Lines], () => Tell(string.Join('\n', help.Lines)));

    private bool ShowHelp(string title, IReadOnlyList<string> lines, Action answer)
    {
        if (PagerFor(lines) is not { } pager)
        {
            return false;
        }

        Watch(ReadAsync(pager, [title, .. lines], answer));
        return true;
    }

    /// <summary>A text that someone asked for, in the pager or else between the messages.</summary>
    /// <param name="write">Writes it there, if it isn't only to be written as it is.</param>
    private async Task ShowTextAsync(string text, Action? write = null)
    {
        write ??= () => Write(text);
        var lines = text.ReplaceLineEndings("\n").Split('\n');
        if (PagerFor(lines) is { } pager)
        {
            await ReadAsync(pager, lines, write);
        }
        else
        {
            write();
        }
    }

    /// <summary>Null when the text belongs between the messages.</summary>
    private Pager? PagerFor(IReadOnlyList<string> lines)
    {
        // Beside each line in the message list is its time.
        var how = TerminalOptions.UsesPager.Read(_app.Preferences);
        return how == "off" || _isLeaving || _isHushed || _display.IsLent
            || (how == "long" && lines.Where(l => !string.IsNullOrWhiteSpace(l)).Sum(l => _layout.Rows(l, Math.Max(10, _display.Width - 6)).Count) <= PageRows)
            ? null : Pager.Find([TerminalOptions.Pager.Read(_app.Preferences), Environment.GetEnvironmentVariable("PAGER")], Programs.Find);
    }

    /// <param name="answer">Writes it between the messages. Some pagers, such as more, end by themselves when all fits on the screen, and nobody could read it.</param>
    private async Task ReadAsync(Pager pager, IEnumerable<string> lines, Action answer)
    {
        // The line with the command is still being taken off the screen.
        await _loop.YieldAsync();
        if (_isLeaving || _display.IsLent || Programs.Find(pager.Program) is not { } program)
        {
            return;
        }

        // Only the user can read this folder.
        var folder = Directory.CreateTempSubdirectory("applecat-");
        try
        {
            var path = Path.Combine(folder.FullName, "help");
            await File.WriteAllTextAsync(path, string.Join('\n', lines) + "\n");
            _loop.Listens = false;
            _display.Lend();
            var since = Stopwatch.GetTimestamp();
            using var process = _pager = Process.Start(new ProcessStartInfo(program, [.. pager.Arguments, path]));
            if (process is not null)
            {
                await process.WaitForExitAsync();
                if (WasKilled(process))
                {
                    GetBack(wasKilled: true);
                }

                if (!_isLeaving && Stopwatch.GetElapsedTime(since) < _tooShortToRead)
                {
                    GetBack();
                    answer();
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            GetBack();
            Tell($"It couldn't be opened in {Path.GetFileName(pager.Program)}: {e.Message}");
        }
        finally
        {
            _pager = null;
            GetBack();
            try
            {
                folder.Delete(recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // The system empties that folder by itself.
            }
        }
    }

    private void GetBack(bool wasKilled = false)
    {
        if (_display.IsLent)
        {
            _display.TakeBack(wasKilled);
            _app.LookedAgain();
        }

        _loop.Listens = true;
    }

    /// <summary>AppleCat goes away, and the pager with it.</summary>
    private void LeavePager()
    {
        GetBack(_pager is { } pager && IsKilled(pager, TimeSpan.FromSeconds(1)));
    }

    /// <summary>Has a pager end, and gives it time to put the terminal back. True when it didn't do that.</summary>
    internal static bool IsKilled(Process pager, TimeSpan patience)
    {
        if (!pager.HasExited)
        {
            _ = Native.kill(pager.Id, Native.SignalEnd);
            if (!pager.WaitForExit(patience))
            {
                pager.Kill();
                pager.WaitForExit(patience);
            }
        }

        return !pager.HasExited || WasKilled(pager);
    }

    /// <summary>A signal ended it. One that ends by itself after a signal gives a number of its own.</summary>
    private static bool WasKilled(Process pager) => pager.ExitCode > 128;
}

/// <summary>A program that shows a text page by page.</summary>
/// <param name="Program">Its whole path.</param>
/// <param name="Arguments">What the user wants it to be started with.</param>
internal sealed record Pager(string Program, IReadOnlyList<string> Arguments)
{
    /// <summary>The first that is there of those that the user chose, or else what most systems have. Null when there is none.</summary>
    /// <param name="chosen">What the setting says, and then the variable PAGER. cat isn't one, and is there for programs that would open one unasked.</param>
    public static Pager? Find(IEnumerable<string?> chosen, Func<string, string?> find)
    {
        return chosen.Append("less").Append("more").Select(c => (c ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Where(w => w.Length > 0 && Path.GetFileName(w[0]) != "cat").Select(w => find(w[0]) is { } program
            ? new Pager(program, w[1..]) : null).FirstOrDefault(p => p is not null);
    }
}
