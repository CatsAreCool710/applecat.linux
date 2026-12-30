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
    private Process? _pager;

    private bool OpensHelp => TerminalOptions.HelpPager.Read(_app.Preferences) == "on";

    /// <summary>False when there is no pager, and /help answers as always.</summary>
    private bool ShowHelp(HelpPlace place)
    {
        if (_isLeaving || _display.IsLent || Pager.Find([TerminalOptions.Pager.Read(_app.Preferences), Environment.GetEnvironmentVariable("PAGER")], Programs.Find) is not { } pager)
        {
            return false;
        }

        Watch(ReadAsync(pager, place));
        return true;
    }

    private async Task ReadAsync(Pager pager, HelpPlace place)
    {
        var (text, line) = Pager.TextOf(place);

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
            await File.WriteAllTextAsync(path, pager.TakesLine ? text : string.Join('\n', text.Split('\n').Skip(line - 1)));
            _loop.Listens = false;
            _display.Lend();
            using var process = _pager = Process.Start(new ProcessStartInfo(program, pager.ArgumentsFor(path, line)));
            if (process is not null)
            {
                await process.WaitForExitAsync();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            GetBack();
            Tell($"The help couldn't be opened in {Path.GetFileName(pager.Program)}: {e.Message}");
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

    private void GetBack()
    {
        if (_display.IsLent)
        {
            _display.TakeBack();
            _app.LookedAgain();
        }

        _loop.Listens = true;
    }

    /// <summary>AppleCat goes away, and the pager with it.</summary>
    private void LeavePager()
    {
        if (_pager is { HasExited: false } pager)
        {
            pager.Kill();
            pager.WaitForExit(1000);
        }

        GetBack();
    }
}

/// <summary>A program that shows a text page by page.</summary>
/// <param name="Program">Its whole path.</param>
/// <param name="Arguments">What the user wants it to be started with.</param>
/// <param name="TakesLine">It can start at a line, given as +12.</param>
internal sealed record Pager(string Program, IReadOnlyList<string> Arguments, bool TakesLine)
{
    /// <summary>The first that is there of those that the user chose, or else what most systems have. Null when there is none.</summary>
    /// <param name="chosen">What the setting says, and then the variable PAGER. cat isn't one, and is there for programs that would open one unasked.</param>
    public static Pager? Find(IEnumerable<string?> chosen, Func<string, string?> find)
    {
        return chosen.Append("less").Append("more").Select(c => (c ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Where(w => w.Length > 0 && Path.GetFileName(w[0]) != "cat").Select(w => find(w[0]) is { } program
            ? new Pager(program, w[1..], Path.GetFileName(w[0]) is "less" or "more" or "w3m") : null).FirstOrDefault(p => p is not null);
    }

    public IEnumerable<string> ArgumentsFor(string path, int line) => [.. Arguments, .. TakesLine && line > 1 ? (string[])[$"+{line}"] : [], path];

    /// <summary>The page as text below its title, and the line to start at, counted from 1.</summary>
    public static (string Text, int Line) TextOf(HelpPlace place)
    {
        var (text, at) = new WebField(place.Title, place.Body, static _ => { }).TextAt(place.Anchor);
        text = $"{place.Title}\n\n{text}".ReplaceLineEndings("\n") + "\n";
        return (text, at == 0 ? 1 : 3 + new WebField(place.Title, place.Body, static _ => { }).TextAt(place.Anchor).Text[..at].ReplaceLineEndings("\n").Count(c => c == '\n'));
    }
}
