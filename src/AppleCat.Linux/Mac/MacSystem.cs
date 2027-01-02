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
using System.Text.RegularExpressions;
using AppleCat.Core;

namespace AppleCat.Linux;

/// <summary>What the terminal version uses on a Mac, where most of what Linux has isn't there.</summary>
internal static partial class MacSystem
{
    public const string Opener = "/usr/bin/open";
    public const string Clipboard = "/usr/bin/pbcopy";
    private const string Who = "/usr/bin/who";

    private static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>The data of the terminal version. The app for the Mac has a folder of its own, so both can run at once.</summary>
    public static string DataFolder => Path.Combine(Home, "Library", "Application Support", "applecat-cli");

    public static string Cache => Path.Combine(Home, "Library", "Caches");

    /// <summary>Not in Documents: macOS asks before a program may look there, and nobody sees that question over SSH.</summary>
    public static string LogFolder => Path.Combine(Home, "AppleCat logs");

    /// <summary>The user sits at another computer. Nothing that comes up or sounds on this one reaches them.</summary>
    public static bool IsOverSsh(Func<string, string?>? variable = null)
    {
        variable ??= Environment.GetEnvironmentVariable;
        return variable("SSH_CONNECTION") is { Length: > 0 } || variable("SSH_TTY") is { Length: > 0 };
    }

    /// <summary>What is known of a terminal: only whether someone uses it from another computer.</summary>
    /// <param name="name">Such as /dev/ttys003.</param>
    public static OuterTerminal Terminal(string name)
    {
        // What this was started with can be from before tmux or GNU Screen was attached somewhere else.
        var users = SystemPrograms.AskAsync(Who, 2).GetAwaiter().GetResult() ?? "";
        var isOverSsh = IsRemote(users, Path.GetFileName(name)) ?? IsOverSsh();
        return new(name, 0, "", "", 0, new HashSet<int>(), IsWayland: false, isOverSsh) { IsOverSsh = isOverSsh };
    }

    /// <summary>Whether the list of users has another computer for a terminal, or null when it doesn't have that terminal.</summary>
    internal static bool? IsRemote(string users, string terminal) =>
        users.Split('\n').Select(l => Login().Match(l)).FirstOrDefault(m => m.Success && m.Groups["on"].Value == terminal) is { } login ? login.Groups["from"].Success : null;

    [GeneratedRegex(@"^\S+\s+(?<on>\S+)\s.*?(?:\((?<from>[^)]+)\))?\s*$")]
    private static partial Regex Login();

    /// <summary>VoiceOver runs, for anyone on this computer.</summary>
    public static bool HasVoiceOver()
    {
        var all = Process.GetProcessesByName("VoiceOver");
        foreach (var one in all)
        {
            one.Dispose();
        }

        return all.Length > 0;
    }

    /// <summary>Shows a notification. The text goes in through a pipe, as everyone can see what a program is started with.</summary>
    public static async Task NotifyAsync(string title, string text)
    {
        if (!await SystemPrograms.CopyAsync(NotificationOf(title, text), "/usr/bin/osascript", ["-"], TimeSpan.FromSeconds(10)).ConfigureAwait(false))
        {
            ErrorLog.Write("A notification couldn't be shown");
        }
    }

    internal static string NotificationOf(string title, string text)
    {
        static string Quoted(string text) => "\"" + string.Concat(text.Select(c => c is '"' or '\\' ? "\\" + c : char.IsControl(c) ? " " : c.ToString())) + "\"";
        return $"display notification {Quoted(text)} with title {Quoted(title)}\n";
    }
}
