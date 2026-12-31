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
        get => StartsAt(AutostartFile());
    }

    internal static bool StartsAt(string file)
    {
        try
        {
            return File.Exists(file) && !File.ReadLines(file).Any(line =>
                line.Trim().Equals("Hidden=true", StringComparison.OrdinalIgnoreCase)
                || line.Trim().Equals("X-GNOME-Autostart-enabled=false", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            return false;
        }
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

    /// <summary>Refreshes AppleCat's own entries after an update. An entry someone edited stays as it is.</summary>
    public static void RenewStart(string? folder = null) =>
        Renew(folder, AutostartFile(), LinksFile(folder), IsInstalled(), Program, Programs.Find("applecat"));

    internal static void Renew(string? folder, string file, string links, bool installed, string executable, string? onPath = null)
    {
        Try(file, DataOf(folder), $" {Quietly}{DataOf(folder)}", false);
        Try(links, null, LinksArguments(folder), true);

        void Try(string path, string? oldArguments, string arguments, bool forLinks)
        {
            if (!File.Exists(path))
            {
                return;
            }

            try
            {
                var text = File.ReadAllText(path);
                var end = forLinks ? LinksEnd(folder) : "";
                var before = Written(text, arguments, end);
                if (before is null && (oldArguments is null || Written(text, oldArguments) is null))
                {
                    // It belongs to another data folder or someone edited it.
                    return;
                }

                if (forLinks && installed && folder is null)
                {
                    File.Delete(path);
                    return;
                }

                // A packaged entry uses the name found on the program search path.
                var previous = before == "applecat" ? onPath : before;
                if (before == executable || previous is null
                    || (Path.IsPathFullyQualified(previous) && (!File.Exists(previous) || IsOtherDownload(previous, executable))))
                {
                    var wanted = Entry(arguments, executable) + end;
                    if (text != wanted)
                    {
                        File.WriteAllText(path, wanted);
                    }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                ErrorLog.Write(e);
            }
        }
    }

    private static bool IsOtherDownload(string before, string now)
    {
        static string? Download(string path) => path.Split('/').LastOrDefault(p =>
            p.StartsWith("applecat-", StringComparison.Ordinal) && p.Contains("-linux-", StringComparison.Ordinal));

        return Download(before) is { } old && Download(now) is { } current && old != current;
    }

    private static string LinksArguments(string? folder) => DataOf(folder) + " %u";
    private static string LinksEnd(string? folder) => folder is null ? "" : "NoDisplay=true\n";

    public static string? CloseLinks(string? folder = null) =>
        CloseLinks(folder, LinksFile(folder), Path.Combine(Folder("XDG_CONFIG_HOME", ".config"), "mimeapps.list"));

    internal static string? CloseLinks(string? folder, string file, string mime)
    {
        try
        {
            if (File.Exists(file) && Written(File.ReadAllText(file), LinksArguments(folder), LinksEnd(folder)) is null)
            {
                return "The desktop entry has been changed. Choose another program for irc: links in the settings of your desktop";
            }

            if (File.Exists(mime))
            {
                var before = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(mime));
                var after = WithoutLinks(before, LinksName(folder));
                if (before != after)
                {
                    File.WriteAllText(mime, after);
                }
            }

            if (File.Exists(file))
            {
                File.Delete(file);
            }

            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLog.Write(e);
            return "Couldn't turn off opening links in AppleCat: " + e.Message;
        }
    }

    // Keep other applications and the order of their entries, comments and line endings.
    private static string WithoutLinks(string before, string name)
    {
        var result = new System.Text.StringBuilder();
        var applies = false;
        var from = 0;
        while (from < before.Length)
        {
            var next = before.IndexOf('\n', from) is >= 0 and var newline ? newline + 1 : before.Length;
            var line = before[from..next];
            from = next;
            var text = line.TrimEnd('\r', '\n');
            var section = text.TrimStart('\uFEFF').Trim();
            if (section.StartsWith('['))
            {
                applies = section is "[Default Applications]" or "[Added Associations]";
            }

            var equals = text.IndexOf('=');
            if (!applies || equals < 0 || !_kinds.Contains(text[..equals].Trim()))
            {
                result.Append(line);
                continue;
            }

            var entries = text[(equals + 1)..].Split(';');
            var kept = entries.Where(e => e.Trim() != name).ToList();
            if (kept.Count == entries.Length)
            {
                result.Append(line);
            }
            else if (kept.Any(e => !string.IsNullOrWhiteSpace(e)))
            {
                result.Append(text.AsSpan(0, equals + 1)).AppendJoin(';', kept).Append(line.AsSpan(text.Length));
            }
        }

        return result.ToString();
    }

    /// <summary>irc: links open in AppleCat.</summary>
    /// <param name="folder">The folder with the data, when it isn't the usual one. They have to open with that.</param>
    public static bool OpensLinks(string? folder = null) =>
        _kinds.All(k => Ask("query", "default", k)?.Trim() == LinksName(folder)) && UsesThisCopy(folder);

    private static bool UsesThisCopy(string? folder)
    {
        var file = LinksFile(folder);
        return File.Exists(file) ? File.ReadAllText(file) == Entry(LinksArguments(folder)) + LinksEnd(folder) : folder is null && IsInstalled();
    }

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

            return UsesThisCopy(folder);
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
            if (File.Exists(file) && Written(File.ReadAllText(file), LinksArguments(folder), LinksEnd(folder)) is null)
            {
                return "The desktop entry has been changed. Choose AppleCat in the settings of your desktop";
            }

            if (folder is null && IsInstalled())
            {
                if (File.Exists(file))
                {
                    File.Delete(file);
                }
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, Entry(LinksArguments(folder)) + LinksEnd(folder));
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

    internal static string LinksEntry(string folder) => Entry(LinksArguments(folder)) + LinksEnd(folder);

    /// <summary>A package has brought a desktop entry for everyone.</summary>
    private static bool IsInstalled() => (Environment.GetEnvironmentVariable("XDG_DATA_DIRS") is { Length: > 0 } set ? set : "/usr/local/share:/usr/share")
        .Split(':', StringSplitOptions.RemoveEmptyEntries).Any(f => File.Exists(Path.Combine(f, "applications", Id + ".desktop")));

    private static string Program => ProgramOf(Environment.ProcessPath, Programs.Find("applecat"));

    internal static string ProgramOf(string? path, string? found)
    {
        if (path is null || path == found)
        {
            return "applecat";
        }

        try
        {
            // In a package, applecat in usr/bin starts the program in usr/lib. In an older one it is a link to that.
            if (found is null || !Path.IsPathFullyQualified(found))
            {
                return path;
            }

            var target = File.ResolveLinkTarget(found, true)?.FullName ?? found;
            return target == path || Path.GetFullPath("../lib/applecat/applecat", Path.GetDirectoryName(target)!) == path ? "applecat" : path;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return path;
        }
    }

    private const string Mark = "X-AppleCat-Written=1";

    private static string? Written(string text, string arguments, string end = "")
    {
        var line = text.Split('\n').FirstOrDefault(l => l.StartsWith("Exec=", StringComparison.Ordinal));
        if (line is null || !line.EndsWith(arguments, StringComparison.Ordinal) || line.Length < arguments.Length + 7)
        {
            return null;
        }

        // An old entry has just the quoted executable, without the two newer lines.
        var quoted = line[5..^arguments.Length];
        if (quoted[0] != '"' || quoted[^1] != '"')
        {
            return null;
        }

        var path = quoted[1..^1].Replace("%%", "%", StringComparison.Ordinal).Replace(@"\\$", "$", StringComparison.Ordinal)
            .Replace(@"\\`", "`", StringComparison.Ordinal).Replace("\\\\\"", "\"", StringComparison.Ordinal).Replace(@"\\\\", @"\", StringComparison.Ordinal);
        var current = Entry(arguments, path) + end;
        static string Earlier(string entry) => entry.Replace("SingleMainWindow=true\nX-GNOME-UsesNotifications=true\n", "", StringComparison.Ordinal);
        var old = current.Replace(Mark + "\n", "", StringComparison.Ordinal)
            .Replace("TryExec=" + Executable(path) + "\n", "", StringComparison.Ordinal);
        return text == current || text == old || text == Earlier(current) || text == Earlier(old) ? path : null;
    }

    private static string Executable(string path) => path.Replace(@"\", @"\\", StringComparison.Ordinal);

    /// <summary>A desktop entry that starts this copy of AppleCat.</summary>
    /// <param name="arguments">What follows the program, ready to be written.</param>
    internal static string Entry(string arguments, string? executable = null) =>
        $"""
        [Desktop Entry]
        Type=Application
        Name=AppleCat
        Comment=Chat on IRC
        Exec={Quote(executable ?? Program)}{arguments}
        TryExec={Executable(executable ?? Program)}
        {Mark}
        Icon={Id}
        Terminal=false
        Categories=Network;Chat;IRCClient;
        MimeType={string.Join(';', _kinds)};
        StartupNotify=true
        SingleMainWindow=true
        X-GNOME-UsesNotifications=true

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

    internal static Task<string?> AskAsync(string program, params string[] arguments) => SystemPrograms.AskAsync(program, 5, arguments);
}
