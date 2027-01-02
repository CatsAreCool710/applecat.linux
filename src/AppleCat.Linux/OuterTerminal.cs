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
using System.Text;

namespace AppleCat.Linux;

/// <summary>
/// A terminal that the user can look at: the one AppleCat runs in, or one where tmux or GNU Screen is
/// attached. What runs in it knows its window, which can be another one than where all of it was started.
/// </summary>
/// <param name="Console">The number of the console, or 0 for a terminal of the desktop.</param>
/// <param name="Display">The X server that it is on, or nothing.</param>
/// <param name="Window">Its window there, or 0 when the terminal doesn't say.</param>
/// <param name="Programs">What runs in it and all that this was started by, among them the terminal itself.</param>
/// <param name="IsWayland">Its desktop uses Wayland, so its window may be none of an X server.</param>
/// <param name="IsRemote">Its window is on another computer or belongs to Windows, and nobody here knows of that.</param>
public sealed record OuterTerminal(string Name, int Console, string Display, string Authority, uint Window, IReadOnlySet<int> Programs, bool IsWayland, bool IsRemote)
{
    /// <summary>The user sits at another computer, so what sounds or comes up on this one doesn't reach them.</summary>
    public bool IsOverSsh { get; init; }

    /// <summary>The terminals where a GNU Screen is attached. Null when that can't be seen.</summary>
    /// <param name="session">Its name, which starts with the number of its process.</param>
    /// <param name="processes">Where the system lists them, for tests.</param>
    public static string[]? OfScreen(string session, string processes = "/proc")
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!int.TryParse(session.Split('.')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var server))
        {
            return null;
        }

        try
        {
            // It keeps each of them open. Those of its own windows it only has from the other side.
            return [.. Directory.EnumerateFileSystemEntries(Path.Combine(processes, $"{server}", "fd")).Select(TargetOf)
                .Where(t => t.StartsWith("/dev/pts/", StringComparison.Ordinal) || Seat.NumberOf(t) > 0).Distinct().Order(StringComparer.Ordinal)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What is known of a terminal from the programs that run in it.</summary>
    /// <param name="name">Such as /dev/pts/3.</param>
    public static OuterTerminal Find(string name, string processes = "/proc")
    {
        ArgumentNullException.ThrowIfNull(name);
        if (OperatingSystem.IsMacOS())
        {
            return MacSystem.Terminal(name);
        }

        var number = DeviceOf(name);
        Dictionary<string, string>? best = null;
        var process = 0;
        foreach (var folder in number == 0 ? [] : Folders(processes))
        {
            if (StatOf(folder) is not { } stat || stat.Terminal != number || VariablesOf(folder) is not { } variables)
            {
                continue;
            }

            if (best is null || (!best.ContainsKey("WINDOWID") && variables.ContainsKey("WINDOWID")))
            {
                (best, process) = (variables, int.Parse(Path.GetFileName(folder), CultureInfo.InvariantCulture));
            }
        }

        string Of(string variable) => best?.GetValueOrDefault(variable) ?? "";
        var isOverSsh = Of("SSH_CONNECTION").Length > 0 || Of("SSH_TTY").Length > 0;
        return new(name, Seat.NumberOf(name), Of("DISPLAY"), Of("XAUTHORITY"),
            uint.TryParse(Of("WINDOWID"), NumberStyles.None, CultureInfo.InvariantCulture, out var window) ? window : 0,
            Above(process, processes), Of("WAYLAND_DISPLAY").Length > 0, isOverSsh || Of("WSL_DISTRO_NAME").Length > 0)
        { IsOverSsh = isOverSsh };
    }

    /// <summary>A process and those that started it, but not the first ones, which started everything.</summary>
    internal static HashSet<int> Above(int process, string processes = "/proc")
    {
        HashSet<int> all = [];
        while (process > 1 && StatOf(Path.Combine(processes, $"{process}")) is { } stat && stat.Name is not ("systemd" or "init" or "login") && all.Add(process))
        {
            process = stat.Parent;
        }

        return all;
    }

    /// <summary>What started a process, or 0 when that isn't known.</summary>
    internal static int ParentOf(int process, string processes = "/proc") => StatOf(Path.Combine(processes, $"{process}"))?.Parent ?? 0;

    /// <summary>The number that the system has for a terminal, as it is in the list of processes.</summary>
    internal static int DeviceOf(string name)
    {
        const int Consoles = 4;
        const int Others = 136;
        if (Seat.NumberOf(name) is > 0 and var console)
        {
            return (Consoles << 8) | console;
        }

        return name.StartsWith("/dev/pts/", StringComparison.Ordinal) && int.TryParse(name.AsSpan(9), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? (Others << 8) | (number & 0xff) | ((number & ~0xff) << 12) : 0;
    }

    /// <summary>The name of a process, what started it, and its terminal.</summary>
    private static (string Name, int Parent, int Terminal)? StatOf(string folder)
    {
        try
        {
            // The name is in parentheses, and can have some itself.
            var text = File.ReadAllText(Path.Combine(folder, "stat"));
            var (start, end) = (text.IndexOf('('), text.LastIndexOf(')'));
            var rest = text[(end + 2)..].Split(' ');
            return (text[(start + 1)..end], int.Parse(rest[1], CultureInfo.InvariantCulture), int.Parse(rest[4], CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or FormatException or OverflowException or IndexOutOfRangeException)
        {
            // It ended just now.
            return null;
        }
    }

    private static Dictionary<string, string>? VariablesOf(string folder)
    {
        try
        {
            Dictionary<string, string> all = [];
            foreach (var one in Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(folder, "environ"))).Split('\0'))
            {
                if (one.IndexOf('=', StringComparison.Ordinal) is > 0 and var at)
                {
                    all[one[..at]] = one[(at + 1)..];
                }
            }

            return all;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // It is someone else's.
            return null;
        }
    }

    private static IEnumerable<string> Folders(string processes)
    {
        try
        {
            return [.. Directory.EnumerateDirectories(processes).Where(f => Path.GetFileName(f).All(char.IsAsciiDigit))];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string TargetOf(string link)
    {
        try
        {
            return File.ResolveLinkTarget(link, returnFinalTarget: false)?.FullName ?? "";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }
}
