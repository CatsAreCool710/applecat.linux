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

using System.Runtime.InteropServices;
using AppleCat.Core;
using AppleCat.Linux;

namespace AppleCat.Desktop;

internal static class Program
{
    private const string Usage = """
        Usage: applecat [--data FOLDER] [--take-over] [irc: LINK or PACKAGE]

          --data FOLDER  keeps settings, history and passwords in that folder
          --take-over    closes an AppleCat that is running with that folder, in a
                         window or a terminal, without asking, and goes on here
          --version      says which version this is
          --help         says this

        applecat-cli is AppleCat for the terminal.
        """;

    private static int Main(string[] args)
    {
        if (args.Contains("--help") || args.Contains("-h"))
        {
            Console.WriteLine(Usage);
            return 0;
        }

        if (args.Contains("--version"))
        {
            Console.WriteLine("AppleCat " + ChatApp.Version);
            return 0;
        }

        var start = Start.Read(args);
        SingleInstance? instance = null;
        var startsAgain = false;
        try
        {
            RunningCopy? other = null;
            string? problem = null;
            Start.Make(start.Folder);
            ErrorLog.Path = Path.Combine(start.Folder, "errors.log");
            try
            {
                instance = SingleInstance.Start(start.Folder, out other);
            }
            catch (IOException e)
            {
                ErrorLog.Write(e);
                problem = e.Message;
            }

            if (other is { Kind: AppKind.Desktop } && !start.TakesOver && other.Open(start.Link ?? ""))
            {
                // The one that is running comes to the front.
                return 0;
            }

            startsAgain = Run(start, ref instance, other, problem);
            if (!startsAgain)
            {
                return problem is null ? 0 : 1;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException)
        {
            ErrorLog.Write(e);
            Console.Error.WriteLine("AppleCat can't start: " + e.Message);
            return 1;
        }
        finally
        {
            instance?.Dispose();
        }

        Restart.Again(["--data", start.Folder]);
        return 1;
    }

    /// <summary>Runs until the user leaves. Gives whether to start again.</summary>
    /// <param name="ours">The data folder, or null while another one has it.</param>
    /// <param name="other">That other one, if it answers.</param>
    /// <param name="problem">Why AppleCat can't start, which is all that is shown then.</param>
    private static bool Run(Start start, ref SingleInstance? ours, RunningCopy? other, string? problem)
    {
        // Which copy is running depends on the data folder, so GTK doesn't look for one itself.
        var program = Gtk.Application.New(Registration.Id, Gio.ApplicationFlags.NonUnique);
        var instance = ours;
        MainWindow? window = null;

        // Without this, GTK doesn't tell when the session ends or the screen is locked.
        program.RegisterSession = true;
        program.OnNew("screensaver-active", () => window?.ScreenLocked(program.ScreensaverActive));
        GLib.UnhandledException.SetHandler(e =>
        {
            ErrorLog.Write(e);
            window?.Failed(e);
        });
        void Open()
        {
            window = MainWindow.Open(program, start.Folder);
            _ = window.BeginAsync(start.Link, instance!.Networks);
            _ = instance.ListenAsync(AppKind.Desktop, window);
        }

        async Task AskAsync()
        {
            // Without a window that belongs to it, the program would end between two questions.
            program.Hold();
            try
            {
                if (other is null)
                {
                    await StartQuestion.TellAsync(program, problem!);
                }
                else if ((instance = await StartQuestion.TakeOverAsync(program, start, other)) is not null)
                {
                    Open();
                }
            }
            finally
            {
                program.Release();
            }
        }

        program.OnActivate += (_, _) =>
        {
            if (instance is null)
            {
                _ = AskAsync();
            }
            else
            {
                Open();
            }
        };

        void Leave()
        {
            if (window is null)
            {
                program.Quit();
            }
            else
            {
                _ = window.LeaveAsync();
            }
        }

        program.OnQueryEnd += (_, _) => Leave();
        PosixSignalRegistration On(PosixSignal signal) => PosixSignalRegistration.Create(signal, context =>
        {
            context.Cancel = true;
            Widgets.Later(Leave);
        });
        using var terminate = On(PosixSignal.SIGTERM);
        using var interrupt = On(PosixSignal.SIGINT);
        using var hangUp = On(PosixSignal.SIGHUP);
        program.RunWithSynchronizationContext(null);
        ours = instance;
        instance?.StopListening();
        window?.Dispose();
        return window?.StartsAgain == true;
    }
}
