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

using AppleCat.Core;
using AppleCat.Forms;
using AppleCat.Linux;

namespace AppleCat.Desktop;

/// <summary>
/// What is asked before the main window is there, while another AppleCat has the data folder. The
/// settings belong to that one, so the window looks as the desktop has it.
/// </summary>
internal static class StartQuestion
{
    /// <summary>How long the other one may take to close before a window says what is going on.</summary>
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(1.5);

    /// <summary>How long (in milliseconds) screen readers may take to know a new program.</summary>
    private const uint Settling = 700;

    /// <summary>Goes on in place of the other one, if the user wants that, and otherwise gives null.</summary>
    public static async Task<SingleInstance?> TakeOverAsync(Gtk.Application program, Start start, RunningCopy other)
    {
        try
        {
            if (!start.TakesOver && !await AgreesAsync(program, start.Wish, other))
            {
                return null;
            }

            var taken = Task.Run(() => other.TakeOver(AppKind.Desktop));
            try
            {
                return await taken.WaitAsync(Soon);
            }
            catch (TimeoutException)
            {
                var waiting = Pages.Reading("AppleCat", f => f.Note("Waiting for the other AppleCat to close…"));
                _ = Show(program, waiting);
                try
                {
                    return await taken;
                }
                finally
                {
                    waiting.Close();
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            await TellAsync(program, e.Message);
            return null;
        }
    }

    /// <summary>Says why AppleCat doesn't start. From a menu, nobody sees what a program writes.</summary>
    public static Task TellAsync(Gtk.Application program, string problem)
    {
        Console.Error.WriteLine("AppleCat can't start: " + problem);
        return Show(program, Pages.Reading("AppleCat can't start", f => f.Note(Field.Escape(problem))));
    }

    private static Pages Ask(RunningCopy other, string? link, Action opensThere)
    {
        var pages = Pages.Of(other.Text, f => f.Note(
            other.Text + ". Only one at a time can use your settings and history. If you go on here, the other one keeps what you were writing, disconnects and closes."), "Close it there and _go on here");
        if (link is not null)
        {
            pages.Extras.Add(new(StartOptions.FromText(link) is null ? "_Open the link there" : "Do that _there", () =>
            {
                opensThere();
                pages.Close();
            }));
        }

        return pages;
    }

    private static async Task<bool> AgreesAsync(Gtk.Application program, string? link, RunningCopy other)
    {
        if (other.IsOlder)
        {
            if (link is null || !await Task.Run(() => other.Open(link)))
            {
                await TellAsync(program, $"{other.Text} with this data folder. {RunningCopy.OlderText}");
            }

            return false;
        }

        var opensThere = false;
        var agrees = await Show(program, Ask(other, link, () => opensThere = true));
        if (opensThere && !await Task.Run(() => other.Open(link!)))
        {
            await TellAsync(program, other.Text + ", but doesn't answer.");
        }

        return agrees;
    }

    private static Task<bool> Show(Gtk.Application program, Pages pages)
    {
        var dialog = new DialogWindow(null, static _ => { }, _ => pages, isModal: false);
        dialog.Window.SetApplication(program);
        var answer = dialog.ShowAsync();

        // GTK tells screen readers about a program only once its first window has the keyboard. What has
        // it then is something they don't know yet, and Orca takes it for gone from then on. So the text
        // gets it a little later.
        var first = dialog.Window.GetFocus();
        dialog.Window.SetFocus(null);
        var isWaiting = false;
        dialog.Window.OnNew("is-active", () =>
        {
            if (isWaiting || !dialog.Window.GetIsActive())
            {
                return;
            }

            isWaiting = true;
            GLib.Functions.TimeoutAdd(GLib.Constants.PRIORITY_DEFAULT, Settling, () =>
            {
                if (!pages.IsClosed && dialog.Window.GetFocus() is null)
                {
                    first?.GrabFocus();
                }

                return false;
            });
        });
        return answer;
    }
}
