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

internal static partial class Program
{
    private const string Usage = $"""
        Usage: applecat [OPTION]... [irc: LINK or PACKAGE]

        {StartOptions.Usage}
          --data FOLDER  keeps settings, history and passwords in that folder
                         You can also write --data=FOLDER
          --take-over    closes an AppleCat that is running with that folder, in a
                         window or a terminal, without asking, and goes on here
          --quiet        starts minimized, or without a window if AppleCat keeps
                         running when it is closed. --background is the same
          --do-not-disturb
                         turns Do not disturb on or off in the AppleCat that is
                         running, or starts it and does that there
          --quit         closes the AppleCat that is running
          -v, --version  says which version this is
          -h, --help     says this

        Without a desktop, applecat starts AppleCat for the terminal, which is
        applecat-cli.
        """;

    [LibraryImport("libc", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint setlocale(int category, string name);

    [LibraryImport("libgtk-4.so.1")]
    private static partial void gtk_disable_setlocale();

    internal static void LanguageOfControls(Func<int, string, bool> choose)
    {
        const int All = 6;
        const int Messages = 5;

        // As GTK would do, but let a screen reader know the controls are in English.
        _ = choose(All, "");
        if (!choose(Messages, "en_US.UTF-8"))
        {
            _ = choose(Messages, "C.UTF-8");
        }
    }

    private static int Main(string[] args)
    {
        Start.UseLocalTime();
        Start start;
        try
        {
            start = Start.Read(args);
        }
        catch (FormatException e)
        {
            Console.Error.WriteLine(e.Message);
            return 2;
        }

        if (start.Options.AsksForHelp)
        {
            Console.WriteLine(Usage);
            return 0;
        }

        if (start.Options.AsksForVersion)
        {
            Console.WriteLine("AppleCat " + ChatApp.Version);
            return 0;
        }

        if (start.Options.Quits)
        {
            try
            {
                Console.WriteLine(start.Quit());
                return 0;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine(e.Message);
                return 1;
            }
        }

        if (!DesktopThere.IsThere(Environment.GetEnvironmentVariable))
        {
            if (Programs.Find("applecat-cli") is { } terminal)
            {
                Restart.Become(terminal, ["applecat-cli", .. args]);
            }

            Console.Error.WriteLine("AppleCat's window needs a desktop, and there is none here. Install applecat-cli, which is AppleCat for the terminal.");
            return 1;
        }

        SingleInstance? instance = null;
        var goesOn = false;
        try
        {
            RunningCopy? other = null;
            string? problem = null;
            try
            {
                start = start.Prepare();
                instance = SingleInstance.Start(start.Folder, out other);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ErrorLog.Write(e);
                problem = e.Message;
            }

            if (other is not null && start is { IsQuiet: true, Wish: null, TakesOver: false })
            {
                // It runs, and nobody asked for its window.
                return 0;
            }

            if (other is not null && start is { SwitchesQuiet: true, TakesOver: false } && other.SwitchQuiet())
            {
                return 0;
            }

            // A desktop gives this to what it starts, for the window that comes up.
            var token = Environment.GetEnvironmentVariable("XDG_ACTIVATION_TOKEN") ?? Environment.GetEnvironmentVariable("DESKTOP_STARTUP_ID");
            if (other is { Kind: AppKind.Desktop } && !start.TakesOver && other.Open(start.Wish ?? "", token))
            {
                // The one that is running comes to the front.
                return 0;
            }

            if (Run(start, ref instance, other, problem) is not true and var ended)
            {
                return problem is null && ended is not null ? 0 : 1;
            }

            goesOn = true;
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
            if (!goesOn)
            {
                start.Finish();
            }
        }

        Restart.Again(["--data", start.Folder]);
        return 1;
    }

    /// <summary>Runs until the user leaves. Gives whether to start again, or null when it couldn't start.</summary>
    /// <param name="ours">The data folder, or null while another one has it.</param>
    /// <param name="other">That other one, if it answers.</param>
    /// <param name="problem">Why AppleCat can't start, which is all that is shown then.</param>
    private static bool? Run(Start start, ref SingleInstance? ours, RunningCopy? other, string? problem)
    {
        gtk_disable_setlocale();
        LanguageOfControls((category, name) => setlocale(category, name) != 0);
        Renderer.Choose(start.Folder);
        FontLoader.AddTo();

        // Which copy is running depends on the data folder, so GTK doesn't look for one itself.
        var program = Gtk.Application.New(Registration.Id, Gio.ApplicationFlags.NonUnique);
        var instance = ours;
        MainWindow? window = null;
        var hasFailed = false;

        // Without this, GTK doesn't tell when the session ends or the screen is locked.
        program.RegisterSession = true;
        program.OnNew("screensaver-active", () => window?.ScreenLocked(program.ScreensaverActive));
        void Survive(Exception e)
        {
            if (window is null)
            {
                ErrorLog.Write(e);
            }
            else
            {
                window.Survived(e);
            }
        }

        GLib.UnhandledException.SetHandler(Survive);
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            e.SetObserved();
            Widgets.Later(() => Survive(e.Exception.GetBaseException()));
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Crash(e.ExceptionObject, window);
        void Open()
        {
            try
            {
                window = MainWindow.Open(program, start.Folder);
            }
#pragma warning disable CA1031 // Whatever it is, someone who started a program and sees nothing has to be told.
            catch (Exception e)
#pragma warning restore CA1031
            {
                ErrorLog.Write(e);
                hasFailed = true;
                _ = FailAsync($"{e.Message}\n\nMore about it is in errors.log in {start.Folder}.");
                return;
            }

            Registration.RenewStart(Start.Unusual(start.Folder));
            _ = window.BeginAsync(start, instance!.Networks);
            if (start.SwitchesQuiet)
            {
                window.SwitchQuiet();
            }

            _ = instance.ListenAsync(AppKind.Desktop, window);
        }

        async Task FailAsync(string text)
        {
            program.Hold();
            await StartQuestion.TellAsync(program, text);

            // Parts of the main window can be there already.
            program.Quit();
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
                _ = window.LeaveAsync(afterSignal: true);
            }
        }

        program.OnQueryEnd += (_, _) =>
        {
            if (window is null)
            {
                program.Quit();
            }
            else
            {
                window.LeaveWithSession();
            }
        };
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
        return hasFailed ? null : window?.StartsAgain == true;
    }

    /// <summary>Nothing can stop AppleCat from ending now, so what was said goes to the disk first.</summary>
    private static void Crash(object what, MainWindow? window)
    {
        ErrorLog.Write(what.ToString() ?? "");
        try
        {
            window?.Rescue();
        }
#pragma warning disable CA1031 // It ends either way, and the first mistake is the one to know.
        catch (Exception e)
#pragma warning restore CA1031
        {
            ErrorLog.Write(e);
        }
    }
}
