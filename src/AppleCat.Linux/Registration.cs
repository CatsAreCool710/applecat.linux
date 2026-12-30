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

namespace AppleCat.Linux;

/// <summary>What the desktop knows about AppleCat: whether it starts with the session, and whether irc: links open in it.</summary>
public static class Registration
{
    /// <summary>The name of the desktop entry, which is also the program's id.</summary>
    public const string Id = "io.github.applecat.AppleCat";

    /// <summary>Tells AppleCat that the desktop started it with the session, and nobody asked for its window.</summary>
    public const string Quietly = "--quiet";

    /// <summary>Turns Do not disturb on or off in the AppleCat that is running, for the menu that a desktop has for a program.</summary>
    public const string Quiet = "--do-not-disturb";

    private static readonly string[] _kinds = ["x-scheme-handler/irc", "x-scheme-handler/ircs"];

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>AppleCat starts when the user logs in.</summary>
    public static bool StartsAtLogin
    {
        get => File.Exists(AutostartFile());
    }

    /// <summary>Changes whether it starts when the user logs in. Gives what went wrong, or null.</summary>
    /// <param name="folder">The folder with the data, when it isn't the usual one.</param>
    public static string? SetStartsAtLogin(bool isOn, string? folder = null)
    {
        try
        {
            var file = AutostartFile();
            if (!isOn)
            {
                File.Delete(file);
                return null;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, AutostartEntry(folder));
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            return "AppleCat can't be started at login: " + e.Message;
        }
    }

    internal static string AutostartEntry(string? folder) => Entry($" {Quietly}{DataOf(folder)}");

    /// <summary>It is as AppleCat wrote it before.</summary>
    internal static bool IsLoud(string entry, string? folder) => entry == Entry(DataOf(folder));

    private static string DataOf(string? folder) => folder is null ? "" : " --data " + Quote(folder);

    /// <summary>One from before it could start quietly does so from now on. If someone has changed it, it stays as it is.</summary>
    public static void RenewStart(string? folder = null)
    {
        try
        {
            var file = AutostartFile();
            if (File.Exists(file) && IsLoud(File.ReadAllText(file), folder))
            {
                File.WriteAllText(file, AutostartEntry(folder));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
        }
    }

    /// <summary>irc: links open in AppleCat.</summary>
    /// <param name="folder">The folder with the data, when it isn't the usual one. They have to open with that.</param>
    public static bool OpensLinks(string? folder = null) =>
        _kinds.All(k => Ask("query", "default", k)?.Trim() == LinksName(folder)) && (folder is null || (File.Exists(LinksFile(folder)) && File.ReadAllText(LinksFile(folder)) == LinksEntry(folder)));

    /// <summary>Asks away from the window, which can already be shown.</summary>
    public static Task<bool?> OpensLinksAsync(string? folder = null) => Task.Run<bool?>(() =>
    {
        try
        {
            foreach (var kind in _kinds)
            {
                if (Ask("query", "default", kind) is not { } answer)
                {
                    return null;
                }

                if (answer.Trim() != LinksName(folder))
                {
                    return false;
                }
            }

            return folder is null || (File.Exists(LinksFile(folder)) && File.ReadAllText(LinksFile(folder)) == LinksEntry(folder));
        }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException)
        {
            return null;
        }
    });

    /// <summary>Lets AppleCat open irc: links. Which program does it otherwise is chosen in the system's settings.</summary>
    /// <param name="folder">The folder with the data, when it isn't the usual one.</param>
    public static string? OpenLinks(string? folder = null)
    {
        try
        {
            var file = LinksFile(folder);
            if (folder is not null || (!File.Exists(file) && !IsInstalled()))
            {
                // This is for a copy that was only unpacked, or one with a folder of its own.
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, folder is null ? Entry(" %u") : LinksEntry(folder));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            return "Links can't be opened in AppleCat: " + e.Message;
        }

        return _kinds.All(k => Ask("default", LinksName(folder), k) is not null) && OpensLinks(folder) ? null : "The system didn't take AppleCat for irc: links. You can choose it in the settings of your desktop";
    }

    /// <summary>An entry of its own for another folder, so that AppleCat in the menu stays what it is.</summary>
    private static string LinksName(string? folder) => Id + (folder is null ? "" : ".links") + ".desktop";

    private static string LinksFile(string? folder) => Path.Combine(Folder("XDG_DATA_HOME", ".local/share"), "applications", LinksName(folder));

    internal static string LinksEntry(string folder) => Entry($" --data {Quote(folder)} %u") + "NoDisplay=true\n";

    /// <summary>A package has brought a desktop entry for everyone.</summary>
    private static bool IsInstalled() => (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } set ? set : "/usr/local/share:/usr/share")
        .Split(':', StringSplitOptions.RemoveEmptyEntries).Any(f => File.Exists(Path.Combine(f, "applications", Id + ".desktop")));

    /// <summary>A desktop entry that starts this copy of AppleCat.</summary>
    /// <param name="arguments">What follows the program, ready to be written.</param>
    internal static string Entry(string arguments) =>
        $"""
        [Desktop Entry]
        Type=Application
        Name=AppleCat
        Comment=Chat on IRC
        Exec={Quote(Environment.ProcessPath ?? "applecat")}{arguments}
        Icon={Id}
        Terminal=false
        Categories=Network;Chat;IRCClient;
        MimeType={string.Join(';', _kinds)};
        StartupNotify=true

        """;

    /// <summary>As the specification for desktop entries wants it.</summary>
    internal static string Quote(string text) =>
        "\"" + text.Replace(@"\", @"\\\\", StringComparison.Ordinal).Replace("\"", @"\\""", StringComparison.Ordinal).Replace("`", @"\\`", StringComparison.Ordinal)
            .Replace("$", @"\\$", StringComparison.Ordinal).Replace("%", "%%", StringComparison.Ordinal) + "\"";

    private static string AutostartFile() => Path.Combine(Folder("XDG_CONFIG_HOME", ".config"), "autostart", Id + ".desktop");

    private static string Folder(string variable, string usual) =>
        Environment.GetEnvironmentVariable(variable) is { } set && Path.IsPathFullyQualified(set) ? set : Path.Combine(Home, usual);

    /// <summary>Asks xdg-mime, and gives what it wrote, or null when it failed.</summary>
    private static string? Ask(params string[] arguments) =>
        Programs.Find("xdg-mime") is { } program ? AskAsync(program, arguments).GetAwaiter().GetResult() : null;

    internal static Task<string?> AskAsync(string program, params string[] arguments) => Programs.AskAsync(program, 5, arguments);
}
