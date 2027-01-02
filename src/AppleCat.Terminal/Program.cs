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
using System.Text;
using AppleCat.Core;
using AppleCat.Linux;

namespace AppleCat.Terminal;

internal static class Program
{
    internal const string Usage = $"""
        Usage: applecat-cli [OPTION]... [irc: LINK or PACKAGE]

        AppleCat for IRC in a terminal. Type /help for the commands.
        /guide opens the guide. /setup asks about your nick and screen reader.
        For a plain layout, type /set terminal_layout plain. New messages then
        appear above the line you type in. AppleCat remembers the choice.

        {StartOptions.Usage}
          --data FOLDER  keeps settings, history and passwords in that folder
                         You can also write --data=FOLDER
          --take-over    closes an AppleCat that is running with that folder, in a
                         window or a terminal, without asking, and goes on here
          --quit         closes the AppleCat that is running
          -v, --version  says which version this is
          -h, --help     says this
        """;

    private static int Main(string[] args)
    {
        Shortcuts.IsInTerminal = true;
        Start.UseLocalTime();
        Start start;
        try
        {
            start = Start.Read(args);
        }
        catch (FormatException e)
        {
            return Say(2, e.Message, 2);
        }

        if (start.Options.AsksForHelp)
        {
            return Say(1, Usage, 0);
        }

        if (start.Options.AsksForVersion)
        {
            return Say(1, "AppleCat " + ChatApp.Version, 0);
        }

        if (start.Options.Quits)
        {
            try
            {
                return Say(1, start.Quit(), 0);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Say(2, e.Message, 1);
            }
        }

        if (Native.isatty(0) == 0 || Native.isatty(1) == 0)
        {
            return Say(2, "AppleCat needs a terminal to run in.", 2);
        }

        if (Environment.GetEnvironmentVariable("TERM") is null or "" or "dumb")
        {
            return Say(2, "This terminal can't move its cursor, which AppleCat needs. TERM says which kind it is.", 2);
        }

        var goesOn = false;
        try
        {
            Readline.Load();
            start = start.Prepare();
            using var instance = SingleInstance.Start(start.Folder, out var other, waits: () => Say(1, "Waiting for the AppleCat that is running", 0)) ?? TakeOver(start, other!);
            if (instance is null)
            {
                return start.Wish is null ? 1 : 0;
            }

            if (!Run(start, instance))
            {
                return 0;
            }

            goesOn = true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException)
        {
            ErrorLog.Write(e);
            return Say(2, "AppleCat can't start: " + e.Message, 1);
        }
        finally
        {
            if (!goesOn)
            {
                start.Finish();
            }
        }

        Restart.Again(["--data", start.Folder]);
        return Say(1, "The backup is restored. Start AppleCat again.", 0);
    }

    /// <summary>
    /// Goes on in place of the one that is running, if the user wants that. Otherwise that one opens the
    /// link, if there is any, and this gives null.
    /// </summary>
    private static SingleInstance? TakeOver(Start start, RunningCopy other)
    {
        var isLink = start.Wish is not null;
        if (!start.TakesOver)
        {
            if (other.IsOlder && !isLink)
            {
                Say(1, $"{other.Text} with this data folder. {RunningCopy.OlderText}", 1);
                return null;
            }

            if (other.IsOlder || !Agrees(other.Text + (isLink ? ". Close it there and open this here? With no, it opens there." : " with this data folder. Close it there and go on here?")))
            {
                if (isLink)
                {
                    Say(1, other.Open(start.Wish!) ? "It opens there" : throw new IOException(other.Text + ", but doesn't answer."), 0);
                }

                return null;
            }
        }

        Say(1, "Closing the other AppleCat", 0);
        return other.TakeOver(AppKind.Terminal);
    }

    /// <summary>Asks before AppleCat has the terminal, so it is a plain line that is answered in the way of the shell.</summary>
    private static bool Agrees(string question)
    {
        Native.Write(1, question + " Type yes or no, or press Enter for no: ");
        if (Native.Read(0) is not { } typed)
        {
            // The end of the input, which isn't followed by a new line.
            Native.Write(1, "\n");
            return false;
        }

        return Questions.Agrees(Encoding.UTF8.GetString(typed).Trim(), isRisky: false) == true;
    }

    /// <summary>Runs until the user leaves. Gives whether to start again.</summary>
    private static bool Run(Start start, SingleInstance instance)
    {
        using var output = new TerminalOutput(1);
        using var loop = new Loop(output: output);
        SynchronizationContext.SetSynchronizationContext(loop);
        using var app = new TerminalApp(loop, start.Folder);
        void LastChance(object? sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                app.GiveBack();
                output.Finish();
            }
#pragma warning disable CA1031 // The original problem still has to be recorded.
            catch (Exception problem)
#pragma warning restore CA1031
            {
                ErrorLog.Write(problem);
            }

            try
            {
                app.Rescue();
            }
            catch (AggregateException problem)
            {
                ErrorLog.Write(problem);
            }

            if (e.ExceptionObject is Exception failure)
            {
                ErrorLog.Write(failure);
            }
        }

        void Unobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            e.SetObserved();
            var problem = e.Exception.GetBaseException();
            loop.Post(() => app.OnFailed(problem));
        }

        PosixSignalRegistration On(PosixSignal signal, Action action) => PosixSignalRegistration.Create(signal, context =>
        {
            context.Cancel = true;
            loop.Post(action);
        });
        using var interrupt = On(PosixSignal.SIGINT, app.Interrupted);
        using var resize = On(PosixSignal.SIGWINCH, app.Resized);
        using var stop = On(PosixSignal.SIGTSTP, app.Pause);

        // Left alone, .NET would set the terminal back to how it was at first.
        using var goOn = On(PosixSignal.SIGCONT, app.Resume);
        using var terminate = On(PosixSignal.SIGTERM, () => app.Watch(app.LeaveAsync()));
        using var hangUp = On(PosixSignal.SIGHUP, () => app.Watch(app.LeaveAsync()));
        using var quit = On(PosixSignal.SIGQUIT, () => app.Watch(app.LeaveAsync()));

        Native.Output = output;
        AppDomain.CurrentDomain.UnhandledException += LastChance;
        TaskScheduler.UnobservedTaskException += Unobserved;
        loop.Post(() =>
        {
            app.Begin(start, instance.Networks);
            app.Watch(instance.ListenAsync(AppKind.Terminal, app));
        });
        try
        {
            loop.Run();
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= Unobserved;
            AppDomain.CurrentDomain.UnhandledException -= LastChance;
            app.GiveBack();
            output.Finish();
            Native.Output = null;
        }

        return app.StartsAgain;
    }

    private static int Say(int file, string text, int code)
    {
        Native.Write(file, text + "\n");
        return code;
    }
}
