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
        Usage: applecat [--data FOLDER] [irc: LINK or PACKAGE]

          --data FOLDER  keeps settings, history and passwords in that folder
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
        try
        {
            Start.Make(start.Folder);
            ErrorLog.Path = Path.Combine(start.Folder, "errors.log");
            using var instance = SingleInstance.Start(start.Folder, start.Link ?? "");
            if (instance is null || !Run(start, instance))
            {
                // The one that is running comes to the front.
                return 0;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or DllNotFoundException)
        {
            ErrorLog.Write(e);
            Console.Error.WriteLine("AppleCat can't start: " + e.Message);
            return 1;
        }

        Restart.Again(["--data", start.Folder]);
        return 1;
    }

    /// <summary>Runs until the user leaves. Gives whether to start again.</summary>
    private static bool Run(Start start, SingleInstance instance)
    {
        // Which copy is running depends on the data folder, so GTK doesn't look for one itself.
        var program = Gtk.Application.New(Registration.Id, Gio.ApplicationFlags.NonUnique);
        MainWindow? window = null;

        // Without this, GTK doesn't tell when the session ends or the screen is locked.
        program.RegisterSession = true;
        program.OnNew("screensaver-active", () => window?.ScreenLocked(program.ScreensaverActive));
        GLib.UnhandledException.SetHandler(e =>
        {
            ErrorLog.Write(e);
            window?.Failed(e);
        });
        program.OnActivate += (_, _) =>
        {
            window = MainWindow.Open(program, start.Folder);
            _ = window.BeginAsync(start.Link);
            _ = instance.ListenAsync(text => Widgets.Later(() => window.Called(text)));
        };
        program.OnQueryEnd += (_, _) => _ = window?.LeaveAsync();
        PosixSignalRegistration On(PosixSignal signal) => PosixSignalRegistration.Create(signal, context =>
        {
            context.Cancel = true;
            Widgets.Later(() => _ = window?.LeaveAsync());
        });
        using var terminate = On(PosixSignal.SIGTERM);
        using var interrupt = On(PosixSignal.SIGINT);
        using var hangUp = On(PosixSignal.SIGHUP);
        program.RunWithSynchronizationContext(null);
        instance.StopListening();
        window?.Dispose();
        return window?.StartsAgain == true;
    }
}
