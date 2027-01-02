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

using System.Globalization;
using AppleCat.Core;
using AppleCat.Core.Extensions;
using AppleCat.Irc.Net;
using AppleCat.Irc.Protocol;

namespace AppleCat.Linux;

/// <summary>What AppleCat was started with: where its data is, and a link or a package to open.</summary>
/// <param name="TakesOver">Another one that is running with that folder closes, without a question.</param>
/// <param name="SwitchesQuiet">Do not disturb is turned on or off, here or in the one that is running.</param>
public sealed record Start(string Folder, string? Link, bool TakesOver = false, bool SwitchesQuiet = false)
{
    /// <summary>The options that AppleCat has on every system.</summary>
    public StartOptions Options { get; init; } = new();

    /// <summary>The desktop started it with the session, so it stays out of the way.</summary>
    public bool IsQuiet => Options.IsQuiet;

    /// <summary>What the one that is running is to do instead of this one: a link or package, or what the options say. Null when it only comes to the front.</summary>
    public string? Wish => Link ?? (Options.HasWishes ? Options.ToText() : null);

    /// <summary>Use the system's choice of dates and times on the main thread and its workers.</summary>
    public static void UseLocalTime()
    {
        var local = TimeCulture(CultureInfo.CurrentCulture, Environment.GetEnvironmentVariable);
        CultureInfo.CurrentCulture = local;
        CultureInfo.DefaultThreadCurrentCulture = local;
    }

    private static readonly string[] TimeLocales = ["LC_ALL", "LC_TIME", "LANG"];

    internal static CultureInfo TimeCulture(CultureInfo present, Func<string, string?> value)
    {
        var locale = TimeLocales.Select(value).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));
        if (locale is null)
        {
            return present;
        }

        var name = locale.Split('.', '@')[0].Replace('_', '-');
        DateTimeFormatInfo format;
        try
        {
            format = (name is "C" or "POSIX" ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(name)).DateTimeFormat;
        }
        catch (CultureNotFoundException)
        {
            return present;
        }

        // Keep the calendar, even when the places chosen for the language and the clock use different ones.
        var copy = (CultureInfo)present.Clone();
        var dates = copy.DateTimeFormat;
        if (dates.Calendar.GetType() == format.Calendar.GetType())
        {
            copy.DateTimeFormat = (DateTimeFormatInfo)format.Clone();
        }
        else
        {
            dates.ShortTimePattern = format.ShortTimePattern;
            dates.LongTimePattern = format.LongTimePattern;
            dates.TimeSeparator = format.TimeSeparator;
            dates.AMDesignator = format.AMDesignator;
            dates.PMDesignator = format.PMDesignator;
            dates.ShortDatePattern = format.ShortDatePattern;
            dates.LongDatePattern = format.LongDatePattern;
            dates.DateSeparator = format.DateSeparator;
        }

        return copy;
    }

    /// <summary>
    /// Reads the options of every AppleCat, <c>--take-over</c>, <c>--do-not-disturb</c> and an irc: link or a package. Without a folder, it is
    /// the usual place for the user's data.
    /// </summary>
    public static Start Read(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var options = StartOptions.Read(args, ItemOf, "--take-over", Registration.Quiet);
        return new(options.Folder ?? (options.IsTemporary ? "" : UsualFolder()), options.Items is [var first, ..] ? first : null, options.Own.Contains("--take-over"), options.Own.Contains(Registration.Quiet))
        {
            Options = options,
        };
    }

    private static string? ItemOf(string text) =>
        text.EndsWith(ExtensionPackage.Ending, StringComparison.OrdinalIgnoreCase) && File.Exists(text) ? Path.GetFullPath(text)
        : Uri.TryCreate(text, UriKind.Absolute, out var file) && file.IsFile && file.LocalPath.EndsWith(ExtensionPackage.Ending, StringComparison.OrdinalIgnoreCase) && File.Exists(file.LocalPath)
            // As file managers give it.
            ? file.LocalPath
        : IrcLink.Parse(text) is null ? null : text;

    /// <summary>Makes the data folder, so that there is a place for errors too. One for this time only is new.</summary>
    public Start Prepare()
    {
        var start = Folder.Length > 0 ? this : this with { Folder = TemporaryData.Make() };
        Make(start.Folder);
        ErrorLog.Path = Path.Combine(start.Folder, "errors.log");
        NoteOpen(start.Folder);
        return start;
    }

    /// <summary>Deletes a folder that was only for this time. Nothing may use it any more.</summary>
    public void Finish()
    {
        if (Folder.Length > 0 && TemporaryData.IsOne(Folder) && TemporaryData.Delete(Folder) is { } problem)
        {
            Console.Error.WriteLine($"{Folder} couldn't be deleted: {problem.Message}");
        }
    }

    /// <summary>Has the one that is running close, and waits for that.</summary>
    /// <returns>What to say about it.</returns>
    /// <exception cref="IOException">It didn't close.</exception>
    public string Quit()
    {
        if (!Directory.Exists(Folder) || !File.Exists(Path.Combine(Folder, "lock")))
        {
            return "AppleCat isn't running";
        }

        using var ours = SingleInstance.Start(Folder, out var other);
        if (ours is not null)
        {
            return "AppleCat isn't running";
        }

        other!.TakeOver(AppKind.None).Dispose();
        return "AppleCat is closed";
    }

    /// <summary>The folder, or null when it is the one that AppleCat takes by itself.</summary>
    public static string? Unusual(string folder) => folder == UsualFolder() ? null : folder;

    /// <summary>The folder that the user's logs go to when no other was chosen.</summary>
    public static string LogFolder => OperatingSystem.IsMacOS() ? MacSystem.LogFolder : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify), "AppleCat logs");

    private const UnixFileMode OnlyUser = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Makes the folder, which only the user can look into. The usual one is closed to others when it was there before.</summary>
    public static void Make(string folder) => Make(folder, Unusual(folder) is null);

    internal static void Make(string folder, bool isUsual)
    {
        if (!Directory.Exists(folder))
        {
            Directory.CreateDirectory(folder, OnlyUser);
        }
        else if (isUsual && IsOpen(folder))
        {
            try
            {
                File.SetUnixFileMode(folder, OnlyUser);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // It belongs to someone else, or its disk knows no rights. What is secret is closed file by file anyway.
            }
        }
    }

    /// <summary>
    /// Writes in the error log, once, that others can look into a folder that the user named. It stays so, as they can
    /// share it on purpose. To be called when there is a log.
    /// </summary>
    public static void NoteOpen(string folder)
    {
        const string Words = "Other users of this computer can look into the data folder. To close it, type: chmod 700 ";
        try
        {
            if (Unusual(folder) is not null && IsOpen(folder) && ErrorLog.Path is { } log && !(File.Exists(log) && File.ReadLines(log).Any(l => l.Contains(Words, StringComparison.Ordinal))))
            {
                ErrorLog.Write(Words + folder);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Then there is no log to write in either.
        }
    }

    /// <summary>Others than the user have any right to it.</summary>
    private static bool IsOpen(string folder) => (File.GetUnixFileMode(folder) & (UnixFileMode)0b111_111) != 0;

    /// <summary>Opens what is in a data folder. Its settings, passwords and history are read, but nothing is connected to yet.</summary>
    /// <param name="bouncerPlace">Where the bouncer is in the menus, for hints about it.</param>
    /// <param name="hasOwnStatus">The program always shows what servers write, in a place of its own.</param>
    public static Opened Open(string folder, ISpeaker speaker, Func<Task> pause, string bouncerPlace = "", bool hasOwnStatus = false)
    {
        string? problem = null;
        try
        {
            Backup.Finish(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // What it has done so far stays, and the next start goes on with the rest.
            ErrorLog.Write(e);
            problem = "The backup isn't completely restored yet\n\nAppleCat tries again when it next starts. " + e.Message;
        }

        var store = new SettingsStore(folder);
        var (settings, promises) = store.LoadForStartAsync().GetAwaiter().GetResult();
        var secrets = LinuxSecrets.Open(folder);
        var app = new ChatApp(settings, store, secrets, promises, new HistoryStore(Path.Combine(folder, "history.db")), speaker, hasOwnStatus: hasOwnStatus)
        {
            DataFolder = folder,
            SystemSettings = LinuxSettings.All,
            UsualLogFolder = LogFolder,
            MayCheckForUpdates = true,
            Pause = pause,
            BouncerPlace = bouncerPlace,
        };
        app.Files.UsualFolder = SystemPrograms.Downloads();
        app.Failed += ErrorLog.Write;
        if (store.ReadingProblem is { } unread)
        {
            problem = unread + (problem is null ? "" : "\n" + problem);
        }

        return new(app, problem);
    }

    /// <summary>The ids of the networks that are in use, for whoever goes on in our place.</summary>
    public static IReadOnlyList<string> NetworksOf(ChatApp app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return [.. app.Networks.Where(n => n.State != ConnectionState.Disconnected).Select(n => n.Config.Id)];
    }

    /// <summary>
    /// Starts what was opened. When it goes on in place of another one, the networks that were in use
    /// there are connected to as well, also those that aren't connected to at every start.
    /// </summary>
    /// <param name="networks">Their ids.</param>
    public static async Task BeginAsync(ChatApp app, IReadOnlyList<string> networks)
    {
        ArgumentNullException.ThrowIfNull(app);
        var (network, name) = (app.Settings.Window.OpenNetwork, app.Settings.Window.OpenName);
        await app.StartAsync();
        var before = app.Current;
        foreach (var next in app.Networks.Where(n => networks.Contains(n.Config.Id) && n.State == ConnectionState.Disconnected).ToList())
        {
            _ = next.ConnectAsync();
            if (next.Config.Id == network && app.Current == before && app.MayOpen())
            {
                // The core couldn't open what was open, as the network wasn't in use yet.
                app.Current = (name.Length == 0 ? null : next.Find(name)) ?? next.Server;
            }
        }
    }

    private static string UsualFolder()
    {
        if (OperatingSystem.IsMacOS())
        {
            return MacSystem.DataFolder;
        }

        // The specification says to ignore a path that isn't whole.
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return Path.Combine(
            Path.IsPathFullyQualified(data ?? "") ? data! : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share"), "applecat");
    }
}

/// <summary>An opened data folder, and what to tell the user about it.</summary>
/// <param name="Problem">Trouble with the settings or a backup. After an empty line comes what it means.</param>
public sealed record Opened(ChatApp App, string? Problem);
